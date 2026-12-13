#!/usr/bin/env bash
# Caller must first verify a successful offline Restore of the project manifest.
set -euo pipefail
if (($# != 5)); then printf '%s\n' 'usage: run-stage98-mvc.sh ZIP FEED CACHE SCRATCH REPORTS' >&2; exit 2; fi
ZIP=$(realpath "$1"); FEED=$(realpath "$2"); CACHE=$(realpath "$3"); ROOT=$(realpath "$4"); REPORTS=$(realpath "$5")
export DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER=1 MSBuildEnableWorkloadResolver=false
# Optional for reproducing the retry: RunAnalyzers=false changes analysis, not project source.
build_options=()
if [[ ${STAGE98_SKIP_ANALYZERS:-0} = 1 ]]; then build_options+=(-p:RunAnalyzers=false); fi
python3 - "$ZIP" "$ROOT" <<'PY'
from pathlib import Path
from zipfile import ZipFile
import shutil,sys
root=Path(sys.argv[2]); probe=root/'Probe'; probe.mkdir()
with ZipFile(sys.argv[1]) as z:
    for name in z.namelist():
        p=Path(name)
        if not p.parts or p.parts[0]!='SemBackDotNet10' or '..' in p.parts or name.endswith('/'):
            continue
        if p.name=='Stage91MvcProbe.cs.txt':
            out=probe/'Program.cs'
        elif not set(p.parts[1:-1]) & {'bin','obj','.git'} and p.suffix in {'.cs','.csproj','.resx','.razor','.cshtml','.props','.targets'}:
            out=root/p
        else:
            continue
        out.parent.mkdir(exist_ok=True,parents=True)
        with z.open(name) as src,out.open('wb') as dest:
            shutil.copyfileobj(src,dest)
PY
printf '%s\n' '<configuration><packageSources><clear/></packageSources><fallbackPackageFolders><clear/></fallbackPackageFolders></configuration>' > "$ROOT/NuGet.Config"
printf '%s\n' '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup><ItemGroup><FrameworkReference Include="Microsoft.AspNetCore.App"/><ProjectReference Include="../SemBackDotNet10/SemBackDotNet10.csproj"/></ItemGroup></Project>' > "$ROOT/Probe/Stage98MvcProbe.csproj"
cd "$ROOT"
for phase in Restore Build Mvc; do
    rc=0
    case "$phase" in
        Restore) timeout -k 5s 150s dotnet restore Probe/Stage98MvcProbe.csproj --configfile NuGet.Config --source "$FEED" --packages "$CACHE" -p:NuGetAudit=false > "$REPORTS/Stage98.ProbeRestore.log" 2>&1 || rc=$? ;;
        Build) timeout -k 5s 335s dotnet build Probe/Stage98MvcProbe.csproj --no-restore --disable-build-servers -c Release -nologo -p:UseSharedCompilation=false "${build_options[@]}" -p:OutDir="$REPORTS/build-output/" > "$REPORTS/Stage98.ProbeBuild.log" 2>&1 || rc=$? ;;
        Mvc) timeout -k 5s 45s dotnet "$REPORTS/build-output/Stage98MvcProbe.dll" project > "$REPORTS/Stage98.Mvc.json" 2> "$REPORTS/Stage98.Mvc.log" || rc=$? ;;
    esac
    printf '%s\n' "$rc" > "$REPORTS/Stage98.Probe$phase.exit"
    ((rc==0)) || exit "$rc"
done
sha256sum "$REPORTS/build-output/SemBackDotNet10.dll" | awk '{print $1 "  SemBackDotNet10.dll"}' > "$REPORTS/Stage98.LocalAssembly.sha256"
