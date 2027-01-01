#!/usr/bin/env python3
"""Separate upstream-only and Caldril-only diagnostics, preserving the project-level risk."""
import argparse
from collections import Counter, defaultdict
import json
from pathlib import Path

from collect import PIN, encode, path_at, save


def diagnostic_risk(expected, actual, syntax):
    """Keep both directions of exact multiset differences.

    Pair only for the breakdown. First account for unchanged codes on a
    different span, then changed codes at the identical span. No heuristic
    pairing makes the overall missing or extra count smaller.
    """
    left, right = (Counter(tuple(row) for row in rows) for rows in (expected, actual))
    missing, extra = left - right, right - left
    residual = missing.copy(), extra.copy()
    pairs = Counter()
    for reason, columns in [('otherLocation', (0, 1)), ('otherCode', (0, 2, 3))]:
        lookups = []
        for side in residual:
            grouped = defaultdict(list)
            for row in sorted(side.elements()):
                grouped[tuple(row[c] for c in columns)].append(row)
            lookups.append(grouped)
        for key in lookups[0].keys() & lookups[1].keys():
            for x, y in zip(lookups[0][key], lookups[1][key]):
                residual[0][x] -= 1
                residual[1][y] -= 1
                pairs[reason] += 1

    return dict(upstreamOnly=sum(missing.values()), rillOnly=sum(extra.values()),
                otherLocation=pairs['otherLocation'], otherCode=pairs['otherCode'],
                unpairedUpstream=sum(residual[0].values()), unpairedRill=sum(residual[1].values()),
                silent=bool(missing and not actual and not syntax),
                missing=list(map(list, sorted(missing.elements()))),
                extra=list(map(list, sorted(extra.elements()))))


def complete_diagnostics(config, observed):
    # A failed source can leave an empty diagnostic list. It provides no
    # evidence of acceptance, even if the project worker returned normally.
    if not observed or observed.get('error') or 'diagnostics' not in observed or 'syntax' not in observed:
        return False
    files = observed.get('files') or []
    paths = Counter(f['path'] for f in files)
    return paths == Counter(f['path'] for f in config['files']) and not any(f.get('error') for f in files)


def summarize(root, label, report):
    summary = json.loads((report / 'summary.json').read_bytes())
    if summary['pin'] != PIN or summary['pending']:
        raise ValueError('Expected a complete paired comparison')
    trial = root / label
    native = root / 'native'
    if json.loads((trial / 'manifest.json').read_bytes())['reference'] != json.loads((native / 'manifest.json').read_bytes()):
        raise ValueError('Reference mismatch')
    affected = defaultdict(set)
    with (report / 'differences.jsonl').open('rb') as source:
        for line in source:
            if b',"diagnostics",' not in line and b',"status",' not in line:
                continue
            fixture, name, group, metric, *_ = json.loads(line)
            if metric in ('diagnostics', 'status') and group != 'unavailable':
                affected[fixture].add((name, group))
    totals = {name: Counter(configurations=n) for name, n in summary['groups'].items()}
    codes = defaultdict(lambda: defaultdict(Counter))
    rows = []
    for fixture, names in sorted(affected.items()):
        reference = json.loads(path_at(native, fixture).read_bytes())
        candidate = json.loads(path_at(trial, fixture).read_bytes())
        expected = {c['name']: c for c in reference['configs'] if not c.get('error')}
        actual = {c['name']: c for c in candidate.get('configs') or []}
        for name, group in sorted(names):
            config, observed = expected[name], actual.get(name)
            count = totals[group]
            if not complete_diagnostics(config, observed):
                count['unmeasured'] += 1
                rows.append(dict(fixture=fixture, name=name, group=group, unmeasured=True))
                continue
            risk = diagnostic_risk(config['diagnostics'], observed['diagnostics'], observed['syntax'])
            if not risk['upstreamOnly'] and not risk['rillOnly']:
                continue
            for key in ('upstreamOnly', 'rillOnly', 'otherLocation', 'otherCode', 'unpairedUpstream', 'unpairedRill'):
                count[key] += risk[key]
            count['withMissing'] += bool(risk['upstreamOnly'])
            count['withExtra'] += bool(risk['rillOnly'])
            count['silent'] += risk['silent']
            for key in ('missing', 'extra'):
                codes[group][key].update(str(row[1]) for row in risk[key])
            rows.append(dict(fixture=fixture, name=name, group=group, **risk,
                             upstreamDiagnostics=len(config['diagnostics']),
                             rillDiagnostics=len(observed['diagnostics']), rillSyntax=len(observed['syntax'])))
    result = dict(pin=PIN, reference=summary['reference'], groups=totals, byCode=codes)
    save(report / 'diagnostic-risk.json', (json.dumps(result, sort_keys=True, indent=2) + '\n').encode())
    save(report / 'diagnostic-risk.jsonl', b''.join(encode(row) + b'\n' for row in rows))
    return result


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    parser.add_argument('--label', default='caldril')
    parser.add_argument('--report', type=Path)
    args = parser.parse_args()
    folder = args.report or args.directory / args.label / 'comparison'
    result = summarize(args.directory, args.label, folder)
    for name, counts in result['groups'].items():
        print(name, dict(counts))
