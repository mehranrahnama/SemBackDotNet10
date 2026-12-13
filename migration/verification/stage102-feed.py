#!/usr/bin/env python3
"""Inventory or reconstruct the private Stage 102 NuGet feed using exact archive hashes."""
import argparse
import concurrent.futures
import hashlib
import json
import re
import subprocess
from pathlib import Path
from xml.etree import ElementTree
from zipfile import ZipFile

BASE = 'https://api.nuget.org/v3-flatcontainer'
PACKAGE = re.compile(r'[a-z0-9][a-z0-9_.-]*', re.ASCII)
VERSION = re.compile(r'[0-9][a-z0-9.-]*', re.ASCII)


def digest(path):
    with path.open('rb') as f:
        return hashlib.file_digest(f, 'sha256').hexdigest()


def spec(package, version):
    if not PACKAGE.fullmatch(package) or not VERSION.fullmatch(version):
        raise ValueError('Invalid package identity')
    return f'{package}.{version}.nupkg'


def inventory(feed):
    rows = []
    for archive in sorted(feed.glob('*.nupkg')):
        with ZipFile(archive) as z:
            manifest, = (name for name in z.namelist() if '/' not in name and name.lower().endswith('.nuspec'))
            meta = ElementTree.fromstring(z.read(manifest)).find('{*}metadata')
            package = meta.find('{*}id').text.lower()
            version = meta.find('{*}version').text.lower()
        if archive.name != spec(package, version):
            raise ValueError(f'Unexpected archive name: {archive.name}')
        rows.append({'package': package, 'version': version, 'sha256': digest(archive)})
    if len(rows) != 84:
        raise ValueError('Expected the 84 archives from Stage 101')
    return rows


def restore_feed(manifest, dest):
    if len(manifest) != 84 or len({(r['package'], r['version']) for r in manifest}) != 84:
        raise ValueError('Expected 84 unique package identities')
    dest.mkdir()

    def fetch(row):
        package, version, expected = row['package'], row['version'], row['sha256']
        name = spec(package, version)
        if not re.fullmatch(r'[0-9a-f]{64}', expected):
            raise ValueError('Invalid SHA-256')
        tmp = dest / (name + '.part')
        try:
            subprocess.run(['curl', '-fsS', '--proto', '=https', '--connect-timeout', '15', '--max-time', '120',
                            '-o', str(tmp), f'{BASE}/{package}/{version}/{name}'], check=True)
            if digest(tmp) != expected:
                raise ValueError(f'SHA-256 mismatch: {name}')
            tmp.rename(dest / name)
        finally:
            tmp.unlink(missing_ok=True)

    with concurrent.futures.ThreadPoolExecutor(max_workers=4) as pool:
        list(pool.map(fetch, manifest))
    if inventory(dest) != manifest:
        raise ValueError('Downloaded feed inventory differs from manifest')


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('action', choices=('inventory', 'fetch'))
    p.add_argument('feed', type=Path)
    p.add_argument('--manifest', type=Path)
    opts = p.parse_args()
    if opts.action == 'inventory':
        print(json.dumps(inventory(opts.feed), indent=2))
    elif opts.manifest:
        restore_feed(json.loads(opts.manifest.read_text()), opts.feed)
        print('Verified all 84 archive hashes and package identities.')
    else:
        p.error('--manifest is required for fetch')


if __name__ == '__main__':
    main()
