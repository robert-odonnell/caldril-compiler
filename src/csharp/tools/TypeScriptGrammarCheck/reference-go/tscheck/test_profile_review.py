import csv
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

from profile_review import classify, summarize


def sample(key, *reasons):
    return dict(hash=key, fixture=key + '.ts', name='config', outcome='refused', stage='Check',
                nativeUnderRill='accepted', nativeCompileResult=dict(syntax=[], diagnostics=[]),
                checkerErrors=[], beforeProfileErrors=[], enteredLowering=False,
                diagnostics=[dict(refusal=kind, path='input.ts', start=i, end=i+1, message=reason)
                             for i, (kind, reason) in enumerate(reasons)])


class ReviewTests(unittest.TestCase):
    policy = 'OutOfProfile', 'var'
    feature = 'NotBuiltYet', 'stored parameter'

    def test_require_clean_reference_and_both_before_profile_observations(self):
        row = sample('project', self.policy)
        self.assertEqual(classify(row), 'policy-review')
        for changes in [dict(checkerErrors=None), dict(beforeProfileErrors=None),
                        dict(checkerErrors=[['input.ts', 2304, 0, 1]]), dict(outcome='limit'),
                        dict(outcome='internal-error', enteredLowering=True), dict(nativeUnderRill='unmeasured')]:
            self.assertIsNone(classify(row | changes))
        result = dict(syntax=[], diagnostics=[['input.ts', 2304, 0, 1]])
        self.assertEqual(classify(row | dict(nativeUnderRill='rejected', nativeCompileResult=result)),
                         'masked-native-error')
        self.assertEqual(classify(sample('a', self.feature)), 'implementation')
        self.assertEqual(classify(sample('b', self.policy, self.feature)), 'policy-and-implementation')
        self.assertIsNone(classify(sample('c', self.policy, ('None', 'other'))))

    def test_count_projects_once_per_message_and_prefer_single_reason_examples(self):
        both = sample('a', self.policy, ('OutOfProfile', 'any'))
        one = sample('b', self.policy, self.policy)
        with TemporaryDirectory() as tmp:
            out = Path(tmp)
            self.assertEqual(summarize([both, one, one], out), {'policy-review': 2})
            with (out / 'profile-review.csv').open() as stream:
                first, second = list(csv.DictReader(stream))
            self.assertEqual((first['projects'], first['sole_message'], first['hash']), ('2', '1', 'b'))
            self.assertEqual((second['projects'], second['sole_message']), ('1', '0'))
