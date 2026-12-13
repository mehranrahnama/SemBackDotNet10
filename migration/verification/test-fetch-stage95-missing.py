import pathlib
import runpy
import subprocess
import tempfile
import unittest
from unittest.mock import patch

HERE = pathlib.Path(__file__).resolve().parent
API = runpy.run_path(str(HERE / 'fetch-stage95-missing.py'))


def inputs(constraint, name='Example.Core'):
    return {'packages': [{'id': name, 'requested_by': [{'constraint_as_reported': constraint}]}]}


class FetchTests(unittest.TestCase):
    def test_lower_bounds(self):
        for spec, selected in [('2.0.0', '2.0.0'), ('[3.1.1, 4.0.0)', '3.1.1'),
                               ('1.0.0-beta14', '1.0.0-beta14')]:
            with self.subTest(spec=spec):
                self.assertEqual(API['plan'](inputs(spec))[0]['selected_version'], selected)

    def test_refuses_unhandled_constraints_or_paths(self):
        for data in (inputs('(1.0.0, 2.0.0)'), inputs('1.*'), inputs('1.0.0', '../x')):
            with self.assertRaises(ValueError):
                API['plan'](data)

    def test_real_constraints_all_supported(self):
        import json
        report = json.loads((HERE / 'Stage94.MissingConstraints.json').read_text())
        self.assertEqual(len(API['plan'](report)), 29)

    def test_partial_and_unexpected_identity_are_never_published(self):
        row = API['plan'](inputs('1.0.0'))[0]
        with tempfile.TemporaryDirectory() as scratch:
            feed = pathlib.Path(scratch)

            def response(cmd, **kwargs):
                pathlib.Path(cmd[cmd.index('-o') + 1]).write_bytes(b'stub')
                return subprocess.CompletedProcess(cmd, 28 if 'api.nuget.org' in cmd[-1] else 0, '200 4', '')

            with patch.object(subprocess, 'run', side_effect=response):
                result = API['fetch'](row, feed, lambda p: (('other', '1.0.0'), 'wrong'), 6)
            self.assertEqual(result['state'], 'unavailable')
            self.assertEqual(list(feed.iterdir()), [])

    def test_valid_fallback_is_published(self):
        row = API['plan'](inputs('1.0.0'))[0]
        with tempfile.TemporaryDirectory() as scratch:
            feed = pathlib.Path(scratch)

            def response(cmd, **kwargs):
                pathlib.Path(cmd[cmd.index('-o') + 1]).write_bytes(b'stub')
                return subprocess.CompletedProcess(cmd, 22 if 'api.nuget.org' in cmd[-1] else 0, '200 4', '')

            with patch.object(subprocess, 'run', side_effect=response):
                result = API['fetch'](row, feed, lambda p: (('example.core', '1.0.0'), 'fixture'), 6)
            self.assertEqual(result['source'], 'dotnet-public')
            self.assertTrue((feed / 'example.core.1.0.0.nupkg').is_file())


if __name__ == '__main__':
    unittest.main(verbosity=2)
