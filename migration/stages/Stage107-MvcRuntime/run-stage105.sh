#!/usr/bin/env bash
# Run a metadata-only Release probe against the exact Stage 102 dependencies.
set -euo pipefail
if (($# != 3)); then echo 'usage: STAGE102_ZIP VERIFIED_FEED EMPTY_WORKDIR' >&2; exit 2; fi
ZIP=$(realpath "$1"); FEED=$(realpath "$2"); WORK=$(realpath "$3")
export DOTNET_CLI_HOME="$WORK/home" DOTNET_NOLOGO=1 DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1 DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER=1 MSBuildEnableWorkloadResolver=false LC_ALL=C
unset DOTNET_ADDITIONAL_DEPS DOTNET_SHARED_STORE DOTNET_STARTUP_HOOKS DOTNET_ROLL_FORWARD MSBuildSDKsPath NUGET_PACKAGES STAGE101_BUILD
[[ $(dotnet --version) == '10.0.403' ]]
mkdir "$WORK/reference" "$WORK/probe" "$WORK/reports"
R="$WORK/reports"
P="$WORK/probe"
rel=SemBackDotNet10/migration/verification
V="$WORK/reference/$rel"
unzip -q "$ZIP" "$rel/run-stage101.sh" "$rel/check-stage98-routes.py" "$rel/Stage98.Fixed/Stage98.Mvc.json" "$rel/Stage102.probe.Assets.json" "$rel/stage102-feed.py" "$rel/Stage102.FeedManifest.json" -d "$WORK/reference"
python3 "$V/stage102-feed.py" inventory "$FEED" | cmp "$V/Stage102.FeedManifest.json"
STAGE101_CACHE="$WORK/cache" bash "$V/run-stage101.sh" "$ZIP" "$FEED" "$P" "$R" probe
cmp "$R/Stage101.probe.Assets.json" "$V/Stage102.probe.Assets.json"
python3 - "$P/Probe/Program.cs" <<'PY'
from pathlib import Path
import sys
p=Path(sys.argv[1]); s=p.read_text(encoding='utf-8-sig')
a='if (!fixture && args is not ["project"]) return 2;'
b='Console.WriteLine(json);\nreturn 0;'
assert s.count(a)==1 and s.count(b)==1
p.write_text(s.replace(a, '''var resolve = args is ["project", "resolve-json"];
if (!fixture && !resolve && args is not ["project"]) return 2;''').replace(b, '''Console.WriteLine(json);
var name = "Newtonsoft.Json";
var before = AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name == name).Select(Describe).ToArray();
var requested = resolve ? Describe(Assembly.Load(name)) : null;
Console.Error.WriteLine(JsonSerializer.Serialize(new { observedBeforeExplicitLoad = before, explicitLoad = requested }));
return 0;

static object Describe(Assembly a) => new {
    assemblyVersion = a.GetName().Version?.ToString(),
    informationalVersion = a.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
    filename = System.IO.Path.GetFileName(a.Location),
    sha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.IO.File.ReadAllBytes(a.Location))).ToLowerInvariant()
};'''))
PY
cd "$P"
rc=0
# Analyzer results are archived in Stage 102; this build is for runtime observation.
timeout -k 10 540 dotnet build Probe/Stage98MvcProbe.csproj --no-restore --disable-build-servers -c Release -nologo -p:UseSharedCompilation=false -p:RunAnalyzers=false -p:CopyLocalLockFileAssemblies=true > "$WORK/build.raw" 2>&1 || rc=$?
printf '%s\n' "$rc" > "$R/Stage105.Build.exit"
python3 - "$WORK" "$R" "$FEED" <<'PY'
from pathlib import Path
import sys
w,r,f=map(Path,sys.argv[1:]); s=(w/'build.raw').read_text(errors='replace')
(r/'Stage105.Build.log').write_text(s.replace(str(f),'<feed>').replace(str(w),'<scratch>'))
PY
((rc==0)) || exit "$rc"
OUT=Probe/bin/Release/net10.0
for mode in passive explicit; do
  args=(project); [[ $mode != explicit ]] || args+=(resolve-json)
  rc=0
  timeout -k 5 60 dotnet "$OUT/Stage98MvcProbe.dll" "${args[@]}" > "$WORK/$mode.mvc.json" 2> "$WORK/$mode.load.raw" || rc=$?
  printf '%s\n' "$rc" > "$R/Stage105.$mode.exit"
  ((rc==0)) || exit "$rc"
  cp "$WORK/$mode.load.raw" "$R/Stage105.$mode.load.json"
  cmp "$WORK/$mode.mvc.json" "$V/Stage98.Fixed/Stage98.Mvc.json"
done
cp "$WORK/passive.mvc.json" "$R/Stage105.Mvc.json"
python3 "$V/check-stage98-routes.py" "$R/Stage105.Mvc.json" > "$R/Stage105.RouteCheck.json"
python3 - "$OUT" "$WORK" "$R" <<'PY'
from pathlib import Path
import hashlib, json, sys
out,w,r=map(Path,sys.argv[1:]); name='Newtonsoft.Json'
deps=json.loads((out/'Stage98MvcProbe.deps.json').read_text()); target=deps['targets'][deps['runtimeTarget']['name']]
rows=[(k,list(v['runtime'])) for k,v in target.items() if k.startswith(name+'/') and 'runtime' in v]
assert len(rows)==1 and len(rows[0][1])==1, rows
key, [asset] = rows[0]
def digest(p): return hashlib.sha256(p.read_bytes()).hexdigest()
explicit=json.loads((r/'Stage105.explicit.load.json').read_text()); actual=explicit['explicitLoad']
output=out/Path(asset).name; source=w/'cache'/key.lower()/asset
assert actual['filename']==output.name and actual['sha256']==digest(output)==digest(source)
assert json.loads((r/'Stage105.passive.load.json').read_text())['explicitLoad'] is None
(r/'Stage105.Runtime.json').write_text(json.dumps({'deps_package':key,'runtime_asset':asset,'output_and_cache_sha256_match':True,'assembly':actual,'mvc_descriptor_count':len(json.loads((r/'Stage105.Mvc.json').read_text()))},indent=2)+'\n')
PY
