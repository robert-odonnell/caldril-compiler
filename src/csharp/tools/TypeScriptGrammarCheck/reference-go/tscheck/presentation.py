#!/usr/bin/env python3
"""Measure display-only changes without editing an exact comparison or its failures."""
import argparse
from collections import Counter, defaultdict
from hashlib import sha256
import json
import os
from pathlib import Path
import subprocess

from baseline_coverage import printed
from collect import PIN, RESPONSE_PREFIX, encode, path_at, save
from compare import Report, indexed
from inventory import read_report


def site(row):
    return tuple(row[:3] + row[4:9])


def candidate(row, conflicts):
    """A printer cannot establish that the selected overload or a symbol was the right one."""
    if row[10] is None or row[11] is None:
        return None, row[9]
    if site(row) in conflicts:
        return None, 'different-symbol-or-overload'
    if row[3] == 'signatures' and row[10][1:] != row[11][1:]:
        return None, 'different-type-arguments'
    pair = row[3], row[10][0], row[11][0]
    for text in pair[1:]:
        if not text or text == 'error' or any(0xd800 <= ord(c) <= 0xdfff for c in text):
            return None, 'incomplete-text'
    return pair, None


def compare_texts(binary, pairs):
    if not pairs:
        return {}
    data = b''.join(encode(dict(kind=k, left=a, right=b)) + b'\n' for k, a, b in pairs)
    command = [str(binary.resolve()), '-test.run', '^TestRillPresentation$']
    result = subprocess.run(command, input=data, stdout=subprocess.PIPE, check=True, timeout=120,
                            env=dict(os.environ, RILL_TS_PRESENTATION='1'))
    rows = [json.loads(s.removeprefix(RESPONSE_PREFIX)) for s in result.stdout.splitlines()
            if s.startswith(RESPONSE_PREFIX)]
    if len(rows) != len(pairs) or any(
            r.get('reason') not in ('same-syntax', 'union-order', 'unparsed', 'limit', 'different')
            or r.get('equivalent') is not (r['reason'] in ('same-syntax', 'union-order'))
            for r in rows):
        raise ValueError('Incomplete response from the presentation worker')
    return dict(zip(pairs, rows, strict=True))


def multiplicities(native, baselines, fixtures):
    """Use the exact comparison's mapping of .types occurrences, including repeated sections."""
    report = Report(None, baselines)
    for fixture in sorted(fixtures):
        data = json.loads(path_at(native, fixture).read_bytes())
        weights = Counter()
        for config in data.get('configs', []):
            if config.get('error'):
                continue
            copies, historical = report.baseline_files(fixture, config)
            for file in config['files']:
                name = printed(file['path'])
                if not copies[name] and name not in historical:
                    continue
                keys = list(indexed(file['facts']['types'], 3))
                counts = Counter({key: copies[name] for key in keys})
                for _, indexes in historical.get(name, []):
                    counts.update(keys[i] for i in indexes)
                for key, n in counts.items():
                    weights[config['name'], file['path'], *key] = n
        yield fixture, weights


def totals(counts, equivalent):
    raw = Counter(counts)
    if not 0 <= equivalent <= raw['different']:
        raise ValueError('Invalid number of equivalent rows')
    return dict(expected=raw['match'] + raw['different'] + raw['missing'], exact=raw['match'],
                displayOnly=equivalent, exactOrDisplayOnly=raw['match'] + equivalent,
                unresolved=raw['different'] - equivalent, missing=raw['missing'], extra=raw['extra'])


def measure(directory, native, baselines, binary):
    _, summary, _ = read_report(directory, native, {})
    with (directory / 'differences.jsonl').open('rb') as stream:
        rows = list(map(json.loads, stream))
    conflicts = {site(r) for r in rows if r[3] in ('symbols', 'overloads')}
    by_fixture = defaultdict(list)
    pairs = set()
    for row in rows:
        if row[3] not in ('types', 'signatures'):
            continue
        pair, reason = candidate(row, conflicts)
        if pair:
            pairs.add(pair)
        by_fixture[row[0]].append((row, pair, reason))
    answers = compare_texts(binary, sorted(pairs))
    display = Counter()
    reasons = defaultdict(Counter)
    different = Counter()
    records = []
    for fixture, weights in multiplicities(native, baselines, by_fixture):
        for row, pair, reason in by_fixture[fixture]:
            _, config, group, metric, path = row[:5]
            both = row[10] is not None and row[11] is not None
            weight = weights[config, path, *row[5:9]] if metric == 'types' and row[10] is not None else 0
            if both:
                different[group] += weight
            verdict = answers[pair] if pair else dict(equivalent=False, reason=reason)
            reasons[metric][verdict['reason']] += 1
            if verdict['equivalent']:
                display[group, metric] += 1
                display[group, 'published'] += weight
            records.append(encode(dict(site=row[:9], published=weight, **verdict)))
    groups = {}
    for group, counts in summary['counts'].items():
        published = summary['baselineTypes'].get(group, {})
        if different[group] != published.get('different', 0):
            raise ValueError(f'Unreconciled published rows in {group}')
        groups[group] = {metric: totals(values, display[group, metric]) for metric, values in (
            ('types', counts.get('types', {})), ('signatures', counts.get('signatures', {})), ('published', published))}
    overall = {metric: {k: sum(g[metric][k] for g in groups.values()) for k in totals({}, 0)}
               for metric in ('types', 'signatures', 'published')}
    result = dict(pin=PIN, reference=summary['reference'], selected=summary['selected'],
                  nativeWorker=sha256(binary.read_bytes()).hexdigest(), groups=groups, totals=overall,
                  reasons=reasons, sites=len(records))
    save(directory / 'presentation.jsonl', b''.join(r + b'\n' for r in records))
    save(directory / 'presentation.json', (json.dumps(result, indent=2, sort_keys=True) + '\n').encode())
    return result


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('report', type=Path)
    parser.add_argument('--captures', type=Path, required=True)
    parser.add_argument('--native', type=Path, required=True)
    parser.add_argument('--upstream', type=Path, required=True)
    args = parser.parse_args()
    revision = subprocess.check_output(['git', '-C', args.upstream, 'rev-parse', 'HEAD'], text=True).strip()
    if revision != PIN:
        parser.error('TypeScript checkout does not match the comparison pin')
    result = measure(args.report, args.captures, args.upstream / 'tsc/testdata/baselines/reference', args.native)
    print(json.dumps(result['totals'], sort_keys=True))
