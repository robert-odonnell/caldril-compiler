import unittest

from isolation_candidates import candidates


def capture(text, declarations, references=()):
    """A small native capture in the same symbol format as facts.go."""
    source = dict(main='/p.ts', files=[dict(path='/p.ts', text=text)])
    symbols = []
    for name, (start, end, kind) in declarations.items():
        a = text.index(name, start, end)
        symbols.append([a, a + len(name), 79, [name, [['/p.ts', start, end, kind]]], None])
    for pos, name in references:
        symbols.append([pos, pos + len(name), 79, [name, [['/p.ts', *declarations[name]]]], None])
    return source, dict(files=[dict(source['files'][0], facts=dict(symbols=symbols))])


class CandidateTests(unittest.TestCase):
    def test_same_line_and_multiple_files_keep_target_and_utf16_positions(self):
        source = dict(main='p.ts', files=[dict(path='dep.ts', text='\ufeff🐦;\r\n'),
                                          dict(path='p.ts', text='\ufeff🐦; bad; extra;\r\n\u2028\u2029')])
        target = ['p.ts', 2304, 4, 7]
        errors = [target, ['p.ts', 2304, 9, 14]]
        trials = list(candidates(source, target, errors))
        self.assertEqual(trials, list(candidates(source, target, errors)))
        self.assertEqual(trials[0], ('statement', 3, dict(main='p.ts', files=[
            dict(path='dep.ts', text='\ufeff   \r\n'),
            dict(path='p.ts', text='\ufeff    bad;       \r\n\u2028\u2029')])))
        for method, count, sample in trials:
            self.assertGreater(count, 0)
            self.assertEqual(sample['files'][1]['text'][1:].encode('utf-16-le')[8:14], 'bad'.encode('utf-16-le'))

    def test_cyclic_references_keep_transitive_definitions_including_variable_keyword(self):
        text = 'type A = B; type B = A; let v: A; use(v); other();'
        source, config = capture(text, {'A': (0, 11, 266), 'B': (11, 23, 266), 'v': (27, 32, 261)},
                                 [(9, 'B'), (21, 'A'), (31, 'A'), (38, 'v')])
        target = ['/p.ts', 2304, 34, 37]
        trials = {m: s['files'][0]['text'].strip() for m, _, s in candidates(source, target, [target], config)}
        self.assertEqual(trials['statement'], 'use(v);')
        self.assertEqual(trials['dependencies'], 'type A = B; type B = A; let v: A; use(v);')

    def test_prune_nested_member_without_dropping_siblings_or_outer_scope(self):
        text = 'interface Foo { x; y; } use();'
        source, config = capture(text, {'Foo': (0, 23, 265), 'x': (15, 18, 172), 'y': (18, 21, 172)})
        target = ['/p.ts', 7008, 16, 17]
        errors = [target, ['/p.ts', 7008, 19, 20]]
        trials = {m: s['files'][0]['text'].strip() for m, _, s in candidates(source, target, errors, config)}
        self.assertEqual(trials['dependencies-pruned'], 'interface Foo { x;    }')

    def test_only_unprotected_indexed_access_is_removed(self):
        text = 'class C { x: C["x"]; }'
        source, config = capture(text, {'C': (0, len(text), 264), 'x': (9, 20, 173)})
        target = ['/p.ts', 2564, 10, 11]
        trials = list(candidates(source, target, [target], config))
        self.assertEqual(trials[0][2]['files'][0]['text'], 'class C { x: C     ; }')
        self.assertFalse(list(candidates(source, ['/p.ts', 1, 16, 17], [], config)))

    def test_no_guesses_for_global_or_out_of_range_targets(self):
        source, config = capture('test', {})
        for target in [['', 2318, 0, 0], ['/p.ts', 2304, 0, 9]]:
            self.assertFalse(list(candidates(source, target, [], config)))
