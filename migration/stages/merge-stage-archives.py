#!/usr/bin/env python3
"""Merge published stage files without changing any executable source file."""
import hashlib
import json
from pathlib import Path, PurePosixPath
import sys
import zipfile

inbox, root = map(Path, sys.argv[1:])
stages = root / 'SemBackDotNet10/migration/stages'
stages.mkdir(parents=False)

names = ['76', '102', '103-Operator', '104-NU1603', '105-Probe', '106-JsonRuntime', '107-MvcRuntime']

def archive(s):
    return inbox / f'SemBackDotNet10-Stage{s}.zip'

def digest(data):
    return hashlib.sha256(data).hexdigest()

checks = {}
for n in names:
    a = archive(n)
    checksum = a.with_suffix('.zip.sha256').read_text().split()
    assert checksum == [digest(a.read_bytes()), a.name], a
    checks[n] = checksum[0]

def files(z, prefix=None):
    seen = set()
    for x in z.infolist():
        p = PurePosixPath(x.filename)
        assert not p.is_absolute() and '..' not in p.parts and '\\' not in x.filename, x.filename
        if x.is_dir():
            continue
        assert p not in seen and p.suffix.lower() not in {'.dll','.nupkg'} and p.name.lower()!='db.sql', x.filename
        seen.add(p)
        if prefix is None or p.parts[:len(prefix)]==prefix:
            yield p, z.read(x)

inventory = {}

def save(data, out, original, n):
    out.parent.mkdir(parents=True, exist_ok=True)
    with out.open('xb') as f:
        f.write(data)
    inventory.setdefault(n, []).append({'archive_path': original.as_posix(), 'merged_path': out.relative_to(root).as_posix(), 'sha256':digest(data)})

with zipfile.ZipFile(archive('76')) as z, zipfile.ZipFile(archive('102')) as base:
    base_names = set(base.namelist())
    for p, data in files(z, ('SemBackDotNet10','migration')):
        if p.as_posix() not in base_names or base.read(p.as_posix())!=data:
            save(data, stages/'Stage76-Archive'/p, p, '76')
for n in names[2:]:
    with zipfile.ZipFile(archive(n)) as z:
        for p, data in files(z):
            save(data, stages/f'Stage{n}'/p, p, n)
(stages/'StageArchives.Manifest.json').write_text(json.dumps({'base':archive('102').name, 'inputs':{archive(n).name:checks[n] for n in names}, 'merged_files':inventory}, indent=2)+'\n')
