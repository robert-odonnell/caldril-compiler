#!/usr/bin/env python3
"""Keep a work list of the last observed differences. Never a single-build score."""
import argparse
from collections import Counter, defaultdict
import csv
from hashlib import sha256
import json
from pathlib import Path

from collect import encode, path_at, PIN, save
from compare import group as native_group
from families import summarize


def capture_layout(native, fixture):
    """Keep the native configuration identities, without retaining source or facts."""
    data = path_at(native, fixture).read_bytes()
    try:
        capture = json.loads(data)
    except json.JSONDecodeError as error:
        raise ValueError(f'Native captures changed: {fixture}') from error
    if capture.get('fixture') != fixture:
        raise ValueError(f'Wrong native fixture: {fixture}')
    configs = capture.get('configs') or []
    expected, failures = {}, set()
    if capture.get('error'):
        failures.add(('', 'native-fixture'))
    elif not configs:
        failures.add(('', 'no-configurations'))
    for config in configs:
        name = config.get('name', '')
        if name in expected:
            raise ValueError(f'Duplicate native configuration: {fixture} {name}')
        if config.get('error'):
            expected[name] = 'unavailable'
            failures.add((name, 'native-config'))
        else:
            expected[name] = native_group(config)
    return sha256(data).digest(), expected, failures


def read_report(directory, native, captures):
    summary = json.loads((directory / 'summary.json').read_bytes())
    if summary['pin'] != PIN or summary['pending']:
        raise ValueError(f'Incomplete or incompatible report: {directory}')
    units = defaultdict(dict)
    fixtures = set()
    with (directory / 'projects.jsonl').open('rb') as stream:
        for fixture, config, group, count in map(json.loads, stream):
            if config in units[fixture]:
                raise ValueError(f'Duplicate configuration: {fixture} {config}')
            units[fixture][config] = group, count
            fixtures.add(fixture)
    # Native failures may have no configurations. Keep the fixture-level
    # observation so that a later run can replace it as a whole.
    observed = Counter()
    statuses = defaultdict(Counter)
    fingerprints = []
    with (directory / 'differences.jsonl').open('rb') as stream:
        for row in map(json.loads, stream):
            fixture, config, group, metric = row[:4]
            fixtures.add(fixture)
            fingerprints.append(sha256(encode(row)).hexdigest())
            if metric == 'status':
                statuses[fixture][tuple(row[1:10])] += 1
            if not config and group == 'unavailable' and metric == 'status' and row[9] in (
                    'native-fixture', 'caldril-fixture', 'no-configurations', 'configuration-count'):
                continue
            if config not in units[fixture] or units[fixture][config][0] != group:
                raise ValueError(f'Unexpected group: {fixture} {config}')
            observed[fixture, config] += 1
    if (len(fixtures) != summary['selected'] or sum(map(len, units.values())) != summary['configurations'] or
            len(fingerprints) != summary['differences'] or
            any(observed[f, name] != count for f, configs in units.items() for name, (_, count) in configs.items())):
        raise ValueError(f'Incomplete projects or differences: {directory}')
    if sorted(fingerprints) != (directory / 'failures.txt').read_text().splitlines():
        raise ValueError(f'Difference fingerprints changed: {directory}')
    reference = sha256()
    for key in sorted(fixtures):
        if key.startswith('/') or '..' in Path(key).parts:
            raise ValueError('Expected relative fixture names')
        if key not in captures:
            captures[key] = capture_layout(native, key)
        digest, expected, failures = captures[key]
        reference.update(digest)
        # A digest identifies the native input, not the subset the report
        # actually visited. A partial replay cannot clear a complete fixture.
        if expected != {name: entry[0] for name, entry in units[key].items()}:
            raise ValueError(f'Native configuration mismatch: {key}')
        if failures - {(site[0], site[-1]) for site in statuses.get(key, ())}:
            raise ValueError(f'Missing native failure: {key}')
    if reference.hexdigest() != summary['reference']:
        raise ValueError(f'Native captures changed: {directory}')
    return fixtures, summary, statuses


def inventory(native, reports, out):
    """Replace all rows for each replayed fixture, including newly exact ones."""
    out.mkdir(parents=True, exist_ok=True)
    captures, owner, summaries, prior_statuses = {}, {}, {}, {}
    if json.loads((native / 'manifest.json').read_bytes())['pin'] != PIN:
        raise ValueError('Wrong native revision')
    for label, folder in reports:
        if not label or label in summaries:
            raise ValueError('Expected distinct build labels')
        fixtures, summary, statuses = read_report(folder, native, captures)
        if summaries and not fixtures.issubset(owner):
            raise ValueError('A replay added fixtures outside the base selection')
        for fixture in fixtures:
            current = statuses.get(fixture, Counter())
            if fixture in owner and current - prior_statuses[fixture]:
                raise ValueError(f'New measurement failure in {label}: {fixture}')
            prior_statuses[fixture] = current
        summaries[label] = {k: summary[k] for k in ('selected', 'configurations', 'reference', 'differences')}
        owner.update(dict.fromkeys(fixtures, label))

    retained = Counter(owner.values())
    counts = Counter()
    grouped = Counter()
    clean = set()
    units = Counter()
    with (out / 'outstanding.jsonl').open('wb') as stream:
        for label, folder in reports:
            with (folder / 'projects.jsonl').open('rb') as projects:
                for fixture, _, group, _ in map(json.loads, projects):
                    if owner[fixture] == label:
                        units[group] += 1
            with (folder / 'differences.jsonl').open('rb') as source:
                for row in map(json.loads, source):
                    fixture, config, group, metric, _, _, _, kind, _, reason = row[:10]
                    if owner[fixture] != label:
                        continue
                    if group == 'clean':
                        clean.add(fixture)
                    stream.write(encode([label, *row]) + b'\n')
                    code = 'TS' + str(kind) if metric in ('diagnostics', 'syntax') else ''
                    grouped[label, group, fixture, metric, reason, code] += 1
                    counts[group, metric, reason, code] += 1
    with (out / 'outstanding.csv').open('w', newline='') as stream:
        writer = csv.writer(stream, lineterminator='\n')
        writer.writerow(['last_build', 'group', 'fixture', 'metric', 'difference', 'code', 'occurrences'])
        for key, count in sorted(grouped.items()):
            writer.writerow([*key, count])
    save(out / 'remaining-clean.txt', ''.join(f + '\n' for f in sorted(clean)).encode())
    result = dict(pin=PIN, scope='last-observed-by-fixture', reports=summaries, retainedFixtures=retained,
                  fixtures=len(owner), configurations=units, remainingCleanFixtures=len(clean),
                  observations=sum(counts.values()), groups=[[*k, v] for k, v in sorted(counts.items())])
    save(out / 'inventory.json', (json.dumps(result, indent=2, sort_keys=True) + '\n').encode())
    summarize(out)
    return result


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--native', type=Path, required=True)
    parser.add_argument('--out', type=Path, required=True)
    parser.add_argument('--report', nargs=2, metavar=('LABEL', 'REPORT_DIRECTORY'), action='append', required=True,
                        help='Base report first, then focused reports from oldest to newest')
    args = parser.parse_args()
    result = inventory(args.native, [(label, Path(path)) for label, path in args.report], args.out)
    print('Last observed, across builds', result['observations'], 'observations in', result['fixtures'], 'fixtures')
    print('Fixtures with clean TypeScript differences', result['remainingCleanFixtures'])
