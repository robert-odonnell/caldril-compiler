import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

from policy_projects import generate


class PolicyProjects(unittest.TestCase):
    def setUp(self):
        work = TemporaryDirectory()
        self.addCleanup(work.cleanup)
        root = Path(work.name)
        self.out = root / 'scratch/inputs.jsonl'
        self.compiler = root / 'compiler'
        self.exercise = self.compiler / 'tests/Caldril.TypeScript.Frontend.Tests/Exercism/sample'
        self.exercise.mkdir(parents=True)
        self.manifest = self.exercise / 'Sample.rproj'
        self.write_manifest(['main.ts', 'a.ts'])
        (self.exercise / 'main.ts').write_bytes(b'\xef\xbb\xbfdriver\r\n')
        (self.exercise / 'a.ts').write_text('current')

    def write_manifest(self, names):
        header = 'module: Sample\nlanguage: typescript\nmain: main.ts\nfiles:\n'
        self.manifest.write_text(header + ''.join(f'  {name}\n' for name in names))

    def test_exercism_variants_preserve_order_bom_and_line_endings(self):
        variant = self.exercise / 'original'
        variant.mkdir()
        for file in (self.manifest, self.exercise / 'main.ts'):
            (variant / file.name).write_bytes(file.read_bytes())
        (variant / 'a.ts').write_text('original')
        (variant / 'expected-diagnostics.txt').write_text('ignored')
        counts = generate(self.compiler, self.out)
        self.assertEqual(counts, {'Exercism': 1, 'Exercism-original': 1})
        rows = [json.loads(line) for line in self.out.read_bytes().splitlines()]
        self.assertEqual(rows, [
            dict(corpus=corpus, id=name, main='main.ts', files=[
                dict(path='main.ts', text='driver\r\n'), dict(path='a.ts', text=text)])
            for corpus, name, text in [('Exercism', 'sample', 'current'),
                                       ('Exercism-original', 'sample/original', 'original')]])

    def test_exercises_are_sorted_and_use_current_sources(self):
        second = self.exercise.parent / 'another'
        second.mkdir()
        for file in (self.manifest, self.exercise / 'main.ts', self.exercise / 'a.ts'):
            (second / file.name).write_bytes(file.read_bytes())
        (second / 'a.ts').write_text('edited')
        counts = generate(self.compiler, self.out)
        self.assertEqual(counts, {'Exercism': 2})
        data = self.out.read_bytes()
        rows = [json.loads(line) for line in data.splitlines()]
        self.assertEqual([row['id'] for row in rows], ['another', 'sample'])
        self.assertEqual([row['files'][1]['text'] for row in rows], ['edited', 'current'])
        generate(self.compiler, self.out)
        self.assertEqual(data, self.out.read_bytes())

    def test_bad_inputs_leave_existing_capture_untouched(self):
        generate(self.compiler, self.out)
        data = self.out.read_bytes()
        for names, problem in [
            ([], 'layout'), (['main.ts', 'absent.ts'], 'mismatch'), (['main.ts'], 'mismatch'),
            (['main.ts', 'main.ts'], 'Duplicate'), (['main.ts', 'MAIN.ts'], 'Duplicate'),
        ]:
            with self.subTest(names=names), self.assertRaisesRegex(ValueError, problem):
                self.write_manifest(names)
                generate(self.compiler, self.out)
            self.assertEqual(data, self.out.read_bytes())

    def test_manifest_cannot_read_outside_the_project(self):
        for name in ('../escape.ts', '/tmp/file.ts', r'C:\file.ts', r'..\file.ts', 'file.json'):
            with self.subTest(name=name), self.assertRaisesRegex(ValueError, 'Unsafe source name'):
                self.write_manifest(['main.ts', name])
                generate(self.compiler, self.out)

    def test_source_symlink_is_refused(self):
        source = self.exercise / 'a.ts'
        source.unlink()
        try:
            source.symlink_to(self.manifest)
        except OSError as error:
            if getattr(error, 'winerror', None) == 1314:
                self.skipTest('Creating a symlink requires Windows Developer Mode or the symlink privilege')
            raise
        with self.assertRaisesRegex(ValueError, 'unsafe project file'):
            generate(self.compiler, self.out)

    def test_original_requires_its_own_valid_manifest(self):
        original = self.exercise / 'original'
        original.mkdir()
        with self.assertRaisesRegex(ValueError, 'one project manifest'):
            generate(self.compiler, self.out)
        (original / self.manifest.name).write_text('invalid')
        with self.assertRaisesRegex(ValueError, 'manifest layout'):
            generate(self.compiler, self.out)
        self.assertFalse(self.out.exists())

    def test_incomplete_or_ambiguous_exercism_manifest(self):
        initial = self.manifest.read_text()
        for mutation, problem in [
            (initial.replace('main: main.ts', 'main: other.ts'), 'Undeclared entry'),
            (initial + '  missing.ts\n', 'mismatch'),
            (initial + '  main.ts\n', 'Duplicate'),
            (initial.replace('  a.ts', '  ../a.ts'), 'Unsafe source name'),
        ]:
            with self.subTest(mutation=mutation), self.assertRaisesRegex(ValueError, problem):
                self.manifest.write_text(mutation)
                generate(self.compiler, self.out)
        (self.exercise / 'second.rproj').write_text(initial)
        with self.assertRaisesRegex(ValueError, 'one project manifest'):
            generate(self.compiler, self.out)

    def test_output_stays_outside_source_checkout(self):
        for folder in (self.compiler, self.exercise):
            with self.subTest(folder=folder), self.assertRaisesRegex(ValueError, 'scratch output'):
                generate(self.compiler, folder / 'inputs.jsonl')
