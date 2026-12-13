#!/usr/bin/env python3
"""Cross-check sanitized Stage 76 and Stage 79 catalog evidence; no server access."""
import argparse
import csv
import json
from pathlib import Path
import re
import runpy

HERE = Path(__file__).resolve().parent
S76 = runpy.run_path(str(HERE / 'triage-stage76-catalog.py'))
text, number = S76['text'], S76['number']
AUDIT_FIELDS = set('Ordinal Stage72Column DumpType DumpBytes Stage72ResolvedBytes CatalogSchema '
                   'CatalogTable CatalogColumnId CatalogColumn CatalogType CatalogBytes '
                   'CatalogNullable CatalogExactSpelling'.split())
CONTEXT_FIELDS = set('stage76_collation stage79_collation stage79_stage72_object_id '
                     'same_test_database_and_probe_context_confirmed dba_metadata_visibility_confirmed '
                     'dba_select_for_stage72_confirmed'.split())
INFO76 = {'ef_lookup_reported_and_visible_candidate_matches_dump_type_length',
          'title_length_differs_from_dump_not_a_get_failure_by_itself', 'nvarchar_max'}


def read_csv(path, fields):
    with path.open(encoding='utf-8-sig', newline='') as source:
        reader = csv.DictReader(source, strict=True)
        if not reader.fieldnames or len(reader.fieldnames) != len(fields) or set(reader.fieldnames) != fields:
            raise ValueError(f'{path.name}: unexpected CSV header')
        rows = list(reader)
    if any(None in row or any(value is None for value in row.values()) for row in rows):
        raise ValueError(f'{path.name}: malformed CSV row; use NULL for SQL NULL')
    return rows


def pairs(items):
    result = {}
    for key, val in items:
        if key in result:
            raise ValueError(f'duplicate context key: {key}')
        result[key] = val
    return result


def read_context(path):
    obj = json.loads(path.read_text(encoding='utf-8-sig'), object_pairs_hook=pairs)
    if not isinstance(obj, dict) or set(obj) != CONTEXT_FIELDS:
        raise ValueError('context must contain exactly the documented fields')
    for key in ('stage76_collation', 'stage79_collation'):
        if not isinstance(obj[key], str) or not re.fullmatch(r'[A-Za-z0-9_]+', obj[key]) or text(obj[key]) is None:
            raise ValueError(f'{key}: supply the exact reported collation')
    oid = obj['stage79_stage72_object_id']
    if oid is not None and (not isinstance(oid, str) or text(oid) != oid):
        raise ValueError('Stage72ObjectId must be a non-blank string or JSON null')
    for key in CONTEXT_FIELDS - {'stage76_collation', 'stage79_collation', 'stage79_stage72_object_id'}:
        if type(obj[key]) is not bool:
            raise ValueError(f'{key}: use true or false')
    return obj


def bit(val):
    val = text(val)
    if val is None:
        return None
    if val.lower() in ('0', 'false'):
        return False
    if val.lower() in ('1', 'true'):
        return True
    raise ValueError('catalog bit must be 0/1, true/false or NULL')


def audit_contract():
    path = HERE.parent / 'sql' / 'verify-stage79-need-priority-audit-catalog-readonly.sql'
    rows = re.findall(r"\((\d+), N'(\w+)',\s+N'(\w+)',\s+(\d+)\)", path.read_text(encoding='utf-8'))
    if [int(row[0]) for row in rows] != [1, 2, 3]:
        raise ValueError('bundled Stage 79 probe contract changed')
    return {int(i): (name, typ, int(size)) for i, name, typ, size in rows}


