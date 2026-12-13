#!/usr/bin/env python3
"""Check Stage 72's extra catalog assumptions against the input dump, not a server."""
import argparse
from pathlib import Path
import re


def require(condition, description):
    if not condition:
        raise SystemExit(f'FAIL: {description}')
    print(f'PASS: {description}')


parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('ddl', type=Path)
args = parser.parse_args()
sql_dir = Path(__file__).resolve().parents[1] / 'sql'
preflight = (sql_dir / 'verify-stage72-need-priority-readonly.sql').read_text()
catalog = (sql_dir / 'verify-stage76-need-priority-catalog-readonly.sql').read_text()
ddl = args.ddl.read_text(encoding='utf-8-sig')

# Match this export's table and column layout, preserving identifier case.
match = re.search(r'^CREATE TABLE \[analysis\]\.\[tblStakeHolderNeedsPriority\]\(\s*(.*?)^\s*CONSTRAINT\b', ddl, re.M | re.S)
require(match is not None, 'db.sql has exact Stage 72 priority table spelling')
columns = dict(re.findall(r'^\s*\[(\w+)\]\s+\[(\w+)\]\s+NULL,?\s*$', match[1], re.M))
probe_columns = set(re.findall(r"\(\d+, N'\w+', N'\w+', N'(\w+)', N'\w+', N'\w+', \d+\)", catalog))
for name, sql_type in [('createdDate', 'datetime'), ('modifiedDate', 'datetime'), ('version', 'bigint')]:
    require(re.search(rf'\bn\.{name}\b', preflight) and name not in probe_columns and columns.get(name) == sql_type,
            f'Stage 72 requires {name} ({sql_type} NULL in db.sql); Stage 76 does not probe it')
require(preflight.index('THROW 51072') < preflight.index('THROW 51073') < preflight.index('FROM sys.columns') < preflight.index('LEFT JOIN [analysis]'),
        'database-name and fixture-ID guards precede metadata and fixture reads')
print('Static comparison only; no T-SQL execution or target catalog validation.')
