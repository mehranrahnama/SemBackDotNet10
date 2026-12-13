#!/usr/bin/env bash
# Build on a successful Stage 101 standalone Restore; do not start the app.
set -euo pipefail
if (($# != 3)); then echo 'usage: ZIP STAGE101_APP_SCRATCH REPORTS' >&2; exit 2; fi
archive=$(realpath "$1"); root=$(realpath "$2"); reports=$(realpath "$3")
project=SemBackDotNet10/SemBackDotNet10.csproj
[[ -f "$root/NuGet.Config" && -f "$root/SemBackDotNet10/obj/project.assets.json" && ! -e "$root/SemBackDotNet10/Program.cs" ]]
python3 - "$archive" "$root" "$project" <<'PY'
from pathlib import Path, PurePosixPath
from zipfile import ZipFile
import json,sys
archive, root, project = Path(sys.argv[1]), Path(sys.argv[2]), Path(sys.argv[3])
r = json.loads((root / project.parent / 'obj/project.assets.json').read_text())
restore = r['project']['restore']
if len(r['packageFolders']) != 1 or restore.get('fallbackFolders') or len(restore.get('sources', {})) != 1:
    raise SystemExit('Build requires one package cache, one source, and no fallback')
cache = Path(next(iter(r['packageFolders'])))
if not cache.is_dir():
    raise SystemExit('Restored cache not found')
for name, package in r['libraries'].items():
    if package['type'] == 'package' and not (cache / package['path'] / '.nupkg.metadata').is_file():
        raise SystemExit(f'Restored cache incomplete: {name}')
with ZipFile(archive) as z:
    if (root/project).read_bytes() != z.read(project.as_posix()):
        raise SystemExit('Restored project differs from archive')
    for name in z.namelist():
        p = PurePosixPath(name)
        if not p.parts or p.parts[0] != 'SemBackDotNet10' or {'..','.git','bin','obj'} & set(p.parts):
            continue
        if p.suffix not in {'.cs','.csproj','.resx','.razor','.cshtml','.props','.targets'} or p.as_posix() == project.as_posix():
            continue
        out = root.joinpath(*p.parts)
        out.parent.mkdir(parents=True, exist_ok=True)
        out.write_bytes(z.read(name))
PY
cd "$root"
unset NUGET_FALLBACK_PACKAGES
export DOTNET_CLI_HOME="$root/home" DOTNET_NOLOGO=1 DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER=1 MSBuildEnableWorkloadResolver=false LC_ALL=C
rc=0
timeout -k 15 "${STAGE102_BUILD_TIMEOUT:-900}" dotnet build "$project" --no-restore --disable-build-servers --configuration Release --nologo -p:UseSharedCompilation=false -p:RunAnalyzers=true -p:RunAnalyzersDuringBuild=true -p:EnableNETAnalyzers=true > "$root/Stage102.raw.log" 2>&1 || rc=$?
printf '%s\n' "$rc" > "$reports/Stage102.Build.exit"
python3 - "$root" "$reports" <<'PY'
from pathlib import Path
import json,sys
root,reports=map(Path,sys.argv[1:])
a=json.loads((root/'SemBackDotNet10/obj/project.assets.json').read_text())
paths={str(root):'<scratch>', **dict.fromkeys(a['packageFolders'],'<cache>'), **dict.fromkeys(a['project']['restore']['sources'],'<feed>')}
text=(root/'Stage102.raw.log').read_text(errors='replace')
for path,label in sorted(paths.items(),key=lambda x:-len(x[0])):
    text=text.replace(path,label)
(reports/'Stage102.Build.log').write_text(text)
PY
exit "$rc"
