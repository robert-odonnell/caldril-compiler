from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from collect import encode, path_at, save
from presentation import candidate, compare_texts, measure, multiplicities, site, totals


class PresentationTests(unittest.TestCase):
    def setUp(self):
        self.row = ['compiler/a.ts', 'a.ts', 'clean', 'types', 'a.ts', 2, 3, 79, 0,
                    'type-text', ['"x"'], ["'x'"]]

    def test_type_pairs_are_not_prejudged_by_classifier(self):
        row = self.row
        row[9:] = ['spacing', ['"a b"'], ['"ab"']]
        self.assertEqual(candidate(row, set()), (('types', '"a b"', '"ab"'), None))

    def test_missing_rows_and_incomplete_text_are_never_equivalent(self):
        for value in (None, ['error'], [''], ['"\ud800"']):
            row = self.row.copy()
            row[11] = value
            self.assertIsNone(candidate(row, set())[0])

    def test_corresponding_symbol_or_overload_difference_blocks_credit(self):
        other = self.row.copy()
        other[3] = 'symbols'
        self.assertIsNone(candidate(self.row, {site(other)})[0])
        other[8] = 1
        self.assertIsNotNone(candidate(self.row, {site(other)})[0])

    def test_type_arguments_are_part_of_a_signature(self):
        row = self.row
        row[3] = 'signatures'
        row[10:] = [['(): number', ['A']], ['(): number', ['B']]]
        self.assertIsNone(candidate(row, set())[0])

    def test_repeated_baselines_do_not_merge_two_sites_at_one_span(self):
        with TemporaryDirectory() as directory:
            root = Path(directory)
            config = dict(name='a.ts', files=[dict(path='a.ts', facts=dict(types=[
                [2, 3, 79, 'string'], [2, 3, 79, 'number']]))])
            save(path_at(root, 'compiler/a.ts'), encode(dict(configs=[config])))
            counts = {'a.ts': 2}
            legacy = {'a.ts': [('older-variant', [1])]}
            with patch('presentation.Report.baseline_files', return_value=(counts, legacy)):
                weights = dict(multiplicities(root, root, ['compiler/a.ts']))['compiler/a.ts']
            self.assertEqual(weights['a.ts', 'a.ts', 2, 3, 79, 0], 2)
            self.assertEqual(weights['a.ts', 'a.ts', 2, 3, 79, 1], 3)

    def test_extra_and_missing_rows_stay_visible(self):
        counts = dict(match=7, different=3, extra=4, missing=1)
        self.assertEqual(totals(counts, 2), dict(expected=11, exact=7, displayOnly=2,
                         exactOrDisplayOnly=9, unresolved=1, extra=4, missing=1))
        with self.assertRaises(ValueError):
            totals(counts, 4)

    @patch('presentation.subprocess.run')
    def test_worker_response_ignores_unrelated_output(self, run):
        pair = ('types', 'number', '(number)')
        run.return_value.stdout = b'CALDRIL {"equivalent":true,"reason":"same-syntax"}\nPASS\n'
        self.assertEqual(compare_texts(Path('unused'), [pair]),
                         {pair: dict(equivalent=True, reason='same-syntax')})

    @patch('presentation.subprocess.run')
    def test_missing_worker_response_fails_closed(self, run):
        pair = ('types', 'number', '(number)')
        for output in (b'PASS\n', b'CALDRIL {}\n',
                       b'CALDRIL {"equivalent":true,"reason":"different"}\n',
                       b'CALDRIL {"equivalent":"yes","reason":"same-syntax"}\n'):
            run.return_value.stdout = output
            with self.assertRaises(ValueError):
                compare_texts(Path('unused'), [pair])

    def test_published_copies_are_credited_only_if_the_counts_reconcile(self):
        row = self.row
        pair = candidate(row, set())[0]
        counts = dict(match=4, different=2, missing=1)
        summary = dict(reference='ref', selected=1, baselineTypes={'clean': counts},
                       counts={'clean': {'types': dict(match=3, different=1)}})
        weights = {(row[1], *row[4:9]): 2}
        with TemporaryDirectory() as directory, \
                patch('presentation.read_report', return_value=(None, summary, None)), \
                patch('presentation.multiplicities', return_value=[(row[0], weights)]), \
                patch('presentation.compare_texts', return_value={
                    pair: dict(reason='same-syntax', equivalent=True)}):
            root = Path(directory)
            exact = root / 'differences.jsonl'
            data = encode(row) + b'\n'
            save(exact, data)
            result = measure(root, root, root, exact)
            self.assertEqual(result['totals']['published'], totals(counts, 2))
            self.assertEqual(result['totals']['types']['displayOnly'], 1)
            self.assertEqual(exact.read_bytes(), data)
            counts['different'] = 3
            with self.assertRaisesRegex(ValueError, 'Unreconciled'):
                measure(root, root, root, exact)
