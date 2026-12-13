#!/usr/bin/env python3
from pathlib import Path
import runpy
import unittest

plan = runpy.run_path(str(Path(__file__).with_name('plan-stage97-constraints.py')))['plan']


def one(*specs):
    return plan({'packages': [{'id': 'Example', 'requested_by': [
        {'package': f'Parent{i}/1.0.0', 'constraint_as_reported': spec}
        for i, spec in enumerate(specs)]}]})


class Planner(unittest.TestCase):
    def candidate(self, expected, *specs):
        row = one(*specs)
        self.assertFalse(row['blocked'])
        self.assertEqual(row['selected'][0]['candidate_version'], expected)
        self.assertEqual(len(row['selected'][0]['requested_by']), len(specs))

    def test_all_parents_and_numeric_order(self):
        self.candidate('9.0.11', '4.5.0', '9.0.2', '9.0.11')

    def test_exact_and_normalization(self):
        self.candidate('5.0.0', '[5.0.0]', '[5.0.0.0, 6.0)', '4.0.0')

    def test_supported_inclusive_upper_and_fourth_component(self):
        self.candidate('1.0.0.2', '[1.0.0.2, 1.0.0.2]', '1.0.0.1')

    def test_lower_exclusive_can_be_satisfied_by_higher_candidate(self):
        self.candidate('2.0.0', '(1.0, 3.0)', '2.0')

    def test_fails_closed_without_selectable_lower_bound(self):
        for specs in [(), ('(,2.0)',), ('(1.0,2.0)',), ('1.*',), ('1.0.0-preview',)]:
            with self.subTest(specs=specs):
                result = one(*specs)
                self.assertFalse(result['selected'])
                self.assertEqual(len(result['blocked']), 1)

    def test_disjoint_constraints_are_not_approximated(self):
        for specs in [('[5.0.0]', '5.0.1'), ('[1.0, 2.0)', '2.0')]:
            with self.subTest(specs=specs):
                self.assertFalse(one(*specs)['selected'])

    def test_duplicate_package_id_fails(self):
        with self.assertRaises(ValueError):
            plan({'packages': [{'id': 'Example', 'requested_by': []},
                               {'id': 'example', 'requested_by': []}]})


if __name__ == '__main__':
    unittest.main(verbosity=2)
