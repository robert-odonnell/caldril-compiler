#!/usr/bin/env python3
"""Compare native and Caldril captures at the same project, file and UTF-16 site."""
import argparse
from collections import Counter, defaultdict
from hashlib import sha256
import json
from pathlib import Path
import re
import sys
import subprocess

from baseline_coverage import HEADER, legacy_mapping, printed, sections
from collect import encode, fixtures, path_at, PIN, save


# Never use a spelling or a source line as an identity. Distinct occurrences
# at identical spans (including missing nodes) retain their traversal order.
def indexed(rows, columns):
    seen = Counter()
    result = {}
    for row in rows:
        key = tuple(row[:columns])
        result[key + (seen[key],)] = row[columns:]
        seen[key] += 1
    return result


def classify(metric, expected, actual):
    if expected is None:
        return 'extra'
    if actual is None:
        return 'missing'
    if metric == 'symbols':
        if expected[0] != actual[0]:
            return 'name' if expected[0][0] != actual[0][0] else 'declarations'
        return 'alias-target'
    if metric == 'overloads':
        return 'selected-declaration'
    if metric == 'signatures':
        if expected[1] != actual[1]:
            return 'type-arguments'
        return 'instantiated-text'
    if metric == 'types':
        left, right = expected[0], actual[0]
        special = ('any', 'error', 'unknown', 'never')
        if left in special or right in special:
            return f'{left if left in special else "type"}-to-{right if right in special else "type"}'
        if sorted(left.split(' | ')) == sorted(right.split(' | ')):
            return 'union-order'
        if left.replace(' ', '') == right.replace(' ', ''):
            return 'spacing'
        if '=>' in left or '=>' in right:
            return 'callable'
        if '{' in left or '{' in right:
            return 'object'
        if ' | ' in left or ' | ' in right:
            return 'union'
        return 'type-text'
    return 'changed'


def group(config):
    if config.get('syntax'):
        return 'recovery'
    if any(not f['path'].lower().endswith(('.ts', '.tsx', '.mts', '.cts')) for f in config['files']):
        return 'mixed'
    if config.get('program'):
        return 'configuration'
    return 'negative' if config['diagnostics'] else 'clean'


