#!/usr/bin/env python3
"""Inventory same-settings syntax failures, separately from syntax-clean checker parity."""
import argparse
import asyncio
from collections import Counter
from hashlib import sha256
from itertools import chain, islice
import json
from pathlib import Path

from collect import PIN, Worker, encode, path_at, save
from isolate import Lines
from safety import Compiler, Reference, project, reference_result, reference_settings, virtual_path


def digest(path):
    with path.open('rb') as f:
        h = sha256()
        for chunk in iter(lambda: f.read(1 << 20), b''):
            h.update(chunk)
        return h.hexdigest()


def compare(expected, observed):
    """Keep code, path, both UTF-16 offsets and multiplicity. None is not silence."""
    left = Counter(map(tuple, expected))
    if observed is None:
        return dict(state='unmeasured', expected=sum(left.values()), missing=None, extra=None)
    right = Counter(map(tuple, observed))
    missing, extra = left - right, right - left
    state = 'partial' if missing and right else 'silent' if missing else 'covered' if left else 'none'
    return dict(state=state, expected=sum(left.values()), observed=sum(right.values()),
                matched=sum((left & right).values()), missing=sorted(missing.elements()), extra=sorted(extra.elements()))


def classify(row, syntax):
    native = row['nativeCompileResult']
    if reference_result(native) != 'rejected' or not native['syntax']:
        raise ValueError('Expected a fixed-settings syntax rejection')
    parser = compare(native['syntax'], syntax)
    checker = compare(native['diagnostics'], row.get('checkerErrors'))
    damaged = {r[0] for r in syntax or []}
    # ParsedSources.Parse(recover:false) supplies an empty SourceFile when
    # parsing failed. An empty checker list cannot prove a miss on that file.
    unavailable = [d for d in checker['missing'] or [] if syntax is None or d[0] in damaged]
    return dict(hash=row['hash'], fixture=row['fixture'], name=row['name'], outcome=row['outcome'],
                enteredLowering=row.get('enteredLowering'), syntax=parser, recovery=checker,
                damagedFileMisses=unavailable, nativeSyntax=native['syntax'], nativeDiagnostics=native['diagnostics'],
                observedSyntax=syntax, checkerErrors=row.get('checkerErrors'))


def inventory(directory, captures, safety):
    origin = json.loads((safety / 'summary.json').read_bytes())
    seen, groups, sources = set(), {}, {}
    fingerprints = {}
    with (safety / 'outcomes.jsonl').open('rb') as stream:
        for row in map(json.loads, stream):
            key, fixture, name = row['hash'], row['fixture'], row['name']
            if (fixture, name) in seen:
                raise ValueError('Repeated safety configuration')
            seen.add((fixture, name))
            native = row.get('nativeCompileResult') or {}
            signature = (row['outcome'], native.get('syntax'), native.get('diagnostics'), row.get('checkerErrors'))
            if signature != fingerprints.setdefault(key, signature):
                raise ValueError('Conflicting safety answers')
            if not native.get('syntax'):
                continue
            if Path(fixture).is_absolute() or '..' in Path(fixture).parts:
                raise ValueError('Expected relative fixture names')

            def capture(folder):
                data = json.loads(path_at(folder, fixture).read_bytes())
                if data['fixture'] != fixture:
                    raise ValueError('Wrong fixture')
                return next((c for c in data.get('configs', []) if c['name'] == name and not c.get('error')), None)

            source = project(capture(directory / 'native'))
            if sha256(encode(source)).hexdigest() != key:
                raise ValueError('Source mismatch')
            # NativeProgram records the raw ParseForAnalysis diagnostics
            # before option-dependent checking. Never infer parser codes by
            # subtracting checker errors from the public profile diagnostics.
            raw = capture(captures)
            syntax = None
            if raw is not None and isinstance(raw.get('syntax'), list):
                if [virtual_path(f['path']) for f in raw['files']] != [f['path'] for f in source['files']]:
                    raise ValueError('Wrong parser inputs')
                syntax = [[virtual_path(p), c, a, b] for p, c, a, b in raw['syntax']]
            if key not in groups:
                groups[key] = classify(row, syntax) | dict(configurations=[])
                sources[key] = source
            elif groups[key]['observedSyntax'] != syntax:
                raise ValueError('Conflicting parser observations')
            groups[key]['configurations'].append([fixture, name])
    if len(seen) != origin['candidates'] or len(fingerprints) != origin['distinctInputs'] or (
            len(groups) != origin['stages']['native']['syntax']):
        raise ValueError('Incomplete safety report')
    return list(groups.values()), sources


