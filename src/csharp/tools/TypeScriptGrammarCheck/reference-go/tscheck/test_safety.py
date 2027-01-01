import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import AsyncMock

from safety import candidates, exclusion, reuse_answers, priority, project, reductions, regression_passed, score, selection, reference_result, validate_reference


class CompilerBoundaryTests(unittest.TestCase):
    def test_reductions_keep_native_evidence_separate_from_the_program(self):
        programs = {}
        cases = reductions(programs)
        self.assertTrue(cases)
        self.assertEqual(len(cases), len(programs))
        for case in cases:
            request = json.loads(programs[case['hash']])
            main = case.get('path', 'main.ts')
            self.assertEqual(request, dict(main=case.get('main', main), files=[dict(path=main, text=case['text']), *case.get('files', [])]))
            span = [case['start'], case['end']]
            phase = 'syntax' if case.get('phase') == 'syntax' else 'diagnostics'
            expected = [[main, case['code'], *span]]
            control = dict(case, outcome='rejected', enteredLowering=False, nativeUnderRill='rejected',
                           checkerErrors=expected, beforeProfileErrors=expected,
                           nativeCompileResult={phase: [[main, case['code'], *span]]},
                           diagnostics=[dict(path=main, tsCode=f"TS{case['code']}", start=span[0], end=span[1])])
            self.assertTrue(regression_passed(control))
            mixed = control | dict(outcome='refused')
            self.assertEqual(regression_passed(mixed), phase == 'diagnostics')
            for stage in ('checkerErrors', 'beforeProfileErrors'):
                for missing in (None, [], [[main, case['code'], span[0], span[1] + 1]]):
                    self.assertFalse(regression_passed(mixed | {stage: missing}))
                    self.assertEqual(regression_passed(control | {stage: missing}), phase == 'syntax')
            for failure in (dict(enteredLowering=True), dict(outcome='module'), dict(diagnostics=[]),
                            dict(nativeUnderRill='accepted'), dict(nativeCompileResult=dict(diagnostics=[]))):
                self.assertFalse(regression_passed(control | failure))
                self.assertFalse(regression_passed(mixed | failure))

    def test_replay_cache_requires_identical_executable_inputs_and_reselects_sources(self):
        with TemporaryDirectory() as tmp:
            source, target = Path(tmp) / 'prior', Path(tmp) / 'current'
            (source / 'cache').mkdir(parents=True)
            manifest = dict(sameCompiler=False, pin='pin', reference='ref', binaries={'dll': 'a'},
                            settings='strict', nativeCompiler='pinned')
            (source / 'manifest.json').write_text(json.dumps(manifest))
            for key in ['one', 'two']:
                (source / 'cache' / (key + '.json')).write_text(key)
            for key in ['reference', 'binaries', 'settings', 'nativeCompiler', 'pin']:
                with self.assertRaisesRegex(ValueError, 'Different'):
                    reuse_answers(source, target, manifest | {key: 'changed'}, ['one'])
            reuse_answers(source, target, dict(manifest, sameCompiler=True), ['two', 'three'])
            self.assertEqual([f.name for f in (target / 'cache').iterdir()], ['two.json'])
            self.assertEqual((target / 'cache/two.json').read_text(), 'two')

    def test_only_source_and_entry_file_go_to_compilation(self):
        a = dict(path='/main.ts', text="import './lib';", facts={'symbols': ['untrusted result']})
        b = dict(path='/lib.d.ts', text='export {};')
        captured = dict(files=[a, b], diagnostics=[['/main.ts', 123, 0, 1]], options={'noCheck': True})
        self.assertEqual(project(captured),
                         dict(files=[dict(path='/main.ts', text=a['text']), b], main='/main.ts'))
        self.assertIsNone(project(dict(files=[b]))['main'])

    def test_corpus_includes_recovery_and_reports_non_typescript_exclusions(self):
        with TemporaryDirectory() as directory:
            report = Path(directory)
            (report / 'diagnostic-risk.jsonl').write_text('')
            groups = ['negative', 'clean', 'configuration', 'recovery', 'mixed', 'unavailable']
            (report / 'projects.jsonl').write_text(''.join(json.dumps([g, '', g, 0]) + '\n' for g in groups))
            self.assertCountEqual([r['fixture'] for r in selection(report, 'corpus')], groups[:4])
        self.assertEqual(exclusion(dict(files=[])), 'no-typescript-input')
        ts = [dict(path='f.' + ext) for ext in ['ts', 'tsx', 'mts', 'cts', 'd.ts']]
        self.assertIsNone(exclusion(dict(files=ts)))
        self.assertEqual(exclusion(dict(files=ts + [dict(path='other.js')])), 'mixed-recovery')

    def test_virtual_drives_preserve_contents_order_and_distinct_roots(self):
        files = [dict(path=drive + ':/a.ts', text='let x = 1') for drive in ['C', 'D']]
        self.assertEqual(project(dict(files=files)), dict(main='/D/a.ts', files=[
            dict(path='/C/a.ts', text='let x = 1'), dict(path='/D/a.ts', text='let x = 1')]))
        with self.assertRaisesRegex(ValueError, 'Conflicting virtual paths'):
            project(dict(files=files + [dict(path='/C/a.ts', text='')]))

    def test_order_prioritizes_silent_errors_and_never_counts_unavailable_cases(self):
        partial = dict(group='negative', name='a', fixture='a', silent=False, upstreamOnly=2)
        silent = dict(group='negative', name='b', fixture='b', silent=True, upstreamOnly=1)
        rows = [partial, dict(silent, group='recovery'), dict(group='negative', unmeasured=True),
                dict(silent, upstreamOnly=0), silent, dict(silent, group='mixed')]
        self.assertEqual(candidates(rows, False), [silent])
        self.assertEqual(candidates(rows, True), [silent, partial])

    def test_standing_check_includes_rejections_already_seen_in_analysis(self):
        with TemporaryDirectory() as directory:
            report = Path(directory)
            (report / 'diagnostic-risk.jsonl').write_text('')
            projects = [['a.ts', 'a', 'negative', 0], ['b.ts', 'b', 'clean', 0]]
            (report / 'projects.jsonl').write_text(''.join(json.dumps(row) + '\n' for row in projects))
            self.assertEqual(selection(report, 'all-negative'), [dict(fixture='a.ts', name='a', group='negative')])
            self.assertEqual([r['fixture'] for r in selection(report, 'all-typescript')], ['a.ts', 'b.ts'])
            self.assertEqual(selection(report, 'missed'), [])

    def test_second_native_pass_decides_rejection_without_code_exclusions(self):
        self.assertEqual(reference_result(dict(diagnostics=[], syntax=[])), 'accepted')
        self.assertEqual(reference_result(dict(diagnostics=[], syntax=[],
            libraryDiagnostics=[['/.lib/lib.profile.d.ts', 2430, 0, 2]])), 'accepted')
        self.assertEqual(reference_result(dict(diagnostics=[['/.src/user.d.ts', 2430, 0, 2]], syntax=[])), 'rejected')
        self.assertEqual(reference_result(dict(diagnostics=[['f.ts', 2441, 0, 1]], syntax=[])), 'rejected')
        self.assertEqual(reference_result(dict(diagnostics=[], syntax=[['f.ts', 1005, 1, 2]])), 'rejected')
        self.assertEqual(reference_result(dict(error='timeout')), 'unmeasured')
        self.assertEqual(reference_result(dict(program=[['', 5108, 0, 0]], syntax=[], diagnostics=[])), 'unmeasured')

    def test_module_risk_outranks_lowering_only_when_native_still_rejects(self):
        # Profile §1 rule 4. Every TypeScript error refuses the program.
        module = dict(fixture='a', name='first', hash='same', outcome='module',
                      enteredLowering=True, nativeUnderRill='rejected')
        accepted = dict(module, nativeUnderRill='accepted')
        lowering = dict(module, outcome='internal-error')
        refusal = dict(module, enteredLowering=False, outcome='refused')
        rows = [refusal, accepted, lowering, module]
        self.assertEqual(sorted(rows, key=priority), [module, lowering, refusal, accepted])
        metric = score(rows)
        self.assertEqual(0, metric['target'])
        self.assertEqual(1, metric['nativeRejectedRillProducedModule'])
        self.assertEqual(1, metric['distinctEmittedInputs'])
        self.assertEqual(1, metric['loweringWithoutModule'])
        self.assertEqual(1, metric['emittedWhenNativeAccepts'])
        self.assertEqual(0, score([refusal, lowering, accepted])['nativeRejectedRillProducedModule'])


