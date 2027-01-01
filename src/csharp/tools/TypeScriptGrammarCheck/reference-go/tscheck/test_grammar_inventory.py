import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

from grammar_inventory import (classify, companions, controls_at, cs_inventory, native_result,
                               sample, unverified, upstream_inventory, xunit_results)


class GrammarInventoryTests(unittest.TestCase):
    def setUp(self):
        directory = TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        self.root = Path(directory.name)
        self.case = dict(code=1005, test='Checking/NativeSafetyTests.Grammar.cs',
                         method='GrammarErrorsBlockCompilation', text='class C {}', status='compile',
                         start=9, end=10)
        self.controls = {('grammar', 1005): self.case}

    def write(self, path, text):
        file = self.root / path
        file.parent.mkdir(parents=True, exist_ok=True)
        file.write_text(text)
        return file

    def test_sites_include_callbacks_and_message_arguments(self):
        self.write('diagnostics/diagnostics_generated.go', ''.join(
            f'var {key} = &Message{{code: {num}, category: CategoryError}}\n'
            for num, key in enumerate('Direct Indirect Also Related Extra'.split(), 1005)))
        self.write('checker/grammarchecks.go', '''package checker
func (c *Checker) helper() {
    x := c.error(node, diagnostics.Direct)
    x.AddRelatedInfo(createDiagnosticForNode(node, diagnostics.Related))
    // diagnostics.Extra
    s := "diagnostics.Extra"
}
''')
        self.write('checker/checker.go', '''package checker
func (c *Checker) other() {
    c.error(node, diagnostics.Extra)
    message := core.IfElse(b,
        diagnostics.Indirect,
        diagnostics.Also)
    c.checkGrammarModuleElementContext(node, message)
    c.grammarErrorOnNode(node, diagnostics.Direct)
}
''')
        self.write('ast/ast.go', '''package ast
func (n *Node) GetResolutionModeOverride() {
    grammarErrorOnNode(n, diagnostics.Direct)
}
''')
        self.write('scanner/scanner.go', '''package scanner
func (s *Scanner) scanEscapeSequence() {
    s.error(diagnostics.Direct)
}
func (s *Scanner) scanString() {
    s.error(diagnostics.Extra)
}
''')
        inventory = upstream_inventory(self.root)
        self.assertEqual({('grammar', n) for n in range(1005, 1009)} | {('regex', 1005)}, set(inventory))
        self.assertEqual(3, len(inventory['grammar', 1005]['sites']))
        self.assertEqual('related', inventory['grammar', 1008]['role'])

    def test_do_not_credit_dead_definitions_unicode_tables_or_assertion_text(self):
        self.write('front/UnicodeCase.generated.cs', '1200, 1201, 1202')
        self.write('front/Declarations.cs', '''public static readonly Diagnostic Unused = new(1203, "unused");
public static readonly Diagnostic Used =
    new(1204, "used");
Error(arg, Diagnostic.Used);
Error(arg, new Diagnostic(1205, "inline"));
''')
        self.write('tests/Reference.cs', 'Assert.DoesNotContain("TS1206", names);')
        uses, literals, mentions = cs_inventory(self.root / 'front', self.root / 'tests')
        self.assertEqual({1204, 1205}, set(uses))
        self.assertEqual({1203, 1204, 1205}, set(literals))
        self.assertEqual({1206}, set(mentions))

    def test_xunit_code_is_first_argument_on_correct_method_and_binary(self):
        payload = json.dumps([self.case])
        self.write('grammar-coverage.json', payload)
        binary = self.write('tests.dll', 'prefix' + payload + 'suffix')
        xml = self.write('tests.xml', f'''<assemblies><assembly name="{binary}">
<test type="Caldril.TypeScript.Frontend.Tests.Checking.NativeSafetyTests" method="Other"
  name="Other(code: 1005, text: 0)" result="Pass" />
<test type="Caldril.TypeScript.Frontend.Tests.Checking.NativeSafetyTests" method="GrammarErrorsBlockCompilation"
  name="GrammarErrorsBlockCompilation(text: code: 1005, code: 1006)" result="Pass" />
<test type="Caldril.TypeScript.Frontend.Tests.Checking.NativeSafetyTests" method="GrammarErrorsBlockCompilation"
  name="GrammarErrorsBlockCompilation(code: 1005, text: 0)" result="Fail" />
</assembly></assemblies>''')
        self.assertEqual(['Fail'], list(xunit_results([xml], self.controls, binary, self.root).values()))
        with self.assertRaisesRegex(ValueError, 'Multiple'):
            xunit_results([xml, xml], self.controls, binary, self.root)
        binary.write_bytes(b'old')
        with self.assertRaisesRegex(ValueError, 'Embedded'):
            xunit_results([xml], self.controls, binary, self.root)

    def test_disallow_duplicate_unknown_or_option_changed_compile_cases(self):
        self.write('regex-coverage.json', '[]')
        for rows in [[self.case, self.case], [dict(self.case, code=1234)],
                     [dict(self.case, options={'target': 'ES5'})]]:
            self.write('grammar-coverage.json', json.dumps(rows))
            with self.assertRaises(ValueError):
                controls_at(self.root, self.controls)

    def test_native_confirmation_needs_code_path_and_span(self):
        answer = dict(diagnostics=[['main.ts', 1005, 9, 10]], syntax=[], program=[], libraryDiagnostics=[])
        self.assertEqual('isolated', native_result(self.case, answer))
        more = dict(answer, diagnostics=answer['diagnostics'] * 2)
        self.assertEqual('multiple', native_result(self.case, more))
        self.assertEqual('TS1005', companions(self.case, dict(result='multiple', nativeCompileResult=more)))
        self.assertEqual(answer['diagnostics'] * 2, more['diagnostics'])
        for case in [dict(self.case, start=8), dict(self.case, path='other.ts'), dict(self.case, code=1006)]:
            self.assertEqual('mismatch', native_result(case, answer))
        self.assertEqual('other-primary', native_result(dict(self.case, code=1006, expectedCode=1005), answer))
        self.assertEqual('unmeasured', native_result(self.case, dict(answer, error='timeout')))
        self.assertEqual('unmeasured', native_result(self.case, dict(answer, libraryDiagnostics=[['lib.ts', 1, 2, 3]])))

    def test_regression_cannot_disappear_by_omitting_a_case_or_changing_its_phase(self):
        self.assertTrue(unverified(dict(role='error', control=''), True))
        row = dict(role='error', control='compile', native='isolated', xunit='Pass')
        self.assertFalse(unverified(row, True))
        self.assertTrue(unverified(dict(row, xunit='Absent'), True))
        self.assertTrue(unverified(dict(row, native='wrong-phase'), True))
        answer = dict(syntax=[['main.ts', 1005, 9, 10]], diagnostics=[], program=[], libraryDiagnostics=[])
        self.assertEqual('wrong-phase', native_result(self.case, answer))
        self.assertEqual('isolated', native_result(dict(self.case, phase='syntax'), answer))

    def test_option_only_control_must_stay_separate(self):
        settings = dict(options={'target': 'ES2026', 'strict': True}, library={'path': 'lib.d.ts'})
        case = dict(self.case, options={'target': 'ES5'}, status='options')
        self.assertEqual({'target': 'ES5', 'strict': True}, sample(case, settings)['options'])
        self.assertEqual('ES2026', settings['options']['target'])
        self.assertEqual('options', classify({'role': 'error'}, case, 'Pass', 'isolated'))
        self.assertEqual('test-absent', classify({'role': 'error'}, case, 'Absent', 'isolated'))
        self.assertEqual('native-absent', classify({'role': 'error'}, case, 'Pass', 'absent'))
        self.assertEqual('related', classify({'role': 'related'}, case, 'Pass', 'isolated'))


if __name__ == '__main__':
    unittest.main()
