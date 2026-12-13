#!/usr/bin/env python3
"""Stage 88 offline integration tests, with synthetic evidence only."""
import csv
import json
from pathlib import Path
import runpy
import subprocess
import sys
import tempfile
import unittest

HERE = Path(__file__).resolve().parent
SCRIPT = HERE / 'review-stage88-pre-get-handoff.py'
TOOL = runpy.run_path(str(SCRIPT))
S86 = runpy.run_path(str(HERE / 'review-stage86-pre-get.py'))


class Handoff(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.dir = Path(tmp.name)
        self.manifest = self.dir / TOOL['MANIFEST']
        ctx, rows76, rows79 = runpy.run_path(str(HERE / 'test-review-stage82-catalog-pair.py'))['sample']()
        self.ctx = ctx
        self.save('catalog-context.json', ctx)
        for name, rows in [('stage76.csv', rows76), ('stage79.csv', rows79)]:
            with (self.dir / name).open('w', encoding='utf-8', newline='') as stream:
                writer = csv.DictWriter(stream, rows[0].keys())
                writer.writeheader()
                writer.writerows(rows)
        source = HERE / 'stage83-synthetic-preflight.csv'
        with source.open(encoding='utf-8-sig', newline='') as stream:
            ids = {row['Scenario']: int(row['FixtureId']) for row in csv.DictReader(stream)}
        (self.dir / 'stage72.csv').write_bytes(source.read_bytes())
        self.approval = {'context': dict.fromkeys(S86['REQUIRED'], True), 'fixture_ids': ids}
        self.save('fixture-approval.json', self.approval)

    def save(self, name, doc):
        (self.dir / name).write_text(json.dumps(doc), encoding='utf-8')

    def cli(self, code, *args):
        run = subprocess.run([sys.executable, str(SCRIPT), str(self.dir), *args],
                             text=True, capture_output=True, timeout=30)
        self.assertEqual(run.returncode, code, run.stdout or run.stderr)
        return json.loads(run.stdout)

    def draft(self, confirmed=True):
        doc = self.cli(0, '--draft')
        self.assertIs(doc[TOOL['CONFIRMED']], False)
        self.assertEqual(set(doc['sha256']), set(TOOL['FILES']))
        doc[TOOL['CONFIRMED']] = confirmed
        self.save(self.manifest.name, doc)

    def test_complete_is_candidate_only_without_http(self):
        self.draft()
        out = self.cli(0)
        self.assertEqual(out['status'], 'candidate_for_pre_get_human_review')
        self.assertEqual(out['stage82'], 'candidate_for_stage72_review')
        self.assertEqual(out['stage86'], 'candidate_for_pre_get_human_review')
        self.assertFalse((self.dir / 'http.json').exists())

    def test_unconfirmed_chain_skips_missing_preflight(self):
        self.draft(False)
        (self.dir / 'stage72.csv').unlink()
        out = self.cli(1)
        self.assertEqual(out['stage86'], 'not_run')
        self.assertIn('Independent', out['reason'])

    def test_catalog_hold_skips_missing_preflight(self):
        self.ctx['dba_metadata_visibility_confirmed'] = False
        self.save('catalog-context.json', self.ctx)
        self.draft()
        (self.dir / 'fixture-approval.json').unlink()
        out = self.cli(1)
        self.assertEqual(out['stage82'], 'hold_for_review')
        self.assertEqual(out['stage86'], 'not_run')

    def test_catalog_tamper_stops_before_both_checks(self):
        self.draft()
        (self.dir / 'stage76.csv').write_text('changed', encoding='utf-8')
        out = self.cli(1)
        self.assertEqual([out[k] for k in ('stage82', 'stage86')], ['not_run', 'not_run'])

    def test_preflight_tamper_stops_stage86(self):
        self.draft()
        (self.dir / 'stage72.csv').write_text('changed', encoding='utf-8')
        out = self.cli(1)
        self.assertEqual(out['stage86'], 'not_run')
        self.assertIn('Preflight SHA-256', out['reason'])

    def test_fixture_swap_fails_even_with_matching_file_hashes(self):
        ids = self.approval['fixture_ids']
        ids['regular'], ids['missing'] = ids['missing'], ids['regular']
        self.save('fixture-approval.json', self.approval)
        self.draft()
        self.assertEqual(self.cli(1)['stage86'], 'hold_for_review')

    def test_duplicate_manifest_key_fails(self):
        self.draft()
        self.manifest.write_text('{"schema_version": 1, ' + self.manifest.read_text()[1:], encoding='utf-8')
        self.assertEqual(self.cli(2)['stage82'], 'not_run')

    def test_malformed_approval_does_not_echo_contents(self):
        (self.dir / 'fixture-approval.json').write_text('secret-canary', encoding='utf-8')
        self.draft()
        out = self.cli(2)
        self.assertEqual(out['stage86'], 'invalid_input')
        self.assertNotIn('secret-canary', json.dumps(out))

    def test_symlink_evidence_is_rejected(self):
        self.draft()
        path = self.dir / 'stage72.csv'
        moved = path.rename(self.dir / 'moved.csv')
        path.symlink_to(moved)
        self.assertEqual(self.cli(2)['stage86'], 'invalid_input')


if __name__ == '__main__':
    unittest.main()
