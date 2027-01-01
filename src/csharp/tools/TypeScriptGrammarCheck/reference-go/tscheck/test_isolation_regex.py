import unittest

from isolation_regex import candidates


def utf16(text):
    return text.removeprefix('\ufeff').encode('utf-16-le')


def fixture(pattern, code, needle, width=None, *, kind=13):
    prefix = '\ufeffconst xs = ["🐦", /bad/z,'
    trivia = ' // /not-a-pattern/\r\n /* more / */ '
    leading = prefix + trivia
    text = leading + pattern + ', /bad/z];\u2028\u2029'
    span = [len(utf16(prefix)) // 2, len(utf16(leading + pattern)) // 2, kind, 'RegExp']
    start = (len(utf16(leading)) + utf16(pattern).index(utf16(needle))) // 2
    target = ['p.ts', code, start, start + (len(utf16(needle)) // 2 if width is None else width)]
    source = dict(main='p.ts', files=[dict(path='dep.ts', text='🐦;\r\n'), dict(path='p.ts', text=text)])
    config = dict(files=[source['files'][0], dict(path='/.src/p.ts', text=text, facts=dict(types=[span]))])
    return source, target, [target], config


class RegexIsolationTests(unittest.TestCase):
    def samples(self, *args):
        inputs = fixture(*args)
        source, (_, _, a, b), _, _ = inputs
        original = source['files'][1]['text']
        trials = list(candidates(*inputs))
        self.assertEqual(trials, list(candidates(*inputs)))
        self.assertTrue(trials)
        self.assertEqual(len(trials), len({trial[2]['files'][1]['text'] for trial in trials}))
        by_method = {}
        for method, count, sample in trials:
            self.assertGreater(count, 0)
            self.assertEqual(sample['main'], 'p.ts')
            first, second = sample['files']
            self.assertEqual(first, dict(path='dep.ts', text='   \r\n'))
            self.assertEqual(second['path'], 'p.ts')
            text = second['text']
            self.assertTrue(text.startswith('\ufeff'))
            self.assertEqual(len(utf16(text)), len(utf16(original)))
            self.assertEqual(utf16(text)[a*2:b*2], utf16(original)[a*2:b*2])
            for char in '\r\n\u2028\u2029':
                self.assertEqual(utf16(text).index(utf16(char)), utf16(original).index(utf16(char)))
            self.assertNotIn('/bad/', text)
            if 'substitute' not in method:
                for i in range(0, len(utf16(text)), 2):
                    self.assertIn(utf16(text)[i:i+2], [utf16(original)[i:i+2], utf16(' ')])
            by_method[method] = text[1:].strip()
        return by_method

    def test_flag_and_inline_repairs_keep_astral_target(self):
        flags = self.samples('/foo/𝘨𝘮𝘶', 1499, '𝘮')
        self.assertTrue(flags['regex-substitute-flags'].endswith('/𝘮'))
        modifiers = self.samples('/(?𝘴𝘪-𝘮:foo)/𝘨', 1499, '𝘪')
        self.assertIn('(?𝘪:)', modifiers['regex-substitute-modifier'])
        conflict = self.samples('/foo/visu', 1502, 'u')
        self.assertTrue(conflict['regex-substitute-flags'].endswith('/vu'))

    def test_zero_width_and_reference_contexts(self):
        escapes = self.samples(r'/\q\u\i\c/u', 1125, r'\i', 0)
        self.assertEqual(escapes['regex-escape-prefix'], '/  \\u    /u')
        refs = self.samples(r'/\2()(\12)\9/', 1533, '12')
        self.assertEqual(refs['regex-backreference'], '/  () \\12   /')
        names = self.samples(r'/(?<_🌚>)(?<_\uD800>)/', 1515, r'_\u', 1)
        self.assertEqual(names['regex-substitute-name-pair'].count('(?<_>)'), 2)

    def test_classes_and_properties(self):
        classes = self.samples(r'/[\1\8\01]/u', 1537, r'\8')
        self.assertEqual(classes['regex-class-atom'], r'/[  \8   ]/u')
        names = self.samples(r'/\p{L}\p{Bad}\p{Invalid}/', 1529, 'Bad')
        self.assertIn(r'\p{Bad}', names['regex-substitute-unicode-property'])
        self.assertTrue(names['regex-substitute-unicode-property'].endswith('/u'))
        sets = self.samples('/[a--b--]/v', 1520, ']', 0)
        self.assertIn('[x--]', sets['regex-substitute-set-end'])

    def test_no_lexical_guess_without_native_literal_or_in_leading_trivia(self):
        self.assertFalse(list(candidates(*fixture('/foo/z', 1499, 'z', kind=11))))
        source, target, errors, config = fixture('/foo/z', 1499, 'z')
        self.assertFalse(list(candidates(source, target, errors)))
        start = config['files'][1]['facts']['types'][0][0]
        self.assertFalse(list(candidates(source, ['p.ts', 1499, start, start + 1], errors, config)))
