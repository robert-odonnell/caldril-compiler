from hashlib import sha256
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

from collect import encode, path_at, PIN, save
from inventory import inventory


class InventoryTests(unittest.TestCase):
    def setUp(self):
        temp = TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.native = self.root / 'native'
        self.dest = self.root / 'inventory'
        save(self.native / 'manifest.json', encode(dict(pin=PIN)))
        for name, configs in [('a.ts', ['one', 'two']), ('b.ts', ['one'])]:
            native = [dict(name=config, files=[dict(path=name)], diagnostics=[] if name == 'a.ts' else [[name, 2322, 0, 1]])
                      for config in configs]
            save(path_at(self.native, name), encode(dict(fixture=name, configs=native)))
        save(path_at(self.native, 'c.ts'), encode(dict(fixture='c.ts', error='failed')))
        self.base = self.report('base', [('a.ts', 'one', 'clean', 1), ('a.ts', 'two', 'clean', 1),
                                         ('b.ts', 'one', 'negative', 1)], failed=['c.ts'])

    def report(self, label, projects, failed=(), status=None):
        folder = self.root / label
        fixtures = sorted({row[0] for row in projects}.union(failed))
        reference = sha256()
        for key in fixtures:
            reference.update(sha256(path_at(self.native, key).read_bytes()).digest())
        rows = [[f, n, group, 'types', f, i, i + 1, 1, 0, 'missing', ['number'], None]
                for f, n, group, count in projects for i in range(count)]
        rows += [[f, '', 'unavailable', 'status', '', -1, -1, -1, 0, 'native-fixture', 'failed', None]
                 for f in failed]
        if status is not None:
            rows[0][3:] = ['status', status, -1, -1, -1, 0, 'caldril-file', 'failed', None]
        save(folder / 'projects.jsonl', b''.join(encode(p) + b'\n' for p in projects))
        save(folder / 'differences.jsonl', b''.join(encode(row) + b'\n' for row in rows))
        save(folder / 'failures.txt', ''.join(sorted(sha256(encode(row)).hexdigest() + '\n' for row in rows)).encode())
        save(folder / 'summary.json', encode(dict(pin=PIN, selected=len(fixtures), configurations=len(projects),
                                                 reference=reference.hexdigest(), differences=len(rows), pending=0)))
        return label, folder

    def test_whole_fixture_replacement_retains_other_builds_and_unavailable_cases(self):
        newer = self.report('new', [('a.ts', 'one', 'clean', 0), ('a.ts', 'two', 'clean', 0)])
        result = inventory(self.native, [self.base, newer], self.dest)
        self.assertEqual(result['retainedFixtures'], {'base': 2, 'new': 1})
        self.assertEqual(result['observations'], 2)
        self.assertEqual((self.dest / 'remaining-clean.txt').read_text(), '')
        self.assertEqual([json.loads(row)[:2] for row in (self.dest / 'outstanding.jsonl').read_bytes().splitlines()],
                         [['base', 'b.ts'], ['base', 'c.ts']])

    def test_changes_keep_the_most_recent_provenance(self):
        newer = self.report('new', [('a.ts', 'one', 'clean', 2), ('a.ts', 'two', 'clean', 0)])
        result = inventory(self.native, [self.base, newer], self.dest)
        self.assertEqual(result['observations'], 4)
        self.assertEqual(result['remainingCleanFixtures'], 1)
        self.assertEqual((self.dest / 'remaining-clean.txt').read_text(), 'a.ts\n')

    def test_incomplete_comparison_does_not_erase_old_differences(self):
        save(self.base[1] / 'differences.jsonl', b'')
        with self.assertRaisesRegex(ValueError, 'Incomplete'):
            inventory(self.native, [self.base], self.dest)

    def test_native_drift_invalidates_comparison(self):
        save(path_at(self.native, 'a.ts'), b'changed')
        with self.assertRaisesRegex(ValueError, 'Native captures changed'):
            inventory(self.native, [self.base], self.dest)

    def test_a_self_consistent_subset_cannot_replace_a_fixture(self):
        for other in [[], [('a.ts', 'renamed', 'clean', 0)], [('a.ts', 'two', 'negative', 0)]]:
            with self.subTest(other=other):
                replay = self.report('new', [('a.ts', 'one', 'clean', 0), *other])
                with self.assertRaisesRegex(ValueError, 'Native configuration mismatch'):
                    inventory(self.native, [self.base, replay], self.dest)

    def test_unavailable_record_cannot_replace_a_measured_program(self):
        replay = self.report('new', [], failed=['a.ts'])
        with self.assertRaisesRegex(ValueError, 'Native configuration mismatch'):
            inventory(self.native, [self.base, replay], self.dest)

    def test_a_new_failed_query_cannot_clear_the_previous_differences(self):
        inventory(self.native, [self.base], self.dest)
        prior = (self.dest / 'outstanding.jsonl').read_bytes()
        replay = self.report('new', [('a.ts', 'one', 'clean', 1), ('a.ts', 'two', 'clean', 0)], status='a.ts')
        with self.assertRaisesRegex(ValueError, 'New measurement failure'):
            inventory(self.native, [self.base, replay], self.dest)
        self.assertEqual(prior, (self.dest / 'outstanding.jsonl').read_bytes())

    def test_a_known_failed_query_can_be_repeated_and_then_resolved(self):
        projects = [('a.ts', 'one', 'clean', 1), ('a.ts', 'two', 'clean', 0)]
        first = self.report('first', projects, status='a.ts')
        second = self.report('second', projects, status='a.ts')
        last = self.report('last', [('a.ts', 'one', 'clean', 0), ('a.ts', 'two', 'clean', 0)])
        self.assertEqual(inventory(self.native, [first, second], self.dest)['observations'], 1)
        self.assertEqual(inventory(self.native, [first, second, last], self.dest)['observations'], 0)
        with self.assertRaisesRegex(ValueError, 'New measurement failure'):
            inventory(self.native, [first, last, second], self.dest)

    def test_duplicate_difference_cannot_displace_another_at_equal_count(self):
        replay = self.report('new', [('a.ts', 'one', 'clean', 2), ('a.ts', 'two', 'clean', 0)])
        path = replay[1] / 'differences.jsonl'
        save(path, path.read_bytes().splitlines(keepends=True)[0] * 2)
        with self.assertRaisesRegex(ValueError, 'Difference fingerprints changed'):
            inventory(self.native, [self.base, replay], self.dest)

    def test_native_configuration_failures_are_required_even_with_blank_names(self):
        save(path_at(self.native, 'd.ts'), encode(dict(fixture='d.ts', configs=[dict(name='', error='failed')])))
        report = self.report('base', [('d.ts', '', 'unavailable', 0)])
        with self.assertRaisesRegex(ValueError, 'Missing native failure'):
            inventory(self.native, [report], self.dest)
