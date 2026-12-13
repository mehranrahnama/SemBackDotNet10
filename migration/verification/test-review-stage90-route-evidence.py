import runpy
import unittest
from pathlib import Path

ns = runpy.run_path(str(Path(__file__).with_name('review-stage90-route-evidence.py')))
review = ns['review']
PATH = '/api/v1/measureActPlan/page'
ROW = dict(route='measure-page', status=404, origin='application', expected_sha256=None,
           deployed_sha256=None, effective_pathbase='/sem', upstream_path='/sem'+PATH,
           routing_path=PATH, endpoint_metadata='present')


class EvidenceTests(unittest.TestCase):
    def classify(self, **kw):
        return review(ROW | kw)['observations']

    def test_proxy(self):
        self.assertEqual(self.classify(origin='proxy', upstream_path=None, routing_path=None), ['proxy-produced-404'])

    def test_prefix_missing_config(self):
        self.assertIn('prefix-reached-routing-without-pathbase', self.classify(effective_pathbase='', routing_path='/sem'+PATH))

    def test_prefix_configured_but_not_removed(self):
        self.assertIn('configured-prefix-not-removed-before-routing', self.classify(routing_path='/sem'+PATH))

    def test_prefix_stripped_by_proxy_is_not_error(self):
        self.assertEqual(self.classify(upstream_path=PATH), ['matching-template-listed-404-still-unresolved'])

    def test_absent_runtime_metadata(self):
        self.assertIn('method-template-missing-from-deployed-metadata', self.classify(endpoint_metadata='absent'))

    def test_paths_differ(self):
        self.assertIn('observed-path-differs', self.classify(upstream_path='other', routing_path='other'))

    def test_binary_mismatch_is_not_cause(self):
        self.assertEqual(self.classify(expected_sha256='a'*64, deployed_sha256='b'*64, endpoint_metadata=None),
                         ['binary-differs','insufficient-404-evidence'])

    def test_unknown_is_not_missing(self):
        self.assertEqual(self.classify(endpoint_metadata=None), ['insufficient-404-evidence'])

    def test_unknown_origin(self):
        self.assertEqual(self.classify(origin=None), ['404-origin-unknown'])

    def test_cartable_503_is_not_a_404(self):
        row = ROW | dict(route='cartable', status=503, upstream_path=None, routing_path=None, endpoint_metadata=None)
        self.assertEqual(review(row)['observations'], ['not-a-404-observation'])

    def test_reject_unsafe_or_inconsistent_fields(self):
        for overrides in ({'routing_path': PATH+'?x=x'}, {'cookie':'x'}, {'status':True},
                          {'deployed_sha256':'bad'}, {'origin':'proxy'}, {'route':'not-in-inventory'}):
            with self.subTest(overrides=overrides), self.assertRaises(ValueError):
                self.classify(**overrides)

    def test_reject_duplicate_keys(self):
        with self.assertRaises(ValueError):
            ns['unique_object']([('status',404),('status',200)])


if __name__ == '__main__':
    unittest.main(verbosity=2)
