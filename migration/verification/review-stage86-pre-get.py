#!/usr/bin/env python3
"""Review the Stage 72 fixture export before any GET observation is collected."""
import argparse
import csv
import hashlib
import json
import math
from pathlib import Path
import runpy
import tempfile

HERE = Path(__file__).resolve().parent
S83 = runpy.run_path(str(HERE / 'review-stage83-need-priority-get.py'))
SCENARIOS = S83['SCENARIOS']
REQUIRED = ('catalog_handoff_approved', 'fixture_ids_dba_approved',
            'stage72_first_result_metadata_reviewed_in_approved_test_database')
MIN32, MAX32 = -(2**31), 2**31 - 1
SCOPE = 'Offline pre-GET consistency only; not authorization, provenance, or a deployed endpoint result.'


def bounded(path, size):
    if path.is_symlink() or not path.is_file():
        raise ValueError('expected a regular file')
    with path.open('rb') as stream:
        data = stream.read(size + 1)
    if not data or len(data) > size:
        raise ValueError('empty or oversized input')
    return data


def parse_approval(path):
    doc = json.loads(bounded(path, 8192).decode('utf-8-sig'), object_pairs_hook=S83['object_pairs'],
                     parse_constant=S83['reject_constant'])
    S83['exact'](doc, {'context', 'fixture_ids'}, 'approval')
    context, ids = doc['context'], doc['fixture_ids']
    S83['exact'](context, set(REQUIRED), 'context')
    S83['exact'](ids, set(SCENARIOS), 'fixture IDs')
    if any(type(v) is not bool for v in context.values()):
        raise ValueError('confirmation values must be booleans')
    if any(not S83['is_int'](v, MIN32, MAX32) for v in ids.values()) or len(set(ids.values())) != len(SCENARIOS):
        raise ValueError('fixture approval requires distinct Int32 IDs')
    return context, ids


def evaluate(rows, ids):
    issues = []
    observed = set()
    for scenario in SCENARIOS:
        row = rows[scenario]
        exists = scenario != 'missing'
        actual_id = S83['csv_int'](row['FixtureId'], MIN32, MAX32)
        if actual_id is None or actual_id in observed:
            issues.append(f'{scenario}: missing or duplicate exported fixture ID')
        observed.add(actual_id)
        if actual_id != ids[scenario]:
            issues.append(f'{scenario}: exported fixture ID differs from independent approval')
        if not S83['csv_bit'](row['FixtureMatches']):
            issues.append(f'{scenario}: FixtureMatches is false')
        if [S83['csv_bit'](row[k]) for k in ('NeedExists', 'StakeholderExists')] != [exists, exists]:
            issues.append(f'{scenario}: unexpected need or stakeholder presence')
        importance = S83['csv_int'](row['Importance'], 0, 255)
        impact = S83['parse_impact'](row['StoredImpact'])
        if not exists:
            if importance is not None or impact is not None:
                issues.append('missing: expected NULL business values')
        else:
            if importance is None:
                issues.append(f'{scenario}: Importance is NULL')
            if impact is None or not math.isfinite(impact) or not -(2**63) <= impact < 2**63:
                issues.append(f'{scenario}: StoredImpact missing or outside the checked Int64 conversion')
    return issues


def review(approval, preflight):
    try:
        context, ids = parse_approval(approval)
    except (OSError, ValueError, RecursionError):
        return 2, 'invalid_input', ['Local approval JSON rejected; see documented schema.'], None
    unconfirmed = [f'{name}: not independently confirmed' for name in REQUIRED if not context[name]]
    if unconfirmed:
        return 1, 'hold_for_review', unconfirmed, None
    try:
        raw = bounded(preflight, 1_048_576)
        with tempfile.TemporaryDirectory(prefix='sem-stage86-') as tmp:
            snapshot = Path(tmp) / 'stage72.csv'
            snapshot.write_bytes(raw)
            issues = evaluate(S83['read_preflight'](snapshot), ids)
    except (OSError, ValueError, csv.Error):
        return 2, 'invalid_input', ['Stage 72 export rejected; check header, scenario rows, and value types locally.'], None
    if issues:
        return 1, 'hold_for_review', issues, None
    return 0, 'candidate_for_pre_get_human_review', [], hashlib.sha256(raw).hexdigest()


def main():
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument('approval_json', type=Path)
    cli.add_argument('stage72_csv', type=Path)
    args = cli.parse_args()
    code, status, issues, digest = review(args.approval_json, args.stage72_csv)
    print(json.dumps(dict(status=status, scope=SCOPE, issues=issues, stage72_sha256=digest), indent=2))
    return code


if __name__ == '__main__':
    raise SystemExit(main())
