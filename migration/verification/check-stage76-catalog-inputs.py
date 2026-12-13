#!/usr/bin/env python3
"""Compare the Stage 76 metadata probe with the input DDL and captured Stage 75 SQL; no DB access."""
import argparse
from collections import Counter
from pathlib import Path
import re

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('ddl', type=Path)
parser.add_argument('provider_log', type=Path)
args = parser.parse_args()
probe = (Path(__file__).resolve().parents[1] / 'sql' / 'verify-stage76-need-priority-catalog-readonly.sql').read_text()
ddl = args.ddl.read_text(encoding='utf-8-sig')
log = args.provider_log.read_text(encoding='utf-8-sig')

def check(condition, message):
    if not condition:
        raise SystemExit(f'FAIL: {message}')
    print(f'PASS: {message}')

rows = re.findall(r"\((\d+), N'(\w+)', N'(\w+)', N'(\w+)', N'(\w+)', N'(\w+)', (\d+)\)", probe)
check([int(row[0]) for row in rows] == list(range(1, 8)), 'seven ordered metadata probes')
tables = dict(re.findall(r'(?ims)^CREATE TABLE \[analysis\]\.\[(\w+)\]\(\s*(.*?)^\s*CONSTRAINT\b', ddl))
for _, dump_table, _, dump_col, _, typ, size in rows:
    field = re.search(rf'^\s*\[{dump_col}\]\s+\[(\w+)\](?:\((\d+)\))?', tables.get(dump_table, ''), re.M)
    check(field and (field[1], int(field[2]) * 2 if field[1] == 'nvarchar' and field[2] else {'int': 4, 'tinyint': 1, 'float': 8}.get(field[1])) == (typ, int(size)), f'exact db.sql column and byte length: {dump_table}.{dump_col}')

command = log.split('--- Actual provider command; not executed ---', 1)[1].split('--- Checks ---', 1)[0]
aliases = {alias: table for table, alias in re.findall(r'\[analysis\]\.\[(\w+)\] AS \[(\w+)\]', command)}
actual = {(aliases[alias], column) for alias, column in re.findall(r'\[(\w+)\]\.\[(\w+)\]', command) if alias in aliases}
expected = Counter((ef_table, ef_col) for _, _, ef_table, _, ef_col, _, _ in rows)
check(set(expected) == actual and all(n == 1 for n in expected.values()), 'all captured provider identifier spellings match the probes exactly')
check(probe.index('THROW 51076') < probe.index('SELECT DB_NAME()') and 'DECLARE @ExpectedDatabase sysname = NULL;' in probe, 'explicit test database guard precedes catalog reads')
print('Static checks only; the T-SQL was not executed.')
