#!/usr/bin/env python3
"""Separate policy review from implementation limits and masked TypeScript errors."""
import argparse
from collections import Counter, defaultdict
import csv
import json
from pathlib import Path

from safety_stages import stage_details


def classify(row):
    stage = stage_details(row)
    if stage['public'] != 'profileOnly':
        return None
    if stage['native'] != 'accepted':
        if stage['native'] == 'semantic' and stage['checker'] == 'silent' and row.get('beforeProfileErrors') == []:
            return 'masked-native-error'
        return None
    # An unanswered query, a truncated diagnostic set or an error from
    # resolution cannot establish that a policy decision alone blocked code.
    if row.get('checkerErrors') != [] or row.get('beforeProfileErrors') != []:
        return None
    kinds = {d['refusal'] for d in row['diagnostics']}
    if kinds == {'OutOfProfile'}:
        return 'policy-review'
    if kinds == {'NotBuiltYet'}:
        return 'implementation'
    return 'policy-and-implementation'


def summarize(rows, out):
    # Keep the full reason, including the declaration or type if given.
    # A message describes an observed refusal, not necessarily a unique rule.
    counts = Counter()
    examples = {}
    projects = defaultdict(set)
    sole = Counter()
    seen = set()
    for row in rows:
        key = row['hash']
        if key in seen:
            continue
        seen.add(key)
        if not (group := classify(row)):
            continue
        counts[group] += 1
        reasons = {(d['refusal'], d['message']) for d in row['diagnostics']}
        for diagnostic in row['diagnostics']:
            reason = group, diagnostic['refusal'], diagnostic['message']
            if key in projects[reason]:
                continue
            projects[reason].add(key)
            sole[reason] += len(reasons) == 1
            # Prefer a case with no other reported refusal for reproduction.
            example = (len(reasons), row['fixture'], row['name'], diagnostic['path'],
                       diagnostic['start'], diagnostic['end'], key)
            examples[reason] = min(example, examples.get(reason, example))
    with (out / 'profile-review.csv').open('w', newline='', encoding='utf-8') as stream:
        writer = csv.writer(stream, lineterminator='\n')
        writer.writerow('group refusal projects sole_message example_fixture config path start end hash message'.split())
        for reason in sorted(projects, key=lambda r: (r[0], -sole[r], -len(projects[r]), r[1:])):
            writer.writerow([*reason[:2], len(projects[reason]), sole[reason], *examples[reason][1:], reason[2]])
    return dict(sorted(counts.items()))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('safety', type=Path)
    args = parser.parse_args()
    with (args.safety / 'outcomes.jsonl').open('rb') as stream:
        print(summarize(map(json.loads, stream), args.safety))
