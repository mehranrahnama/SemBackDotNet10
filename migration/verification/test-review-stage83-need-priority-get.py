#!/usr/bin/env python3
"""Run Stage 83 CLI regressions on synthetic evidence only."""
import csv
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

HERE = Path(__file__).resolve().parent
SCRIPT = HERE / 'review-stage83-need-priority-get.py'


def sample():
    with (HERE / 'stage83-synthetic-preflight.csv').open(newline='', encoding='utf-8') as stream:
        rows = list(csv.DictReader(stream))
    return rows, json.loads((HERE / 'stage83-synthetic-http.json').read_text(encoding='utf-8'))


class Evidence(unittest.TestCase):
    def cli(self, rows, doc):
        with tempfile.TemporaryDirectory() as tmp:
            csv_path, json_path = (Path(tmp) / name for name in ('preflight.csv', 'http.json'))
            with csv_path.open('w', newline='', encoding='utf-8-sig') as stream:
                writer = csv.DictWriter(stream, rows[0].keys())
                writer.writeheader()
                writer.writerows(rows)
            json_path.write_text(json.dumps(doc), encoding='utf-8')
            return subprocess.run([sys.executable, str(SCRIPT), str(csv_path), str(json_path)],
                                  capture_output=True, text=True)

    def result(self, rows, doc, code=1):
        run = self.cli(rows, doc)
        self.assertEqual(run.returncode, code, run.stderr or run.stdout)
        return json.loads(run.stdout)

    def test_complete_pair_with_unordered_csv_and_fractional_impact(self):
        rows, doc = sample()
        result = self.result(list(reversed(rows)), doc, code=0)
        self.assertEqual(result['status'], 'evidence_consistent_for_human_review')
        self.assertEqual(len(result['notes']), 2)
        self.assertIn('tenant isolation', result['scope'])

    def test_catalog_or_safety_context_not_confirmed(self):
        rows, doc = sample()
        for key in doc['context']:
            doc['context'][key] = False
        self.assertEqual(len(self.result(rows, doc)['issues']), 4)

    def test_inconsistent_preflight_even_if_http_matches(self):
        rows, doc = sample()
        rows[1]['FixtureMatches'] = '0'
        rows[3]['NeedExists'] = '1'
        self.assertEqual(len(self.result(rows, doc)['issues']), 2)

    def test_duplicate_ids_and_query_mismatch(self):
        rows, doc = sample()
        rows[1]['FixtureId'] = rows[0]['FixtureId']
        issues = self.result(rows, doc)['issues']
        self.assertTrue(any('duplicate preflight fixture ID' in x for x in issues))
        self.assertTrue(any('GET query ID does not match' in x for x in issues))

    def test_missing_417_without_business_error_evidence(self):
        rows, doc = sample()
        doc['cases'][3]['missing_outcome'] = 'unverified'
        self.assertIn('missing: status alone does not establish the expected business error', self.result(rows, doc)['issues'])

    def test_baseline_style_500_is_not_acceptance(self):
        rows, doc = sample()
        doc['cases'][3].update(http_status=500, media_type=None)
        self.assertTrue(any('HTTP 500 is not an accepted' in x for x in self.result(rows, doc)['issues']))

    def test_404_is_not_substituted_for_the_business_contract(self):
        rows, doc = sample()
        doc['cases'][3].update(http_status=404, missing_outcome='other_confirmed')
        self.assertTrue(any('417 JSON' in x for x in self.result(rows, doc)['issues']))

    def test_checked_conversion_bounds_and_no_floor_rounding(self):
        rows, doc = sample()
        rows[0]['StoredImpact'] = '9.223372036854775808e18'
        doc['cases'][1]['body']['impact'] = -3
        issues = self.result(rows, doc)['issues']
        self.assertTrue(any('regular: StoredImpact missing or outside' in x for x in issues))
        self.assertIn('null-created-only: DTO Impact does not match checked truncation of StoredImpact', issues)

    def test_extra_audit_field_or_wrong_numeric_types(self):
        rows, doc = sample()
        doc['cases'][0]['body']['version'] = 0
        doc['cases'][1]['body']['importance'] = True
        doc['cases'][2]['body']['impact'] = 1.0
        self.assertEqual(len(self.result(rows, doc)['issues']), 3)

    def test_bad_http_status_or_reference(self):
        rows, doc = sample()
        doc['cases'][0].update(http_status=403, media_type='text/plain')
        doc['cases'][1]['reference_match'] = False
        self.assertEqual(len(self.result(rows, doc)['issues']), 2)

    def test_rejects_malformed_input_and_partial_or_duplicate_scenarios(self):
        rows, doc = sample()
        self.assertEqual(self.cli(rows[:-1], doc).returncode, 2)
        self.assertEqual(self.cli(rows + [rows[0]], doc).returncode, 2)
        doc['cases'].pop()
        self.assertEqual(self.cli(rows, doc).returncode, 2)

    def test_rejects_secrets_field_and_unexpected_route(self):
        rows, doc = sample()
        self.assertEqual(self.cli(rows, dict(doc, headers={})).returncode, 2)
        self.assertEqual(self.cli(rows, dict(doc, route='/different')).returncode, 2)

    def test_rejects_missing_response_body_even_if_status_matches(self):
        rows, doc = sample()
        doc['cases'][3]['body'] = {'details': 'synthetic'}
        self.assertEqual(self.cli(rows, doc).returncode, 2)


if __name__ == '__main__':
    unittest.main(verbosity=2)
