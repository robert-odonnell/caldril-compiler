#!/usr/bin/env python3
"""Check native semantic rejections through a separate production compilation worker."""
import argparse
import asyncio
from collections import Counter, defaultdict
from hashlib import sha256
import json
import os
import re
from pathlib import Path

from collect import CONTROLS, PIN, Worker, encode, path_at, save
from safety_stages import stage_details, stage_score
from profile_review import summarize as profile_review


class Compiler(Worker):
    async def start(self):
        self.child = await asyncio.create_subprocess_exec(
            'dotnet', self.args.caldril, '-method',
            'Caldril.TypeScript.Frontend.Tests.Checking.NativeSafetyTests.CompileProjects', '-noColor',
            stdin=asyncio.subprocess.PIPE, stdout=asyncio.subprocess.PIPE,
            limit=256 * 1024 * 1024, stderr=self.log,
            env=dict(os.environ, RILL_TS_SAFETY_STREAM='1', RILL_TS_STD_DIR=str(self.args.std),
                     DOTNET_PROCESSOR_COUNT='1'))


def virtual_path(path):
    # Both in-memory hosts use POSIX roots. Keep the drive as a component
    # so that inputs on different drives never silently merge.
    return re.sub(r'^([a-zA-Z]):/', r'/\1/', path)


def exclusion(config):
    if not config['files']:
        return 'no-typescript-input'
    if any(not f['path'].lower().endswith(('.ts', '.tsx', '.mts', '.cts')) for f in config['files']):
        return 'mixed-recovery'
    return None


def project(config):
    # Caldril has one entry point and no per-file tsconfig. Use the last
    # non-declaration source in program order. Keep every input intact.
    files = [dict(path=virtual_path(f['path']), text=f['text']) for f in config['files']]
    if len({f['path'].lstrip('/') for f in files}) != len(files):
        raise ValueError('Conflicting virtual paths in safety project')
    entry = next((f['path'] for f in reversed(files)
                  if not f['path'].lower().endswith(('.d.ts', '.d.mts', '.d.cts'))), None)
    return dict(files=files, main=entry)


def candidates(rows, partial):
    return sorted((r for r in rows if r['group'] == 'negative' and r.get('upstreamOnly')
                   and (r['silent'] or partial)), key=lambda r: (not r['silent'], r['fixture'], r['name']))


class Reference(Worker):
    async def start(self):
        self.child = await asyncio.create_subprocess_exec(
            self.args.native, '-test.run', '^TestRillProject$', '-test.timeout', '0',
            stdin=asyncio.subprocess.PIPE, stdout=asyncio.subprocess.PIPE,
            stderr=self.log, limit=256 * 1024 * 1024,
            env=dict(os.environ, GOMAXPROCS='1', TS_TEST_PROGRAM_SINGLE_THREADED='true'))


def reference_result(response):
    # The second native invocation, never the original fixture flags, is the
    # authority for acceptance. A host failure cannot turn into a green check.
    if response.get('error') or response.get('program') or not all(
            isinstance(response.get(k), list) for k in ('syntax', 'diagnostics')):
        return 'unmeasured'
    return 'rejected' if response['syntax'] or response['diagnostics'] else 'accepted'


async def validate_reference(worker, settings):
    # Require a clean library independently of any user declarations.
    # A collision in a specific project can still be reported separately.
    for text, expected in [('', 'accepted'),
                           ('let Object = 0; export const x = 1;', 'accepted'),
                           ('const k = Symbol(), s = Symbol("s"); class A { [k] = 42; [s] = 1; } '
                            'interface Service { value: number } '
                            'const p: Provision<Service> = Symbol("p");', 'accepted'),
                           ('interface Service { value: number } const key = Symbol("k"); const forged: Provision<Service> = key;', 'rejected'),
                           ('const a = Symbol(); const b = Symbol(); const x: typeof a = b;', 'rejected'),
                           ('const x: number = "wrong";', 'rejected')]:
        sample = dict(files=[dict(path='/.src/probe.ts', text=text)], main='/.src/probe.ts')
        answer = json.loads(await worker.request(encode(sample | settings)))
        if not text and answer.get('libraryDiagnostics') != []:
            raise ValueError(f'Profile library failed the empty-project check: {str(answer)[:600]}')
        if reference_result(answer) != expected or (
                expected == 'rejected' and [r[1] for r in answer['diagnostics']] != [2322]):
            raise ValueError(f'Native compile-settings control failed: {str(answer)[:600]}')


