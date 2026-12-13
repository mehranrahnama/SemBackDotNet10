#!/usr/bin/env python3
import importlib.util
from pathlib import Path
import unittest

p = Path(__file__).with_name('audit-stage100-build.py')
spec = importlib.util.spec_from_file_location('audit', p)
a = importlib.util.module_from_spec(spec)
spec.loader.exec_module(a)
W0 = 'a.cs(1,5): warning CS0105: duplicate import\n'
W1 = 'b.csproj : warning NU1603: transitive package approximated\n'
W2 = 'a.cs(3,5): warning CS0105: duplicate import\n'
LOG = W0+W1+W2+'\nBuild succeeded.\n'+W0+W1+W2+'    3 Warning(s)\n    0 Error(s)\n'
INV = {'feed_archives': ['one.1.0.0.nupkg', 'two.2.0.0.nupkg'],
       'app': ['One/1.0.0', 'Two/2.0.1'], 'probe': ['One/1.0.0', 'Two/2.0.0']}


class Audit(unittest.TestCase):
    def test_counts_build_once_and_does_not_dedupe_distinct_diagnostics(self):
        report = a.report(LOG, INV)
        self.assertEqual(report['warnings_by_code'], {'CS0105': 2, 'NU1603': 1})
        self.assertEqual(report['build_warning_count'], 3)

    def test_compares_exact_versions_case_insensitively(self):
        sections = a.report(LOG, INV)['runtime_inventory_comparison']
        self.assertEqual(sections['app']['not_found_in_feed_by_archive_filename'], ['Two/2.0.1'])
        self.assertEqual(sections['probe']['not_found_in_feed_by_archive_filename'], [])

    def test_rejects_disagreement_with_summary(self):
        for bad in (LOG.replace('3 Warning(s)', '6 Warning(s)'), LOG.replace(W2, '', 1),
                    LOG.replace('Build succeeded.', 'Build failed.'), LOG.replace('0 Error(s)', '1 Error(s)')):
            with self.assertRaises(ValueError):
                a.report(bad, INV)

    def test_rejects_duplicate_or_non_archive_names(self):
        for bad in (['one.1.0.0.nupkg']*2, ['path/one.nupkg']):
            with self.assertRaises(ValueError):
                a.report(LOG, dict(INV, feed_archives=bad))


if __name__ == '__main__':
    unittest.main(verbosity=2)
