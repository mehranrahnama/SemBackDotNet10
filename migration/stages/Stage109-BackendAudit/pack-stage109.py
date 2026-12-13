#!/usr/bin/env python3
"""Append audit artifacts to the Stage108 source archive; never include build output or secrets."""
from pathlib import Path, PurePosixPath
from zipfile import ZIP_DEFLATED, ZipFile
from hashlib import sha256
import re, sys

base, audit, out = map(Path, sys.argv[1:])
expected = (base.with_name(base.name+'.sha256').read_text().split())[0]
assert sha256(base.read_bytes()).hexdigest() == expected, 'Stage108 SHA-256 mismatch'
assert base.resolve() != out.resolve()
allowed = {'Stage109.fa.md','StartupHook.cs','Stage109Hook.csproj','run-host.py','scan-markers.py','compare-routes.py','known-calls.json','pack-stage109.py','results/HostInventory.json','results/HostChecks.json','results/Markers.json','results/KnownCalls.json','results/Backend.OpenApi.json','results/Summary.json'}
root='SemBackDotNet10/migration/stages/Stage109-BackendAudit/'
with ZipFile(base) as src, ZipFile(out,'w',compression=ZIP_DEFLATED,compresslevel=6) as dst:
    assert src.testzip() is None
    assert len(set(src.namelist()))==len(src.namelist())
    for name in src.namelist():
        p=PurePosixPath(name)
        assert not p.is_absolute() and '..' not in p.parts and '\\' not in name
        assert p.suffix.lower() not in {'.nupkg','.dll','.pdb'} and p.name.lower()!='db.sql'
        assert not name.startswith(root)
        dst.writestr(name,src.read(name))
    for name in sorted(allowed):
        f=audit/name
        if name=='results/Backend.OpenApi.json' and not f.exists(): continue
        dst.writestr(root+name,f.read_bytes())
with ZipFile(out) as z: assert z.testzip() is None
out.with_name(out.name+'.sha256').write_text(f'{sha256(out.read_bytes()).hexdigest()}  {out.name}\n')
