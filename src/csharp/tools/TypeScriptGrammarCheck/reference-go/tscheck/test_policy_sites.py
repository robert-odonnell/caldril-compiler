import json
import os
from pathlib import Path
import subprocess
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from collect import PIN, encode
from policy_sites import scan


class PolicyOutputTests(unittest.TestCase):
    def test_input_must_not_be_overwritten(self):
        with self.assertRaises(ValueError):
            scan(Path('.'), Path('input'), Path('input'))

    def test_failed_scan_does_not_publish_partial_sites(self):
        with TemporaryDirectory() as tmp:
            src, out = Path(tmp) / 'programs', Path(tmp) / 'sites'
            src.write_bytes(b'{}\n')
            out.write_bytes(b'previous')
            with patch('policy_sites.subprocess.check_output', return_value=PIN.encode()), \
                    patch('policy_sites.subprocess.run', side_effect=subprocess.CalledProcessError(1, 'go')), \
                    self.assertRaises(subprocess.CalledProcessError):
                scan(Path(tmp), src, out)
            self.assertEqual(out.read_bytes(), b'previous')


@unittest.skipUnless(os.environ.get('RILL_TS_UPSTREAM'), 'requires the pinned checkout and Go')
class PolicyAstTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.inputs = {
            'nulls': {'main.ts': '\ufeff/* 🍎 */ a == null; ((null)) /* comment */ != b; '
                                'null == null; (c != (null));'},
            'types': {'/defs.d.ts': 'type T = import("./x").X; type F = typeof import("./x").get;',
                      '/app.tsx': 'const view = <p>{void (x != null)}</p>;'},
            'other': {'main.ts': 'import type { T } from "./x"; type R = void; import("./x"); '
                                 'x === null; null !== x; x == undefined; x != y; x.null == y; '
                                 'x == (null as T); x == "null"; /a == null/; "void 0"; // y == null'},
        }
        with TemporaryDirectory() as tmp:
            src, out = Path(tmp) / 'programs', Path(tmp) / 'sites'
            src.write_bytes(b''.join(encode(dict(hash=key, files=[dict(path=p, text=t) for p, t in files.items()])) + b'\n'
                                     for key, files in cls.inputs.items()))
            scan(Path(os.environ['RILL_TS_UPSTREAM']), src, out)
            cls.rows = [json.loads(line) for line in out.read_bytes().splitlines()]

    def snippets(self, index):
        row = self.rows[index]
        for rule, path, start, end in row['sites']:
            original = self.inputs[row['hash']][path].removeprefix('\ufeff').encode('utf-16-le')
            yield rule, original[2 * start:2 * end].decode('utf-16-le')

    def test_only_literal_null_operands_with_half_open_utf16_ranges(self):
        self.assertEqual(list(self.snippets(0)), [
            ('null-equality', 'a == null'),
            ('null-inequality', '((null)) /* comment */ != b'),
            ('null-equality', 'null == null'),
            ('null-inequality', 'c != (null)'),
        ])

    def test_nested_sites_in_input_file_order(self):
        self.assertEqual(list(self.snippets(1)), [
            ('import-type', 'import("./x").X'),
            ('import-type', 'typeof import("./x").get'),
            ('void-operator', 'void (x != null)'),
            ('null-inequality', 'x != null'),
        ])

    def test_unrelated_syntax_still_produces_one_empty_record(self):
        self.assertEqual([row['hash'] for row in self.rows], list(self.inputs))
        self.assertEqual(self.rows[2], dict(hash='other', sites=[]))


if __name__ == '__main__':
    unittest.main()
