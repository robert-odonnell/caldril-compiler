from argparse import Namespace
from contextlib import redirect_stdout
from hashlib import sha256
from io import StringIO
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import AsyncMock, patch

from collect import PIN, encode, path_at, save
from isolate import Lines, check, isolate, missed, previous_results, refinements, summary, targets, units
from safety import project


TARGET = ['p.ts', 2304, 0, 3]
OTHER = ['p.ts', 2304, 4, 7]
SOURCE = dict(files=[dict(path='p.ts', text='bad\nfoo\nbar\nbaz')], main='p.ts')
SETTINGS = dict(options={'strict': True}, library=None)
NATIVE = dict(diagnostics=[TARGET], syntax=[], program=[], libraryDiagnostics=[])
MODULE = dict(outcome='module', enteredLowering=True, diagnostics=[], checkerErrors=[])


def worker(*answers):
    process = AsyncMock()
    process.request.side_effect = [encode(a) for a in answers]
    return process


class IsolationTests(unittest.TestCase):
    def test_only_same_settings_semantic_misses_count_with_multiplicity(self):
        row = dict(nativeCompileResult=dict(NATIVE, diagnostics=[TARGET, TARGET, OTHER]),
                   upstreamOnly=[['p.ts', 2440, 0, 3]], diagnostics=[], checkerErrors=[OTHER, TARGET])
        self.assertEqual(missed(row), (None, {tuple(TARGET): 1}))
        self.assertEqual(missed(dict(row, checkerErrors=[])), (None, {tuple(TARGET): 2, tuple(OTHER): 1}))
        self.assertEqual(missed(dict(row, checkerErrors=None)), ('checker-unmeasured', {}))
        self.assertEqual(missed(dict(row, nativeCompileResult=dict(NATIVE, syntax=[OTHER]))), (None, {}))
        self.assertEqual(missed(dict(row, nativeCompileResult=dict(NATIVE, program=[OTHER]))),
                         ('native-unmeasured', {}))
        del row['checkerErrors']
        with self.assertRaisesRegex(ValueError, 'raw checkerErrors'):
            missed(row)

    def test_line_groups_keep_bom_astral_crlf_and_all_ts_line_breaks_across_files(self):
        source = dict(files=[dict(path='dep.ts', text='x\r\ny'),
                             dict(path='p.ts', text='\ufeff😀\r\nbad\rmore\u2028after\u2029done\n')], main='p.ts')
        lines = Lines(source)
        target = ['p.ts', 2304, 4, 13]
        attempts = list(lines.candidates(target, {2, 3, 4, 6}, {0, 3, 5}))
        self.assertEqual(attempts, list(lines.candidates(target, {2, 3, 4, 6}, {0, 3, 5})))
        self.assertEqual(len({encode(a) for _, _, a in attempts}), len(attempts))
        self.assertEqual(attempts[0][2], dict(main='p.ts', files=[
            dict(path='dep.ts', text=' \r\n '),
            dict(path='p.ts', text='\ufeff  \r\nbad\rmore\u2028     \u2029    \n')]))
        for _, _, sample in attempts:
            self.assertIn('bad\rmore', sample['files'][1]['text'])
            self.assertEqual(units(sample['files'][1]['text']), units(source['files'][1]['text']))
        self.assertEqual(lines.span(['p.ts', 1, 4, 4]), {3})
        self.assertEqual(lines.span(['p.ts', 1, 4, 8]), {3})
        self.assertFalse(lines.span(['', 1, 0, 0]))
        self.assertFalse(lines.span(['p.ts', 1, 0, 200]))