def counts(rows):
    def metric(key):
        return dict(states=Counter(r[key]['state'] for r in rows),
                    **{k: sum(r[key].get(k, 0) for r in rows) for k in ('expected', 'matched', 'observed')},
                    **{k: sum(len(r[key][k] or []) for r in rows) for k in ('missing', 'extra')})
    return dict(inputs=len(rows), configurations=sum(len(r['configurations']) for r in rows),
                syntax=metric('syntax'), recovery=metric('recovery'),
                damagedFileMisses=sum(len(r['damagedFileMisses']) for r in rows),
                outcomes=Counter(r['outcome'] for r in rows),
                nativeRejectedRillProducedModule=sum(r['outcome'] == 'module' for r in rows),
                loweringWithoutModule=sum(bool(r['enteredLowering']) and r['outcome'] != 'module' for r in rows))


def targets(rows):
    for r in rows:
        for phase in ('syntax', 'recovery'):
            for target, n in Counter(r[phase]['missing'] or []).items():
                damaged = phase == 'recovery' and target in r['damagedFileMisses']
                yield dict(hash=r['hash'], fixture=r['fixture'], phase=phase, target=target,
                           occurrences=n, damaged=damaged, state=r[phase]['state'])


def one_error(answer, phase, target):
    syntax = phase == 'syntax'
    return (reference_result(answer) == 'rejected' and not answer.get('libraryDiagnostics') and
            answer['syntax'] == ([list(target)] if syntax else []) and
            answer['diagnostics'] == ([] if syntax else [list(target)]))


async def isolate(site, source, settings, native, compiler, parser, folder, attempts):
    lines = Lines(source)
    phase, target = site['phase'], site['target']
    # Preserve the exact target across a change of phase. For a semantic
    # witness the reducer must remove ALL native syntax errors.
    trials = lines.candidates(target, lines.sites(site['original']), lines.sites(site['observed']))
    if len(site['original']) == 1:
        trials = chain(islice(trials, attempts - 1), [('original', 0, source)])
    count = 0
    for method, blanked, sample in islice(trials, attempts):
        count += 1
        answer = json.loads(await native.request(encode(sample | settings)))
        if reference_result(answer) == 'unmeasured':
            return dict(status='inconclusive', attempts=count, reason=answer.get('error', 'native'))
        if not one_error(answer, phase, target):
            continue
        data = encode(sample)
        key = sha256(data).hexdigest()
        save(path_at(folder / 'programs', key), data)
        result = json.loads(await compiler.request(data))
        raw = json.loads(await parser.request(encode(dict(files=sample['files'], libs=[], options=dict(noCheck=True)))))
        syntax = raw.get('syntax')
        observed = syntax if phase == 'syntax' else result.get('checkerErrors')
        status = 'measured'
        if result.get('outcome') not in ('refused', 'rejected', 'module') or syntax is None or observed is None:
            status = 'inconclusive'
        elif phase == 'recovery' and any(d[0] == target[0] for d in syntax):
            status = 'damaged'
        return dict(status=status, attempts=count, method=method, blankedLines=blanked,
                    isolatedHash=key, nativeCompileResult=answer, observedSyntax=syntax,
                    targetChecked=list(target) in observed if status == 'measured' else None,
                    parserFailure=raw.get('error'), **result)
    return dict(status='uncovered', attempts=count,
                reason='attempt-limit' if next(trials, None) else 'not-isolated' if count else 'no-reduction')


def tally(results):
    return dict(targets=len(results), statuses=Counter(r['status'] for r in results),
                attempts=sum(r.get('attempts', 0) for r in results),
                isolated=sum('isolatedHash' in r for r in results),
                checked=sum(r.get('targetChecked') is True for r in results),
                missed=sum(r.get('targetChecked') is False for r in results),
                outcomes=Counter(r['outcome'] for r in results if 'outcome' in r),
                nativeRejectedRillProducedModule=sum(r.get('outcome') == 'module' for r in results),
                loweringWithoutModule=sum(bool(r.get('enteredLowering')) and r.get('outcome') != 'module' for r in results))


