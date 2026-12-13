#!/usr/bin/env python3
"""Offline pre-GET regressions using only synthetic IDs and exports."""
import csv
import hashlib
import json
from pathlib import Path
import runpy
import subprocess
import sys
import tempfile
import unittest

HERE = Path(__file__).resolve().parent
SCRIPT = HERE / 'review-stage86-pre-get.py'
TOOL = runpy.run_path(str(SCRIPT))


class PreGet(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.approval = Path(temp.name) / 'approval.json'
        self.export = Path(temp.name) / 'stage72.csv'
        with (HERE / 'stage83-synthetic-preflight.csv').open(encoding='utf-8-sig', newline='') as stream:
            self.rows = list(csv.DictReader(stream))
        self.doc = {'context': dict.fromkeys(TOOL['REQUIRED'], True),
                    'fixture_ids': {r['Scenario']: int(r['FixtureId']) for r in self.rows}}

    def check(self, code, write_approval=True, write_export=True):
        if write_approval:
            self.approval.write_text(json.dumps(self.doc), encoding='utf-8')
        if write_export:
            with self.export.open('w', newline='', encoding='utf-8-sig') as stream:
                writer = csv.DictWriter(stream, self.rows[0].keys())
                writer.writeheader()
                writer.writerows(self.rows)
        run = subprocess.run([sys.executable, str(SCRIPT), str(self.approval), str(self.export)],
                             capture_output=True, text=True, timeout=15)
        self.assertEqual(run.returncode, code, run.stdout or run.stderr)
        result = json.loads(run.stdout)
        if code:
            self.assertIsNone(result['stage72_sha256'])
        return result

    def row(self, scenario):
        return next(r for r in self.rows if r['Scenario'] == scenario)

    def test_unordered_pass_is_human_review_and_binds_exact_csv(self):
        self.rows.reverse()
        out = self.check(0)
        self.assertEqual(out['status'], 'candidate_for_pre_get_human_review')
        self.assertEqual(out['stage72_sha256'], hashlib.sha256(self.export.read_bytes()).hexdigest())

    def test_swapped_distinct_approved_ids_do_not_pass(self):
        a, b = self.row('regular'), self.row('missing')
        a['FixtureId'], b['FixtureId'] = b['FixtureId'], a['FixtureId']
        out = self.check(1)
        self.assertEqual(len(out['issues']), 2)
        self.assertTrue(all('independent approval' in x for x in out['issues']))

    def test_duplicate_observed_id(self):
        self.row('missing')['FixtureId'] = self.row('regular')['FixtureId']
        self.assertTrue(any('duplicate' in x for x in self.check(1)['issues']))

    def test_unconfirmed_metadata_stops_before_export(self):
        self.doc['context'][TOOL['REQUIRED'][-1]] = False
        self.assertIn('not independently confirmed', self.check(1, write_export=False)['issues'][0])

    def test_json_approval_requires_explicit_booleans(self):
        self.doc['context'][TOOL['REQUIRED'][0]] = 'true'
        self.assertEqual(self.check(2)['status'], 'invalid_input')

    def test_approved_ids_require_distinct_int32_not_boolean(self):
        for val in (True, 2**31, self.doc['fixture_ids']['regular']):
            with self.subTest(val=val):
                self.doc['fixture_ids']['missing'] = val
                self.check(2)

    def test_fixture_match_alone_not_enough_if_join_missing(self):
        self.row('regular')['StakeholderExists'] = '0'
        self.assertTrue(any('stakeholder presence' in x for x in self.check(1)['issues']))

    def test_reported_audit_condition_must_match(self):
        self.row('null-version-only')['FixtureMatches'] = '0'
        self.assertIn('null-version-only: FixtureMatches is false', self.check(1)['issues'])

    def test_missing_case_has_no_business_values(self):
        self.row('missing').update(Importance='0', StoredImpact='0')
        self.assertIn('missing: expected NULL business values', self.check(1)['issues'])

    def test_present_case_rejects_null_or_overflow_impact(self):
        for val in ('NULL', '9.223372036854775808e18', '1e999'):
            with self.subTest(val=val):
                self.row('regular')['StoredImpact'] = val
                self.check(1)

    def test_negative_limit_and_fraction_in_range(self):
        self.row('regular')['StoredImpact'] = '-9.223372036854775808e18'
        self.row('null-created-only')['StoredImpact'] = '-1.5'
        self.check(0)

    def test_invalid_csv_does_not_echo_approved_ids_or_values(self):
        self.row('regular')['Importance'] = 'private-canary'
        self.assertNotIn('private-canary', json.dumps(self.check(2)))

    def test_duplicate_scenario_rejected(self):
        self.rows.append(self.rows[0].copy())
        self.check(2)

    def test_extra_or_duplicate_json_keys_rejected(self):
        self.doc['DatabaseName'] = 'secret-canary'
        self.assertNotIn('secret-canary', json.dumps(self.check(2)))
        self.doc.pop('DatabaseName')
        self.approval.write_text('{"context":null,' + json.dumps(self.doc)[1:], encoding='utf-8')
        self.check(2, write_approval=False)


if __name__ == '__main__':
    unittest.main(verbosity=2)