class LibraryValidationTests(unittest.IsolatedAsyncioTestCase):
    async def test_library_must_be_clean_without_project_declarations(self):
        clean = dict(diagnostics=[], syntax=[], program=[], libraryDiagnostics=[])
        worker = AsyncMock()
        worker.request.side_effect = [
            *[json.dumps(clean)] * 3,
            *[json.dumps(dict(clean, diagnostics=[['/.src/probe.ts', 2322, 6, 7]]))] * 3]
        settings = dict(options={'strict': True}, library={'text': 'declare const named: string;'})
        await validate_reference(worker, settings)
        request = json.loads(worker.request.call_args_list[0].args[0])
        self.assertEqual(request['library'], settings['library'])
        self.assertEqual(request['options'], settings['options'])
        self.assertEqual(request['files'][0]['text'], '')

    async def test_broken_or_unobserved_library_fails_before_any_project_runs(self):
        for extra in ({}, {'libraryDiagnostics': [['/.lib/lib.profile.d.ts', 2430, 0, 5]]}):
            worker = AsyncMock()
            worker.request.return_value = json.dumps(dict(syntax=[], diagnostics=[], program=[], **extra))
            with self.assertRaisesRegex(ValueError, 'Profile library'):
                await validate_reference(worker, {})
            worker.request.assert_awaited_once()
