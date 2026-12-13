import json
from pathlib import Path
import runpy
import tempfile
import unittest

summarize = runpy.run_path(str(Path(__file__).with_name('report-stage94-restore.py')))['summarize']


class ReportTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.path = Path(temp.name) / 'project.assets.json'
        self.base = {'version': 3, 'targets': {'net10.0': {'Example/1.0.0': {'type': 'package'}}}}

    def result(self, exit_code, **updates):
        self.path.write_text(json.dumps(self.base | updates), encoding='utf-8')
        return summarize(self.path, exit_code)

    def test_timeout_without_assets(self):
        self.assertEqual(summarize(self.path, 124)['status'], 'no-assets')

    def test_assets_do_not_override_failure(self):
        report = self.result(1, logs=[{'level': 'Error', 'code': 'NU1101', 'libraryId': 'Missing.Core'},
                                      {'level': 'Error', 'code': 'NU1102', 'libraryId': 'Old.Core'},
                                      {'level': 'Warning', 'code': 'NU1903', 'libraryId': 'Warn.Core'}])
        self.assertEqual(report['status'], 'restore-not-successful')
        self.assertEqual(report['missing_ids'], ['Missing.Core'])
        self.assertEqual(report['version_issue_ids'], ['Old.Core'])

    def test_exit_success_needs_net10_package_graph(self):
        self.assertEqual(self.result(0, targets={})['status'], 'inconclusive')
        self.assertEqual(self.result(0)['status'], 'resolved-net10.0')

    def test_no_guess_from_unstructured_message(self):
        report = self.result(1, logs=[{'level': 'Error', 'code': 'NU1101', 'message': 'redacted'}])
        self.assertEqual(report['missing_ids'], [])
        self.assertEqual(report['errors'][0], {'code': 'NU1101', 'library_id': None})
        self.assertNotIn('redacted', str(report))

    def test_version_four_reports_approximate_version_warning(self):
        report = self.result(0, version=4, logs=[{'level': 'Warning', 'code': 'NU1603',
                                                  'libraryId': 'Example'}])
        self.assertEqual(report['status'], 'resolved-net10.0')
        self.assertEqual(report['approximation_warning_ids'], ['Example'])

    def test_invalid_assets_version(self):
        with self.assertRaises(ValueError):
            self.result(0, version=1)


if __name__ == '__main__':
    unittest.main(verbosity=2)
