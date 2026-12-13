#!/usr/bin/env bash
set -euo pipefail
if (($# < 3 || $# > 4)); then
  echo 'usage: bash run-stage106.sh STAGE102_ZIP TWO_PACKAGE_FEED NEW_WORKDIR [ARCHIVED_DLL]' >&2; exit 2
fi
zip=$(realpath "$1"); feed=$(realpath "$2"); work=$(realpath -m "$3"); archive=''
if (($# == 4)); then archive=$(realpath "$4"); fi
mkdir "$work"
export DOTNET_CLI_HOME="$work/home" DOTNET_NOLOGO=1 DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1 DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER=1 MSBuildEnableWorkloadResolver=false LC_ALL=C
unset DOTNET_ADDITIONAL_DEPS DOTNET_SHARED_STORE DOTNET_STARTUP_HOOKS DOTNET_ROLL_FORWARD MSBuildSDKsPath NUGET_PACKAGES
mkdir "$work/results"; cd "$work"
dotnet --version > results/SDK.txt
if [[ $(<results/SDK.txt) != 10.0.403 ]]; then echo 'Expected SDK 10.0.403' >&2; exit 2; fi
python3 - "$zip" "$feed" <<'PY'
from pathlib import Path
from zipfile import ZipFile
import hashlib, json, sys
archive,feed=map(Path,sys.argv[1:]); prefix='SemBackDotNet10/migration/verification/'
with ZipFile(archive) as z:
    m=json.loads(z.read(prefix+'Stage102.FeedManifest.json'))
    graphs={k:json.loads(z.read(prefix+f'Stage{stage}.{k}.Assets.json')) for k,stage in [('app',101),('probe',102)]}
expected={r['version']:r['sha256'] for r in m if r['package']=='newtonsoft.json'}
assert set(expected)=={'13.0.3','13.0.4'}
for v,h in expected.items():
    with (feed/f'newtonsoft.json.{v}.nupkg').open('rb') as f:
        assert hashlib.file_digest(f,'sha256').hexdigest()==h, v
Path('expected.json').write_text(json.dumps(expected))
# These archived files are summaries, not raw project.assets.json files.
def listed(graph, project):
    return [s for s in graph[project]['packages'] if s.startswith('Newtonsoft.Json/')]
selections={'app':listed(graphs['app'],'SemBackDotNet10'),'probe':listed(graphs['probe'],'Probe'),'app_project_in_probe_restore':listed(graphs['probe'],'SemBackDotNet10')}
assert selections == {'app':['Newtonsoft.Json/13.0.4'],'probe':['Newtonsoft.Json/13.0.3'],'app_project_in_probe_restore':['Newtonsoft.Json/13.0.4']}
Path('archive-graphs.json').write_text(json.dumps(selections))
PY
mkdir source
for v in 13.0.3 13.0.4; do cp "$feed/newtonsoft.json.$v.nupkg" source/; done
printf '%s\n' '<configuration><packageSources><clear /></packageSources><fallbackPackageFolders><clear /></fallbackPackageFolders></configuration>' > NuGet.Config
for v in 13.0.3 13.0.4; do
  mkdir "$v"
  printf '%s\n' '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><NuGetAudit>false</NuGetAudit></PropertyGroup>' "<ItemGroup><PackageReference Include=\"Newtonsoft.Json\" Version=\"[$v]\" /></ItemGroup></Project>" > "$v/Resolution.csproj"
  printf '%s\n' 'using System;' 'using System.IO;' 'using System.Linq;' 'using System.Reflection;' 'using System.Security.Cryptography;' 'using System.Text.Json;' 'const string name = "Newtonsoft.Json";' 'var before = AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == name);' 'var a = Assembly.Load(name);' 'if (string.IsNullOrEmpty(a.Location)) throw new InvalidOperationException("No physical assembly location");' 'Console.WriteLine(JsonSerializer.Serialize(new { loadedBefore = before, assemblyVersion = a.GetName().Version?.ToString(), informationalVersion = a.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion, filename = Path.GetFileName(a.Location), sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(a.Location))).ToLowerInvariant() }));' > "$v/Program.cs"
  timeout 90 dotnet restore "$v/Resolution.csproj" --configfile NuGet.Config --source "$work/source" --packages "$work/cache/$v" --disable-build-servers > "$v/restore.raw" 2>&1
  timeout 90 dotnet build "$v/Resolution.csproj" --no-restore --disable-build-servers -p:UseSharedCompilation=false -c Release -nologo > "$v/build.raw" 2>&1
  timeout 30 dotnet "$v/bin/Release/net10.0/Resolution.dll" > "$v/runtime.json"
done
python3 - "$archive" <<'PY'
from pathlib import Path
from zipfile import ZipFile
import hashlib,json,sys
from datetime import datetime, timezone
expected=json.loads(Path('expected.json').read_text()); report={}
def digest(s): return hashlib.sha256(s).hexdigest()
for v,h in expected.items():
    base=Path(v); output=base/'bin/Release/net10.0'; deps=json.loads((output/'Resolution.deps.json').read_text()); key=f'Newtonsoft.Json/{v}'
    target=deps['targets'][deps['runtimeTarget']['name']]; assert [k for k in target if k.startswith('Newtonsoft.Json/')]==[key]
    asset,=target[key]['runtime']; runtime=json.loads((base/'runtime.json').read_text())
    assert runtime['filename']==Path(asset).name and runtime['loadedBefore'] is False
    with ZipFile(f'source/newtonsoft.json.{v}.nupkg') as z:
        dll=z.read(asset); assert z.testzip() is None
    assert runtime['sha256']==digest(dll)==digest((output/runtime['filename']).read_bytes())
    report[v]={'archive_sha256':h,'runtime_asset':asset,'runtime':runtime,'runtime_matches_archive_and_output':True}
    for phase in ('restore','build'):
        log=(base/f'{phase}.raw').read_text().replace(str(Path.cwd()),'<scratch>')
        Path(f'results/{v}.{phase}.log').write_text(log)
assert report['13.0.3']['runtime']['sha256']!=report['13.0.4']['runtime']['sha256']
assert report['13.0.3']['runtime']['assemblyVersion']==report['13.0.4']['runtime']['assemblyVersion']
result={'sdk':Path('results/SDK.txt').read_text().strip(),'scope':'standalone exact-package console harness; not the Stage 102 MVC probe or deployed host','archived_assets_summaries':json.loads(Path('archive-graphs.json').read_text()),'versions':report,'optional_local_dll_comparison':None}
if sys.argv[1]:
    p=Path(sys.argv[1]); h=digest(p.read_bytes())
    result['optional_local_dll_comparison']={'filename':p.name,'sha256':h,'matches_tested_runtime_assets':[v for v,r in report.items() if r['runtime']['sha256']==h]}
Path('results/Stage106.Runtime.json').write_text(json.dumps(result,indent=2)+'\n')
PY
