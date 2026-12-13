#!/usr/bin/env bash
# Use an existing trusted flat local feed and a disposable restore work directory.
set -euo pipefail
if (($# != 6)); then printf '%s\n' 'usage: run-stage98-round.sh TOOLS INPUT FEED RESTORE_DIR REPORTS PREFIX' >&2; exit 2; fi
TOOLS=$(realpath "$1"); INPUT=$(realpath "$2"); FEED=$(realpath "$3"); WORK=$(realpath "$4"); REPORTS=$(realpath "$5"); P=$6
export PYTHONDONTWRITEBYTECODE=1 DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER=1 MSBuildEnableWorkloadResolver=false
python3 "$TOOLS/plan-stage97-constraints.py" "$INPUT" --fetch-input "$REPORTS/$P.FetchInput.json" > "$REPORTS/$P.Plan.json"
fetch_rc=0
python3 "$TOOLS/fetch-stage95-missing.py" "$REPORTS/$P.FetchInput.json" "$FEED" --workers 12 --seconds 16 > "$REPORTS/$P.Fetch.log" || fetch_rc=$?
printf '%s\n' "$fetch_rc" > "$REPORTS/$P.Fetch.exit"
python3 - "$REPORTS/$P.Fetch.log" <<'PY' > "$REPORTS/$P.RetryInput.txt"
import json,sys
for line in open(sys.argv[1]):
    r=json.loads(line)
    if r['state']=='unavailable':
        print(r['id']+'='+r['selected_version'])
PY
mapfile -t pending < "$REPORTS/$P.RetryInput.txt"
retry_rc=0
if ((${#pending[@]})); then
    timeout 100s python3 "$TOOLS/fetch-stage96-ranges.py" "$FEED" "${pending[@]}" > "$REPORTS/$P.Retry.log" || retry_rc=$?
fi
printf '%s\n' "$retry_rc" > "$REPORTS/$P.Retry.exit"
python3 - "$FEED" "$REPORTS/$P.FetchInput.json" <<'PY'
import json,sys
from pathlib import Path
f, i = map(Path, sys.argv[1:])
for r in json.loads(i.read_text())['packages']:
    n=r['id'].lower(); v=r['requested_by'][0]['constraint_as_reported']
    assert (f/f'{n}.{v}.nupkg').is_file(), (n,v)
PY
cd "$WORK"
# Avoid accepting stale assets even if the command times out.
rm -f obj/project.assets.json obj/project.nuget.cache
rc=0
timeout -k 5s 155s dotnet restore SemBackDotNet10.csproj --configfile NuGet.Config --source "$FEED" --packages "$WORK/packages" --force -p:NuGetAudit=false --verbosity normal > "$REPORTS/$P.Restore.log" 2>&1 || rc=$?
printf '%s\n' "$rc" > "$REPORTS/$P.Restore.exit"
summary_rc=0
python3 "$TOOLS/report-stage94-restore.py" obj/project.assets.json --restore-exit "$rc" > "$REPORTS/$P.RestoreSummary.json" || summary_rc=$?
if [[ -s obj/project.assets.json ]]; then
    python3 "$TOOLS/extract-stage97-constraints.py" obj/project.assets.json > "$REPORTS/$P.MissingConstraints.json"
fi
((summary_rc<=1)) || exit "$summary_rc"
exit "$rc"
