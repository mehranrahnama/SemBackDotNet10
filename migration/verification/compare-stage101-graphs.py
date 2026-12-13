#!/usr/bin/env python3
"""Record a package-only baseline and compare restored package identities."""
import argparse
import json
from pathlib import Path


def read(path):
    return json.loads(path.read_text(encoding='utf-8'))


def norm(items):
    return {item.lower(): item for item in items}


def compare(before, after):
    one, two = norm(before), norm(after)
    return {'baseline_package_count': len(one), 'new_package_count': len(two),
            'only_in_baseline': [one[k] for k in sorted(one.keys() - two.keys())],
            'only_in_new': [two[k] for k in sorted(two.keys() - one.keys())]}


p = argparse.ArgumentParser(description=__doc__)
s = p.add_subparsers(dest='action', required=True)
snap = s.add_parser('baseline')
snap.add_argument('assets', type=Path)
report = s.add_parser('compare')
for k in ('baseline', 'runtime', 'app', 'probe'):
    report.add_argument(k, type=Path)
a = p.parse_args()
if a.action == 'baseline':
    print(json.dumps(sorted(k for k, v in read(a.assets)['libraries'].items() if v['type'] == 'package'), indent=2))
else:
    baseline = read(a.baseline)
    runtime = read(a.runtime)
    app, probe = read(a.app), read(a.probe)
    graph = lambda mode, project: mode[project]['packages']
    result = {'standalone_vs_stage100': compare(baseline, graph(app, 'SemBackDotNet10')),
              'referenced_app_vs_stage100': compare(baseline, graph(probe, 'SemBackDotNet10'))}
    for label, current in [('app', graph(app, 'SemBackDotNet10')), ('probe', graph(probe, 'Probe'))]:
        prev = runtime[label]
        if isinstance(prev, dict):
            prev = prev['libraries']
        overlap = compare(prev, current)
        result[f'{label}_stage98_runtime_identities_not_in_new_restore'] = overlap['only_in_baseline']
    print(json.dumps(result, indent=2))
