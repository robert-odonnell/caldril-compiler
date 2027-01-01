import csv
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

from families import display_family, family, select, summarize


class FamilyTests(unittest.TestCase):
    def test_replay_keeps_directions_duplicates_and_unavailable_sites(self):
        with TemporaryDirectory() as tmp:
            folder = Path(tmp)
            rows = [['build', f, '', 'negative', 'diagnostics', f, 1, 2, 2322, 0, reason, None, None]
                    for f, reason in [('b.ts', 'missing'), ('a.ts', 'extra'), ('a.ts', 'missing'), ('b.ts', 'missing')]]
            rows.append(['build', 'c.ts', '', 'unavailable', 'status', '', -1, -1, -1, 0, 'native-fixture', 'failed', None])
            totals = dict(observations=5, groups=[['negative', 'diagnostics', 'missing', 'TS2322', 3],
                                                  ['negative', 'diagnostics', 'extra', 'TS2322', 1],
                                                  ['unavailable', 'status', 'native-fixture', '', 1]])
            (folder / 'inventory.json').write_text(json.dumps(totals))
            sites = folder / 'outstanding.jsonl'
            sites.write_text(''.join(json.dumps(row) + '\n' for row in rows))
            self.assertEqual(summarize(folder), 3)
            with (folder / 'families.csv').open() as stream:
                groups = list(csv.DictReader(stream))
            self.assertEqual([g['observations'] for g in groups], ['3', '1', '1'])
            self.assertEqual(groups[0]['example_line'], '1')
            self.assertEqual(select(folder, ('negative', 'diagnostics', 'missing-TS2322')), ['a.ts', 'b.ts'])
            with self.assertRaisesRegex(ValueError, 'No sites'):
                select(folder, ('negative', 'diagnostics', 'missing-TS2323'))
            sites.write_text(sites.read_text().replace('extra', 'missing'))
            with self.assertRaisesRegex(ValueError, 'reconcile'):
                summarize(folder)

    def test_display_is_a_symptom_and_type_arguments_take_priority(self):
        self.assertEqual(display_family("() => 'a'", '() => "a"', 'different'), 'literal-quotes')
        self.assertEqual(display_family('import("a").X', 'import("b").X', 'different'), 'module-path')
        self.assertEqual(display_family('A', 'B', 'union-order'), 'union-order')
        self.assertEqual(display_family('A', 'B', 'number-to-error'), 'number-to-error')
        header = ['build', 'a.ts', '', 'clean', 'signatures', 'a.ts', 0, 1, 1, 0, 'different']
        self.assertEqual(family([*header, ['a', ['T']], ['b', ['K']]]), 'type-arguments')
        self.assertEqual(family([*header, ['a', ['T']], None]), 'different')
