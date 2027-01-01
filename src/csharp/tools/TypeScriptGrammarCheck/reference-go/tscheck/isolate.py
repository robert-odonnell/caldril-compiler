#!/usr/bin/env python3
"""Try to isolate missed semantic errors from a same-settings safety run."""
import argparse
import asyncio
from bisect import bisect_right
from collections import Counter
from hashlib import sha256
from itertools import chain, islice
import json
from pathlib import Path
import re

from collect import PIN, encode, path_at, save
from safety import Compiler, Reference, project, reference_result, reference_settings
from safety_stages import stage_details
import isolation_candidates
import isolation_context
import isolation_regex


def missed(row):
    # Analysis under fixture flags and published profile refusals tell us
    # nothing about what the production checker saw under Caldril's settings.
    stages = stage_details(row)
    if stages['native'] == 'unmeasured':
        return 'native-unmeasured', Counter()
    if stages['native'] != 'semantic':
        return None, Counter()
    if 'checkerErrors' not in row and not row.get('error'):
        raise ValueError('Use safety outcomes captured with the raw checkerErrors probe')
    if stages['missing'] is None:
        return 'checker-unmeasured', Counter()
    return None, Counter(map(tuple, stages['missing']))


def targets(directory, outcomes, include_unmeasured=False):
    """Group by complete program, retaining configuration and occurrence counts."""
    groups, unknown = {}, []
    captures = {}
    previous = None
    with outcomes.open('rb') as stream:
        for row in map(json.loads, stream):
            reason, missing = missed(row)
            fixture, name, key = row['fixture'], row['name'], row['hash']
            if reason:
                unknown.append(dict(fixture=fixture, name=name, hash=key, reason=reason, outcome=row['outcome']))
                # A missed observation cannot establish a checker miss. Keep
                # these diagnostic targets in a separate stratum.
                if include_unmeasured and reason == 'checker-unmeasured':
                    missing = Counter(map(tuple, row['nativeCompileResult']['diagnostics']))
            if not missing:
                continue
            if Path(fixture).is_absolute() or '..' in Path(fixture).parts:
                raise ValueError('Expected relative fixture names')
            if previous != fixture:
                native = json.loads(path_at(directory / 'native', fixture).read_bytes())
                captures = {c['name']: c for c in native['configs'] if not c.get('error')}
                previous = fixture
            source = project(captures[name])
            if sha256(encode(source)).hexdigest() != key:
                raise ValueError(f'Source mismatch for {fixture} {name}')
            if key not in groups:
                groups[key] = (source, row, missing, [])
            _, first, expected, configs = groups[key]
            if missing != expected or row['checkerErrors'] != first['checkerErrors'] or (
                    row['nativeCompileResult'] != first['nativeCompileResult']):
                raise ValueError(f'Inconsistent safety answers for {key}')
            configs.append([fixture, name])
    return groups, unknown


def units(text):
    return len(text.encode('utf-16-le', 'surrogatepass')) // 2


