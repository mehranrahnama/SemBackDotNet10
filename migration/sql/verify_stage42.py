"""Check that the Stage42 patch is surgical; exercise its CASE with modeled input.

Usage: python3 verify_stage42.py /path/to/original/db.sql
SQLite checks the branching and cardinality only, not SQL Server's decimal
semantics or execution of the stored procedure.
"""
import re
import sqlite3
import sys
from pathlib import Path


def require(condition, message):
    if not condition:
        raise AssertionError(message)


baseline = Path(sys.argv[1]).read_text(encoding="utf-8-sig")
patch = Path(__file__).with_name("Stage42.Report_StrategyMapDashboard.sql").read_text(encoding="utf-8-sig")
procedure_pattern = r"^(?:CREATE|ALTER) PROCEDURE \[dbo\]\.\[Report_StrategyMapDashboard\][ \t]*\n.*?(?=^GO[ \t]*$)"
original = re.search(procedure_pattern, baseline, re.I | re.M | re.S).group()
modified = re.search(procedure_pattern, patch, re.I | re.M | re.S).group()
old = re.search(r"^\s*declare @PCNEachPerspective\s+decimal\(18,4\)\s*=case.*?else null end$", original, re.I | re.M | re.S)
new = re.search(r"^\s*-- STAGE42_PCN_BEGIN\n(.*?)^\s*-- STAGE42_PCN_END$", modified, re.M | re.S)
require(old and new, "Expected PCN blocks were not found")
require(re.sub(r"^CREATE", "ALTER", original[:old.start()], flags=re.I) == modified[:new.start()] and
        original[old.end():] == modified[new.end():], "Procedure changed outside the PCN calculation")
print("PASS: procedure signature, output schema, joins and all other calculations are unchanged")
expression = re.search(r"=\s*(CASE\b.*?)\s*;", new[1], re.I | re.S).group(1)
require(not re.search(r"\b(SELECT|FROM|JOIN)\b", expression, re.I), "Ratio regained a row-producing query")
require("@SumMeasureWeightFromEachPerspective / @SumMeasureWeightToEachPerspective" in old[0] and
        "@SumMeasureWeightFromEachPerspective / @SumMeasureWeightToEachPerspective" in expression,
        "Ratio formula changed")
print("PASS: ratio uses the same aggregate variables without a row-producing subquery")

with sqlite3.connect(":memory:") as db:
    db.execute("CREATE TABLE measures (weight REAL, score REAL, plan_value REAL)")
    sql = "SELECT " + expression
    cases = [
        ("one planned measure", [(2, .5, 1)], .5),
        ("two planned measures", [(2, .5, 1), (2, 1, 1)], .75),
        ("unplanned row does not affect ratio", [(2, .5, 1), (100, 1, None)], .5),
        ("no rows", [], None),
        ("unknown score", [(2, None, 1)], None),
        ("zero numerator", [(2, 0, 1)], None),
        ("zero denominator despite positive numerator", [(2, 1, 1), (-2, 0, 1)], None),
        ("negative numerator", [(2, -.5, 1)], None),
        ("negative denominator despite positive numerator", [(-2, -.5, 1)], None),
    ]
    for label, rows, expected in cases:
        db.execute("DELETE FROM measures")
        db.executemany("INSERT INTO measures VALUES (?, ?, ?)", rows)
        numerator, denominator = db.execute("SELECT SUM(weight * score), SUM(weight) FROM measures WHERE plan_value IS NOT NULL").fetchone()
        actual = db.execute(sql, dict(SumMeasureWeightFromEachPerspective=numerator,
                                      SumMeasureWeightToEachPerspective=denominator)).fetchone()[0]
        require(actual == expected, f"{label}: expected {expected}, got {actual}")
        print(f"PASS: {label}")
