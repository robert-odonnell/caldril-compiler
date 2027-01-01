import csv
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

from policy_measure import projects
from policy_rank import collate, publish, rank


def refusal(start, message):
    return dict(path='file.ts', start=start, end=start+5, message=message, refusal='OutOfProfile')


def project(key, *diagnostics):
    return dict(group='Upstream', hash=key, fixture=key, name='', nativeUnderRill='accepted',
                nativeCompileResult=dict(syntax=[], diagnostics=[]), checkerErrors=[], beforeProfileErrors=[],
                outcome='refused', enteredLowering=False, diagnostics=list(diagnostics))


class PolicyRankingTests(unittest.TestCase):
    variable = refusal(0, "'var' is not in the profile")
    any_type = refusal(5, "'any' is not in the profile")
    condition = refusal(10, "A condition must be of type 'boolean', not 'number'")
    other_condition = refusal(15, "A condition must be of type 'boolean', not 'string'")
    comparison = "'==' is not supported: use '===' (the profile has no coercing equality)."

    def test_rank_sole_projects_before_frequency_and_keep_exact_pairs(self):
        one = project('a', self.condition, self.other_condition)
        rows = [one, one, project('b', self.variable, self.any_type), project('c', self.any_type, self.variable),
                project('d', self.variable, self.any_type, self.other_condition)]
        with TemporaryDirectory() as tmp:
            folder = Path(tmp)
            (folder / 'outcomes.jsonl').write_text(''.join(json.dumps(r) + '\n' for r in rows))
            path = folder / 'sites.jsonl'
            path.write_text(''.join(json.dumps(dict(hash=k, sites=[])) + '\n' for k in 'abcd'))
            publish([(folder, path, 'Upstream')], folder)
            with (folder / 'policy-rules.csv').open() as stream:
                first, second, *_ = csv.DictReader(stream)
            self.assertEqual((first['rule'], first['Upstream sole']), ('boolean-condition', '1'))
            self.assertEqual((second['Upstream sole'], second['Upstream present']), ('0', '3'))
            with (folder / 'policy-pairs.csv').open() as stream:
                pair, = csv.DictReader(stream)
            self.assertEqual((pair['first'], pair['second'], pair['Upstream']), ('any', 'var', '2'))

    def test_remove_only_the_exact_null_site_and_keep_hidden_negative_cases(self):
        row = project('a', refusal(10, self.comparison), refusal(15, self.comparison))
        other = dict(project('b', self.variable), nativeUnderRill='rejected',
                     nativeCompileResult=dict(syntax=[], diagnostics=[['file.ts', 2307, 0, 1]]))
        sites = {'a': {('file.ts', 10, 15): {'null-inequality'}},
                 'b': {('file.ts', 15, 20): {'import-type'}}}
        _, eligible, affected, _ = collate([row, other], sites)
        self.assertEqual(len(eligible), 1)
        self.assertEqual(rank(eligible)[2]['Upstream', ('loose-equality', 'null-comparison')], 1)
        self.assertEqual(rank(eligible, subtract=True)[0]['Upstream', 'loose-equality'], 1)
        self.assertEqual(affected['Upstream', 'import-type'], {'b'})

    def test_ordinary_symbol_refusals_share_the_declaration_rule(self):
        row = project('sym', refusal(1, "'Symbol(...)' is only allowed as the initializer"),
                      refusal(5, "'Symbol' is only available to declare a file-scope symbol"))
        _, eligible, _, _ = collate([row], {'sym': {}})
        self.assertEqual(rank(eligible)[0]['Upstream', 'symbol-declaration'], 1)

    def test_do_not_turn_unmapped_explanations_into_a_singleton(self):
        row = project('a', self.variable, refusal(5, 'Some new diagnostic'))
        counts, eligible, _, _ = collate([row], {'a': {}})
        self.assertFalse(eligible)
        self.assertEqual(counts['Upstream', 'unclassified'], 1)
        with self.assertRaisesRegex(ValueError, 'No matching'):
            collate([project('a', refusal(1, "The 'void' operator is not in the profile"))], {'a': {}})

    def test_local_project_uses_manifest_entry_even_when_last_file_is_a_dependency(self):
        files = [dict(path=name, text='') for name in ['main.ts', 'dep.ts']]
        a = dict(id='example', corpus='Exercism', main='main.ts', files=files)
        b = dict(a, id='example/original', corpus='Exercism-original', main='entry.ts',
                 files=[dict(path='entry.ts', text=''), files[1]])
        inputs, metadata = projects(map(json.dumps, [a, b]))
        self.assertEqual(len(metadata), 2)
        for row in (a, b):
            key = metadata[row['corpus'], row['id']]['hash']
            self.assertEqual(json.loads(inputs[key])['main'], row['main'])
        with self.assertRaisesRegex(ValueError, 'duplicate'):
            projects(map(json.dumps, [a, a]))
        for main in (None, 'missing.ts'):
            with self.subTest(main=main), self.assertRaisesRegex(ValueError, 'Missing main'):
                projects([json.dumps(dict(a, main=main))])

    def test_unknown_corpora_are_rejected_before_measurement_and_ranking(self):
        with self.assertRaisesRegex(ValueError, 'Unknown corpus'):
            projects([json.dumps(dict(corpus='Unknown', id='sample'))])
        with self.assertRaisesRegex(ValueError, 'Unknown corpus'):
            collate([dict(project('a', self.variable), group='Unknown')], {'a': {}})