class ProbeTests(unittest.IsolatedAsyncioTestCase):
    def setUp(self):
        temp = TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)

    async def probe(self, native, compiler, attempts=12):
        return await isolate(Lines(SOURCE), TARGET, ({0, 1}, {3}), SETTINGS, native, compiler, attempts, self.root)

    async def test_only_single_exact_clean_reference_reaches_the_original_compiler(self):
        native = worker(dict(NATIVE, diagnostics=[TARGET, OTHER]), dict(NATIVE, syntax=[OTHER]),
                        dict(NATIVE, diagnostics=[OTHER]), NATIVE)
        report = dict(outcome='rejected', checkerErrors=[TARGET], enteredLowering=False,
                      diagnostics=[dict(path='p.ts', tsCode='TS2304', start=0, end=3)])
        compiler = worker(report)
        row = await self.probe(native, compiler)
        self.assertEqual((row['attempts'], row['status'], row['targetChecked']), (4, 'measured', True))
        self.assertEqual(row['stages']['projection'], 'reportedAll')
        self.assertEqual(row['diagnostics'], report['diagnostics'])
        sample = path_at(self.root / 'programs', row['isolatedHash']).read_bytes()
        self.assertEqual(row['isolatedHash'], sha256(sample).hexdigest())
        compiler.request.assert_awaited_once_with(sample)
        self.assertEqual(set(json.loads(sample)), {'main', 'files'})
        self.assertEqual(json.loads(native.request.await_args.args[0]), json.loads(sample) | SETTINGS)

    async def test_uncovered_timeouts_and_inconclusive_workers_are_not_clean_compilations(self):
        compiler = worker()
        bounded = await self.probe(worker(dict(NATIVE, diagnostics=[])), compiler, 1)
        self.assertEqual((bounded['reason'], bounded['attempts']), ('attempt-limit', 1))
        program = await self.probe(worker(dict(NATIVE, program=[OTHER])), compiler)
        timeout = await self.probe(worker(dict(error='timeout')), compiler)
        compiler.request.assert_not_awaited()
        stopped = await self.probe(worker(NATIVE), worker(dict(error='timeout')))
        limited = await self.probe(worker(NATIVE), worker(dict(outcome='limit', checkerErrors=None)))
        rows = [bounded, program, timeout, stopped, limited]
        counts = summary([dict(row, occurrences=1, configurations=[['fixture', 'name']]) for row in rows])
        self.assertEqual([counts[k] for k in ('uncovered', 'inconclusive', 'timeouts', 'measured')], [1, 2, 2, 0])
        self.assertEqual(counts['nativeRejectedRillProducedModule'], 0)
        self.assertEqual(counts['noCheckerErrors'], 0)
        self.assertEqual(counts['uncoveredReasons'], {'attempt-limit': 1})
        self.assertEqual(counts['publicCoverage'], {'unmeasured': 2})

    async def test_single_error_original_is_rechecked_if_no_reduction_exists(self):
        source = dict(main="p.ts", files=[dict(path="p.ts", text="bad")])
        process = worker(MODULE)
        row = await isolate(Lines(source), TARGET, (set(), set()), SETTINGS, worker(NATIVE), process,
                            1, self.root, original=NATIVE)
        self.assertEqual((row['method'], row['outcome'], row['attempts']), ('original', 'module', 1))
        process.request.assert_awaited_once_with(encode(source))
        other = dict(NATIVE, libraryDiagnostics=[["lib.d.ts", 2430, 3, 9]])
        blocked = worker()
        result = await self.probe(worker(other), blocked, attempts=1)
        self.assertEqual(result['status'], 'uncovered')
        blocked.request.assert_not_awaited()

    async def test_refinement_checks_the_previous_source_again_and_rejects_missing_sites(self):
        identity = dict(safety={'pin': PIN}, inputs="observed", includeUnmeasured=False)
        save(self.root / 'manifest.json', encode(identity))
        groups = {"k": (None, None, {tuple(TARGET): 1}, None)}
        data = encode(SOURCE)
        key = sha256(data).hexdigest()
        save(path_at(self.root / 'programs', key), data)
        row = dict(hash='k', isolatedHash=key, target=TARGET)
        path = self.root / 'outcomes.jsonl'
        save(path, encode(row))
        self.assertEqual(previous_results(self.root, identity, groups), {('k', tuple(TARGET)): row})
        save(path, b'')
        with self.assertRaisesRegex(ValueError, 'Incomplete'):
            previous_results(self.root, identity, groups)
        save(path, encode(row) + b'\n' + encode(row))
        with self.assertRaisesRegex(ValueError, 'Duplicate'):
            previous_results(self.root, identity, groups)
        native = worker(dict(NATIVE, diagnostics=[OTHER]))
        compiler = worker()
        trials = refinements((row, self.root), Lines(SOURCE), TARGET, NATIVE, None)
        result = await isolate(Lines(SOURCE), TARGET, (), SETTINGS, native, compiler, 12, self.root,
                               refinement=trials)
        compiler.request.assert_not_awaited()
        self.assertEqual(result['status'], 'uncovered')
        save(path_at(self.root / 'programs', key), b'{}')
        with self.assertRaisesRegex(ValueError, 'changed'):
            next(refinements((row, self.root), Lines(SOURCE), TARGET, NATIVE, None))

    async def test_context_candidates_require_one_exact_error_and_replay_keeps_the_label(self):
        text = 'import alias = require("url");'
        source = dict(main='p.ts', files=[dict(path='p.ts', text=text)])
        start = text.index('"')
        target = ['p.ts', 2591, start, start + 5]
        answer = dict(NATIVE, diagnostics=[target, OTHER])
        lines = Lines(source)
        native = worker(answer, dict(NATIVE, diagnostics=[target]))
        compiler = worker(MODULE)
        candidates = refinements(({}, self.root), lines, target, answer, None, context=True)
        # Explicitly exercise the two replacements, after the pure cuts.
        trials = (trial for trial in candidates if trial[0].startswith('context-'))
        outcome = await isolate(lines, target, None, SETTINGS, native, compiler, 2, self.root, refinement=trials)
        self.assertEqual(outcome['attempts'], 2)
        self.assertEqual(outcome['method'], 'context-module-type')
        self.assertEqual(outcome['outcome'], 'module')
        [(method, _, saved)] = refinements((outcome, self.root), lines, target, answer, None, context=True)
        self.assertEqual(method, outcome['method'])
        compiler.request.assert_awaited_once_with(encode(saved))

    def test_global_diagnostic_can_try_a_whole_file_without_a_source_position(self):
        lines = Lines(SOURCE)
        self.assertTrue(list(lines.candidates(('', 2318, 0, 0), {0}, set())))
        self.assertFalse(list(lines.candidates(('missing.ts', 2322, 0, 1), {0}, set())))

    async def test_hash_verified_run_deduplicates_variants_and_fails_on_an_image(self):
        folder = self.root / 'safety'
        args = Namespace(directory=self.root, safety=folder, out=None, jobs=1, attempts=1,
                         caldril=self.root / 'test.dll', native=self.root / 'tscheck', std=self.root, report_only=False)
        names = ['test.dll', 'Caldril.TypeScript.Frontend.dll', 'Caldril.TypeScript.Runtime.rhil']
        for name in names + ['tscheck']:
            save(self.root / name, b'')
        digest = sha256(b'').hexdigest()
        identity = dict(pin=PIN, binaries={n: digest for n in names}, nativeCompiler=digest,
                        settings=sha256(encode(SETTINGS)).hexdigest())
        save(folder / 'manifest.json', encode(identity))
        save(self.root / 'native/manifest.json', encode(dict(pin=PIN)))
        fixture = 'compiler/sample.ts'
        configs = [dict(name=name, files=SOURCE['files'], options={'noCheck': True}) for name in ['a', 'b']]
        save(path_at(self.root / 'native', fixture), encode(dict(configs=configs)))
        sample = encode(project(configs[0]))
        row = dict(fixture=fixture, hash=sha256(sample).hexdigest(), outcome='rejected', checkerErrors=[OTHER],
                   nativeCompileResult=dict(NATIVE, diagnostics=[TARGET, OTHER]))
        outcomes = folder / 'outcomes.jsonl'
        save(outcomes, b''.join(encode(dict(row, name=c['name'])) + b'\n' for c in configs))
        with patch('isolate.reference_settings', return_value=SETTINGS), redirect_stdout(StringIO()), \
             patch('isolate.Compiler', return_value=worker(MODULE, MODULE)), \
             patch('isolate.Reference', return_value=worker(NATIVE, NATIVE)):
            with self.assertRaisesRegex(SystemExit, 'lowering'):
                await check(args)
            args.report_only = True
            await check(args)
        result = json.loads((self.root / 'isolation/summary.json').read_bytes())
        self.assertEqual(result['missingOccurrences'], 2)
        self.assertEqual(result['targets'], 1)
        self.assertEqual(result['byChecker']['partial']['nativeRejectedRillProducedModule'], 1)
        self.assertEqual(result['byChecker']['silent']['targets'], 0)
        failed = dict(row, name='a', checkerErrors=None)
        save(outcomes, encode(failed))
        self.assertEqual(targets(self.root, outcomes)[0], {})
        affected, unknown = targets(self.root, outcomes, include_unmeasured=True)
        self.assertEqual(len(unknown), 1)
        self.assertEqual(affected[row['hash']][2], {tuple(TARGET): 1, tuple(OTHER): 1})
        save(outcomes, encode(dict(row, name='a', hash='wrong')))
        with self.assertRaisesRegex(ValueError, 'Source mismatch'):
            targets(self.root, outcomes)
