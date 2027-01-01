import json
import os
from pathlib import Path
import unittest

from safety_unavailable import failed, failures, parse_units, recover


class UnavailableInputTests(unittest.TestCase):
    def test_fixture_failures_and_configuration_failures_keep_separate_denominators(self):
        self.assertEqual(failures(dict(configs=[dict(name='ok')])), [])
        self.assertEqual(failures(dict(error='timeout')),
                         [dict(kind='native-fixture', name='', error='timeout')])
        capture = dict(configs=[dict(name='one', error='unsupported'), dict(name='ok'),
                                dict(name='two', error='unsupported')])
        missing = {'case.ts': failures(capture)}
        self.assertEqual([r['name'] for r in missing['case.ts']], ['one', 'two'])
        units = [dict(fixture='case.ts', links={}, files=[dict(path='a.ts', text='const a = 1;')])]
        programs, targets, excluded = recover(units, missing)
        self.assertFalse(excluded)
        self.assertEqual(len(programs), 1)
        self.assertEqual(targets[0]['unavailable'], missing['case.ts'])
        # Options and original failure details never enter either compiler.
        self.assertEqual(json.loads(programs[targets[0]['hash']]),
                         dict(files=units[0]['files'], main='a.ts'))

    def test_virtual_paths_preserve_root_order_and_last_write_without_applying_metadata(self):
        files = [dict(path='/a.mts', text='old'), dict(path='/package.json', text='{}'),
                 dict(path='/b.cts', text=''), dict(path='/tsconfig.json', text='invalid'),
                 dict(path='/a.mts', text='new'), dict(path='/c.d.mts', text='declare const x: number;')]
        units = [dict(fixture='case.ts', links={}, files=files)]
        programs, targets, excluded = recover(units, {'case.ts': []})
        self.assertFalse(excluded)
        self.assertEqual(targets[0]['metadata'], ['/package.json', '/tsconfig.json'])
        self.assertEqual(targets[0]['overwritten'], ['/a.mts'])
        self.assertEqual(json.loads(programs[targets[0]['hash']]),
                         dict(main='/b.cts', files=[files[4], files[2], files[5]]))

    def test_no_silent_partial_projects(self):
        for path in ('/b.js', '/data.json'):
            files = [dict(path='/a.ts', text='export {}'), dict(path=path, text='{}')]
            records = [dict(fixture='a.ts', links={}, files=files)]
            programs, targets, excluded = recover(records, {'a.ts': []})
            self.assertFalse(programs or targets)
            self.assertEqual(excluded[0]['other'], [path])

    def test_failure_policy_distinguishes_resource_limits_and_independent_rejections(self):
        row = dict(nativeUnderRill='accepted', outcome='limit')
        self.assertFalse(failed(row, False))
        self.assertTrue(failed(row, True))
        for change in (dict(nativeUnderRill='unmeasured'), dict(outcome='worker-failure'),
                       dict(outcome='module', nativeUnderRill='rejected'),
                       dict(outcome='refused', enteredLowering=True, nativeUnderRill='rejected'),
                       dict(outcome='module', checkerErrors=[['a.ts', 2322, 8, 9]])):
            self.assertTrue(failed(row | change, False))

    @unittest.skipUnless(os.environ.get('RILL_TS_UPSTREAM'), 'requires the pinned checkout and Go')
    def test_pinned_parser_extracts_raw_virtual_units_before_option_validation(self):
        records = parse_units(Path(os.environ['RILL_TS_UPSTREAM']),
                              ['compiler/noImplicitUseStrict_commonjs.ts',
                               'compiler/noCrashWithVerbatimModuleSyntaxAndImportsNotUsedAsValues.ts'])
        self.assertEqual(records[0]['files'][0]['path'], '/.src/noImplicitUseStrict_commonjs.ts')
        self.assertEqual([f['path'] for f in records[1]['files']], ['/.src/file.ts', '/.src/index.ts'])
        for record in records:
            for file in record['files']:
                self.assertNotIn('// @', file['text'])


if __name__ == '__main__':
    unittest.main()
