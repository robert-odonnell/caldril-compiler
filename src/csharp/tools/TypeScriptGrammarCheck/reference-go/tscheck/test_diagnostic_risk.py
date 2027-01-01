import unittest

from diagnostic_risk import complete_diagnostics, diagnostic_risk


class DirectionTests(unittest.TestCase):
    def test_lost_file_does_not_count_as_silent_acceptance(self):
        config = dict(files=[dict(path='a.ts'), dict(path='b.ts')])
        observed = dict(syntax=[], diagnostics=[], files=[dict(path='a.ts')])
        self.assertFalse(complete_diagnostics(config, observed))
        observed['files'].append(dict(path='b.ts', error='failed'))
        self.assertFalse(complete_diagnostics(config, observed))
        del observed['files'][1]['error']
        self.assertTrue(complete_diagnostics(config, observed))

    def test_typescript_error_and_no_rill_error_is_a_safety_candidate(self):
        risk = diagnostic_risk([['a.ts', 2322, 1, 3]], [], [])
        self.assertEqual((1, 0, True), (risk['upstreamOnly'], risk['rillOnly'], risk['silent']))

    def test_valid_program_with_extra_rill_error_is_not_silent(self):
        risk = diagnostic_risk([], [['a.ts', 2339, 4, 5]], [])
        self.assertEqual((0, 1, False), (risk['upstreamOnly'], risk['rillOnly'], risk['silent']))

    def test_different_location_does_not_hide_a_missed_occurrence(self):
        risk = diagnostic_risk([['a.ts', 2322, 1, 3]] * 2, [['a.ts', 2322, 2, 3]], [])
        self.assertEqual((2, 1, 1, 1), (risk['upstreamOnly'], risk['rillOnly'], risk['otherLocation'], risk['unpairedUpstream']))
        self.assertFalse(risk['silent'])

    def test_different_code_or_rill_syntax_failure_is_still_a_rejection(self):
        original = [['a.ts', 2322, 1, 3]]
        risk = diagnostic_risk(original, [['a.ts', 2345, 1, 3]], [])
        self.assertEqual(1, risk['otherCode'])
        self.assertFalse(risk['silent'])
        self.assertFalse(diagnostic_risk(original, [], [['a.ts', 1005, 1, 3]])['silent'])
