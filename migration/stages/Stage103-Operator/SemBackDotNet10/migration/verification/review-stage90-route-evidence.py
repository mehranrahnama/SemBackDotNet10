#!/usr/bin/env python3
"""Offline triage of sanitized route evidence; no HTTP, SQL, or deployment access."""
import argparse
import json
import re
from pathlib import Path

# Paths relative to api/v1. Replace real numeric IDs with the literal {id}.
ROUTES = {
    'measure-page': ('POST', 'measureActPlan/page', 'declared'),
    'measure-progress': ('POST', 'measureActPlan/measure-progress/page', 'declared'),
    'action-progress': ('POST', 'actionActPlan/page/progress', 'declared'),
    'action-by-object': ('POST', 'actionPlan-by-object/page', 'declared'),
    'cartable': ('GET', 'cartable/page', 'declared'),
    'role-list': ('GET', 'role/list', 'declared'),
    'role-page': ('POST', 'role/page', 'declared'),
    'user-roles': ('GET', 'roles/by-user-check/{id}', 'declared'),
    'certificate-page': ('POST', 'Certificate/getAll', 'declared'),
    'certificate-level': ('GET', 'Certificate/getAll/{id}', 'declared'),
    'criteria': ('GET', 'criteria/getAll/{id}', 'declared'),
    'action-criteria': ('GET', 'ActionCriteria/getAll/{id}', 'declared'),
    'action-counts': ('POST', 'actionPlan/counts', 'declared'),
    'catalog-by-plan': ('POST', 'actionPlanCatalog/page/by_planId', 'declared'),
    'daily-value': ('PUT', 'measureActPlan/daily-value', 'write-contract-open'),
    'controlpanel': ('PUT', 'controlpanel', 'write-contract-open'),
    'evaluation-team': ('POST', 'evaluationTeamHeader/findAllMasterRater', 'no-reviewed-mvc-action'),
    'evaluation-measure': ('POST', 'evaluationMeasure/page', 'no-reviewed-mvc-action'),
    'evaluation-action': ('POST', 'evaluationAction/page', 'no-reviewed-mvc-action'),
    'switch-user': ('POST', 'switch_user', 'identity-flow-open'),
}
KEYS = {'route', 'status', 'origin', 'expected_sha256', 'deployed_sha256', 'effective_pathbase',
        'upstream_path', 'routing_path', 'endpoint_metadata'}


def review(row):
    if not isinstance(row, dict) or set(row) != KEYS:
        raise ValueError('Invalid evidence fields')
    if not isinstance(row['route'], str) or row['route'] not in ROUTES:
        raise ValueError('Unknown route key')
    if type(row['status']) is not int or not 100 <= row['status'] <= 599:
        raise ValueError('Invalid status')
    if row['origin'] not in ('proxy', 'application', None):
        raise ValueError('Invalid origin')
    if row['endpoint_metadata'] not in ('present', 'absent', None):
        raise ValueError('Invalid endpoint_metadata')
    for field in ('expected_sha256', 'deployed_sha256'):
        value = row[field]
        if value is not None and (not isinstance(value, str) or not re.fullmatch('[0-9a-fA-F]{64}', value)):
            raise ValueError('Invalid binary digest')
    base = row['effective_pathbase']
    if base not in ('', '/sem', None):
        raise ValueError('Only /sem, empty, or unknown PathBase is in scope')
    method, route, source = ROUTES[row['route']]
    canonical = '/api/v1/' + route
    upstream, routed = row['upstream_path'], row['routing_path']
    for path in (upstream, routed):
        if path not in (canonical, '/sem' + canonical, 'other', None):
            raise ValueError('Use only an allowlisted path, other, or null (no URLs, query strings, or IDs)')
    if row['origin'] == 'proxy' and (upstream is not None or routed is not None):
        raise ValueError('A proxy-only response cannot have observed application paths')

    expected, deployed = row['expected_sha256'], row['deployed_sha256']
    binary = 'unknown' if expected is None or deployed is None else ('same' if expected.lower() == deployed.lower() else 'different')
    flags = []
    if binary == 'different':
        flags.append('binary-differs')
    if row['status'] == 404:
        if row['origin'] == 'proxy':
            flags.append('proxy-produced-404')
        elif row['origin'] == 'application':
            if upstream == '/sem' + canonical and base == '' and routed == upstream:
                flags.append('prefix-reached-routing-without-pathbase')
            elif upstream == '/sem' + canonical and base == '/sem' and routed == upstream:
                flags.append('configured-prefix-not-removed-before-routing')
            if upstream == 'other' or routed == 'other':
                flags.append('observed-path-differs')
            if row['endpoint_metadata'] == 'absent' and routed == canonical:
                flags.append('method-template-missing-from-deployed-metadata')
            if row['endpoint_metadata'] == 'present' and routed == canonical:
                flags.append('matching-template-listed-404-still-unresolved')
        else:
            flags.append('404-origin-unknown')
        if not flags or flags == ['binary-differs']:
            flags.append('insufficient-404-evidence')
    else:
        flags.append('not-a-404-observation')
    return {'route': row['route'], 'method': method, 'template': canonical,
            'source': source, 'binary_comparison': binary, 'observations': flags}


def unique_object(items):
    result = {}
    for key, value in items:
        if key in result:
            raise ValueError('Duplicate JSON key')
        result[key] = value
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('evidence', type=Path)
    args = parser.parse_args()
    try:
        text = args.evidence.read_text(encoding='utf-8')
        data = json.loads(text, object_pairs_hook=unique_object)
        if not isinstance(data, list) or not 1 <= len(data) <= 200:
            raise ValueError('Expected 1 to 200 evidence rows')
        result = [review(row) for row in data]
    except (OSError, UnicodeError, ValueError) as exc:
        parser.exit(2, f'Invalid evidence ({exc.__class__.__name__}); see Stage90.fa.md.\n')
    print(json.dumps(result, indent=2))


if __name__ == '__main__':
    main()
