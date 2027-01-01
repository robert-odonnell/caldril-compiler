#!/usr/bin/env python3
"""Reconcile a combined allowance replay with its exact per-rule source sets."""
import argparse
from collections import Counter
import csv
from hashlib import sha256
import json
from pathlib import Path

from allowance import assess
from collect import PIN, encode
from policy_rank import APPROVALS
from safety_stages import stage_score


def checks(rows, selections):
    # Reassess the raw worker evidence. A green project in the ranking
    # never substitutes for a missing negative control.
    results = {}
    for row in rows:
        key = row['hash']
        if key in results:
            raise ValueError('Duplicate replay project')
        if row.get('target') is not None:
            raise ValueError('Expected full projects, not isolated targets')
        results[key] = assess(row)
    if set(results) != set().union(*selections.values()):
        raise ValueError('Replay does not cover exactly the affected inputs')
    status = {}
    for rule, keys in selections.items():
        cohort = [results[key] for key in sorted(keys)]
        stages = stage_score(cohort)
        failed = sum(not r['passed'] for r in cohort)
        no_negative = stages['native']['semantic'] == 0
        status[rule] = dict(affected=len(keys), native=stages['native'], checker=stages['semantic'],
                            failed=failed, failures=Counter(reason for r in cohort for reason in r['failures']),
                            missing=Counter(f'TS{v[1]}' for r in cohort for v in r['stages']['missing'] or []),
                            noNegativeControl=no_negative, passed=not failed and not no_negative)
    return status, results


def report(rank, safety, replay):
    inputs = {rule: set((rank / f'Upstream-{rule}.txt').read_text().splitlines()) for rule in APPROVALS}
    full = json.loads((safety / 'manifest.json').read_bytes())
    manifest = json.loads((replay / 'manifest.json').read_bytes())
    if manifest['pin'] != PIN or any(full[k] != manifest[k] for k in ('pin', 'nativeCompiler', 'binaries', 'settings')):
        raise ValueError('Need matching native and Caldril workers, libraries and options')
    with (replay / 'outcomes.jsonl').open('rb') as stream:
        status, results = checks(map(json.loads, stream), inputs)
    if manifest['selection'] != sha256(encode(sorted(results))).hexdigest():
        raise ValueError('Changed allowance selection')
    with (safety / 'outcomes.jsonl').open('rb') as stream:
        covered = set()
        for row in map(json.loads, stream):
            key = row['hash']
            if key in results:
                covered.add(key)
                if (results[key]['nativeCompileResult'] != row['nativeCompileResult'] or
                        results[key]['stages'] != row['stages'] or results[key]['outcome'] != row['outcome']):
                    raise ValueError(f'Changed probe result for {key}')
    if covered != results.keys():
        raise ValueError('Missing project from safety corpus')
    (rank / 'policy-gate.json').write_text(json.dumps(status, indent=2, sort_keys=True) + '\n')
    with (rank / 'policy-gate.csv').open('w', newline='', encoding='utf-8') as stream:
        writer = csv.writer(stream, lineterminator='\n')
        writer.writerow('rule hash fixture result native checker outcome missing_codes'.split())
        for rule, keys in inputs.items():
            for key in sorted(keys):
                row = results[key]
                writer.writerow([rule, key, row['origins'][0][0], ','.join(row['failures']) or 'pass',
                                 row['stages']['native'], row['stages']['checker'], row['outcome'],
                                 ' '.join(f'TS{d[1]}' for d in row['stages']['missing'] or [])])
    return status


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    for option in ['rank', 'safety', 'replay']:
        parser.add_argument('--' + option, type=Path, required=True)
    args = parser.parse_args()
    result = report(args.rank, args.safety, args.replay)
    for name, data in result.items():
        print(name, 'passed' if data['passed'] else 'blocked', data['failed'], 'of', data['affected'])
    if not all(row['passed'] for row in result.values()):
        raise SystemExit('The masking precondition is not met for every rule')
