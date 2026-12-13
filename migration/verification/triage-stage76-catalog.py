#!/usr/bin/env python3
"""Triage the Stage 76 CSV export offline. Does not make a mapping decision."""
import argparse
import csv
import json
from pathlib import Path
import re

# Validate the export against the exact probe shipped with this archive.
def probe_contract():
    path = Path(__file__).resolve().parents[1] / 'sql' / 'verify-stage76-need-priority-catalog-readonly.sql'
    rows = re.findall(r"\((\d+), N'(\w+)', N'(\w+)', N'(\w+)', N'(\w+)', N'(\w+)', (\d+)\)",
                      path.read_text(encoding='utf-8'))
    if [int(row[0]) for row in rows] != list(range(1, 8)):
        raise ValueError('bundled Stage 76 probe contract differed from expected ordinals')
    return {int(i): (f'[analysis].[{dump}]', dc, f'[analysis].[{ef}]', ec, typ, int(size))
            for i, dump, ef, dc, ec, typ, size in rows}


LABELS = ('DumpObject', 'DumpColumn', 'EfObject', 'EfColumn', 'DumpType', 'DumpBytes')
FIELDS = set('Ordinal DumpObject DumpColumn EfObject EfColumn DumpObjectId EfObjectId '
             'DumpResolvedBytes EfResolvedBytes CatalogObjectId CatalogSchema CatalogTable '
             'CatalogColumn CatalogType CatalogBytes CatalogNullable DumpType DumpBytes EfLookup'.split())


def text(value):
    if value is None or value.strip().upper() in ('', 'NULL'):
        return None
    return value.strip()


def number(value):
    value = text(value)
    return None if value is None else int(value)


def distinct(rows, key, parse=text):
    values = {parse(row[key]) for row in rows}
    if len(values) != 1:
        raise ValueError(f'inconsistent {key} within one Ordinal')
    return values.pop()


def inspect(rows, metadata_confirmed):
    contract = probe_contract()
    grouped = {i: [] for i in contract}
    for row in rows:
        if None in row or any(row[f] is None for f in FIELDS):
            raise ValueError('CSV row has missing or extra fields; encode SQL NULL as NULL')
        ordinal = number(row['Ordinal'])
        if ordinal not in grouped:
            raise ValueError(f'unexpected Ordinal: {ordinal}')
        grouped[ordinal].append(row)
    if not all(grouped.values()):
        raise ValueError('all Ordinals 1–7 must be present')
    results = []
    known_ids = {}
    for ordinal, candidates in grouped.items():
        expected = contract[ordinal]
        store_type, dump_bytes = expected[-2:]
        actual = tuple(distinct(candidates, k, number if k == 'DumpBytes' else text) for k in LABELS)
        if actual != expected:
            raise ValueError(f'Ordinal {ordinal}: identifiers or dump type/length differ from bundled Stage 76 probe')
        dump = distinct(candidates, 'DumpObjectId')
        ef = distinct(candidates, 'EfObjectId')
        for name, object_id in ((actual[0], dump), (actual[2], ef)):
            if known_ids.setdefault(name, object_id) != object_id:
                raise ValueError(f'inconsistent ObjectId for {name} across lookup rows')
        ef_bytes = distinct(candidates, 'EfResolvedBytes', number)
        dump_resolved_bytes = distinct(candidates, 'DumpResolvedBytes', number)
        result = {'ordinal': ordinal, 'ef': [distinct(candidates, k) for k in ('EfObject', 'EfColumn')],
                  'dump': [distinct(candidates, k) for k in ('DumpObject', 'DumpColumn')],
                  'ef_object_id': ef, 'dump_object_id': dump, 'ef_resolved_bytes': ef_bytes,
                  'dump_resolved_bytes': dump_resolved_bytes, 'dump_expected_bytes': dump_bytes,
                  'catalog_candidates': [{k: text(row[k]) for k in ('CatalogObjectId', 'CatalogSchema',
                    'CatalogTable', 'CatalogColumn', 'CatalogType', 'CatalogBytes', 'CatalogNullable')}
                                             for row in candidates]}
        matching = [row for row in candidates if ef is not None and text(row['CatalogObjectId']) == ef
                    and text(row['CatalogColumn']) is not None]
        notes = []
        if dump is not None and ef is not None and dump != ef:
            notes.append('different_object_ids_confirm_target_with_dba')
        if (ef is not None and ef_bytes is not None
                and (dump is None or dump_resolved_bytes is None)):
            notes.append('dump_spelling_not_resolved_in_probe_verify_stage72_names')
        if ef is None or ef_bytes is None:
            notes.append('ef_lookup_unresolved_review_catalog_with_dba' if metadata_confirmed
                         else 'ef_lookup_unknown_verify_metadata_visibility')
        elif len(matching) != 1:
            notes.append('ef_lookup_reported_but_catalog_candidate_not_unique')
        else:
            row = matching[0]
            if not all(text(row[k]) for k in ('CatalogSchema', 'CatalogTable', 'CatalogNullable')):
                notes.append('incomplete_catalog_candidate')
            if number(row['CatalogBytes']) != ef_bytes:
                notes.append('lookup_and_catalog_length_disagree')
            if text(row['CatalogType']) != store_type:
                notes.append('catalog_store_type_differs_review_reader')
            elif store_type == 'nvarchar' and ef_bytes != dump_bytes:
                notes.append('title_length_differs_from_dump_not_a_get_failure_by_itself')
                if ef_bytes == -1:
                    notes.append('nvarchar_max')
                elif ef_bytes <= 0 or ef_bytes % 2:
                    notes.append('invalid_nvarchar_byte_length_review_export')
            elif store_type != 'nvarchar' and ef_bytes != dump_bytes:
                notes.append('unexpected_fixed_type_byte_length')
            if (text(row['CatalogNullable']) or '').lower() in {'1', 'true'}:
                notes.append('nullable_source_column_review_materialization')
        if ef is not None and ef_bytes is not None and not notes:
            notes.append('ef_lookup_reported_and_visible_candidate_matches_dump_type_length')
        result['findings'] = notes
        results.append(result)
    return results


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('csv', type=Path)
    parser.add_argument('--collation', required=True, help='Exact DatabaseCollation from the first result set')
    parser.add_argument('--dba-metadata-confirmed', action='store_true',
                        help='Use only if DBA independently confirmed metadata visibility for both objects in the probe context')
    args = parser.parse_args()
    try:
        if text(args.collation) is None:
            raise ValueError('DatabaseCollation is required')
        with args.csv.open(encoding='utf-8-sig', newline='') as source:
            reader = csv.DictReader(source)
            if not reader.fieldnames or len(reader.fieldnames) != len(FIELDS) or set(reader.fieldnames) != FIELDS:
                raise ValueError('CSV header must contain exactly the Stage 76 second result-set columns')
            result = inspect(reader, args.dba_metadata_confirmed)
    except (ValueError, OSError, csv.Error) as error:
        parser.exit(2, f'INPUT ERROR: {error}\n')
    print(json.dumps({'database_collation': args.collation, 'dba_metadata_confirmed_in_probe_context': args.dba_metadata_confirmed,
                      'scope': 'offline triage only; not SELECT permission, verified target selection, or GET acceptance',
                      'rows': result}, ensure_ascii=False, indent=2))


if __name__ == '__main__':
    main()
