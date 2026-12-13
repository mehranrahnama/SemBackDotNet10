#!/usr/bin/env python3
"""Check the evidence files delivered in Stage 101; no network or project execution."""
import json
from pathlib import Path

root = Path(__file__).resolve().parent


def load(name):
    return json.loads((root / f'Stage101.{name}.json').read_text())


def code(name):
    return int((root / f'Stage101.{name}.exit').read_text())


feed = load('Feed')
assert feed['feed_archive_count'] == 84 and len(feed['added']) == 8
assert len({x['package'] for x in feed['added']}) == 8
assert all(x['prior_sdk_cache_sha512_equal'] and x['signature_entry_present'] for x in feed['added'])
assert code('Signature') == 0
for label, expected in [('app', {'SemBackDotNet10': 82}), ('probe', {'SemBackDotNet10': 82, 'Probe': 63})]:
    assert code(f'{label}.Restore') == 0
    rows = load(f'{label}.Assets')
    assert rows.keys() == expected.keys()
    for name, count in expected.items():
        r = rows[name]
        assert r['only_local_source'] and r['only_dedicated_cache'] and r['fallback_count'] == 0
        assert r['package_count'] == r['listed_in_feed_count'] == len({p.lower() for p in r['packages']}) == count

graphs = load('GraphComparison')
for name in ('standalone_vs_stage100', 'referenced_app_vs_stage100'):
    assert not graphs[name]['only_in_baseline'] and not graphs[name]['only_in_new']
for label in ('app', 'probe'):
    assert not graphs[f'{label}_stage98_runtime_identities_not_in_new_restore']
print('Signature status, feed records, both isolated Restore results and package identity comparisons verified.')
