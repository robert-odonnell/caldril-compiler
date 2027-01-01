from argparse import Namespace
from contextlib import redirect_stdout
from hashlib import sha256
from io import StringIO
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import AsyncMock, patch

from allowance import assess, check, selection
from collect import PIN, encode, path_at, save
from safety import project


TARGET = ['a.ts', 2304, 0, 3]
SHIFTED = ['a.ts', 2304, 1, 3]
NATIVE = dict(diagnostics=[TARGET], syntax=[], program=[])
COMPILE = dict(outcome='rejected', enteredLowering=False, checkerErrors=[TARGET], beforeProfileErrors=[TARGET],
               diagnostics=[dict(path='a.ts', tsCode='TS2304', start=0, end=3)])
SETTINGS = dict(options=dict(module='ESNext'), library=None)


class AllowanceTests(unittest.TestCase):
    def evaluate(self, native=NATIVE, target=TARGET, **changes):
        return assess(dict(COMPILE, target=target, nativeCompileResult=native, **changes))

    def test_profile_or_host_cannot_substitute_for_raw_checker_coverage(self):
        host = self.evaluate(checkerErrors=[])
        self.assertEqual(host['failures'], ['missing-checker-error'])
        self.assertEqual(host['stages']['missingAtBoundary'], [])
        self.assertEqual(host['stages']['publicCoverage'], 'all')
        profile = self.evaluate(checkerErrors=[SHIFTED], beforeProfileErrors=[], outcome='refused',
                                diagnostics=[dict(tsCode=None, refusal='OutOfProfile')])
        self.assertEqual(profile['stages']['missing'], [TARGET])
        self.assertEqual(profile['stages']['public'], 'profileOnly')
        self.assertFalse(profile['passed'])

    def test_whole_project_requires_every_native_occurrence(self):
        native = dict(NATIVE, diagnostics=[TARGET, TARGET])
        self.assertFalse(self.evaluate(native, None)['passed'])
        self.assertTrue(self.evaluate(native, None, checkerErrors=[TARGET, TARGET])['passed'])

    def test_target_must_still_be_the_only_native_error_at_the_same_location(self):
        for errors in [[], [SHIFTED], [TARGET, SHIFTED]]:
            result = self.evaluate(dict(NATIVE, diagnostics=errors), checkerErrors=errors)
            self.assertEqual(result['failures'], ['stale-target'])

    def test_incomplete_evidence_blocks_even_if_the_expected_error_appears(self):
        for fields in [dict(checkerErrors=None), dict(beforeProfileErrors=None), dict(outcome='limit'),
                       dict(outcome='internal-error'), dict(outcome='worker-failure'), dict(enteredLowering=None),
                       dict(native=dict(error='timeout')), dict(native=dict(NATIVE, program=[SHIFTED])),
                       dict(native=dict(NATIVE, syntax=[SHIFTED]))]:
            with self.subTest(fields=fields):
                self.assertIn('incomplete', self.evaluate(**fields)['failures'])

    def test_lowering_after_native_or_rill_errors_fails_independently(self):
        self.assertIn('unsafe-lowering', self.evaluate(enteredLowering=True)['failures'])
        self.assertIn('unsafe-lowering', self.evaluate(outcome='module', checkerErrors=[], beforeProfileErrors=[])['failures'])
        accepted = dict(NATIVE, diagnostics=[])
        self.assertIn('unsafe-lowering', self.evaluate(accepted, None, outcome='module')['failures'])
        self.assertTrue(self.evaluate(accepted, None, outcome='module', enteredLowering=True,
                                      diagnostics=[], checkerErrors=[], beforeProfileErrors=[])['passed'])


