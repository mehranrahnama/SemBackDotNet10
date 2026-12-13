#!/usr/bin/env python3
"""Offline acceptance review of Stage 72 fixture CSV and sanitized GET observations."""
import argparse
import csv
import json
import math
from pathlib import Path
import re

ROUTE = '/api/v1/stakeholderneedsPriority'
SCENARIOS = ('regular', 'null-created-only', 'null-version-only', 'missing')
PREFLIGHT_FIELDS = set('Scenario FixtureId NeedExists StakeholderExists Importance StoredImpact FixtureMatches'.split())
CONTEXT = set('catalog_handoff_approved same_test_database_and_fixture_window_confirmed '
              'full_test_host_and_authorized_tenant_confirmed startup_migrations_disabled_confirmed'.split())
CASE_FIELDS = set('scenario fixture_id http_status media_type body reference_match missing_outcome'.split())
DTO_FIELDS = set('stakeHolderNeedsPriorityId stakeHolderId needTitle importance impact stakeHolderName'.split())
MISSING_OUTCOMES = {'expected_business_error_confirmed', 'other_confirmed', 'unverified'}


def object_pairs(items):
    result = {}
    for key, value in items:
        if key in result:
            raise ValueError('duplicate JSON key')
        result[key] = value
    return result


def reject_constant(_):
    raise ValueError('non-finite JSON literal')


def exact(obj, fields, label):
    if not isinstance(obj, dict) or set(obj) != fields:
        raise ValueError(f'{label}: unexpected or missing fields')


def index(rows, key, label):
    result = {}
    for row in rows:
        name = row[key]
        if not isinstance(name, str) or name not in SCENARIOS or name in result:
            raise ValueError(f'{label}: invalid or duplicate scenario')
        result[name] = row
    if set(result) != set(SCENARIOS):
        raise ValueError(f'{label}: all four scenarios are required')
    return result


def read_preflight(path):
    with path.open(encoding='utf-8-sig', newline='') as stream:
        reader = csv.DictReader(stream, strict=True)
        header = reader.fieldnames or []
        if len(header) != len(PREFLIGHT_FIELDS) or set(header) != PREFLIGHT_FIELDS:
            raise ValueError('unexpected Stage 72 CSV header')
        rows = list(reader)
        if any(None in row or any(v is None for v in row.values()) for row in rows):
            raise ValueError('malformed CSV row; encode SQL NULL as NULL')
        return index(rows, 'Scenario', 'preflight')


def is_int(value, low, high):
    return type(value) is int and low <= value <= high


def csv_int(value, low, high):
    val = value.strip()
    if val.upper() == 'NULL':
        return None
    if not re.fullmatch(r'[+-]?[0-9]+', val) or not is_int(int(val), low, high):
        raise ValueError('unexpected integer in Stage 72 CSV')
    return int(val)


def csv_bit(value):
    val = value.strip().lower()
    if val not in ('0', '1', 'true', 'false'):
        raise ValueError('Stage 72 bits must be 0/1 or true/false')
    return val in ('1', 'true')


def parse_impact(value):
    val = value.strip()
    if val.upper() == 'NULL':
        return None
    if not re.fullmatch(r'[+-]?(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)(?:[eE][+-]?[0-9]+)?', val):
        raise ValueError('unexpected StoredImpact text in Stage 72 CSV')
    return float(val)


def read_http(path):
    doc = json.loads(path.read_text(encoding='utf-8-sig'), object_pairs_hook=object_pairs, parse_constant=reject_constant)
    exact(doc, {'method', 'route', 'context', 'cases'}, 'HTTP evidence')
    if doc['method'] != 'GET' or doc['route'] != ROUTE:
        raise ValueError('wrong method or logical route')
    exact(doc['context'], CONTEXT, 'context')
    if any(type(v) is not bool for v in doc['context'].values()):
        raise ValueError('context flags must be booleans')
    cases = doc['cases']
    if not isinstance(cases, list):
        raise ValueError('cases must be an array')
    for case in cases:
        exact(case, CASE_FIELDS, 'HTTP case')
        if not is_int(case['fixture_id'], -(2**31), 2**31-1) or not is_int(case['http_status'], 100, 599):
            raise ValueError('invalid HTTP fixture_id or status')
        if case['media_type'] is not None and not isinstance(case['media_type'], str):
            raise ValueError('media_type must be a string or null')
        if case['scenario'] == 'missing':
            if (case['body'] is not None or case['reference_match'] is not None
                    or not isinstance(case['missing_outcome'], str) or case['missing_outcome'] not in MISSING_OUTCOMES):
                raise ValueError('missing case requires outcome category and no body/reference data')
        elif case['missing_outcome'] is not None or type(case['reference_match']) is not bool:
            raise ValueError('present cases require a boolean reference_match and null missing_outcome')
    return doc['context'], index(cases, 'scenario', 'HTTP evidence')