class Lines:
    """Physical lines numbered across files, with per-file UTF-16 lookup."""
    def __init__(self, source):
        self.source = source
        self.files, self.active = {}, set()
        self.lines = []
        for file in source['files']:
            text = file['text']
            parts = re.split(r'(\r\n|[\n\r\u2028\u2029])', text.removeprefix('\ufeff'))
            starts, first, position = [], len(self.lines), 0
            for body, newline in zip(parts[::2], [*parts[1::2], '']):
                starts.append(position)
                size = units(body)
                if body.strip():
                    self.active.add(len(self.lines))
                self.lines.append((body + newline, ' ' * size + newline))
                position += size + len(newline)
            self.files[file['path']] = (first, starts, position)

    def span(self, diagnostic):
        path, _, start, end = diagnostic
        if path not in self.files:
            return set()
        first, starts, length = self.files[path]
        if not 0 <= start <= end <= length:
            return set()
        a = first + bisect_right(starts, start) - 1
        b = first + bisect_right(starts, max(start, end - 1))
        return set(range(a, b))

    def blank(self, removed):
        files = []
        for file in self.source['files']:
            first, starts, _ = self.files[file['path']]
            bom = '\ufeff' if file['text'].startswith('\ufeff') else ''
            text = ''.join(self.lines[i][i in removed] for i in range(first, first + len(starts)))
            files.append(dict(path=file['path'], text=bom + text))
        return dict(files=files, main=self.source['main'])

    def sites(self, errors):
        return {line for d in errors for line in self.span(d)}

    def masks(self, target, protected, native, checker):
        # Prefer a small standalone reproducer. Then retain definitions by
        # blanking only other error sites, contiguous groups and file tails.
        first, starts, _ = self.files[target[0]]
        a, b = min(protected), max(protected)
        yield 'target', self.active
        yield 'all-errors', native | checker
        yield 'native-errors', native
        yield 'checker-errors', checker
        yield 'prefix', set(range(b + 1, first + len(starts)))
        yield 'suffix', set(range(first, a))
        yield 'file', self.active.difference(range(first, first + len(starts)))
        size = 1
        while size < len(starts):
            yield 'context', self.active.difference(range(max(first, a - size), min(first + len(starts), b + size + 1)))
            size *= 2
        for line in sorted(native | checker):
            yield 'line', {line}

    def candidates(self, target, native, checker):
        protected = self.span(target)
        # Global diagnostics have no source span. Retain whole files
        # individually and try deleting each line that raises another error.
        if not protected and target[0]:
            return
        if protected:
            masks = self.masks(target, protected, native, checker)
        else:
            masks = chain([('all-errors', native | checker)],
                          (('file', self.active.difference(range(first, first + len(starts))))
                           for first, starts, _ in self.files.values()),
                          (('line', {line}) for line in sorted(self.active)))
        seen = set()
        for method, mask in masks:
            removed = frozenset((self.active & mask) - protected)
            if removed and removed not in seen:
                seen.add(removed)
                yield method, len(removed), self.blank(removed)


async def isolate(lines, target, masks, settings, native, compiler, attempts, folder, *, original=None, refinement=None):
    result = dict(target=list(target), attempts=0, status='uncovered', reason='no-reduction')
    trials = lines.candidates(target, *masks) if refinement is None else refinement
    # A one-line program with a single diagnostic is already a witness.
    # Still try a smaller input first and always re-run the native worker.
    single = original is not None and original['diagnostics'] == [list(target)] and not original.get('libraryDiagnostics')
    if single and refinement is None:
        trials = chain(islice(trials, attempts - 1), [('original', 0, lines.source)])
    for method, count, sample in islice(trials, attempts):
        result['attempts'] += 1
        answer = json.loads(await native.request(encode(sample | settings)))
        if reference_result(answer) == 'unmeasured':
            status = 'timeout' if answer.get('error') == 'timeout' else 'inconclusive'
            return dict(result, status=status, reason='native', nativeCompileResult=answer)
        if answer['syntax'] or answer.get('libraryDiagnostics') or answer['diagnostics'] != [list(target)]:
            continue
        # The compiler receives only the reduced text, paths and original
        # entry point. Never pass it the reference settings or answers.
        data = encode(sample)
        key = sha256(data).hexdigest()
        save(path_at(folder / 'programs', key), data)
        response = json.loads(await compiler.request(data))
        if 'error' in response:
            response['outcome'] = 'worker-failure'
        errors = response.get('checkerErrors')
        status = 'measured'
        if response.get('error') == 'timeout':
            status = 'timeout'
        elif errors is None or response['outcome'] in ('worker-failure', 'internal-error', 'limit', 'unsupported'):
            status = 'inconclusive'
        row = dict(result, status=status, reason=None if status == 'measured' else 'compiler',
                   isolatedHash=key, method=method, nativeCompileResult=answer,
                   targetChecked=None if errors is None else list(target) in errors, **response)
        row['blankedLines' if refinement is None else 'blankedRegions'] = count
        row['stages'] = stage_details(row)
        return row
    if result['attempts']:
        result['reason'] = 'attempt-limit' if next(trials, None) else 'not-isolated'
    elif target[0] and not lines.span(target):
        result['reason'] = 'no-source-span'
    return result