class Report:
    def __init__(self, out, baselines=None):
        self.baselines = baselines
        self.baseline_types = defaultdict(Counter)
        self.legacy_types = defaultdict(Counter)
        self.out = out
        self.counts = defaultdict(lambda: defaultdict(Counter))
        self.libraries = defaultdict(Counter)
        self.program = []
        self.groups = Counter()
        self.categories = Counter()
        self.exact = Counter()
        self.units = []
        self.failures = []
        self.project = None

    def difference(self, metric, path, site, reason, expected, actual):
        row = [*self.project, metric, path, *site, reason, expected, actual]
        self.out.write(encode(row) + b'\n')
        self.categories[metric + '/' + reason] += 1
        # Persist hashes of individual failed comparisons. A fixed success
        # percentage would let one newly broken location replace one repair.
        self.failures.append(sha256(encode(row)).hexdigest())

    def problem(self, reason, path='', detail=None, site=(-1, -1, -1, 0)):
        self.difference('status', path, site, reason, detail, None)

    def compare_sites(self, metric, path, left, right, repetitions=0, historical=None):
        expected, actual = indexed(left, 3), indexed(right, 3)
        counts = Counter()
        for key in sorted(expected.keys() | actual.keys()):
            before, after = expected.get(key), actual.get(key)
            if before == after:
                counts['match'] += 1
            else:
                counts['extra' if before is None else 'missing' if after is None else 'different'] += 1
                self.difference(metric, path, key, classify(metric, before, after), before, after)

        if historical:
            keys = list(expected)
            for reason, indexes in historical:
                for index in indexes:
                    key = keys[index]
                    outcome = 'missing' if key not in actual else 'match' if expected[key] == actual[key] else 'different'
                    self.legacy_types[reason][outcome] += 1
                    self.baseline_types[self.project[2]][outcome] += 1
        if repetitions:
            for name, count in counts.items():
                self.baseline_types[self.project[2]][name] += repetitions * count
        self.counts[self.project[2]][metric].update(counts)
        if path.startswith('/.lib/'):
            self.libraries[metric].update(counts)

    def diagnostics(self, metric, expected, actual):
        # Exact multiset comparison. A changed location counts once as
        # missing and once as extra, without pairing arbitrary duplicates.
        left = Counter(tuple(row) for row in expected)
        right = Counter(tuple(row) for row in actual)
        counts = self.counts[self.project[2]][metric]
        matches = left & right
        counts['match'] += sum(matches.values())
        libraries = self.libraries[metric]
        libraries['match'] += sum(n for row, n in matches.items() if row[0].startswith('/.lib/'))
        for reason, delta, opposite in [('missing', left - right, right - left), ('extra', right - left, left - right)]:
            counts[reason] += sum(delta.values())
            elsewhere = {(name, code) for name, code, _, _ in opposite}
            for row in sorted(delta):
                name, code, start, end = row
                if name.startswith('/.lib/'):
                    libraries[reason] += delta[row]
                label = 'location-' + reason if (name, code) in elsewhere else reason
                for index in range(delta[row]):
                    self.difference(metric, name, (start, end, code, index), label,
                                    list(row) if reason == 'missing' else None, list(row) if reason == 'extra' else None)

    def baseline_files(self, fixture, config):
        # baseline_coverage.py verifies that these native records reproduce
        # every committed row. This second denominator excludes extra probes
        # and counts a redirected file once per printed occurrence.
        if self.baselines is None or config.get('error'):
            return Counter(), {}
        suite = fixture.split('/')[0]
        path = self.baselines / suite / (Path(config['name']).stem + '.types')
        if not path.exists():
            return Counter(), {}
        lines = path.read_bytes().decode('utf-8', 'replace').split('\r\n')
        header = HEADER.fullmatch(lines[0])
        if not header or header[1] != fixture:
            raise ValueError(f'Wrong fixture for baseline {path}')
        redirects = {printed(k): printed(v) for k, v in config.get('redirects', {}).items()}
        names = [redirects.get(name, name) for name, _ in sections(lines)]
        historical = defaultdict(list)
        if mapping := legacy_mapping(path):
            reason, records = mapping
            for name, indexes in zip(names, records, strict=True):
                historical[name].append((reason, indexes))
        return Counter(names), historical

    def compare(self, fixture, ref, trial):
        if ref.get('fixture') != fixture or trial.get('fixture') != fixture:
            raise ValueError(f'Wrong input for {fixture}')
        self.project = [fixture, '', 'unavailable']
        if ref.get('error'):
            self.problem('native-fixture', detail=ref['error'])
        if trial.get('error'):
            self.problem('caldril-fixture', detail=trial['error'])
        if not ref.get('configs') and not ref.get('error'):
            self.problem('no-configurations')
        rows = trial.get('configs') or []
        configurations = ref.get('configs') or []
        if len(rows) != len(configurations):
            self.problem('configuration-count', detail=[len(configurations), len(rows)])
        for i, config in enumerate(configurations):
            candidate = rows[i] if i < len(rows) else {}
            category = 'unavailable' if config.get('error') else group(config)
            self.project = [fixture, config.get('name', ''), category]
            self.groups[category] += 1
            # Keep project/configuration diagnostics from the native host
            # separate from the checker. Caldril does not run tsc's config parser.
            self.program.extend([*self.project, *row] for row in config.get('program') or [])
            start = len(self.failures)
            if config.get('error'):
                self.problem('native-config', detail=config['error'])
            else:
                if candidate.get('name') != config['name']:
                    self.problem('config-name', detail=candidate.get('name'))
                    candidate = {}
                if candidate.get('error'):
                    self.problem('caldril-config', detail=candidate['error'].splitlines()[0])
                for metric in ('diagnostics', 'syntax'):
                    self.diagnostics(metric, config[metric], candidate.get(metric, []))
                paths = {file['path']: file for file in candidate.get('files', [])}
                if len(paths) != len(candidate.get('files', [])):
                    self.problem('duplicate-source')
                occurrences, historical = self.baseline_files(fixture, config)
                for file in config['files']:
                    path = file['path']
                    actual = paths.pop(path, None)
                    if actual is None:
                        self.problem('missing-file', path)
                        actual = {}
                    if actual.get('error'):
                        self.problem('caldril-file', path, actual['error'])
                    left, right = file['facts'], actual.get('facts', {})
                    for side, facts in [('native', left), ('caldril', right)]:
                        for index, (metric, pos, end, kind, error) in enumerate(facts.get('errors', [])):
                            self.problem(f'{side}-{metric}', path, error, (pos, end, kind, index))
                    name = printed(path)
                    self.compare_sites('types', path, left['types'], right.get('types', []), occurrences[name], historical.get(name))
                    self.compare_sites('symbols', path, left['symbols'], right.get('symbols', []))
                    sigs = left['signatures'], right.get('signatures', [])
                    self.compare_sites('overloads', path, *([row[:4] for row in rows] for rows in sigs))
                    self.compare_sites('signatures', path, *([row[:3] + row[4:] for row in rows] for rows in sigs))
                for path in paths:
                    self.problem('extra-file', path)
            differences = len(self.failures) - start
            if not differences:
                self.exact[category] += 1
            self.units.append([*self.project, differences])


