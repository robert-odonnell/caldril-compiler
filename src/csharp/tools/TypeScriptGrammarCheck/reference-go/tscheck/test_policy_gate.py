import unittest

from policy_gate import checks


class PolicyGateTests(unittest.TestCase):
    def example(self, key, errors):
        return dict(hash=key, target=None, outcome='refused', nativeUnderRill='rejected',
                    nativeCompileResult=dict(syntax=[], diagnostics=[['file.ts', 2307, 1, 2]]),
                    diagnostics=[dict(refusal='OutOfProfile')], checkerErrors=errors,
                    beforeProfileErrors=errors, enteredLowering=False)

    def test_repeated_membership_preserves_partial_omissions_and_incomplete_results(self):
        covered = self.example('a', [['file.ts', 2307, 1, 2]])
        partial = self.example('b', [['file.ts', 2307, 3, 4]])
        incomplete = dict(self.example('c', []), outcome='limit', diagnostics=[])
        results, rows = checks([covered, partial, incomplete], dict(x={'a'}, y={'a', 'b'}, z={'b', 'c'}))
        self.assertTrue(results['x']['passed'])
        self.assertFalse(results['y']['passed'])
        self.assertEqual(results['z']['failed'], 2)
        self.assertEqual(results['z']['failures'], {'missing-checker-error': 2, 'incomplete': 1})
        self.assertEqual(len(rows), 3)

    def test_missing_or_unrelated_projects_invalidate_the_gate(self):
        with self.assertRaisesRegex(ValueError, 'exactly'):
            checks([], dict(x={'a'}))
        with self.assertRaisesRegex(ValueError, 'exactly'):
            checks([self.example('x', [])], dict(x={'a'}))
        with self.assertRaisesRegex(ValueError, 'Duplicate'):
            checks([self.example('a', [])] * 2, dict(x={'a'}))

    def test_positive_examples_alone_do_not_prove_safety(self):
        clean = dict(self.example('a', []), nativeUnderRill='accepted',
                     nativeCompileResult=dict(syntax=[], diagnostics=[]))
        status, _ = checks([clean], dict(x={'a'}, y=set()))
        self.assertFalse(status['x']['passed'])
        self.assertFalse(status['y']['passed'])
