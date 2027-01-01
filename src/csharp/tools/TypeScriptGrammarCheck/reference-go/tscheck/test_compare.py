import copy
import io
import unittest
from pathlib import Path
from tempfile import TemporaryDirectory

from collect import inputs, virtual_files
from compare import Report
from convergence import changes


def fixture():
    declaration = ['/.src/a.ts', 0, 18, 250]
    symbol = ['f', [declaration]]
    facts = dict(types=[[3, 4, 80, 'number'], [6, 7, 80, 'string']],
                 symbols=[[3, 4, 80, ['use', []], symbol]],
                 signatures=[[3, 7, 220, declaration, '(x: number): number', ['number']]], errors=[])
    config = dict(files=[dict(path='/.src/b.ts', facts=facts, text='   f(1)', external=True)],
                  syntax=[], diagnostics=[], libs=[], options={}, name='b.ts')
    return dict(fixture='compiler/b.ts', configs=[config])


class StrictComparison(unittest.TestCase):
    def setUp(self):
        self.reference = fixture()
        self.caldril = copy.deepcopy(self.reference)
        self.config = self.caldril['configs'][0]
        self.facts = self.config['files'][0]['facts']

    def compare(self):
        report = Report(io.BytesIO())
        report.compare(self.reference['fixture'], self.reference, self.caldril)
        return report

    def test_no_oracle_answers_cross_the_worker_boundary(self):
        self.assertEqual(set(inputs(self.config)), {'files', 'libs', 'name', 'options'})
        self.assertEqual(set(inputs(self.config)['files'][0]), {'path', 'text', 'external'})
        self.assertEqual(self.compare().exact, {'clean': 1})

    def test_extract_check_order_from_configuration(self):
        self.config['name'] = 'case(checkorder=typesfirst,strict=true).ts'
        self.assertEqual(inputs(self.config)['checkOrder'], 'typesfirst')
        self.config['name'] = 'case(module=esnext,checkorder=isolated).tsx'
        self.assertEqual(inputs(self.config)['checkOrder'], 'isolated')

    def test_isolated_input_order_comes_from_fixture_directives(self):
        text = """// @checkOrder: default, isolated
// @filename: a.ts
import './b';
// @filename: b.ts
export const b = 1;"""
        self.assertEqual(virtual_files(text)['inputOrder'], ['/.src/a.ts', '/.src/b.ts'])
        for source in (text + "\nrequire('./a');", text + '\n/// <reference path="a.ts" />',
                       '// @noImplicitReferences: true\n' + text):
            self.assertEqual(virtual_files(source)['inputOrder'], ['/.src/b.ts', '/.src/a.ts'])
        self.assertNotIn('inputOrder', virtual_files(text.replace('isolated', 'reverse')))

    def test_package_files_and_links_are_inputs_only(self):
        result = virtual_files("""// @currentDirectory: /p
// @filename: lib/package.json
{"types":"./types.d.ts"}
// @filename: helper.mjs
// @link: lib -> node_modules/example
// @filename: lib/types.d.ts
// @symlink: other.d.ts
export const x: string;""")
        self.assertEqual(result['uncheckedJs'], ['/p/helper.mjs'])
        self.assertEqual(result['currentDirectory'], '/p')
        self.assertEqual(result['packages'], {'/p/lib/package.json': '{"types":"./types.d.ts"}'})
        self.assertEqual(result['symlinks'], {'/p/node_modules/example': '/p/lib', '/p/other.d.ts': '/p/lib/types.d.ts'})

    def test_published_types_have_a_distinct_denominator_and_keep_redirects(self):
        self.reference['configs'][0]['redirects'] = {'/.src/link.ts': '/.src/b.ts'}
        self.facts['types'].pop()
        with TemporaryDirectory() as directory:
            path = Path(directory) / 'compiler/b.types'
            path.parent.mkdir()
            path.write_bytes(b'//// [tests/cases/compiler/b.ts] ////\r\n=== b.ts ===\r\n=== link.ts ===')
            report = Report(io.BytesIO(), Path(directory))
            report.compare(self.reference['fixture'], self.reference, self.caldril)
            self.assertEqual(report.baseline_types['clean'], dict(match=2, missing=2))
            self.assertEqual(report.counts['clean']['types'], dict(match=1, missing=1))

    def test_location_and_duplicate_diagnostics(self):
        self.reference['configs'][0]['diagnostics'] = [['a', 2322, 3, 5]] * 2
        self.config['diagnostics'] = [['a', 2322, 3, 5], ['a', 2322, 3, 6]]
        self.assertEqual(self.compare().counts['negative']['diagnostics'],
                         dict(match=1, extra=1, missing=1))

    def test_support_files_and_config_diagnostics_stay_visible(self):
        for program in (self.reference, self.caldril):
            program['configs'][0]['files'][0]['path'] = '/.lib/react.d.ts'
        self.reference['configs'][0]['program'] = [['', 5108, 0, 0]]
        self.facts['types'].pop()
        report = self.compare()
        self.assertEqual(report.libraries['types'], dict(match=1, missing=1))
        self.assertEqual(report.counts['configuration']['types'], report.libraries['types'])
        self.assertEqual(report.program[0][3:], ['', 5108, 0, 0])

    def test_cannot_match_repeated_names_by_text(self):
        a, b = self.facts['types']
        a[3], b[3] = b[3], a[3]
        self.assertEqual(self.compare().counts['clean']['types'], {'different': 2})

    def test_alias_target_is_part_of_identity(self):
        self.facts['symbols'][0][4] = ['f', [['/.src/different.ts', 0, 18, 250]]]
        self.assertEqual(self.compare().categories, {'symbols/alias-target': 1})

    def test_equal_totals_can_hide_regressions_and_changed_answers(self):
        before = {1: 'a', 2: 'b', 3: 'c'}
        after = {2: 'b', 3: 'd', 4: 'a'}
        self.assertEqual(dict(changes(before, after)),
                         {1: 'cleared', 2: 'unchanged', 3: 'changed', 4: 'introduced'})

    def test_same_text_different_overload(self):
        self.facts['signatures'][0][3] = None
        self.assertEqual(self.compare().categories, {'overloads/selected-declaration': 1})

    def test_type_parameter_not_in_parameter_or_result(self):
        self.facts['signatures'][0][5] = ['string']
        self.assertEqual(self.compare().categories, {'signatures/type-arguments': 1})

    def test_probe_failure_and_missing_project_are_never_matches(self):
        self.facts['errors'].append(['type', 3, 4, 80, 'failed'])
        self.assertFalse(self.compare().exact)
        self.caldril['configs'] = []
        self.assertFalse(self.compare().exact)


if __name__ == '__main__':
    unittest.main()
