#!/usr/bin/env python3
"""Compare complete reports site by site, including unchanged failures."""
import argparse
from collections import Counter, defaultdict
from hashlib import sha256
import json
from pathlib import Path

from collect import encode, PIN, save


def observations(path):
    result = {}
    with (path / 'differences.jsonl').open('rb') as stream:
        for line in stream:
            row = json.loads(line)
            # A changed diagnostic's reason can move from 'extra' to
            # 'location-extra' without changing the unexpected diagnostic.
            # Status records can share a site across different API queries.
            key = tuple(row[:9]) + (row[9] if row[3] == 'status' else '',)
            if key in result:
                raise ValueError(f'Duplicate observation {key}')
            result[key] = sha256(encode(row[10:])).digest()
    return result


def changes(old, new):
    for key in sorted(old.keys() | new.keys()):
        if key not in old:
            state = 'introduced'
        elif key not in new:
            state = 'cleared'
        elif old[key] != new[key]:
            state = 'changed'
        else:
            state = 'unchanged'
        yield key, state


def compare(before, after):
    first, second = [json.loads((p / 'summary.json').read_bytes()) for p in (before, after)]
    if any(s['pin'] != PIN or s['pending'] for s in (first, second)) or first['reference'] != second['reference']:
        raise ValueError('Need complete comparisons against identical native inputs')
    by_group = defaultdict(lambda: defaultdict(Counter))
    totals = defaultdict(Counter)
    delta = after / 'changes.jsonl'
    with delta.open('wb') as stream:
        for key, state in changes(observations(before), observations(after)):
            by_group[key[2]][key[3]][state] += 1
            totals[key[3]][state] += 1
            stream.write(encode([*key, state]) + b'\n')
    result = dict(reference=first['reference'], counts=by_group, totals=totals,
                  before=first['differences'], after=second['differences'])
    save(after / 'convergence.json', (json.dumps(result, indent=2, sort_keys=True) + '\n').encode())
    return result


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('before', type=Path)
    parser.add_argument('after', type=Path)
    args = parser.parse_args()
    result = compare(args.before, args.after)
    print(f"{result['before']} -> {result['after']} discrepancies")
    for metric, counts in sorted(result['totals'].items()):
        print(metric, dict(counts))