def refinements(previous, lines, target, answer, config, *, context=False):
    """Always recheck an existing witness. Otherwise try structured cuts at the same site."""
    old, folder = previous
    if key := old.get('isolatedHash'):
        data = path_at(folder / 'programs', key).read_bytes()
        if sha256(data).hexdigest() != key:
            raise ValueError('Isolated input changed')
        saved = json.loads(data)
        if project(saved) != saved or saved['main'] != lines.source['main']:
            raise ValueError('Invalid input envelope')
        # Only source is passed to the two workers. Neither worker sees
        # the old verdict, target, settings of the fixture or AST hints.
        # Preserve the distinction between substitutions and pure cuts on future runs.
        method = old.get('method', '')
        yield method if method.startswith('context-') else 'replay', 0, saved
        return
    seen = set()
    strategies = (isolation_context.candidates,) if context else (isolation_regex.candidates, isolation_candidates.candidates)
    for strategy in strategies:
        for method, count, sample in strategy(lines.source, target, answer['diagnostics'], config):
            digest = sha256(encode(sample)).digest()
            if digest not in seen:
                seen.add(digest)
                yield method, count, sample


def previous_results(folder, identity, groups):
    manifest = json.loads((folder / 'manifest.json').read_bytes())
    if any(manifest.get(k) != identity[k] for k in ('safety', 'inputs', 'includeUnmeasured')):
        raise ValueError('Refinement must use the original safety inputs')
    data = (folder / 'outcomes.jsonl').read_bytes()
    previous = {}
    for row in map(json.loads, data.splitlines()):
        key = row['hash'], tuple(row['target'])
        if key in previous:
            raise ValueError('Duplicate isolation target')
        previous[key] = row
    if previous.keys() != {(key, target) for key, group in groups.items() for target in group[2]}:
        raise ValueError('Incomplete isolation target set')
    identity['previous'] = sha256(data).hexdigest()
    return previous


async def run(args, folder, groups, settings, previous=None):
    # Schedule individual sites independently, even for one large fixture.
    def jobs():
        for key, (source, row, missing, configs) in groups.items():
            lines = Lines(source)
            answer = row['nativeCompileResult']
            errors = row['checkerErrors']
            masks = lines.sites(answer['diagnostics']), lines.sites(errors or [])
            config = None
            if previous is not None:
                native = json.loads(path_at(args.directory / 'native', row['fixture']).read_bytes())
                config = next(c for c in native['configs'] if c['name'] == row['name'])
            for target, occurrences in sorted(missing.items()):
                yield key, lines, row, configs, masks, target, occurrences, config

    work = jobs()
    rows = []

    async def worker(index):
        with (folder / f'worker-{index}.log').open('ab', buffering=0) as log:
            compiler, native = Compiler(args, log), Reference(args, log)
            try:
                for key, lines, row, configs, masks, target, occurrences, config in work:
                    log.write(encode([key, target]) + b'\n')
                    errors = row['checkerErrors']
                    state = 'unmeasured' if errors is None else 'partial' if errors else 'silent'
                    answer = row['nativeCompileResult']
                    # The manifest binds the checkpoint to both compilers, all inputs,
                    # settings and the reduction strategy. Retry transient failures.
                    cache = path_at(folder / 'trials', sha256(encode([key, target])).hexdigest())
                    result = json.loads(cache.read_bytes()) if cache.exists() else None
                    if not result or result['status'] in ('timeout', 'inconclusive'):
                        refine = None if previous is None else refinements(
                            (previous[key, target], args.refine), lines, target, answer, config,
                            context=getattr(args, 'context', False))
                        result = await isolate(lines, target, masks, settings, native, compiler, args.attempts,
                                               folder, original=answer, refinement=refine)
                        if previous is not None and previous[key, target].get('isolatedHash') != result.get('isolatedHash'):
                            if previous[key, target].get('isolatedHash') and result['status'] == 'uncovered':
                                raise ValueError('Original witness no longer isolates the expected native diagnostic')
                        save(cache, encode(result))
                    elif result.get('isolatedHash'):
                        body = path_at(folder / 'programs', result['isolatedHash']).read_bytes()
                        if sha256(body).hexdigest() != result['isolatedHash']:
                            raise ValueError('Isolated input changed')
                    rows.append(dict(hash=key, fixture=row['fixture'], name=row['name'], configurations=configs,
                                     occurrences=occurrences, originalOutcome=row['outcome'], originalChecker=state,
                                     originalCheckerErrors=None if errors is None else len(errors),
                                     originalNativeErrors=len(answer['diagnostics']), **result))
                    if len(rows) % 100 == 0:
                        print(len(rows), 'distinct targets', flush=True)
            finally:
                await compiler.close()
                await native.close()

    await asyncio.gather(*(worker(i) for i in range(args.jobs)))
    return sorted(rows, key=lambda r: (r.get('outcome') != 'module', r['fixture'], r['name'], r['target']))


