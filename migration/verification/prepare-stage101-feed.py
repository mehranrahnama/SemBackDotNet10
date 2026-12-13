#!/usr/bin/env python3
"""Prepare a private local feed; no packages are placed in the report directory."""
import base64
import concurrent.futures
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys
from xml.etree import ElementTree as ET
from zipfile import ZipFile


def prepare(row, dest):
    package, version = row.lower().split('/')
    name = f'{package}.{version}.nupkg'
    url = f'https://api.nuget.org/v3-flatcontainer/{package}/{version}/{name}'
    path = dest / name
    temp = path.with_suffix('.part')
    subprocess.run(['curl', '-fsS', '--proto', '=https', '--connect-timeout', '7', '--max-time', '25', '-o', str(temp), url], check=True)
    with ZipFile(temp) as z:
        manifest, = [n for n in z.namelist() if '/' not in n and n.lower().endswith('.nuspec')]
        meta = ET.fromstring(z.read(manifest)).find('{*}metadata')
        if (meta.find('{*}id').text.lower(), meta.find('{*}version').text.lower()) != (package, version):
            raise ValueError(f'package identity mismatch: {row}')
        signature_present = '.signature.p7s' in z.namelist()
    data = temp.read_bytes()
    cache_hash = Path('/usr/share/dotnet-packages') / package / version / (name + '.sha512')
    same = None if not cache_hash.is_file() else cache_hash.read_text().strip() == base64.b64encode(hashlib.sha512(data).digest()).decode()
    if same is False:
        raise ValueError(f'archive disagrees with prior SDK cache hash: {row}')
    temp.rename(path)
    return {'package': row, 'source': url, 'sha256': hashlib.sha256(data).hexdigest(), 'prior_sdk_cache_sha512_equal': same, 'signature_entry_present': signature_present}


if __name__ == '__main__':
    old, dest, stage100, runtime = map(Path, sys.argv[1:])
    dest.mkdir()
    for f in old.glob('*.nupkg'):
        shutil.copyfile(f, dest / f.name)
    needed = set(json.loads(stage100.read_text())['not_found_in_feed_by_archive_filename'])
    needed.update(json.loads(runtime.read_text())['runtime_inventory_comparison']['probe']['not_found_in_feed_by_archive_filename'])
    with concurrent.futures.ThreadPoolExecutor(max_workers=4) as pool:
        rows = list(pool.map(lambda row: prepare(row, dest), sorted(needed)))
    print(json.dumps({'feed_archive_count': len(list(dest.glob('*.nupkg'))), 'added': rows}, indent=2))
