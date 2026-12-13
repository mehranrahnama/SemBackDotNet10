#!/usr/bin/env python3
"""Extract package-parent constraints for NU1101/NU1102 from fresh net10.0 assets."""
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
        name, code = row.get('libraryId'), row.get('code')
        if code in ('NU1101', 'NU1102') and row.get('level', '').lower() == 'error':
            if not isinstance(name, str) or not re.fullmatch(r'[A-Za-z0-9._-]+', name):
                raise ValueError(f'{code} diagnostic lacks a valid library ID')
            _, codes = ids.setdefault(name.casefold(), (name, set()))
            codes.add(code)
    hits = {k: [] for k in ids}
    for parent, row in sorted(graph.items(), key=lambda x: x[0].casefold()):
        if row.get('type') != 'package':
            continue
        for dep, bound in row.get('dependencies', {}).items():
            if dep.casefold() in hits:
                hits[dep.casefold()].append({'package': parent, 'constraint_as_reported': bound})
    return {'scope': 'NU1101/NU1102 errors and package-parent constraints in targets.net10.0 from fresh assets; excludes direct project constraints and is not a resolved graph.',
            'packages': [{'id': ids[k][0], 'diagnostic_codes': sorted(ids[k][1]),
                          'requested_by': hits[k]} for k in sorted(ids)]}


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('assets', type=Path)
    args = p.parse_args()
    print(json.dumps(constraints(json.loads(args.assets.read_text(encoding='utf-8-sig'))), indent=2))


if __name__ == '__main__':
    main()