def summary(rows):
    isolated = [r for r in rows if 'isolatedHash' in r]
    emitted = [r for r in isolated if r['outcome'] == 'module']
    counts = Counter(r['status'] for r in rows)
    return dict(targets=len(rows), missingOccurrences=sum(r['occurrences'] * len(r['configurations']) for r in rows),
                attempts=sum(r['attempts'] for r in rows), isolated=len(isolated), measured=counts['measured'],
                uncovered=counts['uncovered'], inconclusive=counts['inconclusive'], timeouts=counts['timeout'],
                outcomes=Counter(r['outcome'] for r in isolated),
                publicCoverage=Counter(r['stages']['publicCoverage'] for r in isolated),
                uncoveredReasons=Counter(r['reason'] for r in rows if r['status'] == 'uncovered'),
                targetChecked=sum(r['targetChecked'] is True for r in isolated),
                targetMissed=sum(r['targetChecked'] is False for r in isolated),
                noCheckerErrors=sum(r.get('checkerErrors') == [] for r in isolated),
                loweringWithoutModule=sum(bool(r.get('enteredLowering')) and r['outcome'] != 'module' for r in isolated),
                nativeRejectedRillProducedModule=len(emitted), target=0,
                distinctEmittedInputs=len({r['isolatedHash'] for r in emitted}))


