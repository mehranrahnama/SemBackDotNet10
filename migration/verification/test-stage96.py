#!/usr/bin/env python3
import hashlib
import base64
from pathlib import Path
import runpy
import tempfile
import unittest
from zipfile import ZipFile

HERE = Path(__file__).parent
meta = runpy.run_path(str(HERE / 'fetch-stage96-ranges.py'))['metadata']
extract = runpy.run_path(str(HERE / 'extract-stage96-constraints.py'))['constraints']
inventory = runpy.run_path(str(HERE / 'inventory-stage96-nuspec.py'))['inventory']
DIGEST = base64.b64encode(hashlib.sha512(b'abc').digest()).decode()
HEAD = ('HTTP/1.1 200 Connection Established\r\n\r\nHTTP/2 206\r\n'
        f'Content-Range: bytes 0-2/3\r\nETag: test\r\nx-ms-meta-sha512: {DIGEST}\r\n\r\n')


class Ranges(unittest.TestCase):
    def test_final_range_is_clamped(self):
        self.assertEqual(meta(HEAD, 3, 0, 7), (3, 'test', DIGEST))

    def test_rejects_full_response(self):
        with self.assertRaises(ValueError):
            meta(HEAD.replace('HTTP/2 206', 'HTTP/2 200'), 3, 0, 7)

    def test_rejects_wrong_range_or_truncated_body(self):
        for size, start in [(2, 0), (3, 1)]:
            with self.subTest(size=size, start=start), self.assertRaises(ValueError):
                meta(HEAD, size, start, 7)

    def test_rejects_changed_object(self):
        with self.assertRaises(ValueError):
            meta(HEAD, 3, 0, 7, (3, 'other', DIGEST))

    def test_rejects_duplicates_or_incompatible_encoding(self):
        for extra in ['ETag: duplicate', 'Content-Encoding: gzip']:
            with self.subTest(extra=extra), self.assertRaises(ValueError):
                meta(HEAD.rstrip() + '\r\n' + extra, 3, 0, 7)


class Manifests(unittest.TestCase):
    def test_preserves_groups_and_constraints_separately(self):
        text = '''<package xmlns="urn:fake"><metadata><id>Parent</id><version>1.0.0</version>
        <dependencies><dependency id="Missing" version="[1.2.0, 2.0.0)"/>
        <group targetFramework="net8.0"><dependency id="missing" version="3.0.0"/></group>
        </dependencies></metadata></package>'''
        with tempfile.TemporaryDirectory() as tmp:
            feed = Path(tmp)
            with ZipFile(feed / 'parent.nupkg', 'w') as archive:
                archive.writestr('Parent.nuspec', text)
            result = inventory(feed, ['MISSING', 'Absent'])
        self.assertEqual(result['archives_scanned'], 1)
        rows = result['packages']['MISSING']
        self.assertEqual([(r['target_framework'], r['constraint']) for r in rows],
                         [(None, '[1.2.0, 2.0.0)'), ('net8.0', '3.0.0')])
        self.assertEqual(result['packages']['Absent'], [])


class Assets(unittest.TestCase):
    def test_uses_only_missing_diagnostics_and_net10_package_parents(self):
        assets = {'version': 4, 'logs': [{'code': 'NU1101', 'level': 'Error', 'libraryId': 'Missing'},
                  {'code': 'NU1603', 'level': 'Warning', 'libraryId': 'Approximate'}],
                  'targets': {'net10.0': {'A/1': {'type': 'package', 'dependencies': {'missing': '1.0'}},
                                         'B/2': {'type': 'package', 'dependencies': {'Missing': '[1.0, 2.0)'}},
                                         'Project/1': {'type': 'project', 'dependencies': {'Missing': '3.0'}}},
                              'net9.0': {'Irrelevant/1': {'type': 'package', 'dependencies': {'Missing': '4.0'}}}}}
        self.assertEqual(extract(assets)['packages'], [
            {'id': 'Missing', 'requested_by': [{'package': 'A/1', 'constraint_as_reported': '1.0'},
                                               {'package': 'B/2', 'constraint_as_reported': '[1.0, 2.0)'}]}])


if __name__ == '__main__':
    unittest.main(verbosity=2)