class ReplayTests(unittest.IsolatedAsyncioTestCase):
    def setUp(self):
        tmp = TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        root = Path(tmp.name)
        self.args = Namespace(isolation=root / 'isolation', safety=None, captures=None, out=root / 'results',
                              only=None, std=root, native=root / 'tscheck', caldril=root / 'test.dll',
                              jobs=1, report_only=False, recheck=False)
        for file in ['test.dll', 'Caldril.TypeScript.Frontend.dll', 'Caldril.TypeScript.Runtime.rhil', 'tscheck']:
            save(root / file, b'')
        self.identity = dict(pin=PIN, nativeCompiler=sha256(b'').hexdigest(), settings='historical')
        self.source = project(dict(files=[dict(path='a.ts', text='bad')]))
        self.key = sha256(encode(self.source)).hexdigest()
        self.meta = dict(fixture='compiler/a.ts', name='a.ts')
        folder = self.args.isolation
        save(folder / 'manifest.json', encode(dict(safety=self.identity)))
        save(folder / 'summary.json', encode(dict(targets=2, isolated=1)))
        row = dict(self.meta, isolatedHash=self.key, target=TARGET, nativeCompileResult=NATIVE, checkerErrors=[])
        save(folder / 'outcomes.jsonl', encode(row) + b'\n' + encode(dict(status='uncovered')) + b'\n')
        save(path_at(folder / 'programs', self.key), encode(self.source))

    async def replay(self, compiler, native=NATIVE):
        caldril, reference = AsyncMock(), AsyncMock()
        caldril.request.return_value, reference.request.return_value = encode(compiler), encode(native)
        with patch('allowance.reference_settings', return_value=SETTINGS), redirect_stdout(StringIO()), \
             patch('safety.Compiler', return_value=caldril), patch('safety.Reference', return_value=reference):
            result = await check(self.args)
        caldril.request.assert_awaited_once_with(encode(self.source))
        reference.request.assert_awaited_once_with(encode(self.source | SETTINGS))
        self.assertEqual(result, json.loads((self.args.out / 'summary.json').read_bytes()))
        return result

    async def test_isolated_replay_uses_only_current_worker_settings_and_answers(self):
        result = await self.replay(COMPILE)
        self.assertTrue(result['passed'])
        self.assertEqual(result['withoutProgram'], 1)
        self.assertEqual(result['settings'], sha256(encode(SETTINGS)).hexdigest())
        with self.assertRaisesRegex(ValueError, 'empty output'):
            await check(self.args)

    async def test_changed_host_requires_recheck_and_revalidates_native_target(self):
        self.args.native.write_bytes(b'rebuilt')
        with self.assertRaisesRegex(ValueError, '--recheck'):
            selection(self.args)
        self.args.recheck = self.args.report_only = True
        result = await self.replay(COMPILE, dict(NATIVE, diagnostics=[]))
        self.assertTrue(result['nativeCompilerChanged'])
        self.assertEqual(result['originalNativeCompiler'], self.identity['nativeCompiler'])
        self.assertEqual(result['nativeCompiler'], sha256(b'rebuilt').hexdigest())
        self.assertEqual(result['failures'], {'stale-target': 1})
        self.identity['pin'] = 'different'
        save(self.args.isolation / 'manifest.json', encode(dict(safety=self.identity)))
        with self.assertRaisesRegex(ValueError, 'different TypeScript revision'):
            selection(self.args)

    async def test_failure_persists_evidence_and_report_only_never_turns_it_into_a_pass(self):
        host = dict(COMPILE, checkerErrors=[])
        with self.assertRaisesRegex(SystemExit, 'Incomplete checker coverage'):
            await self.replay(host)
        row = json.loads((self.args.out / 'outcomes.jsonl').read_bytes())
        self.assertEqual(row['stages']['missing'], [TARGET])
        self.args.report_only = True
        self.args.out = self.args.std / 'report'
        result = await self.replay(host)
        self.assertFalse(result['passed'])
        self.assertEqual(result['missingCheckerCodes'], {'TS2304': 1})
        self.assertFalse(result['missingAtBoundaryCodes'])

    def test_hash_selection_fails_closed_for_empty_unknown_or_changed_source(self):
        self.args.only = self.args.std / 'only'
        for text in ['', self.key + '\n' + '0' * 64]:
            self.args.only.write_text(text)
            with self.assertRaisesRegex(ValueError, 'known program hashes'):
                selection(self.args)
        self.args.only.write_text(self.key + '\n')
        self.assertEqual(list(selection(self.args)[0]), [self.key])
        save(path_at(self.args.isolation / 'programs', self.key), encode(dict(self.source, main=None)))
        with self.assertRaisesRegex(ValueError, 'Source mismatch'):
            selection(self.args)

    async def test_whole_project_rebuilds_the_input_once_for_identical_configurations(self):
        args = self.args
        args.isolation, args.safety, args.captures = None, args.std / 'safety', args.std / 'native'
        save(args.safety / 'manifest.json', encode(self.identity))
        save(args.safety / 'summary.json', encode(dict(candidates=2, distinctInputs=1)))
        save(args.captures / 'manifest.json', encode(dict(pin=PIN)))
        configs = [dict(name=name, files=self.source['files'], diagnostics=[], options=dict(noCheck=True))
                   for name in ['a.ts', 'b.ts']]
        save(path_at(args.captures, self.meta['fixture']), encode(dict(configs=configs)))
        save(args.safety / 'outcomes.jsonl', b''.join(
            encode(dict(self.meta, name=c['name'], hash=self.key)) + b'\n' for c in configs))
        self.assertTrue((await self.replay(COMPILE))['passed'])
        row = json.loads((args.out / 'outcomes.jsonl').read_bytes())
        self.assertEqual(len(row['origins']), 2)
        args.out = args.std / 'accepted'
        args.report_only = True
        result = await self.replay(dict(COMPILE, checkerErrors=[], beforeProfileErrors=[]), dict(NATIVE, diagnostics=[]))
        self.assertFalse(result['passed'])
        self.assertTrue(result['noNegativeControl'])
        save(args.safety / 'summary.json', encode(dict(candidates=3, distinctInputs=1)))
        with self.assertRaisesRegex(ValueError, 'Incomplete safety'):
            selection(args)