def evaluate(preflight, context, cases):
    issues = [f'{key}: not independently confirmed' for key in sorted(context) if not context[key]]
    notes = []
    ids = set()
    for scenario in SCENARIOS:
        row, case = preflight[scenario], cases[scenario]
        missing = scenario == 'missing'
        fixture = csv_int(row['FixtureId'], -(2**31), 2**31-1)
        if fixture is None or fixture in ids:
            issues.append(f'{scenario}: missing or duplicate preflight fixture ID')
        ids.add(fixture)
        if case['fixture_id'] != fixture:
            issues.append(f'{scenario}: GET query ID does not match preflight fixture ID')
        expected_presence = not missing
        presence = [csv_bit(row[k]) for k in ('NeedExists', 'StakeholderExists')]
        if not csv_bit(row['FixtureMatches']) or presence != [expected_presence, expected_presence]:
            issues.append(f'{scenario}: preflight fixture did not match expected presence/condition')
        importance = csv_int(row['Importance'], 0, 255)
        impact = parse_impact(row['StoredImpact'])
        status = case['http_status']
        media = (case['media_type'] or '').split(';', 1)[0].strip().lower()
        if missing:
            if importance is not None or impact is not None:
                issues.append(f'{scenario}: absent fixture must have NULL business values')
            if status == 500:
                issues.append(f'{scenario}: HTTP 500 is not an accepted business response; review the real host exception pipeline')
            elif status != 417 or media != 'application/json':
                issues.append(f'{scenario}: expected business response (417 JSON) was not observed')
            if case['missing_outcome'] != 'expected_business_error_confirmed':
                issues.append(f'{scenario}: status alone does not establish the expected business error')
            continue
        if impact is None or not math.isfinite(impact) or not -(2**63) <= impact < 2**63:
            issues.append(f'{scenario}: StoredImpact missing or outside the checked Int64 conversion')
            projected_impact = None
        else:
            projected_impact = math.trunc(impact)
            if impact != projected_impact:
                notes.append(f'{scenario}: fractional StoredImpact checked against truncation toward zero; Java parity not tested')
        if importance is None:
            issues.append(f'{scenario}: preflight Importance is missing')
        if status != 200 or media != 'application/json':
            issues.append(f'{scenario}: HTTP 200 application/json was not observed')
        dto = case['body']
        if not isinstance(dto, dict) or set(dto) != DTO_FIELDS:
            issues.append(f'{scenario}: DTO must have exactly the six expected JSON fields')
        else:
            if (not is_int(dto['stakeHolderNeedsPriorityId'], -(2**31), 2**31-1)
                    or dto['stakeHolderNeedsPriorityId'] != fixture):
                issues.append(f'{scenario}: DTO need ID does not match preflight fixture')
            if not is_int(dto['stakeHolderId'], -(2**31), 2**31-1):
                issues.append(f'{scenario}: invalid joined stakeholder ID')
            if any(dto[key] is not None and not isinstance(dto[key], str) for key in ('needTitle', 'stakeHolderName')):
                issues.append(f'{scenario}: titles must be strings or null')
            if not is_int(dto['importance'], 0, 255) or dto['importance'] != importance:
                issues.append(f'{scenario}: DTO Importance does not match preflight')
            if not is_int(dto['impact'], -(2**63), 2**63-1) or dto['impact'] != projected_impact:
                issues.append(f'{scenario}: DTO Impact does not match checked truncation of StoredImpact')
        if not case['reference_match']:
            issues.append(f'{scenario}: joined stakeholder ID and titles not independently matched to fixture reference')
    return {'status': 'hold_for_review' if issues else 'evidence_consistent_for_human_review',
            'scope': 'offline only; does not authenticate evidence or establish Java parity, authorization enforcement, or tenant isolation',
            'issues': issues, 'notes': notes}


def main():
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument('preflight_csv', type=Path)
    cli.add_argument('http_json', type=Path)
    args = cli.parse_args()
    try:
        result = evaluate(read_preflight(args.preflight_csv), *read_http(args.http_json))
    except (ValueError, OSError, csv.Error) as exc:
        cli.exit(2, f'INPUT ERROR: {exc}\n')
    print(json.dumps(result, indent=2, ensure_ascii=False))
    return 1 if result['issues'] else 0


if __name__ == '__main__':
    raise SystemExit(main())
