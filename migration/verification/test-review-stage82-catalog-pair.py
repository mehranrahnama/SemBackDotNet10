#!/usr/bin/env python3
"""Synthetic CLI and cross-probe regressions; never connects to a database."""
import csv
import json
from pathlib import Path
import runpy
import subprocess
import sys
import tempfile
import unittest

HERE = Path(__file__).resolve().parent
SCRIPT = HERE / 'review-stage82-catalog-pair.py'
review = runpy.run_path(str(SCRIPT))


def sample():
    context = dict(stage76_collation='Latin1_General_100_CI_AS', stage79_collation='Latin1_General_100_CI_AS',
                   stage79_stage72_object_id='10', same_test_database_and_probe_context_confirmed=True,
                   dba_metadata_visibility_confirmed=True, dba_select_for_stage72_confirmed=True)
    rows76 = runpy.run_path(str(HERE / 'test-triage-stage76-catalog.py'))['sample']()
    rows76 = [{k: str(v) for k, v in row.items()} for row in rows76]
    rows79 = [dict(Ordinal=str(i), Stage72Column=name, DumpType=typ, DumpBytes=str(size),
                   Stage72ResolvedBytes=str(size), CatalogSchema='analysis', CatalogTable='tblStakeHolderNeedsPriority',
                   CatalogColumnId=str(12 + i), CatalogColumn=name, CatalogType=typ,
                   CatalogBytes=str(size), CatalogNullable='1', CatalogExactSpelling='1')
              for i, (name, typ, size) in review['audit_contract']().items()]
    return context, rows76, rows79


class Pair(unittest.TestCase):
    def cli(self, ctx, a, b):
        with tempfile.TemporaryDirectory() as tmp:
            paths = [Path(tmp) / name for name in ('76.csv', '79.csv', 'context.json')]
            for path, data in zip(paths, (a, b)):
                with path.open('w', newline='', encoding='utf-8-sig') as stream:
                    writer = csv.DictWriter(stream, data[0].keys())
                    writer.writeheader()
                    writer.writerows(data)
            paths[2].write_text(json.dumps(ctx), encoding='utf-8')
            return subprocess.run([sys.executable, str(SCRIPT), *map(str, paths)], capture_output=True, text=True)

    def result(self, ctx, a, b, code=1):
        run = self.cli(ctx, a, b)
        self.assertEqual(run.returncode, code, run.stderr or run.stdout)
        return json.loads(run.stdout)

    def test_complete_pair_is_candidate_only(self):
        result = self.result(*sample(), code=0)
        self.assertEqual(result['status'], 'candidate_for_stage72_review')
        self.assertIn('neither authorization', result['scope'])

    def test_collation_mismatch(self):
        ctx, a, b = sample()
        ctx['stage79_collation'] = 'Latin1_General_100_CS_AS'
        self.assertIn('collations differ between exports', self.result(ctx, a, b)['issues'])

    def test_same_collation_does_not_establish_same_context(self):
        ctx, a, b = sample()
        ctx['same_test_database_and_probe_context_confirmed'] = False
        ctx['dba_select_for_stage72_confirmed'] = False
        self.assertEqual(len(self.result(ctx, a, b)['issues']), 2)

    def test_audit_object_id_mismatch(self):
        ctx, a, b = sample()
        ctx['stage79_stage72_object_id'] = '21'
        self.assertTrue(any('ObjectId differ' in x for x in self.result(ctx, a, b)['issues']))

    def test_null_is_unknown_without_dba_visibility(self):
        ctx, a, b = sample()
        ctx['dba_metadata_visibility_confirmed'] = False
        b[0]['Stage72ResolvedBytes'] = 'NULL'
        self.assertIn('Stage 79 createdDate: unknown: verify metadata visibility', self.result(ctx, a, b)['issues'])
        ctx['dba_metadata_visibility_confirmed'] = True
        self.assertIn('Stage 79 createdDate: unresolved: DBA review required', self.result(ctx, a, b)['issues'])

    def test_ef_lookup_does_not_replace_stage72_lookup(self):
        ctx, a, b = sample()
        for row in a[:5]:
            row.update(DumpObjectId='NULL', DumpResolvedBytes='NULL')
        self.assertTrue(any('Stage 72 name lookup' in x for x in self.result(ctx, a, b)['issues']))

    def test_case_folded_audit_candidate_is_not_resolution(self):
        ctx, a, b = sample()
        b[0].update(CatalogColumn='CreatedDate', CatalogExactSpelling='0')
        self.assertTrue(self.result(ctx, a, b, code=0)['notes'])
        b[0]['Stage72ResolvedBytes'] = 'NULL'
        self.assertTrue(self.result(ctx, a, b)['issues'])

    def test_two_audit_candidates_remain_ambiguous(self):
        ctx, a, b = sample()
        b.append(dict(b[0], CatalogColumn='CreatedDate', CatalogExactSpelling='0'))
        self.assertIn('Stage 79 createdDate: multiple catalog rows', self.result(ctx, a, b)['issues'])

    def test_audit_type_mismatch_and_fixture_impossible(self):
        ctx, a, b = sample()
        b[2].update(CatalogType='int', CatalogBytes='4', CatalogNullable='0')
        result = self.result(ctx, a, b)
        self.assertTrue(any('type/length differs' in x for x in result['issues']))
        self.assertTrue(any('NOT NULL' in x for x in result['issues']))

    def test_title_length_remains_informational(self):
        ctx, a, b = sample()
        a[2].update(EfResolvedBytes='-1', DumpResolvedBytes='-1', CatalogBytes='-1')
        self.assertTrue(any('title_length_differs' in x for x in self.result(ctx, a, b, code=0)['notes']))

    def test_stage76_and_stage79_table_spelling_disagreement(self):
        ctx, a, b = sample()
        b[0]['CatalogTable'] = 'tblstakeholderneedspriority'
        self.assertTrue(any('does not match Stage 76 target' in x for x in self.result(ctx, a, b)['issues']))

    def test_rejects_incomplete_or_modified_audit_contract(self):
        ctx, a, b = sample()
        self.assertEqual(self.cli(ctx, a, b[:-1]).returncode, 2)
        b[0]['DumpType'] = 'datetime2'
        self.assertEqual(self.cli(ctx, a, b).returncode, 2)

    def test_rejects_string_attestation_null_collation_and_extra_fields(self):
        ctx, a, b = sample()
        self.assertEqual(self.cli(dict(ctx, dba_select_for_stage72_confirmed='true'), a, b).returncode, 2)
        self.assertEqual(self.cli(dict(ctx, stage76_collation='NULL'), a, b).returncode, 2)
        self.assertEqual(self.cli(dict(ctx, DatabaseName='synthetic'), a, b).returncode, 2)


if __name__ == '__main__':
    unittest.main(verbosity=2)
