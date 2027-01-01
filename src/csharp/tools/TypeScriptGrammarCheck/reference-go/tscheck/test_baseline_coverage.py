from collections import Counter
import io
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

from baseline_coverage import audit, compare_section, legacy_copy, legacy_mapping


class BaselineCoverage(unittest.TestCase):
    def test_source_can_resemble_a_record_and_offsets_are_utf16(self):
        line = '> = T extends U ? 1 : 2'
        source = line + '\n𠮷, 𠮷;'
        start = len(line) + 1
        file = dict(text=source, facts=dict(
            types=[[start, start + 2, 79, 'X'], [start + 3, start + 6, 79, 'Y']],
            sites=[[1, start], [1, start + 4]]))
        rows = [line, '𠮷, 𠮷;', '>𠮷 : X', '>𠮷 : Y']
        counts = Counter()
        self.assertIsNone(compare_section('a.ts', rows, file, counts))
        self.assertEqual(counts['matched'], 2)
        rows[2], rows[3] = rows[3], rows[2]
        self.assertEqual(compare_section('a.ts', rows, file, Counter())['reason'], 'row-order')

    def test_redirects_and_missing_alternate_configurations(self):
        with TemporaryDirectory() as work:
            root = Path(work)
            baselines = root / 'tsc/testdata/baselines/reference/compiler'
            native = root / 'native'
            baselines.mkdir(parents=True)
            (native / 'compiler').mkdir(parents=True)
            text = ('//// [tests/cases/compiler/test.ts] ////\r\n\r\n'
                    '=== a.ts ===\r\nx;\r\n>x : X\r\n'
                    '=== b.ts ===\r\nx;\r\n>x : X\r\n')
            for config in ['true', 'false']:
                (baselines / f'test(strict={config}).types').write_bytes(text.encode())
            facts = dict(types=[[0, 1, 79, 'X']], sites=[[0, 0]])
            file = dict(path='/.src/a.ts', text='x;', facts=facts)
            config = dict(name='test(strict=true).ts', files=[file], redirects={'/.src/b.ts': '/.src/a.ts'})
            data = dict(fixture='compiler/test.ts', configs=[config])
            (native / 'compiler/test.ts.json').write_text(json.dumps(data))
            counts = audit(root, native, io.StringIO())
            self.assertEqual(counts['baselines'], 2)
            self.assertEqual(counts['exact'], 1)
            self.assertEqual(counts['uncovered'], 2)
            self.assertEqual(counts['matched'], 2)
            self.assertEqual(counts['replayedRecords'], 1)

    def test_legacy_copy_must_match_whole_source_and_type_rows(self):
        with TemporaryDirectory() as work:
            root = Path(work)
            baselines = root / 'tsc/testdata/baselines/reference/compiler'
            baselines.mkdir(parents=True)
            native = root / 'native'
            (native / 'compiler').mkdir(parents=True)
            legacy = baselines / 'test.types'
            current = baselines / 'test(checkorder=default).types'
            header = b'//// [tests/cases/compiler/test.ts] ////\r\n\r\n=== test.ts ===\r\n'
            x = b'x;\r\n>x : X\r\n'
            y = b'y;\r\n>y : Y\r\n'
            current.write_bytes(header + x + y)
            self.assertIsNone(legacy_mapping(current))
            legacy.write_bytes(current.read_bytes())
            self.assertEqual(legacy_mapping(current), ('identical', [[0, 1]]))
            legacy.write_bytes(header + y)
            self.assertEqual(legacy_mapping(current), ('subset', [[1]]))
            facts = dict(types=[[0, 1, 79, 'X'], [2, 4, 79, 'Y']], sites=[[0, 0], [1, 3]])
            source = dict(path='/.src/test.ts', text='x;\ny;', facts=facts)
            config = dict(name='test(checkorder=default).ts', files=[source])
            data = dict(fixture='compiler/test.ts', configs=[config])
            (native / 'compiler/test.ts.json').write_text(json.dumps(data))
            counts = audit(root, native, io.StringIO())
            self.assertEqual(counts['exact'], 2)
            self.assertEqual(counts['matched'], 3)
            self.assertEqual(counts['legacyRecords'], 1)
            legacy.write_bytes(header + y.replace(b'Y', b'X'))
            with self.assertRaises(ValueError):
                legacy_mapping(current)

    def test_legacy_copy_preserves_other_options(self):
        with TemporaryDirectory() as work:
            root = Path(work)
            before = root / 'foo(strict=true).types'
            before.touch()
            self.assertEqual(legacy_copy(root / 'foo(checkorder=default,strict=true).types'), before)
            self.assertIsNone(legacy_copy(root / 'foo(checkorder=default,strict=false).types'))
            self.assertIsNone(legacy_copy(root / 'foo(checkorder=typesfirst,strict=true).types'))


if __name__ == '__main__':
    unittest.main()
