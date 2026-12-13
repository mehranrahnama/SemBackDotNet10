#!/usr/bin/env python3
"""Synthetic dossier regressions; no host, network, database, or customer data."""
import csv
import json
from pathlib import Path
import runpy
import shutil
import subprocess
import sys
import tempfile
import unittest

HERE = Path(__file__).resolve().parent
SCRIPT = HERE / 'review-stage85-evidence-bundle.py'
GATE = runpy.run_path(str(SCRIPT))
CONFIRMED = GATE['CONFIRMED']
SAMPLE = runpy.run_path(str(HERE / 'test-review-stage82-catalog-pair.py'))['sample']


class Bundle(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.d = Path(tmp.name)
        ctx, rows76, rows79 = SAMPLE()
        self.write('catalog-context.json', ctx)
        for name, rows in [('stage76.csv', rows76), ('stage79.csv', rows79)]:
            with (self.d / name).open('w', newline='', encoding='utf-8-sig') as stream:
                writer = csv.DictWriter(stream, rows[0].keys())
                writer.writeheader()
                writer.writerows(rows)
        for name, source in [('stage72.csv', 'stage83-synthetic-preflight.csv'),
                             ('http.json', 'stage83-synthetic-http.json')]:
            shutil.copyfile(HERE / source, self.d / name)
        self.seal()

    def write(self, name, obj):
        (self.d / name).write_text(json.dumps(obj), encoding='utf-8')

    def read(self, name):
        return json.loads((self.d / name).read_text(encoding='utf-8-sig'))

    def seal(self, confirmed=True):
        self.write('manifest.json', {'schema_version': 1, CONFIRMED: confirmed,
                                     'sha256': GATE['digests'](GATE['load_evidence'](self.d))})

    def cli(self, code, *options):
        run = subprocess.run([sys.executable, str(SCRIPT), str(self.d), *options],
                             capture_output=True, text=True, timeout=15)
        self.assertEqual(run.returncode, code, run.stderr or run.stdout)
        return json.loads(run.stdout)

    def test_positive_is_human_review_only(self):
        out = self.cli(0)
        self.assertEqual(out['status'], 'candidate_for_human_review')
        self.assertEqual(out['stage82'], 'candidate_for_stage72_review')
        self.assertEqual(out['stage83'], 'evidence_consistent_for_human_review')
        self.assertIn('not provenance', out['scope'])

    def test_draft_never_confirms_or_overwrites(self):
        expected = self.read('manifest.json')
        draft = self.cli(0, '--draft')
        self.assertIs(draft[CONFIRMED], False)
        self.assertEqual(draft['sha256'], expected['sha256'])
        self.assertEqual(self.read('manifest.json'), expected)

    def test_false_joint_confirmation_blocks_both(self):
        self.seal(False)
        out = self.cli(1)
        self.assertEqual((out['stage82'], out['stage83']), ('not_run', 'not_run'))

    def test_changed_http_bytes_not_read_as_evidence(self):
        with (self.d / 'http.json').open('ab') as stream:
            stream.write(b' ')
        out = self.cli(1)
        self.assertEqual(out['issues'], ['http.json: SHA-256 mismatch'])
        self.assertEqual((out['stage82'], out['stage83']), ('not_run', 'not_run'))

    def test_stage82_conflict_stops_even_with_invalid_http(self):
        ctx = self.read('catalog-context.json')
        ctx['stage79_collation'] = 'Latin1_General_100_CS_AS'
        self.write('catalog-context.json', ctx)
        (self.d / 'http.json').write_text('bad', encoding='utf-8')
        self.seal()
        out = self.cli(1)
        self.assertEqual((out['stage82'], out['stage83']), ('hold_for_review', 'not_run'))

    def test_invalid_stage82_stops_without_echoing_values(self):
        self.write('catalog-context.json', {'private-canary': 'private-value'})
        self.seal()
        out = self.cli(2)
        self.assertEqual((out['stage82'], out['stage83']), ('invalid_input', 'not_run'))
        self.assertNotIn('private-', json.dumps(out))

    def test_missing_id_500_cannot_pass_even_with_good_catalog(self):
        doc = self.read('http.json')
        missing = next(c for c in doc['cases'] if c['missing_outcome'] is not None)
        missing['http_status'] = 500
        self.write('http.json', doc)
        self.seal()
        out = self.cli(1)
        self.assertEqual((out['stage82'], out['stage83']), ('candidate_for_stage72_review', 'hold_for_review'))

    def test_invalid_stage83_is_not_a_hold_or_pass(self):
        self.write('http.json', {})
        self.seal()
        self.assertEqual(self.cli(2)['stage83'], 'invalid_input')

    def test_manifest_duplicate_key_rejected(self):
        path = self.d / 'manifest.json'
        raw = path.read_text(encoding='utf-8')
        path.write_text('{"schema_version":1,' + raw[1:], encoding='utf-8')
        self.assertEqual(self.cli(2)['status'], 'invalid_input')

    def test_manifest_requires_boolean_and_exact_fixed_filenames(self):
        manifest = self.read('manifest.json')
        self.write('manifest.json', dict(manifest, **{CONFIRMED: 'true'}))
        self.cli(2)
        manifest['sha256']['../http.json'] = manifest['sha256'].pop('http.json')
        self.write('manifest.json', manifest)
        self.cli(2)

    def test_missing_and_symlink_inputs_rejected(self):
        path = self.d / 'http.json'
        path.unlink()
        self.cli(2)
        path.symlink_to(HERE / 'stage83-synthetic-http.json')
        self.cli(2)

    def test_oversized_input_rejected(self):
        (self.d / 'stage76.csv').write_bytes(b'x' * (GATE['LIMIT'] + 1))
        self.cli(2)


if __name__ == '__main__':
    unittest.main(verbosity=2)
