#!/usr/bin/env python3
"""Extract dependency constraints for NU1101 IDs from a fresh net10.0 assets graph."""
import argparse
import json
from pathlib import Path
import re


def constraints(assets):
    if assets.get('version') not in (3, 4):
        raise ValueError('unsupported assets version')
    graph = assets['targets']['net10.0']
    ids = {}
    for row in assets.get('logs', []):
        name = row.get('libraryId')
        if row.get('code') == 'NU1101' and row.get('level', '').lower() == 'error':
            if not isinstance(name, str) or not re.fullmatch(r'[A-Za-z0-9._-]+', name):
                raise ValueError('NU1101 diagnostic lacks a valid library ID')
            ids[name.casefold()] = name
    hits = {k: [] for k in ids}
    for parent, row in sorted(graph.items(), key=lambda x: x[0].casefold()):
        if row.get('type') != 'package':
            continue
        for dep, bound in row.get('dependencies', {}).items():
            if dep.casefold() in hits:
                hits[dep.casefold()].append({'package': parent, 'constraint_as_reported': bound})
    return {'scope': 'NU1101 diagnostics and package-parent constraints in targets.net10.0 of a fresh assets file; not a resolved graph.',
            'packages': [{'id': ids[k], 'requested_by': hits[k]} for k in sorted(ids)]}


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('assets', type=Path)
    args = p.parse_args()
    print(json.dumps(constraints(json.loads(args.assets.read_text(encoding='utf-8-sig'))), indent=2))


if __name__ == '__main__':
    main()