async def reference_settings(args, folder):
    with (folder / 'settings.log').open('ab', buffering=0) as log:
        worker, native = Compiler(args, log), Reference(args, log)
        try:
            settings = json.loads(await worker.request(b'settings'))
            if set(settings) != {'options', 'library'}:
                raise ValueError('Missing compiler settings')
            await validate_reference(native, settings)
            return settings
        finally:
            await worker.close()
            await native.close()


def priority(row):
    # Profile §1 rule 4. A TypeScript error anywhere refuses the program.
    stage = 0 if row['outcome'] == 'module' else 1 if row.get('enteredLowering') else (
        3 if row['outcome'] in ('refused', 'rejected') else 2)
    native = {'rejected': 0, 'unmeasured': 1, 'accepted': 2}[row['nativeUnderRill']]
    # Prioritize recursive layout failures within a stage. This is display
    # order only. All project errors participate in the rejection predicate.
    codes = {d[1] for d in row.get('nativeCompileResult', {}).get('diagnostics', [])}
    circular = bool(codes & {2310, 2313, 2456, 2502, 2506, 2577, 2615, 2716, 4109, 4110})
    return native, stage, not circular, row['fixture'], row['name']


def score(rows):
    rejected = [r for r in rows if r['nativeUnderRill'] == 'rejected']
    emitted = [r for r in rejected if r['outcome'] == 'module']
    return dict(nativeRejectedRillProducedModule=len(emitted), target=0,
                distinctEmittedInputs=len({r['hash'] for r in emitted}),
                loweringWithoutModule=sum(bool(r.get('enteredLowering')) and r['outcome'] != 'module' for r in rejected),
                nativeUnderRill=Counter(r['nativeUnderRill'] for r in rows),
                outcomesForNativeRejections=Counter(r['outcome'] for r in rejected),
                emittedWhenNativeAccepts=sum(r['nativeUnderRill'] == 'accepted' and r['outcome'] == 'module' for r in rows),
                inconclusive=sum(r['nativeUnderRill'] == 'unmeasured' or
                                 r['outcome'] in ('unsupported', 'worker-failure') for r in rows))


def reductions(programs):
    # Small counterexamples can emit even when a second, unrelated error
    # blocks the full upstream fixture. They have a separate denominator.
    cases = json.loads((CONTROLS / 'safety-reductions.json').read_bytes())
    result = []
    for case in cases:
        path = case.get('path', 'main.ts')
        main = case.get('main', path)
        files = [dict(path=path, text=case['text']), *case.get('files', [])]
        data = encode(dict(main=main, files=files))
        key = sha256(data).hexdigest()
        programs[key] = data
        result.append(dict(hash=key, **case))
    return result


def regression_passed(row):
    expected = [row.get('path', 'main.ts'), row['code'], row['start'], row['end']]
    # Report the actual native verdict independently. A stale regression
    # expectation must never turn a native acceptance into a safety defect.
    syntax = row.get('phase') == 'syntax'
    native_errors = row['nativeCompileResult'].get('syntax' if syntax else 'diagnostics', [])
    # The worker labels a mixed result 'refused' if ANY profile rule fires.
    # Require the exact semantic error twice before profile validation and
    # again in the public result. A profile refusal alone cannot pass.
    if syntax:
        stopped = row['outcome'] == 'rejected'
    else:
        stopped = (row['outcome'] in ('rejected', 'refused') and
                   expected in (row.get('checkerErrors') or []) and
                   expected in (row.get('beforeProfileErrors') or []))
    return (row['nativeUnderRill'] == 'rejected' and expected in native_errors and
            stopped and not row['enteredLowering'] and
            any([d['path'], d['tsCode'], d['start'], d['end']] ==
                [expected[0], f"TS{row['code']}", row['start'], row['end']] for d in row['diagnostics']))


