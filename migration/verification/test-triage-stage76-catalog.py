#!/usr/bin/env python3
"""Synthetic CLI regressions for catalog triage; no database or real catalog output."""
import csv
import json
from pathlib import Path
import runpy
import subprocess
import sys
import tempfile
import unittest

SCRIPT = Path(__file__).with_name('triage-stage76-catalog.py')
module = runpy.run_path(str(SCRIPT))
FIELDS = sorted(module['FIELDS'])


def sample():
    return [dict(Ordinal=i, DumpObject=d, DumpColumn=dc, EfObject=e, EfColumn=ec,
                 DumpObjectId=10 if i <= 5 else 20, EfObjectId=10 if i <= 5 else 20,
                 DumpResolvedBytes=size, EfResolvedBytes=size, CatalogObjectId=10 if i <= 5 else 20,
                 CatalogSchema='analysis', CatalogTable=d.split('.')[-1].strip('[]'), CatalogColumn=dc,
                 CatalogType=typ, CatalogBytes=size, CatalogNullable=0, DumpType=typ, DumpBytes=size,
                 EfLookup='synthetic; intentionally ignored by analyzer')
            for i, (d, dc, e, ec, typ, size) in module['probe_contract']().items()]


class Catalog(unittest.TestCase):
    def run_cli(self, rows, *options, fields=FIELDS):
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / 'synthetic.csv'
            with path.open('w', encoding='utf-8-sig', newline='') as handle:
                writer = csv.DictWriter(handle, fields, extrasaction='ignore')
                writer.writeheader()
                writer.writerows(rows)
            return subprocess.run([sys.executable, str(SCRIPT), str(path), '--collation',
                                   'Latin1_General_100_CS_AS', *options], capture_output=True, text=True)

    def findings(self, rows, *options, ordinal=1):
        run = self.run_cli(rows, *options)
        self.assertEqual(run.returncode, 0, run.stderr)
        result = json.loads(run.stdout)
        self.assertIn('not SELECT permission', result['scope'])
        return result['rows'][ordinal - 1]['findings']

    def test_success_uses_lookup_not_collation_name_or_annotation(self):
        self.assertEqual(self.findings(sample()), ['ef_lookup_reported_and_visible_candidate_matches_dump_type_length'])

    def test_null_lookup_is_unknown_without_metadata_confirmation(self):
        rows = sample()
        rows[0]['EfResolvedBytes'] = 'NULL'
        self.assertIn('ef_lookup_unknown_verify_metadata_visibility', self.findings(rows))
        self.assertIn('ef_lookup_unresolved_review_catalog_with_dba', self.findings(rows, '--dba-metadata-confirmed'))

    def test_two_distinct_table_ids_require_dba(self):
        rows = sample()
        for r in rows[:5]:
            r['EfObjectId'] = 'object-EF'
        rows += [dict(r, CatalogObjectId='object-EF', CatalogTable='tblstakeholderneedspriority',
                      CatalogColumn=r['EfColumn']) for r in rows[:5]]
        self.assertIn('different_object_ids_confirm_target_with_dba', self.findings(rows))

    def test_ef_lookup_alone_does_not_clear_stage72_names(self):
        rows = sample()
        for r in rows[:5]:
            r.update(DumpObjectId='NULL', DumpResolvedBytes='NULL')
        self.assertIn('dump_spelling_not_resolved_in_probe_verify_stage72_names', self.findings(rows))

    def test_max_is_length_finding_not_null(self):
        rows = sample()
        rows[2].update(EfResolvedBytes=-1, DumpResolvedBytes=-1, CatalogBytes=-1)
        self.assertEqual(self.findings(rows, ordinal=3),
                         ['title_length_differs_from_dump_not_a_get_failure_by_itself', 'nvarchar_max'])

    def test_visible_candidate_does_not_override_null_lookup(self):
        rows = sample()
        for r in rows[:5]:
            r.update(EfObjectId='NULL', EfResolvedBytes='NULL')
        self.assertEqual(self.findings(rows), ['ef_lookup_unknown_verify_metadata_visibility'])

    def test_duplicate_catalog_candidate_remains_ambiguous(self):
        rows = sample()
        rows.append(dict(rows[0], CatalogColumn='stakeholderneedspriorityid'))
        self.assertIn('ef_lookup_reported_but_catalog_candidate_not_unique', self.findings(rows))

    def test_reader_risks_are_reported(self):
        rows = sample()
        rows[0].update(CatalogType='bigint', CatalogBytes=8, CatalogNullable=1)
        self.assertEqual(self.findings(rows), ['lookup_and_catalog_length_disagree',
            'catalog_store_type_differs_review_reader', 'nullable_source_column_review_materialization'])

    def test_rejects_partial_export_or_header(self):
        self.assertEqual(self.run_cli(sample()[:-1]).returncode, 2)
        self.assertEqual(self.run_cli(sample(), fields=FIELDS[:-1]).returncode, 2)

    def test_rejects_identifier_edits_and_inconsistent_object_ids(self):
        rows = sample()
        rows[0]['EfColumn'] = 'redacted'
        self.assertEqual(self.run_cli(rows).returncode, 2)
        rows = sample()
        rows[0]['EfObjectId'] = 999
        self.assertEqual(self.run_cli(rows).returncode, 2)


if __name__ == '__main__':
    unittest.main(verbosity=2)