async def check(args):
    folder = args.out or args.safety.parent / 'isolation'
    folder.mkdir(exist_ok=True, parents=True)
    manifest = json.loads((args.safety / 'manifest.json').read_bytes())
    files = [args.caldril, args.caldril.with_name('Caldril.TypeScript.Frontend.dll'),
             args.std / 'Caldril.TypeScript.Runtime.rhil']
    hashes = {p.name: sha256(p.read_bytes()).hexdigest() for p in files}
    recheck = getattr(args, 'recheck', False)
    include_unmeasured = getattr(args, 'include_unmeasured', False)
    if (manifest['pin'] != PIN or json.loads((args.directory / 'native/manifest.json').read_bytes())['pin'] != PIN or
            manifest['nativeCompiler'] != sha256(args.native.read_bytes()).hexdigest() or
            any(manifest['binaries'][k] != v for k, v in hashes.items()
                if not recheck or k.endswith('.rhil'))):
        raise ValueError('Use the same pinned source, workers and libraries as the safety run')
    settings = await reference_settings(args, folder)
    if manifest['settings'] != sha256(encode(settings)).hexdigest():
        raise ValueError('Safety compiler settings changed')
    outcomes = args.safety / 'outcomes.jsonl'
    identity = dict(safety=manifest, inputs=sha256(outcomes.read_bytes()).hexdigest(), maxAttempts=args.attempts,
                    binaries=hashes, includeUnmeasured=include_unmeasured, reducer=sha256(Path(__file__).read_bytes()).hexdigest())
    if (args.safety / 'summary.json').exists():
        origin = json.loads((args.safety / 'summary.json').read_bytes())
        with outcomes.open('rb') as stream:
            observed = [(r['fixture'], r['name'], r['hash']) for r in map(json.loads, stream)]
        if (len(observed) != origin['candidates'] or len({item[:2] for item in observed}) != len(observed)
                or len({item[2] for item in observed}) != origin['distinctInputs']):
            raise ValueError('Incomplete safety results')
    groups, unknown = targets(args.directory, outcomes, include_unmeasured)
    previous = None
    if getattr(args, 'refine', None):
        previous = previous_results(args.refine, identity, groups)
        identity['context'] = getattr(args, 'context', False)
        identity['strategies'] = {m.__name__: sha256(Path(m.__file__).read_bytes()).hexdigest()
                                  for m in (isolation_candidates, isolation_regex, isolation_context)}
    if (folder / 'manifest.json').exists() and json.loads((folder / 'manifest.json').read_bytes()) != identity:
        raise ValueError('Select a fresh isolation output directory')
    save(folder / 'manifest.json', encode(identity))
    save(folder / 'unmeasured.jsonl', b''.join(encode(row) + b'\n' for row in unknown))
    rows = await run(args, folder, groups, settings, previous)
    save(folder / 'outcomes.jsonl', b''.join(encode(row) + b'\n' for row in rows))
    by_checker = {state: summary([r for r in rows if r['originalChecker'] == state])
                  for state in ('partial', 'silent', 'unmeasured')}
    observed = [r for r in rows if r['originalChecker'] != 'unmeasured']
    substitutions = [r for r in rows if r.get('method', '').startswith('context-')]
    report = dict(distinctInputs=len(groups), unmeasuredConfigurations=len(unknown),
                  contextSubstitutions=summary(substitutions),
                  confirmedMisses=summary(observed), complete=len(rows) == sum(r['status'] == 'measured' for r in rows)
                  and not unknown,
                  byChecker=by_checker, **summary(rows))
    save(folder / 'summary.json', (json.dumps(report, indent=2, sort_keys=True) + '\n').encode())
    print(json.dumps(report, sort_keys=True))
    if not args.report_only and (report['nativeRejectedRillProducedModule'] or report['loweringWithoutModule']):
        raise SystemExit('An isolated native rejection reached lowering or produced a module')
    if not args.report_only and not report['complete']:
        raise SystemExit('Incomplete per-error evidence. See uncovered, unmeasured, inconclusive and timeout rows')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    parser.add_argument('--safety', type=Path, required=True)
    parser.add_argument('--native', type=Path, required=True)
    parser.add_argument('--caldril', type=Path, required=True)
    parser.add_argument('--std', type=Path, required=True)
    parser.add_argument('--out', type=Path)
    parser.add_argument('--recheck', action='store_true', help='Use the original misses with a newer Caldril build')
    parser.add_argument('--include-unmeasured', action='store_true', help='Also try sites with no checker observation')
    parser.add_argument('--refine', type=Path, help='Replay all witnesses and try finer reductions on remaining targets')
    parser.add_argument('--context', action='store_true', help='Refine unresolved targets with sibling cuts and labelled context substitutions')
    parser.add_argument('--attempts', type=int, default=12)
    parser.add_argument('--timeout', type=int, default=120)
    parser.add_argument('--jobs', type=int, default=2)
    parser.add_argument('--report-only', action='store_true')
    args = parser.parse_args()
    if args.context and not args.refine:
        parser.error('--context requires --refine')
    if min(args.attempts, args.timeout, args.jobs) < 1:
        parser.error('Attempts, timeout and jobs must be positive')
    asyncio.run(check(args))
