#!/usr/bin/env python3
"""Review one local, sanitized Stage 82 + Stage 83 evidence bundle, offline."""
import argparse
import csv
import hashlib
import hmac
import json
from pathlib import Path
import re
import runpy
import tempfile

HERE = Path(__file__).resolve().parent
FILES = ('stage76.csv', 'stage79.csv', 'catalog-context.json', 'stage72.csv', 'http.json')
MANIFEST = 'manifest.json'
CONFIRMED = 'same_test_database_across_catalog_preflight_and_full_host_confirmed'
LIMIT = 1_048_576
SCOPE = 'Offline consistency only; not provenance, authorization, execution, tenant isolation, or release approval.'


class InputError(ValueError):
    pass


def read_bounded(directory, name, limit):
    path = directory / name
    if path.is_symlink() or not path.is_file():
        raise InputError(f'{name}: missing or not a regular non-symlink file')
    try:
        with path.open('rb') as stream:
            raw = stream.read(limit + 1)
    except OSError:
        raise InputError(f'{name}: could not read file') from None
    if not raw or len(raw) > limit:
        raise InputError(f'{name}: empty or exceeds size limit')
    return raw


def unique_keys(items):
    result = {}
    for key, value in items:
        if key in result:
            raise ValueError('duplicate key')
        result[key] = value
    return result


def read_manifest(directory):
    raw = read_bounded(directory, MANIFEST, 8192)
    try:
        manifest = json.loads(raw.decode('utf-8-sig'), object_pairs_hook=unique_keys)
    except (ValueError, RecursionError):
        raise InputError('manifest.json: invalid JSON or duplicate keys') from None
    if (type(manifest) is not dict or set(manifest) != {'schema_version', CONFIRMED, 'sha256'}
            or type(manifest['schema_version']) is not int or manifest['schema_version'] != 1
            or type(manifest[CONFIRMED]) is not bool):
        raise InputError('manifest.json: wrong schema, version, or attestation type')
    hashes = manifest['sha256']
    if (type(hashes) is not dict or set(hashes) != set(FILES) or
            any(type(v) is not str or re.fullmatch(r'[0-9a-f]{64}', v) is None for v in hashes.values())):
        raise InputError('manifest.json: expected exactly five named, lowercase SHA-256 digests')
    return manifest


def load_evidence(directory):
    return {name: read_bounded(directory, name, LIMIT) for name in FILES}


def digests(raw):
    return {name: hashlib.sha256(data).hexdigest() for name, data in raw.items()}


def summary(status, catalog='not_run', http='not_run', issues=()):
    return dict(status=status, scope=SCOPE, stage82=catalog, stage83=http, issues=list(issues))


def check(directory):
    manifest = read_manifest(directory)
    raw = load_evidence(directory)
    mismatches = [name for name, digest in digests(raw).items()
                  if not hmac.compare_digest(digest, manifest['sha256'][name])]
    if mismatches:
        return 1, summary('hold_for_review', issues=[f'{name}: SHA-256 mismatch' for name in mismatches])
    if not manifest[CONFIRMED]:
        return 1, summary('hold_for_review', issues=['Independent cross-stage test database confirmation is missing.'])

    with tempfile.TemporaryDirectory(prefix='sem-stage85-') as tmp:
        # Parse the exact bytes that were hashed, not the original paths a second time.
        paths = {name: Path(tmp) / name for name in FILES}
        for name, path in paths.items():
            path.write_bytes(raw[name])
        catalog = runpy.run_path(str(HERE / 'review-stage82-catalog-pair.py'))
        try:
            result82 = catalog['evaluate'](
                catalog['read_context'](paths['catalog-context.json']),
                catalog['read_csv'](paths['stage76.csv'], catalog['S76']['FIELDS']),
                catalog['read_csv'](paths['stage79.csv'], catalog['AUDIT_FIELDS']))
        except (ValueError, OSError, csv.Error, RecursionError):
            return 2, summary('invalid_input', catalog='invalid_input', issues=['Stage 82 input rejected; inspect locally.'])
        if result82['status'] != 'candidate_for_stage72_review' or result82['issues']:
            return 1, summary('hold_for_review', catalog='hold_for_review', issues=['Stage 82 did not pass; inspect locally.'])
        http = runpy.run_path(str(HERE / 'review-stage83-need-priority-get.py'))
        try:
            result83 = http['evaluate'](http['read_preflight'](paths['stage72.csv']),
                                        *http['read_http'](paths['http.json']))
        except (ValueError, OSError, csv.Error, RecursionError):
            return 2, summary('invalid_input', catalog=result82['status'], http='invalid_input',
                              issues=['Stage 83 input rejected; inspect locally.'])
        if result83['status'] != 'evidence_consistent_for_human_review' or result83['issues']:
            return 1, summary('hold_for_review', catalog=result82['status'], http='hold_for_review',
                              issues=['Stage 83 did not pass; inspect locally.'])
        return 0, summary('candidate_for_human_review', catalog=result82['status'], http=result83['status'])


def main():
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument('directory', type=Path)
    cli.add_argument('--draft', action='store_true', help='Print a draft manifest; its attestation is always false')
    args = cli.parse_args()
    try:
        if args.draft:
            result = {'schema_version': 1, CONFIRMED: False, 'sha256': digests(load_evidence(args.directory))}
            print(json.dumps(result, indent=2))
            return 0
        code, result = check(args.directory)
    except InputError as exc:
        code, result = 2, summary('invalid_input', issues=[str(exc)])
    except OSError:
        code, result = 2, summary('invalid_input', issues=['Local read or temporary snapshot failed.'])
    print(json.dumps(result, indent=2))
    return code


if __name__ == '__main__':
    raise SystemExit(main())
