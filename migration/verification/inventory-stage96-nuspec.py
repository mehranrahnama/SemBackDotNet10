#!/usr/bin/env python3
"""List verbatim .nuspec dependency constraints matching specific observed missing IDs."""
import argparse
import json
from pathlib import Path
import xml.etree.ElementTree as ET
from zipfile import ZipFile


def inventory(feed, ids):
    lookup = {i.casefold(): i for i in ids}
    hits = {i: [] for i in lookup.values()}
    archives = sorted(feed.glob('*.nupkg'))
    for path in archives:
        with ZipFile(path) as z:
            files = [i for i in z.infolist() if '/' not in i.filename and i.filename.lower().endswith('.nuspec')]
            if len(files) != 1 or files[0].file_size > 2 * 1024 * 1024:
                raise ValueError(f'unexpected manifest: {path.name}')
            root = ET.fromstring(z.read(files[0]))
        for item in root.iter():
            item.tag = item.tag.rsplit('}', 1)[-1]
        meta = root.find('metadata')
        parent = meta.findtext('id'), meta.findtext('version')
        deps = meta.find('dependencies')
        if deps is None:
            continue
        groups = [(None, deps.findall('dependency'))]
        groups.extend((g.get('targetFramework'), g.findall('dependency')) for g in deps.findall('group'))
        for framework, entries in groups:
            for row in entries:
                match = lookup.get(row.get('id', '').casefold())
                if match is not None:
                    hits[match].append({'parent': parent[0], 'parent_version': parent[1],
                                        'target_framework': framework, 'constraint': row.get('version')})
    return {'scope': 'Local .nuspec declarations from all groups; not NuGet framework selection or a resolved graph.',
            'archives_scanned': len(archives), 'packages': hits}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('feed', type=Path)
    parser.add_argument('observed', type=Path)
    args = parser.parse_args()
    if not args.feed.is_dir():
        parser.error('feed directory does not exist')
    ids = json.loads(args.observed.read_text(encoding='utf-8'))['new_ids']
    print(json.dumps(inventory(args.feed, ids), indent=2, sort_keys=True))


if __name__ == '__main__':
    main()
