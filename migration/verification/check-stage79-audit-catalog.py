#!/usr/bin/env python3
"""Static contract checks for the Stage 79 probe; does not execute T-SQL."""
import argparse
from pathlib import Path
import re


def check(condition, description):
    if not condition:
        raise SystemExit(f'FAIL: {description}')
    print(f'PASS: {description}')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('dump', type=Path)
    ddl = parser.parse_args().dump.read_text(encoding='utf-8-sig')
    sql = Path(__file__).resolve().parents[1] / 'sql'
    preflight = (sql / 'verify-stage72-need-priority-readonly.sql').read_text(encoding='utf-8')
    baseline = (sql / 'verify-stage76-need-priority-catalog-readonly.sql').read_text(encoding='utf-8')
    probe = (sql / 'verify-stage79-need-priority-audit-catalog-readonly.sql').read_text(encoding='utf-8')
    match = re.search(r"DECLARE @Stage72Object nvarchar\(517\) = N'(\[analysis\]\.\[\w+\])';", probe)
    check(match is not None and f'LEFT JOIN {match[1]} n ON' in preflight,
          'probe uses the exact table literal bound to n in Stage 72')
    dump_table = re.search(r'^CREATE TABLE ' + re.escape(match[1]) + r'\(\s*(.*?)^\s*CONSTRAINT\b', ddl, re.M | re.S)
    check(dump_table is not None, 'table is present in the input dump (reference only)')
    rows = re.findall(r"\((\d+), N'(\w+)',\s*N'(\w+)',\s*(\d+)\)", probe)
    check([int(row[0]) for row in rows] == [1, 2, 3], 'exactly three ordered audit rows')
    dump_types = dict(re.findall(r'^\s*\[(\w+)\]\s+\[(\w+)\]\s+NULL,?\s*$', dump_table[1], re.M))
    base_names = set(re.findall(r"\(\d+, N'\w+', N'\w+', N'(\w+)', N'\w+', N'\w+', \d+\)", baseline))
    needed = set(re.findall(r'\bn\.(\w+)\b', preflight)) - base_names
    check({row[1] for row in rows} == needed, 'audit rows cover all Stage 72 n.* references absent from Stage 76')
    bytes_by_type = {'datetime': 8, 'bigint': 8}
    for _, name, typ, size in rows:
        check(dump_types.get(name) == typ and bytes_by_type.get(typ) == int(size),
              f'{name}: reference contains {typ} NULL and expected storage length is {size}')
    check(re.search(r'DECLARE @ExpectedDatabase sysname = NULL;\s*IF @ExpectedDatabase IS NULL OR DB_NAME\(\) COLLATE Latin1_General_100_BIN2 <> @ExpectedDatabase COLLATE Latin1_General_100_BIN2\s*THROW 51079', probe)
          and probe.index('THROW 51079') < probe.index('OBJECT_ID('), 'unset/wrong database check precedes lookup')
    check("OBJECT_ID(@Stage72Object, N'U')" in probe and 'COL_LENGTH(@Stage72Object, e.Stage72Column)' in probe,
          'runtime resolution is reported separately from catalog search')
    check('LEFT JOIN sys.tables AS t ON t.object_id = @Stage72ObjectId' in probe
          and 'LEFT JOIN sys.columns AS c ON c.object_id = t.object_id' in probe
          and 'WHERE' not in probe and 'DISTINCT' not in probe,
          'lookup is scoped to resolved object and keeps missing rows and duplicate candidates')
    check('WHEN c.column_id IS NULL THEN CONVERT(bit, NULL)' in probe
          and 'c.name COLLATE Latin1_General_100_BIN2 = e.Stage72Column COLLATE Latin1_General_100_BIN2' in probe
          and 'c.name COLLATE Latin1_General_100_CI_AS = e.Stage72Column COLLATE Latin1_General_100_CI_AS' in probe,
          'binary spelling check does not replace case-insensitive candidate search')
    body = re.sub(r'/\*.*?\*/', '', probe, flags=re.S)
    sources = re.findall(r'\b(?:FROM|JOIN)\s+([\w.]+|\()', body, re.I)
    check(sources == ['(', 'Expected', 'sys.tables', 'sys.schemas', 'sys.columns']
          and not re.search(r'\b(?:INSERT|UPDATE|DELETE|DROP|ALTER|CREATE|MERGE|TRUNCATE|INTO|EXEC(?:UTE)?|USE)\b', body, re.I),
          'only the expected value list and system-catalog reads appear in the probe text')
    print('Static checks only: no SQL Server connection, compilation, or execution.')


if __name__ == '__main__':
    main()
