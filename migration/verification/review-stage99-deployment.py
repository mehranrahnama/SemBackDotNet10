#!/usr/bin/env python3
"""Compare sanitized, operator-supplied observations with Stage 98. Offline only."""
import argparse
import importlib.util
import json
import re
from pathlib import Path

HERE = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location('stage90', HERE / 'review-stage90-route-evidence.py')
s90 = importlib.util.module_from_spec(spec)
spec.loader.exec_module(s90)
ROUTES = ('measure-page', 'measure-progress', 'action-progress', 'action-by-object', 'cartable')
FIXED = HERE / 'Stage98.Fixed'
FIELDS = s90.KEYS | {'method', 'proxy_input_path'}


def load_json(path, limit=262144):
    with path.open('rb') as f:
        raw = f.read(limit + 1)
    if len(raw) > limit:
        raise ValueError('oversized file')
    return json.loads(raw.decode('utf-8'), object_pairs_hook=s90.unique_object)


def baseline(directory):
    with (directory / 'Stage98.LocalAssembly.sha256').open('rb') as f:
        digest = re.fullmatch(rb'([0-9a-f]{64})  SemBackDotNet10\.dll\n?', f.read(256))
    if not digest:
        raise ValueError('invalid local digest file')
    descriptors = load_json(directory / 'Stage98.Mvc.json')
    if not isinstance(descriptors, list) or len(descriptors) != 370:
        raise ValueError('unexpected local descriptor inventory')
    for key in ROUTES:
        method, path, _ = s90.ROUTES[key]
        matches = [r for r in descriptors if isinstance(r['template'], str)
                   and r['template'].strip('/').casefold() == ('api/v1/' + path).casefold()
                   and method in r['methods']]
        if len(matches) != 1:
            raise ValueError('unexpected local method/template count')
    return digest[1].decode('ascii')


def compare(a, b):
    return 'unknown' if a is None or b is None else ('same' if a.lower() == b.lower() else 'different')


def review(row, local_sha):
    if not isinstance(row, dict) or set(row) != FIELDS or row['route'] not in ROUTES:
        raise ValueError('invalid observation fields or route')
    expected_method, path, _ = s90.ROUTES[row['route']]
    canonical = '/api/v1/' + path
    prefixed = '/sem' + canonical
    before, after = row['proxy_input_path'], row['upstream_path']
    if before not in (canonical, prefixed, 'other', None):
        raise ValueError('invalid proxy ingress path')
    method = row['method']
    if method not in ('GET', 'HEAD', 'POST', 'PUT', 'DELETE', 'PATCH', 'OPTIONS', 'other', None):
        raise ValueError('invalid observed HTTP method')
    evidence = {k: row[k] for k in s90.KEYS}
    if row['status'] is None:
        if any(row[k] is not None for k in ('origin', 'proxy_input_path', 'upstream_path', 'routing_path', 'method')):
            raise ValueError('request observations require status')
        evidence['status'] = 200  # schema validation only; never emitted or classified
    triage = s90.review(evidence)
    flags = []
    if before == prefixed and after == canonical:
        flags.append('prefix-removed-before-application-entry')
    if before == canonical and after == prefixed:
        flags.append('prefix-added-before-application-entry')
    if row['status'] is None:
        state = 'awaiting-observation'
    elif row['status'] != 404:
        state = 'not-a-404-observation'
    elif row['origin'] == 'proxy':
        state = 'proxy-reported-as-404-origin'
    elif method is None:
        state = 'observed-method-unknown'
    elif method != expected_method:
        state = 'observed-method-differs-from-target'
    elif row['origin'] is None:
        state = '404-origin-unknown'
    else:
        state = 'application-reported-as-404-origin'
        flags.extend(x for x in triage['observations'] if x != 'binary-differs')
    return {'route': row['route'], 'target_method': expected_method, 'target_template': canonical,
            'status': row['status'], 'state': state, 'local_descriptor_matches': 1,
            'deployed_vs_local_sha256': compare(row['deployed_sha256'], local_sha),
            'deployed_vs_expected_release_sha256': triage['binary_comparison'], 'observations': flags}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('evidence', type=Path)
    args = parser.parse_args()
    try:
        local = baseline(FIXED)
        rows = load_json(args.evidence, 65536)
        if not isinstance(rows, list) or not 1 <= len(rows) <= 100:
            raise ValueError('invalid observation count')
        result = [review(row, local) for row in rows]
    except (OSError, UnicodeError, ValueError, TypeError, KeyError, RecursionError):
        parser.exit(2, 'Invalid local baseline or observation file; see Stage99.fa.md. No input echoed.\n')
    print(json.dumps({'scope': 'offline triage; no deployment, HTTP, SQL or authorization verification',
                      'local_stage': 98, 'results': result}, indent=2))


if __name__ == '__main__':
    main()
