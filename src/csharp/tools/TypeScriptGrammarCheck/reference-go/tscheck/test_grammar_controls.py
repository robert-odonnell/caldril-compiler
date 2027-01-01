import json
import unittest

from collect import CONTROLS
from grammar_controls import controls, evaluate


class GrammarControlTests(unittest.TestCase):
    def setUp(self):
        self.row = dict(status='compile', text='break;', code=1105, start=0, end=5, public=True)
        self.site = ['main.ts', 1105, 0, 5]
        self.answer = dict(outcome='rejected', enteredLowering=False, nativeUnderRill='rejected',
                           checkerErrors=[self.site], diagnostics=[dict(path='main.ts', tsCode='TS1105', start=0, end=5)],
                           nativeCompileResult=dict(diagnostics=[self.site], syntax=[], libraryDiagnostics=[]))

    def test_only_program_sources_and_paths_reach_compilation(self):
        source = self.row | dict(path='main.d.ts', files=[dict(path='dep.ts', text='', facts='ignored')])
        rows, data = controls([source, self.row | dict(status='options'), self.row | dict(status='open')])
        self.assertEqual(len(rows), 1)
        self.assertEqual(json.loads(data[rows[0]['hash']]), dict(main='main.d.ts', files=[
            dict(path='main.d.ts', text='break;'), dict(path='dep.ts', text='')]))
        with self.assertRaises(ValueError):
            controls([source | dict(options=dict(module='commonjs'))])
        with self.assertRaises(ValueError):
            controls([])

    def test_unrelated_or_extra_errors_are_not_isolated_proof(self):
        self.assertTrue(evaluate(self.row, self.answer)['isolated'])
        other = ['main.ts', 2304, 0, 5]
        for key in ('diagnostics', 'syntax', 'libraryDiagnostics'):
            old = self.answer['nativeCompileResult']
            result = evaluate(self.row, self.answer | dict(nativeCompileResult=old | {key: old[key] + [other]}))
            self.assertFalse(result['isolated'])
        for errors in (None, [], [other], [['main.ts', 1105, 0, 6]]):
            self.assertFalse(evaluate(self.row, self.answer | dict(checkerErrors=errors))['passed'])

    def test_losing_public_code_or_reaching_lowering_fails_independently(self):
        self.assertTrue(evaluate(self.row, self.answer)['passed'])
        for change in (dict(nativeUnderRill='accepted'), dict(nativeUnderRill='unmeasured'),
                       dict(diagnostics=[]), dict(outcome='module'), dict(enteredLowering=True),
                       dict(outcome='internal-error'), dict(outcome='limit')):
            self.assertFalse(evaluate(self.row, self.answer | change)['passed'])
        self.assertTrue(evaluate(self.row | dict(public=False), self.answer | dict(diagnostics=[]))['passed'])

    def test_syntax_errors_require_pinned_syntax_evidence_and_the_public_span(self):
        row = self.row | dict(phase='syntax')
        self.assertFalse(evaluate(row, self.answer)['passed'])
        answer = self.answer | dict(checkerErrors=None, nativeCompileResult=dict(diagnostics=[], syntax=[self.site]))
        self.assertTrue(evaluate(row, answer)['passed'])
        self.assertFalse(evaluate(row, answer | dict(diagnostics=[]))['passed'])

    def test_embedded_cases_have_a_unique_code_and_nonempty_fixed_programs(self):
        for name in ('grammar', 'regex'):
            cases = json.loads((CONTROLS / f'{name}-coverage.json').read_bytes())
            self.assertEqual(len(cases), len({r['code'] for r in cases}))
            rows, _ = controls(cases)
            for row in rows:
                self.assertTrue(row['text'])
                self.assertTrue(0 <= row['start'] <= row['end'] <= len(row['text'].encode('utf-16-le')) // 2)