def evaluate(context, rows76, rows79):
    issues, notes = [], []
    meta = context['dba_metadata_visibility_confirmed']
    for key in ('same_test_database_and_probe_context_confirmed', 'dba_metadata_visibility_confirmed',
                'dba_select_for_stage72_confirmed'):
        if not context[key]:
            issues.append(key + ': missing confirmation')
    if context['stage76_collation'] != context['stage79_collation']:
        issues.append('collations differ between exports')
    unresolved = ('unresolved: DBA review required' if meta else 'unknown: verify metadata visibility')
    projection = S76['inspect'](rows76, meta)
    primary_id = projection[0]['dump_object_id']
    audit_id = context['stage79_stage72_object_id']
    if primary_id is None or audit_id is None:
        issues.append('Stage 72 target ObjectId ' + unresolved)
    elif primary_id != audit_id:
        issues.append('Stage 76 dump target and Stage 79 Stage72ObjectId differ')
    if primary_id is not None and primary_id == projection[5]['dump_object_id']:
        issues.append('need-priority and stakeholder resolve to the same ObjectId')

    expected76 = S76['probe_contract']()
    for result in projection:
        tag = f"Stage 76 ordinal {result['ordinal']}"
        expected_type = expected76[result['ordinal']][-2]
        for finding in result['findings']:
            if finding != 'ef_lookup_reported_and_visible_candidate_matches_dump_type_length':
                (notes if finding in INFO76 else issues).append(f'{tag}: {finding}')
        dump_id = result['dump_object_id']
        size = result['dump_resolved_bytes']
        if dump_id is None or size is None:
            issues.append(f'{tag}: Stage 72 name lookup {unresolved}')
            continue
        candidates = [c for c in result['catalog_candidates']
                      if c['CatalogObjectId'] == dump_id and c['CatalogColumn'] is not None]
        if len(candidates) != 1:
            issues.append(f'{tag}: Stage 72 catalog column missing or ambiguous')
            continue
        c = candidates[0]
        dump_object, dump_column = result['dump']
        if (c['CatalogType'] != expected_type or number(c['CatalogBytes']) != size
                or (c['CatalogSchema'] or '').casefold() != 'analysis'
                or (c['CatalogTable'] or '').casefold() != dump_object.split('.')[-1][1:-1].casefold()
                or c['CatalogColumn'].casefold() != dump_column.casefold()
                or bit(c['CatalogNullable']) is None):
            issues.append(f'{tag}: Stage 72 catalog details inconsistent with lookup or expected type')
        if result['ef_object_id'] == dump_id and result['ef_resolved_bytes'] != size:
            issues.append(f'{tag}: EF and Stage 72 lookup lengths differ on the same object')

    contract = audit_contract()
    grouped = {i: [] for i in contract}
    for row in rows79:
        i = number(row['Ordinal'])
        if i not in contract:
            raise ValueError('unexpected Stage 79 ordinal')
        if (text(row['Stage72Column']), text(row['DumpType']), number(row['DumpBytes'])) != contract[i]:
            raise ValueError(f'Stage 79 ordinal {i}: export differs from bundled probe contract')
        grouped[i].append(row)
    if not all(grouped.values()):
        raise ValueError('all Stage 79 ordinals 1–3 must be present')
    column_ids = set()
    tables76 = {(c['CatalogSchema'], c['CatalogTable']) for result in projection[:5]
                for c in result['catalog_candidates'] if primary_id is not None and c['CatalogObjectId'] == primary_id}
    for i, candidates in grouped.items():
        name, typ, size = contract[i]
        if len(candidates) != 1:
            issues.append(f'Stage 79 {name}: multiple catalog rows')
            continue
        row = candidates[0]
        column_id = number(row['CatalogColumnId'])
        lookup = number(row['Stage72ResolvedBytes'])
        if column_id is None or audit_id is None or lookup is None:
            issues.append(f'Stage 79 {name}: {unresolved}')
            continue
        col = text(row['CatalogColumn'])
        exact = bit(row['CatalogExactSpelling'])
        nullable = bit(row['CatalogNullable'])
        if (column_id <= 0 or column_id in column_ids or not col or col.casefold() != name.casefold()
                or exact is None or exact != (col == name) or nullable is None):
            issues.append(f'Stage 79 {name}: inconsistent catalog identifiers or flags')
        column_ids.add(column_id)
        if text(row['CatalogSchema']) is None or text(row['CatalogTable']) is None:
            issues.append(f'Stage 79 {name}: missing catalog schema or table')
        elif tables76 != {(text(row['CatalogSchema']), text(row['CatalogTable']))}:
            issues.append(f'Stage 79 {name}: catalog schema/table does not match Stage 76 target')
        if text(row['CatalogType']) != typ or number(row['CatalogBytes']) != size or lookup != size:
            issues.append(f'Stage 79 {name}: audit type/length differs or lookup is inconsistent')
        if nullable is False and name in ('createdDate', 'version'):
            issues.append(f'Stage 79 {name}: NOT NULL conflicts with a required Stage 72 fixture; review with DBA')
        if exact is False and col and col.casefold() == name.casefold():
            notes.append(f'Stage 79 {name}: spelling differs, but probe lookup reports a resolved length')
    return {'status': 'hold_for_review' if issues else 'candidate_for_stage72_review',
            'scope': 'offline evidence consistency only; neither authorization, execution, nor EF mapping acceptance',
            'issues': issues, 'notes': notes}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for key in ('stage76_csv', 'stage79_csv', 'context_json'):
        parser.add_argument(key, type=Path)
    args = parser.parse_args()
    try:
        result = evaluate(read_context(args.context_json), read_csv(args.stage76_csv, S76['FIELDS']),
                          read_csv(args.stage79_csv, AUDIT_FIELDS))
    except (ValueError, OSError, csv.Error) as error:
        parser.exit(2, f'INPUT ERROR: {error}\n')
    print(json.dumps(result, indent=2, ensure_ascii=False))
    return 1 if result['issues'] else 0


if __name__ == '__main__':
    raise SystemExit(main())
