#!/usr/bin/env python3
"""Review the catalog-to-preflight handoff from sanitized local files only."""
import argparse
import csv
import hashlib
import json
from pathlib import Path
import re
import runpy
import tempfile

HERE = Path(__file__).resolve().parent
S85 = runpy.run_path(str(HERE / 'review-stage85-evidence-bundle.py'))
CATALOG = ('stage76.csv', 'stage79.csv', 'catalog-context.json')
PREFLIGHT = ('stage72.csv', 'fixture-approval.json')
FILES = CATALOG + PREFLIGHT
MANIFEST = 'pre-get-manifest.json'
CONFIRMED = 'same_test_database_across_catalog_and_preflight_confirmed'
SCOPE = 'Offline consistency only; not provenance, authorization, HTTP execution, or tenant isolation.'


def load(directory, names):
    return {name: S85['read_bounded'](directory, name, 8192 if name.endswith('.json') else 1_048_576)
            for name in names}


def digest(raw):
    return {name: hashlib.sha256(data).hexdigest() for name, data in raw.items()}


def read_manifest(directory):
    raw = S85['read_bounded'](directory, MANIFEST, 8192)
    doc = json.loads(raw.decode('utf-8-sig'), object_pairs_hook=S85['unique_keys'])
    if (type(doc) is not dict or set(doc) != {'schema_version', CONFIRMED, 'sha256'}
            or type(doc['schema_version']) is not int or doc['schema_version'] != 1
            or type(doc[CONFIRMED]) is not bool):
        raise ValueError('Invalid manifest schema')
    hashes = doc['sha256']
    if (type(hashes) is not dict or set(hashes) != set(FILES)
            or any(type(h) is not str or not re.fullmatch('[a-f0-9]{64}', h) for h in hashes.values())):
        raise ValueError('Invalid digest schema')
    return doc


def snapshot(directory, target, names, expected):
    raw = load(directory, names)
    if any(expected[name] != h for name, h in digest(raw).items()):
        return False
    for name, data in raw.items():
        (target / name).write_bytes(data)
    return True


def check(directory):
    stage82 = stage86 = 'not_run'

    def result(code, reason=None):
        return code, dict(status={0: 'candidate_for_pre_get_human_review', 1: 'hold_for_review',
                                 2: 'invalid_input'}[code], scope=SCOPE, stage82=stage82,
                          stage86=stage86, reason=reason)

    try:
        manifest = read_manifest(directory)
    except (ValueError, OSError, RecursionError):
        return result(2, 'Manifest missing or invalid; inspect locally.')
    try:
        with tempfile.TemporaryDirectory(prefix='sem-stage88-') as tmp:
            target = Path(tmp)
            stage82 = 'invalid_input'
            if not snapshot(directory, target, CATALOG, manifest['sha256']):
                stage82 = 'not_run'
                return result(1, 'Catalog SHA-256 mismatch.')
            s82 = runpy.run_path(str(HERE / 'review-stage82-catalog-pair.py'))
            report = s82['evaluate'](
                s82['read_context'](target / 'catalog-context.json'),
                s82['read_csv'](target / 'stage76.csv', s82['S76']['FIELDS']),
                s82['read_csv'](target / 'stage79.csv', s82['AUDIT_FIELDS']))
            stage82 = report['status']
            if stage82 != 'candidate_for_stage72_review' or report['issues']:
                return result(1, 'Stage 82 did not pass; inspect locally.')
            if not manifest[CONFIRMED]:
                return result(1, 'Independent catalog-to-preflight test database confirmation is missing.')
            stage86 = 'invalid_input'
            if not snapshot(directory, target, PREFLIGHT, manifest['sha256']):
                stage86 = 'not_run'
                return result(1, 'Preflight SHA-256 mismatch.')
            s86 = runpy.run_path(str(HERE / 'review-stage86-pre-get.py'))
            code, stage86, _, _ = s86['review'](target / 'fixture-approval.json', target / 'stage72.csv')
            return result(code, None if code == 0 else 'Stage 86 did not pass; inspect locally.')
    except (ValueError, OSError, csv.Error, RecursionError):
        return result(2, 'Evidence or temporary snapshot could not be read; inspect locally.')


def main():
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument('directory', type=Path)
    cli.add_argument('--draft', action='store_true', help='Print an unconfirmed manifest draft; do not review')
    args = cli.parse_args()
    if args.draft:
        try:
            print(json.dumps({'schema_version': 1, CONFIRMED: False,
                              'sha256': digest(load(args.directory, FILES))}, indent=2))
        except (ValueError, OSError):
            cli.exit(2, 'Draft failed: missing or unreadable local evidence.\n')
        return 0
    code, report = check(args.directory)
    print(json.dumps(report, indent=2))
    return code


if __name__ == '__main__':
    raise SystemExit(main())