def run(args):
    root = args.directory
    native, trial = root / 'native', root / args.label
    manifest = json.loads((native / 'manifest.json').read_bytes())
    if manifest['pin'] != PIN or json.loads((trial / 'manifest.json').read_bytes())['reference'] != manifest:
        sys.exit('Unpaired captures')
    keys = fixtures(args.upstream)
    if len(keys) != 13212:
        sys.exit('Wrong upstream corpus')
    if args.only:
        selected = set(args.only.read_text().splitlines())
        if selected - set(keys):
            sys.exit('Unknown fixture in selection')
        keys = sorted(selected)
    if args.filter:
        keys = [key for key in keys if re.search(args.filter, key)]
    destination = args.out or trial / 'comparison'
    if args.before and args.before.resolve() == (destination / 'failures.txt').resolve():
        sys.exit('Choose a separate destination for the candidate')
    destination.mkdir(parents=True, exist_ok=True)
    pending = []
    reference = sha256()
    with (destination / 'differences.jsonl').open('wb') as stream:
        report = Report(stream, args.upstream / 'tsc/testdata/baselines/reference')
        for key in keys:
            n, r = path_at(native, key), path_at(trial, key)
            if not n.exists() or not r.exists():
                pending.append(key)
            else:
                data = n.read_bytes()
                reference.update(sha256(data).digest())
                report.compare(key, json.loads(data), json.loads(r.read_bytes()))
    totals = defaultdict(Counter)
    for category, metrics in report.counts.items():
        for metric, counts in metrics.items():
            totals[metric].update(counts)
    summary = dict(pin=PIN, selected=len(keys), pending=len(pending), configurations=sum(report.groups.values()),
                   groups=report.groups, exact=report.exact, counts=report.counts, totals=totals,
                   baselineTypes=report.baseline_types, historicalTypes=report.legacy_types,
                   reference=reference.hexdigest(), supportLibraries=report.libraries,
                   safety=dict(nativeRejectedRillProducedModule=None, target=0, scope='not-run'),
                   nativeProgramDiagnostics=len(report.program), categories=report.categories, differences=len(report.failures))
    save(destination / 'summary.json', (json.dumps(summary, indent=2, sort_keys=True) + '\n').encode())
    save(destination / 'program.jsonl', b''.join(encode(row) + b'\n' for row in report.program))
    save(destination / 'projects.jsonl', b''.join(encode(row) + b'\n' for row in report.units))
    save(destination / 'pending.txt', ''.join(key + '\n' for key in pending).encode())
    save(destination / 'failures.txt', ''.join(item + '\n' for item in sorted(report.failures)).encode())
    print(f'{len(keys) - len(pending)}/{len(keys)} fixtures, {summary["configurations"]} configurations, '
          f'{sum(report.exact.values())} exact, {len(report.failures)} differences')
    for metric, values in sorted(totals.items()):
        print(metric, dict(values))
    baseline = sum(report.baseline_types.values(), Counter())
    print('types in published baselines', dict(baseline))
    if not keys or len(pending) == len(keys) or pending and not args.partial:
        sys.exit('Incomplete capture. Inspect pending.txt.')
    if len(keys) == 13212:
        unaccounted = 638280 - sum(baseline[k] for k in ('match', 'missing', 'different'))
        if unaccounted:
            print(f'{unaccounted} upstream baseline records outside the comparison, run baseline_coverage.py')
            if args.strict:
                sys.exit('Baseline coverage incomplete')
    # The compile check is a separate process. A comparison without the
    # toolchain must never display an apparent zero for unmeasured safety.
    if args.safety_dll:
        from diagnostic_risk import summarize
        summarize(root, args.label, destination)
        command = [sys.executable, Path(__file__).with_name('safety.py'), root,
                   '--label', args.label, '--report', destination, '--caldril', args.safety_dll,
                   '--native', args.safety_native, '--std', args.std, '--jobs', str(args.safety_jobs),
                   '--corpus']
        if args.strict:
            command.append('--strict')
        sys.stdout.flush()
        if subprocess.run(command).returncode:
            sys.exit('Compilation safety check failed')
    else:
        print('Native tsc rejects the program, and Caldril produced a module    unmeasured    target 0')
    if args.before:
        old_summary = json.loads(args.before.with_name('summary.json').read_bytes())
        if pending or old_summary.get('pending') or old_summary.get('reference') != summary['reference']:
            sys.exit('Regression comparison requires complete captures of the same native inputs')
        old = Counter(args.before.read_text().splitlines())
        now = Counter(report.failures)
        print(f'{sum((old - now).values())} previous differences gone, {sum((now - old).values())} new')
        if now - old:
            sys.exit('New differences')
    if args.strict and report.failures:
        sys.exit('Differences found')


if __name__ == '__main__':
    import os
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    parser.add_argument('--upstream', default=os.getenv('RILL_TS_UPSTREAM'), type=Path,
                        required='RILL_TS_UPSTREAM' not in os.environ)
    parser.add_argument('--label', default='caldril')
    parser.add_argument('--out', type=Path)
    parser.add_argument('--only', type=Path)
    parser.add_argument('--filter')
    parser.add_argument('--partial', action='store_true')
    parser.add_argument('--strict', action='store_true')
    parser.add_argument('--before', type=Path, help='prior failures.txt, fail for any new difference')
    parser.add_argument('--safety-native', type=Path, help='reference compiled from the pinned Go overlay')
    parser.add_argument('--safety-dll', type=Path, help='test assembly for the standing compilation check')
    parser.add_argument('--std', type=Path, help='directory of prebuilt Caldril modules')
    parser.add_argument('--safety-jobs', type=int, default=2)
    args = parser.parse_args()
    if len({bool(args.safety_dll), bool(args.safety_native), bool(args.std)}) != 1:
        parser.error('Supply --safety-dll, --safety-native and --std together')
    run(args)
