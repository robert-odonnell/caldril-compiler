import unittest

from isolation_context import candidates
from test_isolation_candidates import capture


class ContextTests(unittest.TestCase):
    def test_sibling_item_in_a_defaulted_parameter_keeps_original_scope(self):
        text = 'function f([x,y]=[]) {}'
        source, config = capture(text, {'f': (0, len(text), 263)})
        target = ['/p.ts', 7031, 12, 13]
        errors = [target, ['/p.ts', 7031, 14, 15]]
        trials = {m: s['files'][0]['text'] for m, _, s in candidates(source, target, errors, config)}
        self.assertEqual(trials['prune-sibling-items'], 'function f([x  ]=[]) {}')
        for sample in trials.values():
            self.assertEqual(sample[12:13], 'x')

    def test_prune_other_diagnostic_lines_within_function(self):
        text = 'function f() {\r\n  a();\r\n  b();\r\n}'
        source, config = capture(text, {'f': (0, len(text), 263)})
        target = ['/p.ts', 2775, 18, 19]
        errors = [target, ['/p.ts', 2775, 26, 27]]
        trials = list(candidates(source, target, errors, config))
        self.assertEqual(trials, list(candidates(source, target, errors[::-1], config)))
        lines = next(s for m, _, s in trials if m == 'prune-sibling-lines')
        self.assertEqual(lines['files'][0]['text'], text.replace('b();', '    '))

    def test_substitution_retains_bom_utf16_token_line_breaks_and_input_order(self):
        before, token = '\ufeff🐦\r\nimport alias = require(', '"🐟"'
        text = before + token + ');\u2028more\u2029'
        source = dict(main='a.ts', files=[dict(path='a.ts', text=text), dict(path='b.ts', text='bad\n')])
        start = len(before[1:].encode('utf-16-le')) // 2
        target = ['a.ts', 2591, start, start + 4]
        sample = next(s for m, _, s in candidates(source, target, [target]) if m == 'context-module')
        self.assertEqual(sample, dict(main='a.ts', files=[
            dict(path='a.ts', text='\ufeff  \r\n' + 'import {} from '.rjust(start - 4) + token + '; \u2028    \u2029'),
            dict(path='b.ts', text='   \n')]))
        self.assertEqual(source['files'][0]['text'], text)

    def test_no_substitution_across_newline_or_beyond_available_space(self):
        for before, after in [('a', ';'), (' ' * 20 + '\na', ';'), (' ' * 20, ''), (' ' * 20, '\n;')]:
            source = dict(main='p.ts', files=[dict(path='p.ts', text=before + '"x"' + after)])
            target = ['p.ts', 2307, len(before), len(before) + 3]
            self.assertFalse(any(m.startswith('context-') for m, _, _ in candidates(source, target, [target])))

    def test_missing_global_empty_and_out_of_bounds_ranges_are_skipped(self):
        source = dict(main='p.ts', files=[dict(path='p.ts', text='bad')])
        for target in [['', 2318, 0, 0], ['q.ts', 1, 0, 1], ['p.ts', 1, 2, 2], ['p.ts', 1, 2, 4]]:
            self.assertFalse(list(candidates(source, target, [])))

    def test_signature_chunks_cross_lines_without_moving_the_token(self):
        original = '\ufeffinterface C {\r\n    ({p: name}): any;\u2028    new ({p: boolean}): any;\u2029}'
        source = dict(main='p.ts', files=[dict(path='p.ts', text=original)])
        target = ['p.ts', 2842, 24, 28]
        trial = next(s for m, _, s in candidates(source, target, [target]) if m == 'context-signature')
        value = trial['files'][0]['text']
        self.assertEqual(value[25:29], 'name')
        self.assertEqual(len(value), len(original))
        self.assertEqual(''.join(value.split()), '\ufefftypeF=({p:name}:any)=>0')
        for i, c in enumerate(original):
            if c in '\r\n\u2028\u2029':
                self.assertEqual(value[i], c)

    def test_async_annotation_is_substituted_and_return_expression_is_preserved(self):
        text = "async function* g(): AsyncIterator<any, { x: 'x' }, any> {\n  return Promise.resolve({ x: 'x' });\n}"
        start = text.index('return')
        source = dict(main='p.ts', files=[dict(path='p.ts', text=text)])
        target = ['p.ts', 2322, start, start + 6]
        sample = next(s for m, _, s in candidates(source, target, [target]) if m == 'context-generator')
        value = sample['files'][0]['text']
        self.assertIn('AsyncGenerator', value)
        self.assertEqual(text[start:], value[start:])

    def test_quantifiers_and_properties_retain_exact_token_and_flags(self):
        for code, token, flags in [(1507, '{2,1}?', 'u'), (1530, r'\P{=foo}', '')]:
            text = 'const x = /abc' + token + 'xyz/' + flags + ';'
            start = text.index(token)
            source = dict(main='p.ts', files=[dict(path='p.ts', text=text)])
            target = ['p.ts', code, start, start + len(token)]
            sample = next(s for m, _, s in candidates(source, target, [target]) if m == 'context-regex-token')
            self.assertEqual(sample['files'][0]['text'].strip(), '/' + token + '/' + flags)
            self.assertEqual(sample['files'][0]['text'].index(token), start)

    def test_binding_default_keeps_variable_and_scope(self):
        text = 'const obj: { x?: number } = { };\nlet x: number;\n// Bad binding\n({ x = undefined } = obj);'
        a = text.index('x =')
        source = dict(main='p.ts', files=[dict(path='p.ts', text=text)])
        target = ['p.ts', 2322, a, a + 1]
        sample = next(s for m, _, s in candidates(source, target, []) if m == 'context-binding-default')
        value = sample['files'][0]['text']
        self.assertTrue(value[a:].startswith('x=undefined}=obj);'))
        self.assertIn('({x:x=', ''.join(value.split()))

    def test_private_constraint_probe_removes_field_initialization_error(self):
        text = 'class A {\n  private key: number;\n}\n\ntype X<T extends A> = [T["key"], 1];'
        a = text.index('T[')
        target = ['p.ts', 4105, a, a + len('T["key"]')]
        source = dict(main='p.ts', files=[dict(path='p.ts', text=text)])
        sample = next(s for m, _, s in candidates(source, target, []) if m == 'context-private-field')
        value = sample['files'][0]['text']
        self.assertIn('private key!:number', value)
        self.assertEqual(value.index('T["key"]'), a)

    def test_removing_one_base_preserves_the_override_and_all_offsets(self):
        text = 'interface Child<T> extends A<T>, B<T> { x: T }'
        source, config = capture(text, {'Child': (0, len(text), 265)})
        target = ['/p.ts', 2430, 10, 15]
        witnesses = [s['files'][0]['text'] for m, _, s in candidates(source, target, [target], config)
                     if m == 'prune-base']
        self.assertEqual(witnesses, [text.replace('A<T>,', '     '), text.replace(', B<T>', '      ')])

    def test_recursive_function_keeps_the_return_and_call_on_one_line(self):
        text = 'function first() {\r\n    return second();\r\n}\r\nfunction second(){return first()}'
        source = dict(main='p.ts', files=[dict(path='p.ts', text=text)])
        target = ['p.ts', 7023, 9, 14]
        sample = next(s for m, _, s in candidates(source, target, []) if m == 'context-recursive-function')
        value = sample['files'][0]['text']
        self.assertEqual(value[9:14], 'first')
        self.assertIn('return +first()', value)
        self.assertNotIn('second', value)

    def test_local_contexts_keep_the_diagnosed_name_and_original_line(self):
        cases = [
            (2454, 'import {Foo} from "./a";\nvar color:Foo;\ncolor.x;', 'color', 'var color:number;color;'),
            (2565, 'class Store {\n    #v: number;\n    constructor() {\n        let v = this.#v;\n        this.#v = 1;\n    }\n}', '#v', 'this.#v;this.#v=0;'),
            (7022, 'var cycle = imported.cycle;', 'cycle', 'var cycle=cycle'),
            (17011, 'class Derived extends Base {\n  constructor() {\n    const value = super.x;\n    super();\n  }\n}', 'super', 'super.x();super()'),
        ]
        for code, text, token, expected in cases:
            with self.subTest(code=code):
                a = text.index('this.#v') + 5 if code == 2565 else text.rindex('color') if code == 2454 else text.index(token)
                target = ['p.ts', code, a, a + len(token)]
                source = dict(main='p.ts', files=[dict(path='p.ts', text=text)])
                sample = next(s for m, _, s in candidates(source, target, []) if m.startswith('context-'))
                value = sample['files'][0]['text']
                self.assertEqual(value[a:a + len(token)], token)
                self.assertEqual([i for i, ch in enumerate(value) if ch == '\n'],
                                 [i for i, ch in enumerate(text) if ch == '\n'])
                self.assertIn(expected.replace(' ', ''), ''.join(value.split()))
