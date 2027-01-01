import json
import unittest

from safety_stages import stage_details, stage_score


A = ['/.src/a.ts', 2322, 5, 6]
B = ['/.src/b.ts', 2304, 15, 19]
REFUSAL = dict(tsCode=None, refusal='OutOfProfile')


def report(error):
    path, code, start, end = error
    return dict(tsCode=f'TS{code}', path=path, start=start, end=end, refusal='None')


def row(key, native, checker, public, outcome='rejected', syntax=None):
    return dict(hash=key, nativeUnderRill='rejected' if native or syntax else 'accepted',
                nativeCompileResult=dict(diagnostics=native, syntax=syntax or [], program=[]),
                outcome=outcome, enteredLowering=outcome == 'module', diagnostics=public,
                checkerErrors=checker)


class SafetyStageTests(unittest.TestCase):
    def test_zeroes_and_distinct_inputs_ignore_fixture_settings(self):
        empty = stage_score([])
        self.assertEqual(0, empty['unsafeModules'])
        self.assertEqual(0, empty['targets']['unsafeModules'])
        self.assertEqual(0, empty['semanticByChecker']['silent']['module'])
        program = row('same', [A], [A], [report(A)])
        copies = [dict(program, fixture='a.ts', fixtureErrors=[B], group='silent'),
                  dict(program, fixture='b.ts', upstreamOnly=[], group='no-omission')]
        score = stage_score(copies)
        self.assertEqual(stage_score([program]), score)
        self.assertEqual(1, score['distinctInputs'])
        self.assertEqual(1, score['semantic']['covered'])
        self.assertEqual(1, score['semanticByChecker']['covered']['typescript'])
        self.assertEqual(score, json.loads(json.dumps(score)))
        with self.assertRaises(ValueError):
            stage_score([program, dict(program, outcome='module')])

    def test_checker_uses_exact_multisets_with_file_code_and_two_offsets(self):
        shifted = [*A[:3], 7]
        wrong_file = [B[0], *A[1:]]
        other_code = [B[0], 2552, *B[2:]]
        observed = [A, shifted, wrong_file, other_code]
        program = row('x', [A, A, A, B], observed, list(map(report, observed)))
        details = stage_details(program)
        self.assertEqual('partial', details['checker'])
        self.assertEqual([A, A, B], details['missing'])
        self.assertEqual(sorted([shifted, wrong_file, other_code]), details['extra'])
        self.assertEqual(1, details['otherLocation'])
        self.assertEqual([], details['omittedFromCompile'])
        score = stage_score([program])
        for key in ('withMissing', 'withExtra', 'otherLocation'):
            self.assertEqual(1, score[key])

    def test_projection_distinguishes_reported_errors_from_possible_notes(self):
        partial = row('some', [A], [A, B], [report(B), REFUSAL], 'refused')
        hidden = row('all', [A], [A], [REFUSAL], 'refused')
        unrelated = row('different', [A], [A], [report(B)])
        self.assertEqual([A], stage_details(partial)['omittedFromCompile'])
        self.assertEqual('typescript', stage_details(partial)['public'])
        self.assertEqual('profileOnly', stage_details(hidden)['public'])
        score = stage_score([partial, hidden, unrelated])
        self.assertEqual(3, score['semantic']['covered'])
        self.assertEqual(0, score['withMissing'])
        self.assertEqual(1, score['projection']['omittedSome'])
        self.assertEqual(2, score['projection']['omittedAll'])
        self.assertEqual(0, score['semanticByChecker']['silent']['profileOnly'])

    def test_public_typescript_code_may_be_unrelated_to_the_missing_diagnostic(self):
        projects = [row('all', [A], [], [report(A), report(B)]),
                    row('some', [A, A], [], [report(A)]),
                    row('unrelated', [A], [], [report(B)]),
                    row('none', [A], [], [REFUSAL], 'refused'),
                    row('unmeasured', [A], [], [report(A)], 'limit')]
        score = stage_score(projects)
        self.assertEqual(3, score['semanticByChecker']['silent']['typescript'])
        self.assertEqual(dict(all=1, some=1, unrelated=1, none=1, unmeasured=1),
                         score['publicCoverageByChecker']['silent'])

    def test_silent_rejections_stopped_by_profile_or_lowered_or_emitted(self):
        refusal = row('refusal', [A], [], [REFUSAL], 'refused')
        mixed = row('mixed', [A], [], [REFUSAL, dict(tsCode=None, refusal='None')], 'refused')
        crash = dict(row('crash', [A], [], [], 'internal-error'), enteredLowering=True)
        emitted = row('module', [A], [], [], 'module')
        score = stage_score([refusal, mixed, crash, emitted])
        self.assertEqual(4, score['native']['semantic'])
        self.assertEqual(4, score['semantic']['silent'])
        self.assertEqual(4, score['withMissing'])
        for key in ('profileOnly', 'profileMixed', 'lowering', 'module'):
            self.assertEqual(1, score['semanticByChecker']['silent'][key])
        self.assertEqual(1, score['profileOnlyRefusal'])
        self.assertEqual(2, score['reachedLowering'])
        self.assertEqual(1, score['unsafeModules'])
        self.assertEqual(1, score['unmeasured'])

    def test_native_acceptance_and_syntax_are_separate_from_semantic_misses(self):
        clean = row('clean', [], [], [], 'module')
        clean['nativeCompileResult']['libraryDiagnostics'] = [A]
        extra = row('extra', [], [B], [report(B)])
        syntax = row('syntax', [A], [], [], 'module', syntax=[B])
        parser = dict(row('parser', [], None, [report(B)], syntax=[B]), stage='Parse')
        self.assertIsNone(stage_details(syntax)['missing'])
        self.assertEqual([B], stage_details(extra)['extra'])
        score = stage_score([clean, extra, syntax, parser])
        self.assertEqual(dict(clean=1, extra=1, unmeasured=0), score['accepted'])
        self.assertEqual(0, score['withMissing'])
        self.assertEqual(1, score['syntax']['module'])
        self.assertEqual(1, score['syntax']['parse'])
        self.assertEqual(1, score['unsafeModules'])
        self.assertEqual(1, score['reachedLowering'])

    def test_raw_errors_block_lowering_independently_of_native_acceptance(self):
        emitted = row('emitted', [], [B], [], 'module')
        crash = dict(row('lowered', [A], [A], [], 'internal-error'), enteredLowering=True)
        score = stage_score([emitted, crash])
        self.assertEqual(2, score['checkerErrorsReachedLowering'])
        self.assertEqual(1, score['checkerErrorsProducedModule'])
        self.assertEqual(0, score['unsafeModules'])
        self.assertEqual(1, score['reachedLowering'])
        self.assertEqual(1, score['accepted']['extra'])

    def test_missing_observation_is_not_a_silent_checker(self):
        old = row('old', [A], None, [], 'module')
        del old['checkerErrors']
        limit = row('limit', [A], None, [], 'limit')
        failed = row('failed', [], [], [], 'module')
        failed.update(nativeUnderRill='unmeasured', nativeCompileResult=dict(error='timeout'))
        program_error = row('program', [], [], [], 'module')
        program_error['nativeCompileResult']['program'] = [B]
        for case in (old, limit, failed, program_error):
            details = stage_details(case)
            self.assertEqual('unmeasured', details['checker'])
            self.assertIsNone(details['missing'])
        score = stage_score([old, limit, failed, program_error])
        self.assertEqual(4, score['unmeasured'])
        self.assertEqual(2, score['semantic']['unmeasured'])
        self.assertEqual(2, score['native']['unmeasured'])
        self.assertEqual(0, score['semantic']['silent'])
        self.assertEqual(1, score['unsafeModules'])

    def test_before_profile_separates_host_diagnostics_and_preserves_multiplicity(self):
        host = dict(row('host', [A], [], [report(A)]), beforeProfileErrors=[A])
        merged = dict(row('merged', [A, B], [A], [REFUSAL], 'refused'), beforeProfileErrors=[A, B])
        duplicate = dict(row('duplicate', [A, A], [A], [report(A)]), beforeProfileErrors=[A])
        old = row('old', [A], [], [report(A)])
        truncated = dict(row('limited', [A], [A], [], 'limit'), beforeProfileErrors=None)
        self.assertEqual([A], stage_details(duplicate)['missingAtBoundary'])
        self.assertIsNone(stage_details(old)['missingAtBoundary'])
        score = stage_score([host, merged, duplicate, old, truncated])
        self.assertEqual(dict(measured=3, unmeasured=2, missingInRaw=3, missingAfterBoth=1, withMissing=1),
                         score['boundary'])
        self.assertEqual(1, score['beforeProfileByChecker']['silent']['all'])
        self.assertEqual(1, score['beforeProfileByChecker']['partial']['all'])
        self.assertEqual(1, score['beforeProfileByChecker']['partial']['some'])

    def test_project_diagnostic_blocks_lowering_even_for_native_acceptance(self):
        program = dict(row('host', [], [], [], 'module'), beforeProfileErrors=[B])
        score = stage_score([program])
        self.assertEqual(1, score['beforeProfileErrorsReachedLowering'])
        self.assertEqual(0, score['checkerErrorsReachedLowering'])
        self.assertEqual(0, score['targets']['beforeProfileErrorsReachedLowering'])
