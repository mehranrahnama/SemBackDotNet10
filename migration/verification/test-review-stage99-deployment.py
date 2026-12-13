#!/usr/bin/env python3
import copy
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
import importlib.util

HERE = Path(__file__).resolve().parent
SCRIPT = HERE / 'review-stage99-deployment.py'
spec = importlib.util.spec_from_file_location('stage99', SCRIPT)
m = importlib.util.module_from_spec(spec)
spec.loader.exec_module(m)
BASE = m.baseline(m.FIXED)
PATH = '/api/v1/measureActPlan/page'


def row(**changes):
    return {'route': 'measure-page', 'status': 404, 'origin': 'application', 'method': 'POST',
            'expected_sha256': None, 'deployed_sha256': None, 'effective_pathbase': '/sem',
            'proxy_input_path': '/sem' + PATH, 'upstream_path': PATH, 'routing_path': PATH,
            'endpoint_metadata': 'present'} | changes


class Review(unittest.TestCase):
    def test_template_is_empty(self):
        template = m.load_json(HERE / 'stage99-deployment-template.json')
        self.assertEqual(tuple(r['route'] for r in template), m.ROUTES)
        self.assertTrue(all(all(v is None for k, v in r.items() if k != 'route') and
                            m.review(r, BASE)['state'] == 'awaiting-observation' for r in template))

    def test_local_digest_is_not_expected_release(self):
        out = m.review(row(deployed_sha256=BASE.upper()), BASE)
        self.assertEqual(out['deployed_vs_local_sha256'], 'same')
        self.assertEqual(out['deployed_vs_expected_release_sha256'], 'unknown')

    def test_separate_comparisons(self):
        out = m.review(row(expected_sha256='a'*64, deployed_sha256='a'*64), BASE)
        self.assertEqual(out['deployed_vs_local_sha256'], 'different')
        self.assertEqual(out['deployed_vs_expected_release_sha256'], 'same')
        self.assertNotIn('binary-differs', out['observations'])

    def test_prefix_removed_is_observation_only(self):
        out = m.review(row(), BASE)
        self.assertEqual(out['observations'], ['prefix-removed-before-application-entry',
                                               'matching-template-listed-404-still-unresolved'])

    def test_unstripped_prefix(self):
        for base, flag in (('', 'prefix-reached-routing-without-pathbase'),
                           ('/sem', 'configured-prefix-not-removed-before-routing')):
            self.assertIn(flag, m.review(row(effective_pathbase=base, upstream_path='/sem'+PATH,
                                             routing_path='/sem'+PATH), BASE)['observations'])

    def test_absent_metadata(self):
        self.assertIn('method-template-missing-from-deployed-metadata',
                      m.review(row(endpoint_metadata='absent'), BASE)['observations'])

    def test_wrong_or_unknown_method(self):
        for method, expected in [('GET', 'observed-method-differs-from-target'),
                                 (None, 'observed-method-unknown')]:
            out = m.review(row(method=method, endpoint_metadata='absent'), BASE)
            self.assertEqual(out['state'], expected)
            self.assertNotIn('method-template-missing-from-deployed-metadata', out['observations'])

    def test_proxy_origin_and_contradiction(self):
        out = m.review(row(origin='proxy', upstream_path=None, routing_path=None, method=None), BASE)
        self.assertEqual(out['state'], 'proxy-reported-as-404-origin')
        with self.assertRaises(ValueError):
            m.review(row(origin='proxy'), BASE)

    def test_non_404(self):
        out = m.review(row(route='cartable', status=503, method='GET', proxy_input_path=None,
                           upstream_path=None, routing_path=None), BASE)
        self.assertEqual(out['state'], 'not-a-404-observation')

    def test_unknown_origin(self):
        self.assertEqual(m.review(row(origin=None), BASE)['state'], '404-origin-unknown')

    def test_reject_sensitive_or_out_of_scope_inputs(self):
        for changes in ({'proxy_input_path': PATH+'?secret=x'}, {'upstream_path': 'https://example.test'+PATH},
                        {'token': 'secret'}, {'route': 'role-page'}, {'status': None},
                        {'effective_pathbase': '/outside'}, {'deployed_sha256': 'fake'}):
            with self.subTest(changes=changes), self.assertRaises(ValueError):
                m.review(row(**changes), BASE)

    def test_cli_rejects_duplicate_keys_oversize_without_echo(self):
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp)/'evidence.json'
            for text in ('[{"route":"never-echo","route":"measure-page"}]', 'x'*65537):
                path.write_text(text)
                result = subprocess.run([sys.executable, str(SCRIPT), str(path)], text=True, capture_output=True)
                self.assertEqual(result.returncode, 2)
                self.assertFalse(result.stdout)
                self.assertNotIn('never-echo', result.stderr)

    def test_baseline_rejects_duplicate_local_match(self):
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp)
            digest = 'Stage98.LocalAssembly.sha256'
            mvc = 'Stage98.Mvc.json'
            (path/digest).write_bytes((m.FIXED/digest).read_bytes())
            data = m.load_json(m.FIXED/mvc)
            data[0] = copy.deepcopy(next(r for r in data if r['template'] == PATH.lstrip('/') and 'POST' in r['methods']))
            (path/mvc).write_text(json.dumps(data))
            with self.assertRaises(ValueError):
                m.baseline(path)


if __name__ == '__main__':
    unittest.main(verbosity=2)
