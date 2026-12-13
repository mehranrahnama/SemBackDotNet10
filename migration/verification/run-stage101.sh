#!/usr/bin/env bash
set -euo pipefail
if (($# != 5)); then echo 'usage: ZIP FEED SCRATCH REPORTS app|probe' >&2; exit 2; fi
ZIP=$(realpath "$1"); FEED=$(realpath "$2"); ROOT=$(realpath "$3"); REPORT=$(realpath "$4"); mode=$5
[[ $mode == app || $mode == probe ]] || exit 2
CACHE=$(realpath -m "${STAGE101_CACHE:-$ROOT/packages}")
[[ ! -e $CACHE && ! -e $ROOT/SemBackDotNet10 ]] || exit 2
[[ $ROOT != "$CACHE" ]] || exit 2
python3 - "$ZIP" "$ROOT" "$mode" <<'PY'
from pathlib import Path
from zipfile import ZipFile
import sys
root=Path(sys.argv[2]); mode=sys.argv[3]
with ZipFile(sys.argv[1]) as z:
    for name in z.namelist():
        if mode=='app' and name!='SemBackDotNet10/SemBackDotNet10.csproj':
            continue
        p=Path(name)
        if not p.parts or p.parts[0]!='SemBackDotNet10' or '..' in p.parts or name.endswith('/'):
            continue
        if p.name=='Stage91MvcProbe.cs.txt' and mode=='probe':
            out=root/'Probe/Program.cs'
        elif not set(p.parts[1:-1]) & {'bin','obj','.git'} and p.suffix in {'.cs','.csproj','.resx','.razor','.cshtml','.props','.targets'}:
            out=root/p
        else:
            continue
        out.parent.mkdir(exist_ok=True,parents=True)
        out.write_bytes(z.read(name))
PY
project=SemBackDotNet10/SemBackDotNet10.csproj
if [[ $mode == probe ]]; then
    project=Probe/Stage98MvcProbe.csproj
    printf '%s\n' '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup><ItemGroup><FrameworkReference Include="Microsoft.AspNetCore.App"/><ProjectReference Include="../SemBackDotNet10/SemBackDotNet10.csproj"/></ItemGroup></Project>' > "$ROOT/$project"
fi
cd "$ROOT"
printf '%s\n' '<configuration><packageSources><clear/></packageSources><fallbackPackageFolders><clear/></fallbackPackageFolders></configuration>' > NuGet.Config
unset NUGET_FALLBACK_PACKAGES
export DOTNET_CLI_HOME="$ROOT/home" NUGET_HTTP_CACHE_PATH="$ROOT/http" NUGET_CERT_REVOCATION_MODE=offline
export DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER=1 DOTNET_NOLOGO=1 MSBuildEnableWorkloadResolver=false LC_ALL=C
prefix="$REPORT/Stage101.$mode"
rc=0
# Capture the SDK result before aggregation and scrub temporary roots from text logs.
(timeout -k 5 "${STAGE101_RESTORE_TIMEOUT:-220}" dotnet restore "$project" --configfile NuGet.Config --source "$FEED" --packages "$CACHE" --no-http-cache -p:NuGetAudit=false -p:RestoreFallbackFolders= -p:RestoreAdditionalProjectFallbackFolders=) > "$ROOT/restore.log" 2>&1 || rc=$?
python3 -c 'import sys; from pathlib import Path; print(Path(sys.argv[1]).read_text(errors="replace").replace(sys.argv[2], "<scratch>").replace(sys.argv[3], "<feed>"),end="")' "$ROOT/restore.log" "$ROOT" "$FEED" > "$prefix.Restore.log"
printf '%s\n' "$rc" > "$prefix.Restore.exit"
((rc==0)) || exit "$rc"
python3 - "$ROOT" "$FEED" "$prefix" "$CACHE" <<'PY'
import json,sys
from pathlib import Path
root,feed=map(Path,sys.argv[1:3]); rows={}
for p in sorted(root.glob('*/obj/project.assets.json')):
    x=json.loads(p.read_text()); r=x['project']['restore']
    names=sorted(k for k,v in x['libraries'].items() if v['type']=='package')
    only_source=set(r.get('sources',{}))=={str(feed)}
    only_cache={Path(k) for k in x['packageFolders']}=={Path(sys.argv[4])}
    fallback_count=len(r.get('fallbackFolders', []))
    archive_count=sum((feed/(n.lower().replace('/','.')+'.nupkg')).is_file() for n in names)
    rows[p.parts[-3]]={'package_count': len(names), 'listed_in_feed_count': archive_count,'only_local_source': only_source,'only_dedicated_cache': only_cache,'fallback_count': fallback_count,'packages': names,'diagnostics': sorted({item['code'] for item in x.get('logs',[])})}
assert len(rows)==(2 if Path(sys.argv[3]).name.endswith('.probe') else 1)
Path(sys.argv[3]+'.Assets.json').write_text(json.dumps(rows,indent=2)+'\n')
assert all(r['only_local_source'] and r['only_dedicated_cache'] and not r['fallback_count'] and r['package_count']==r['listed_in_feed_count'] for r in rows.values())
PY
[[ $mode == probe && ${STAGE101_BUILD:-0} == 1 ]] || exit 0
rc=0
(timeout -k 5 "${STAGE101_BUILD_TIMEOUT:-260}" dotnet build "$project" --no-restore --disable-build-servers -c Release -nologo -p:UseSharedCompilation=false -p:RunAnalyzers=true -p:RunAnalyzersDuringBuild=true) > "$ROOT/build.log" 2>&1 || rc=$?
python3 -c 'import sys; from pathlib import Path; print(Path(sys.argv[1]).read_text(errors="replace").replace(sys.argv[2], "<scratch>"),end="")' "$ROOT/build.log" "$ROOT" > "$prefix.Build.log"
printf '%s\n' "$rc" > "$prefix.Build.exit"
exit "$rc"
