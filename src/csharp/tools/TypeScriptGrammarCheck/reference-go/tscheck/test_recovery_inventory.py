from hashlib import sha256
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import AsyncMock

from collect import encode, path_at, save
from recovery_inventory import classify, compare, counts, inventory, isolate, one_error, tally, targets
from safety import project

SYNTAX = ['bad.ts', 1005, 2, 3]
TYPE = ['main.ts', 2304, 0, 3]
BASE = dict(hash='id', fixture='compiler/a.ts', name='a.ts', outcome='rejected', enteredLowering=False,
            diagnostics=[], checkerErrors=[], nativeCompileResult=dict(syntax=[SYNTAX], diagnostics=[TYPE]))


def worker(answer):
    instance = AsyncMock()
    instance.request.return_value = encode(answer)
    return instance


class RecoveryInventoryTests(unittest.TestCase):
    def test_phase_locations_and_duplicates_are_preserved(self):
        other = ['bad.ts', 1005, 3, 4]
        result = compare([SYNTAX, SYNTAX], [SYNTAX, other])
        self.assertEqual(result['matched'], 1)
        self.assertEqual(result['missing'], [tuple(SYNTAX)])
        self.assertEqual(result['extra'], [tuple(other)])
        self.assertEqual(result['state'], 'partial')

    def test_unavailable_observations_are_not_silence(self):
        row = classify(dict(BASE, checkerErrors=None), None)
        self.assertEqual(row['syntax']['state'], 'unmeasured')
        self.assertEqual(row['recovery']['state'], 'unmeasured')
        self.assertEqual(list(targets([row])), [])

    def test_syntax_clean_and_program_failures_cannot_enter(self):
        for native in (dict(syntax=[], diagnostics=[TYPE]),
                       dict(syntax=[SYNTAX], diagnostics=[TYPE], program=[TYPE])):
            with self.assertRaises(ValueError):
                classify(dict(BASE, nativeCompileResult=native), [])

    def test_distinguish_unparsed_file_from_another_source_in_same_project(self):
        damaged = ['bad.ts', 2304, 0, 1]
        r = classify(dict(BASE, nativeCompileResult=dict(syntax=[SYNTAX], diagnostics=[TYPE, damaged])), [SYNTAX])
        r['configurations'] = [['compiler/a.ts', 'one'], ['compiler/a.ts', 'two']]
        self.assertEqual(counts([r])['configurations'], 2)
        self.assertEqual(counts([r])['inputs'], 1)
        self.assertEqual(counts([r])['damagedFileMisses'], 1)
        self.assertEqual([(site['target'], site['damaged']) for site in targets([r])],
                         [(tuple(damaged), True), (tuple(TYPE), False)])

    def test_profile_error_does_not_cover_syntax_or_checker_target(self):
        row = classify(dict(BASE, diagnostics=[dict(tsCode='TS1005')]), [])
        self.assertEqual(row['syntax']['state'], 'silent')
        self.assertEqual(row['recovery']['state'], 'silent')

    def test_duplicate_configurations_reconcile_parser_and_native_paths(self):
        with TemporaryDirectory() as folder:
            root = Path(folder)
            captures, safety = root / 'caldril', root / 'safety'
            fixture = BASE['fixture']
            source = dict(path='C:/bad.ts', text='a b')
            configs = [dict(name=name, files=[source]) for name in ['first', 'second']]
            observations = [dict(c, syntax=[['C:/bad.ts', 1005, 2, 3]]) for c in configs]
            key = sha256(encode(project(configs[0]))).hexdigest()
            errors = dict(syntax=[['/C/bad.ts', 1005, 2, 3]], diagnostics=[])
            rows = [dict(BASE, name=c['name'], hash=key, nativeCompileResult=errors) for c in configs]
            save(path_at(root / 'native', fixture), encode(dict(fixture=fixture, configs=configs)))
            save(path_at(captures, fixture), encode(dict(fixture=fixture, configs=observations)))
            save(safety / 'outcomes.jsonl', b'\n'.join(map(encode, rows)))
            save(safety / 'summary.json', encode(dict(candidates=2, distinctInputs=1,
                                                      stages=dict(native=dict(syntax=1)))))
            grouped, sources = inventory(root, captures, safety)
            self.assertEqual(len(sources), 1)
            self.assertEqual(len(grouped[0]['configurations']), 2)
            self.assertEqual(grouped[0]['syntax']['state'], 'covered')
            observations[1]['syntax'] = []
            save(path_at(captures, fixture), encode(dict(fixture=fixture, configs=observations)))
            with self.assertRaisesRegex(ValueError, 'Conflicting parser'):
                inventory(root, captures, safety)
            source['text'] = 'changed'
            save(path_at(root / 'native', fixture), encode(dict(fixture=fixture, configs=configs)))
            with self.assertRaisesRegex(ValueError, 'Source mismatch'):
                inventory(root, captures, safety)

    def test_one_error_requires_one_occurrence_in_the_right_phase(self):
        original = dict(syntax=[SYNTAX], diagnostics=[])
        self.assertTrue(one_error(original, 'syntax', SYNTAX))
        self.assertFalse(one_error(original, 'recovery', SYNTAX))
        for candidate in (dict(original, diagnostics=[TYPE]), dict(original, libraryDiagnostics=[TYPE]),
                          dict(original, syntax=[SYNTAX, SYNTAX]), dict(original, syntax=[['bad.ts', 1005, 2, 4]])):
            self.assertFalse(one_error(candidate, 'syntax', SYNTAX))


class RecoveryReductionTests(unittest.IsolatedAsyncioTestCase):
    async def test_recheck_the_original_even_when_it_already_has_one_error(self):
        source = dict(files=[dict(path='bad.ts', text='a b')], main='bad.ts')
        site = dict(phase='syntax', target=SYNTAX, original=[SYNTAX], observed=[])
        compiler = worker(dict(outcome='module', checkerErrors=[], enteredLowering=True))
        parser = worker(dict(syntax=[]))
        native = worker(dict(syntax=[SYNTAX], diagnostics=[]))
        with TemporaryDirectory() as folder:
            result = await isolate(site, source, dict(options={}), native, compiler, parser, Path(folder), 1)
        compiler.request.assert_awaited_once_with(encode(source))
        self.assertIs(result['targetChecked'], False)
        self.assertEqual(tally([result])['nativeRejectedRillProducedModule'], 1)

    async def test_recovery_to_semantic_requires_clean_syntax_after_blanking(self):
        source = dict(files=[dict(path='main.ts', text='bad\n???')], main='main.ts')
        site = dict(phase='recovery', target=TYPE, original=[TYPE, ['main.ts', 1005, 4, 7]], observed=[])
        native = worker(dict(syntax=[], diagnostics=[TYPE]))
        compiler = worker(dict(outcome='rejected', checkerErrors=[TYPE]))
        parser = worker(dict(syntax=[['main.ts', 1005, 3, 3]]))
        with TemporaryDirectory() as folder:
            result = await isolate(site, source, dict(options={}), native, compiler, parser, Path(folder), 2)
        self.assertIsNone(result['targetChecked'])
        self.assertEqual(result['status'], 'damaged')
        self.assertEqual(tally([result])['missed'], 0)