async def check(args):
    folder = args.out
    folder.mkdir(exist_ok=True, parents=True)
    manifest = json.loads((args.safety / 'manifest.json').read_bytes())
    captures = json.loads((args.captures / 'manifest.json').read_bytes())
    if (manifest['pin'] != PIN or captures['pin'] != PIN or
            json.loads((args.directory / 'native/manifest.json').read_bytes())['pin'] != PIN or
            any(manifest['binaries'].get(k) != v for k, v in captures['binaries'].items())):
        raise ValueError('Use identical Caldril parser and safety builds and the pinned reference')
    identity = dict(safety=manifest, inputs=digest(args.safety / 'outcomes.jsonl'),
                    isolate=args.isolate, attempts=args.attempts, includeDamaged=args.include_damaged)
    if args.isolate:
        files = [args.caldril, args.caldril.with_name('Caldril.TypeScript.Frontend.dll'),
                 args.std / 'Caldril.TypeScript.Runtime.rhil']
        hashes = {p.name: digest(p) for p in files}
        if (manifest['nativeCompiler'] != digest(args.native) or
                any(v != manifest['binaries'][k] for k, v in hashes.items() if k.endswith('.rhil'))):
            raise ValueError('Wrong native compiler or Caldril libraries')
        settings = await reference_settings(args, folder)
        if manifest['settings'] != sha256(encode(settings)).hexdigest():
            raise ValueError('Compiler settings changed')
        identity.update(binaries=hashes, reducer=digest(Path(__file__)))
    if (folder / 'manifest.json').exists() and json.loads((folder / 'manifest.json').read_bytes()) != identity:
        raise ValueError('Use a fresh output folder')
    rows, sources = inventory(args.directory, args.captures, args.safety)
    save(folder / 'manifest.json', encode(identity))
    save(folder / 'inventory.jsonl', b''.join(encode(r) + b'\n' for r in rows))
    scope = counts(rows)
    save(folder / 'scope.json', encode(scope))
    print(json.dumps(scope), flush=True)
    if not args.isolate:
        return
    todo = sorted(targets(rows), key=lambda s: (s['damaged'], s['state'] != 'silent', s['phase'] != 'recovery',
                                                 s['fixture'], s['target']))
    by_hash = {r['hash']: r for r in rows}
    results = []
    with (folder / 'worker.log').open('ab', buffering=0) as log:
        parser_args = argparse.Namespace(**(vars(args) | dict(native=None)))
        compiler, native, parser = Compiler(args, log), Reference(args, log), Worker(parser_args, log)
        try:
            for site in todo:
                key, phase = site['hash'], site['phase']
                cache = path_at(folder / 'trials', sha256(encode([key, phase, site['target']])).hexdigest())
                if site['damaged'] and not args.include_damaged:
                    result = dict(status='skipped-damaged')
                elif cache.exists():
                    result = json.loads(cache.read_bytes())
                else:
                    r = by_hash[key]
                    inputs = site | dict(original=r['nativeSyntax'] + r['nativeDiagnostics'],
                                         observed=(r['observedSyntax'] or []) + (r['checkerErrors'] or []))
                    result = await isolate(inputs, sources[key], settings, native, compiler, parser, folder, args.attempts)
                    save(cache, encode(result))
                results.append(site | result)
                if len(results) % 100 == 0:
                    print(len(results), tally(results), flush=True)
        finally:
            await native.close()
            await compiler.close()
            await parser.close()
    report = dict(scope=scope, **tally(results))
    for phase in ('syntax', 'recovery'):
        report[phase] = tally([r for r in results if r['phase'] == phase])
    save(folder / 'outcomes.jsonl', b''.join(encode(r) + b'\n' for r in results))
    save(folder / 'summary.json', (json.dumps(report, indent=2, sort_keys=True) + '\n').encode())
    print(report)
    if report['nativeRejectedRillProducedModule'] or report['loweringWithoutModule']:
        raise SystemExit('An isolated native error reached lowering or produced a module')


if __name__ == '__main__':
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('directory', type=Path)
    for option in ('safety', 'captures', 'out'):
        p.add_argument('--' + option, type=Path, required=True)
    for option in ('native', 'caldril', 'std', 'upstream'):
        p.add_argument('--' + option, type=Path)
    p.add_argument('--isolate', action='store_true')
    p.add_argument('--include-damaged', action='store_true', help='Also reduce diagnostics on unparsed files')
    p.add_argument('--timeout', type=int, default=12)
    p.add_argument('--attempts', type=int, default=2)
    args = p.parse_args()
    if min(args.attempts, args.timeout) < 1 or (args.isolate and not all([args.native, args.std, args.caldril, args.upstream])):
        p.error('Use positive limits and supply --native, --caldril, --std, --upstream for isolation')
    asyncio.run(check(args))