def selection(report, scope):
    with (report / 'diagnostic-risk.jsonl').open() as stream:
        affected = {(r['fixture'], r['name']): r for r in map(json.loads, stream) if r['group'] == 'negative'}
    if scope not in ('all-negative', 'all-typescript', 'corpus'):
        return candidates(affected.values(), scope == 'missed')
    # Compilation can discard an error even when the analysis checker found
    # it. Never restrict the standing check to known diagnostic differences.
    targets = []
    with (report / 'projects.jsonl').open() as stream:
        for fixture, name, group, _ in map(json.loads, stream):
            if (group == 'negative' or scope in ('all-typescript', 'corpus') and group in ('clean', 'configuration')
                    or scope == 'corpus' and group == 'recovery'):
                targets.append(affected.get((fixture, name), dict(fixture=fixture, name=name, group=group)))
    return sorted(targets, key=lambda r: (not r.get('silent'), not r.get('upstreamOnly'), r['fixture'], r['name']))


def reuse_answers(previous, destination, identity, programs):
    # A safety sweep may start before the companion analysis replay
    # finishes. Its inputs are content-addressed. The analysis provenance
    # flag belongs to the new report, never to the cached worker answer.
    old = json.loads((previous / 'manifest.json').read_bytes())
    def worker_key(manifest):
        return {k: v for k, v in manifest.items() if k != 'sameCompiler'}

    if worker_key(old) != worker_key(identity):
        raise ValueError('Different native captures, workers, compiler settings or libraries')
    for key in programs:
        source = previous / 'cache' / (key + '.json')
        path = destination / 'cache' / (key + '.json')
        if not path.exists() and source.is_file():
            save(path, source.read_bytes())


async def run_workers(args, folder, inputs, settings):
    queue = iter(inputs.items())
    completed = 0

    async def run(index):
        nonlocal completed
        with (folder / f'worker-{index}.log').open('ab', buffering=0) as log:
            worker, native = Compiler(args, log), Reference(args, log)
            try:
                for key, data in queue:
                    path = folder / 'cache' / (key + '.json')
                    cached = json.loads(path.read_bytes()) if path.exists() else {}
                    if not cached or cached.get('outcome') == 'worker-failure' or cached.get('nativeUnderRill') == 'unmeasured':
                        log.write(encode(key) + b'\n')
                        answer = json.loads(await native.request(encode(json.loads(data) | settings)))
                        outcome = json.loads(await worker.request(data))
                        outcome['nativeUnderRill'] = reference_result(answer)
                        outcome['nativeCompileResult'] = answer
                        if 'error' in outcome:
                            outcome['outcome'] = 'worker-failure'
                        save(path, encode(outcome))
                    completed += 1
                    if completed % 100 == 0 or completed == len(inputs):
                        print(completed, '/', len(inputs), 'distinct programs', flush=True)
            finally:
                await worker.close()
                await native.close()

    await asyncio.gather(*(run(i) for i in range(args.jobs)))


