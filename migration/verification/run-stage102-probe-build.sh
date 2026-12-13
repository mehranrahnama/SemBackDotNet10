#!/usr/bin/env bash
# Build the Stage 101 probe after its isolated Restore; do not run it.
set -euo pipefail
if (($# != 2)); then echo 'usage: PROBE_SCRATCH REPORTS' >&2; exit 2; fi
root=$(realpath "$1"); reports=$(realpath "$2")
project=Probe/Stage98MvcProbe.csproj
cd "$root"
[[ -f "$project" && -f Probe/obj/project.assets.json && -f SemBackDotNet10/obj/project.assets.json ]]
unset NUGET_FALLBACK_PACKAGES
export DOTNET_CLI_HOME="$root/home" DOTNET_NOLOGO=1 DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER=1 MSBuildEnableWorkloadResolver=false LC_ALL=C
rc=0
timeout -k 15 "${STAGE102_BUILD_TIMEOUT:-900}" dotnet build "$project" --no-restore --disable-build-servers --configuration Release --nologo -p:UseSharedCompilation=false -p:RunAnalyzers=true -p:RunAnalyzersDuringBuild=true -p:EnableNETAnalyzers=true -p:CopyLocalLockFileAssemblies=false > "$root/Stage102.probe.raw.log" 2>&1 || rc=$?
printf '%s\n' "$rc" > "$reports/Stage102.probe.Build.exit"
python3 - "$root" "$reports" <<'PY'
from pathlib import Path
import json, sys
root,reports=map(Path,sys.argv[1:])
a=json.loads((root/'Probe/obj/project.assets.json').read_text())
paths={str(root):'<scratch>', **dict.fromkeys(a['packageFolders'],'<cache>'), **dict.fromkeys(a['project']['restore']['sources'],'<feed>')}
text=(root/'Stage102.probe.raw.log').read_text(errors='replace')
for path,label in sorted(paths.items(),key=lambda x:-len(x[0])):
    text=text.replace(path,label)
(reports/'Stage102.probe.Build.log').write_text(text)
PY
exit "$rc"
