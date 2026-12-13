#!/usr/bin/env python3
"""Fallback source compilation and isolated probe against a prior verified runtime directory.
Not a replacement for project restore/build; does not run the production entry point.
Usage: python3 direct-check.py SOURCE_PROJECT_DIR PRIOR_RUNTIME_DIR WORK_DIR
"""
import re, shutil, subprocess, sys
from pathlib import Path

source, prior, work = (Path(p).resolve() for p in sys.argv[1:])
work.mkdir(parents=True, exist_ok=True)
dotnet = Path(shutil.which('dotnet')).resolve().parent
version = subprocess.check_output(['dotnet', '--version'], text=True).strip()
csc = dotnet / 'sdk' / version / 'Roslyn/bincore/csc.dll'
refs = {}
for refpack in ('Microsoft.NETCore.App.Ref', 'Microsoft.AspNetCore.App.Ref'):
    base = dotnet / 'packs' / refpack
    refdir = max((p for p in base.iterdir() if re.fullmatch(r'10\.0\.\d+', p.name)), key=lambda p: int(p.name.split('.')[-1])) / 'ref/net10.0'
    refs.update({p.name:p for p in refdir.glob('*.dll')})
for p in prior.glob('*.dll'):
    if p.name != 'SemBackDotNet10.dll': refs.setdefault(p.name,p)
imp = work/'Implicit.cs'
imp.write_text('\n'.join('global using '+n+';' for n in ('System','System.Collections.Generic','System.IO','System.Linq','System.Net.Http','System.Net.Http.Json','System.Threading','System.Threading.Tasks','Microsoft.AspNetCore.Builder','Microsoft.AspNetCore.Hosting','Microsoft.AspNetCore.Http','Microsoft.AspNetCore.Routing','Microsoft.Extensions.Configuration','Microsoft.Extensions.DependencyInjection','Microsoft.Extensions.Hosting','Microsoft.Extensions.Logging'))+'\n')

def compile(target, out, files, extra=()):
    rsp = work/(out.stem+'.rsp')
    args = ['/nologo','/langversion:14','/nullable:enable','/optimize+','/target:'+target,f'/out:"{out}"', *(f'/r:"{p}"' for p in [*refs.values(), *extra]), *(f'"{p}"' for p in [imp, *files])]
    rsp.write_text('\n'.join(args)+'\n')
    with (work/(out.stem+'.compile.log')).open('w') as log:
        subprocess.run(['dotnet','exec',str(csc),'@'+str(rsp)],stdout=log,stderr=subprocess.STDOUT,check=True)

app = work/'SemBackDotNet10.dll'
probe = work/'Stage111Probe.dll'
files = sorted(p for p in source.rglob('*.cs') if not any(q in ('obj','bin') or q.startswith('.') for q in p.relative_to(source).parts) and p.relative_to(source).parts[:2] != ('migration','stages'))
compile('exe', app, files)
compile('exe', probe, [source/'migration/stages/Stage111-BuildValidation/Program.cs'], [app])
for p in prior.iterdir():
    if p.is_file() and p.name not in (app.name, probe.name) and p.suffix in ('.dll','.json'):
        dst = work/p.name
        if not dst.exists(): dst.symlink_to(p)
for name in ('runtimes',):
    if (prior/name).is_dir() and not (work/name).exists(): (work/name).symlink_to(prior/name, target_is_directory=True)
with (work/'Probe.json').open('w') as output:
    subprocess.run(['dotnet','exec','--runtimeconfig',str(work/'SemBackDotNet10.runtimeconfig.json'),'--depsfile',str(work/'SemBackDotNet10.deps.json'),str(probe)],cwd=work,stdout=output,check=True)
print(f'{len(files)} C# files compiled; result: {work / "Probe.json"}')