async def check(args):
    report = args.report or args.directory / args.label / 'comparison'
    risks = json.loads((report / 'diagnostic-risk.json').read_bytes())
    comparison = json.loads((report / 'summary.json').read_bytes())
    reference = comparison['reference']
    if risks['pin'] != PIN or risks['reference'] != reference or comparison['pending']:
        raise ValueError('Wrong or incomplete diagnostic comparison')
    source = json.loads((args.directory / args.label / 'manifest.json').read_bytes())
    if source['reference'] != json.loads((args.directory / 'native/manifest.json').read_bytes()):
        raise ValueError('Wrong native captures')
    binaries = [args.caldril, args.caldril.with_name('Caldril.TypeScript.Frontend.dll')]
    libraries = [args.std / 'Caldril.TypeScript.Runtime.rhil']
    hashes = {p.name: sha256(p.read_bytes()).hexdigest() for p in binaries + libraries}
    same = source['binaries']['Caldril.TypeScript.Frontend.dll'] == hashes['Caldril.TypeScript.Frontend.dll']
    if not same and not (args.recheck and args.out):
        raise ValueError('Use the same compiler as the checker report or --recheck and --out for a separate follow-up')
    targets = selection(report, args.scope)
    result = args.out or report / 'safety'
    result.mkdir(exist_ok=True, parents=True)
    settings = await reference_settings(args, result)
    identity = dict(reference=reference, pin=PIN, binaries=hashes, sameCompiler=same,
                    nativeCompiler=sha256(args.native.read_bytes()).hexdigest(),
                    settings=sha256(encode(settings)).hexdigest(), options=settings['options'])
    if (result / 'manifest.json').exists() and json.loads((result / 'manifest.json').read_bytes()) != identity:
        raise ValueError('Select a new output directory for a different compiler or risk report')
    save(result / 'manifest.json', encode(identity))
    programs, metadata = {}, []
    excluded, remapped = [], []
    previous = None
    for risk in targets:
        fixture, name = risk['fixture'], risk['name']
        if fixture != previous:
            native = json.loads(path_at(args.directory / 'native', fixture).read_bytes())
            configs = {c['name']: c for c in native['configs'] if not c.get('error')}
            previous = fixture
        config = configs[name]
        # Syntax takes priority over file extensions in compare.group.
        # Recheck every TS-only recovery case irrespective of fixture errors.
        if args.scope == 'corpus' and (reason := exclusion(config)):
            excluded.append(dict(fixture=fixture, name=name, reason=reason))
            continue
        if not config['diagnostics'] and args.scope not in ('all-typescript', 'corpus'):
            raise ValueError(f'Expected a native error for {fixture} {name}')
        inputs = project(config)
        data = encode(inputs)
        key = sha256(data).hexdigest()
        programs[key] = data
        changes = {f['path']: virtual_path(f['path']) for f in config['files']
                   if virtual_path(f['path']) != f['path']}
        if changes:
            remapped.append(dict(fixture=fixture, name=name, paths=changes))
        group = (risk['group'] if args.scope == 'corpus' or risk.get('group') in ('clean', 'configuration', 'recovery') else
                 'silent' if risk.get('silent') else 'partial' if risk.get('upstreamOnly') else
                 'unmeasured' if risk.get('unmeasured') else 'no-omission')
        missing = risk.get('missing', [])
        metadata.append(dict(fixture=fixture, name=name, hash=key, main=inputs['main'], group=group,
                             upstreamOnly=missing, fixtureErrors=config['diagnostics']))
    distinct = len(programs)
    if args.scope == 'corpus':
        if len(metadata) + len(excluded) != len(targets):
            raise ValueError('Corpus selection lost configurations')
        save(result / 'selected.jsonl', b''.join(encode(row) + b'\n' for row in metadata))
        save(result / 'excluded.jsonl', b''.join(encode(row) + b'\n' for row in excluded))
        save(result / 'remapped.jsonl', b''.join(encode(row) + b'\n' for row in remapped))
        print(f'{len(metadata)} TS-only configurations, {distinct} source sets, {len(excluded)} exclusions', flush=True)
    controls = reductions(programs)
    if args.reuse:
        reuse_answers(args.reuse, result, identity, programs)
    await run_workers(args, result, programs, settings)

    def response(meta):
        return json.loads((result / 'cache' / (meta['hash'] + '.json')).read_bytes())

    checks = [dict(**item, **response(item)) for item in controls]
    for row in checks:
        row['stages'] = stage_details(row)
        row['passed'] = regression_passed(row)
    save(result / 'reductions.jsonl', b''.join(encode(row) + b'\n' for row in checks))
    regressions = dict(stages=stage_score(checks), cases=len(checks), failed=sum(not r['passed'] for r in checks), **score(checks))
    counts = defaultdict(Counter)
    rows = []
    for meta in metadata:
        outcome = response(meta)
        counts[meta['group']][outcome['outcome']] += 1
        counts[meta['group']]['enteredLowering'] += bool(outcome.get('enteredLowering'))
        rows.append(dict(**meta, **outcome, stages=stage_details(outcome)))
    save(result / 'outcomes.jsonl', b''.join(encode(row) + b'\n' for row in sorted(rows, key=priority)))
    negative = risks['groups'].get('negative', {})
    stages = stage_score(rows)
    metric = dict(reductions=regressions, stages=stages, **score(rows))
    # The compiler uses the library for lookup without checking it as a
    # project file. Report its own diagnostics once, with their original spans.
    library_errors = sorted({tuple(d) for row in rows for d in row['nativeCompileResult'].get('libraryDiagnostics', [])})
    summary = dict(**identity, libraryDiagnostics=library_errors, emptyProjectLibraryDiagnostics=[], scope=args.scope, candidates=len(metadata), distinctInputs=distinct,
                   availableNegative=negative.get('configurations', 0), outcomes=counts,
                   unmeasured=negative.get('unmeasured', 0), **metric)
    if args.scope == 'corpus':
        exclusions = Counter(r['reason'] for r in excluded)
        summary['excludedMixedRecovery'] = exclusions['mixed-recovery']
        summary['excludedEmpty'] = exclusions['no-typescript-input']
        summary['remappedConfigurations'] = len(remapped)
        summary['distinctScore'] = score(list({r['hash']: r for r in rows}.values()))
        summary['fixtureGroups'] = comparison['groups']
        summary['profileReview'] = profile_review(rows, result)
    save(result / 'summary.json', (json.dumps(summary, indent=2, sort_keys=True) + '\n').encode())
    if same and not args.out:
        comparison['safety'] = dict(scope=args.scope, candidates=len(metadata),
                                    availableNegative=summary['availableNegative'], **metric)
        save(report / 'summary.json', (json.dumps(comparison, indent=2, sort_keys=True) + '\n').encode())
    print(f"Native tsc rejects the program, and Caldril produced a module    {metric['nativeRejectedRillProducedModule']}"
          f"    target 0    ({args.scope}, {len(rows)} configurations)")
    print(f"Native rejects under Caldril settings, reached lowering without a module    {metric['loweringWithoutModule']}")
    print('Native under Caldril settings', dict(metric['nativeUnderRill']))
    print('Native semantic rejections by raw checker coverage (distinct inputs)', stages['semantic'])
    print('Before profile, raw and project TS errors', stages['boundary'])
    print('Public TS matches on raw-silent rejections', stages['publicCoverageByChecker']['silent'])
    print('Native accepts by raw checker result (distinct inputs)', stages['accepted'])
    print('Raw checker errors in public TS diagnostics (distinct inputs)', stages['projection'])
    print('Profile library diagnostics with an empty project    0    target 0')
    print('Distinct library diagnostics with project sources', len(library_errors))
    print(f"Native tsc rejects the program, and Caldril produced a module    {regressions['nativeRejectedRillProducedModule']}"
          f"    target 0    ({len(checks)} reduced programs, {regressions['failed']} failed controls)")
    if not args.report_only and any((row.get('checkerErrors') or row.get('beforeProfileErrors')) and
                                    (row.get('enteredLowering') or row['outcome'] == 'module')
                                    for row in rows + checks):
        raise SystemExit('A TypeScript error observed before profile checking reached lowering')
    if regressions['failed'] and not args.report_only:
        raise SystemExit('Reduced program regression or reference drift. See safety/reductions.jsonl')
    if metric['inconclusive'] and not args.report_only:
        raise SystemExit('Incomplete safety comparison')
    failures = any(r['outcome'] in ('limit', 'internal-error', 'unsupported', 'worker-failure') or
                   r['nativeUnderRill'] == 'rejected' and (r['outcome'] == 'module' or r.get('enteredLowering'))
                   for r in rows)
    if args.strict and (failures or summary['unmeasured']):
        raise SystemExit('A rejected program reached lowering or a probe failed or reached a resource limit')
    if metric['nativeRejectedRillProducedModule'] and not args.report_only:
        raise SystemExit('Module safety target missed')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    parser.add_argument('--native', type=Path, required=True)
    parser.add_argument('--caldril', type=Path, required=True)
    parser.add_argument('--std', type=Path, required=True)
    parser.add_argument('--label', default='caldril')
    parser.add_argument('--report', type=Path)
    parser.add_argument('--out', type=Path)
    parser.add_argument('--recheck', action='store_true')
    parser.add_argument('--reuse', type=Path, help='Reuse answers with identical source hashes, binaries and settings')
    parser.add_argument('--timeout', type=int, default=120)
    parser.add_argument('--jobs', type=int, default=2)
    scope = parser.add_mutually_exclusive_group()
    scope.add_argument('--corpus', dest='scope', action='store_const', const='corpus',
                       help='All captured TypeScript-only configurations, including syntax recovery')
    scope.add_argument('--all-typescript', dest='scope', action='store_const', const='all-typescript')
    scope.add_argument('--include-partial', dest='scope', action='store_const', const='missed')
    scope.add_argument('--silent-only', dest='scope', action='store_const', const='silent')
    parser.set_defaults(scope='all-negative')
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument('--strict', action='store_true')
    mode.add_argument('--report-only', action='store_true')
    args = parser.parse_args()
    if args.jobs < 1:
        parser.error('--jobs must be positive')
    asyncio.run(check(args))
