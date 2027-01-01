#!/usr/bin/env python3
"""Recheck selected programs before relaxing a profile rule (profile §1, rule 4).

Old outcomes select sources and isolated targets only. A host diagnostic,
profile refusal or different checker error cannot cover a missing TS error.
"""
import argparse
import asyncio
from collections import Counter
from hashlib import sha256
import json
from pathlib import Path
import re

from collect import PIN, encode, path_at, save
from safety import project, reference_settings, run_workers
from safety_stages import stage_details, stage_score


def selection(args):
    folder = args.isolation or args.safety
    manifest = json.loads((folder / 'manifest.json').read_bytes())
    summary = json.loads((folder / 'summary.json').read_bytes())
    data = (folder / 'outcomes.jsonl').read_bytes()
    rows = [json.loads(line) for line in data.splitlines()]
    total = len(rows)
    if args.isolation:
        manifest = manifest['safety']
        rows = [r for r in rows if 'isolatedHash' in r]
        if total != summary['targets'] or len(rows) != summary['isolated']:
            raise ValueError('Incomplete isolation outcomes')
        field = 'isolatedHash'
    else:
        if not args.captures or json.loads((args.captures / 'manifest.json').read_bytes())['pin'] != PIN:
            raise ValueError('Supply --captures pointing to the pinned native capture directory')
        if (total != summary['candidates'] or len({(r['fixture'], r['name']) for r in rows}) != total or
                len({r['hash'] for r in rows}) != summary['distinctInputs']):
            raise ValueError('Incomplete safety outcomes')
        field = 'hash'
    if manifest['pin'] != PIN:
        raise ValueError('Original comparison used a different TypeScript revision')
    native = sha256(args.native.read_bytes()).hexdigest()
    changed = manifest['nativeCompiler'] != native
    if changed and not args.recheck:
        raise ValueError('A rebuilt native host at the same pin requires --recheck')

    available = {r[field] for r in rows}
    selected = available if args.only is None else set(args.only.read_text().splitlines())
    if not selected or selected - available or not all(re.fullmatch('[0-9a-f]{64}', h) for h in selected):
        raise ValueError('Expected a nonempty selection of known program hashes')
    programs, metadata = {}, {}
    previous = None
    for row in sorted(rows, key=lambda r: (r['fixture'], r['name'])):
        key, fixture, name = row[field], row['fixture'], row['name']
        if key not in selected:
            continue
        if args.isolation:
            saved = path_at(folder / 'programs', key).read_bytes()
            if sha256(saved).hexdigest() != key:
                raise ValueError(f'Source mismatch for isolated program {key}')
            source = json.loads(saved)
            target = row['target']
            if not target or row['nativeCompileResult']['diagnostics'] != [target]:
                raise ValueError(f'Invalid original target for {key}')
        else:
            if Path(fixture).is_absolute() or '..' in Path(fixture).parts:
                raise ValueError('Expected relative fixture names')
            if previous != fixture:
                captured = json.loads(path_at(args.captures, fixture).read_bytes())
                configs = {c['name']: c for c in captured['configs'] if not c.get('error')}
                previous = fixture
            source, target = configs[name], None
        # Reconstruct the same input envelope, excluding answers and options.
        sample = encode(project(source))
        if sha256(sample).hexdigest() != key:
            raise ValueError(f'Source mismatch for {fixture} {name}')
        programs[key] = sample
        item = metadata.setdefault(key, dict(hash=key, target=target, origins=[]))
        if item['target'] != target:
            raise ValueError(f'Conflicting targets for {key}')
        item['origins'].append([fixture, name])
    identity = dict(pin=PIN, nativeCompiler=native, originalNativeCompiler=manifest['nativeCompiler'],
                    nativeCompilerChanged=changed, input=sha256(data).hexdigest(),
                    scope=field, available=len(available), selected=len(selected), withoutProgram=total - len(rows),
                    selection=sha256(encode(sorted(selected))).hexdigest())
    return programs, metadata, identity


def assess(row):
    stages = stage_details(row)
    failures = []
    if (stages['native'] not in ('semantic', 'accepted') or stages['checker'] == 'unmeasured' or
            not isinstance(row.get('beforeProfileErrors'), list) or not isinstance(row.get('enteredLowering'), bool) or
            stages['projection'] == 'unmeasured' or row.get('outcome') not in ('rejected', 'refused', 'module')):
        failures.append('incomplete')
    if row['target'] is not None and stages['native'] != 'unmeasured' and (
            stages['native'] != 'semantic' or row['nativeCompileResult']['diagnostics'] != [row['target']]):
        failures.append('stale-target')
    if stages['missing']:
        failures.append('missing-checker-error')
    if stages['reachedLowering'] and (stages['native'] in ('semantic', 'syntax') or
                                      stages['checkerErrorsReachedLowering'] or stages['beforeProfileErrorsReachedLowering']):
        failures.append('unsafe-lowering')
    return dict(row, stages=stages, failures=failures, passed=not failures)


async def check(args):
    programs, metadata, identity = selection(args)
    folder = args.out
    folder.mkdir(parents=True, exist_ok=True)
    if any(folder.iterdir()):
        raise ValueError('Choose an empty output directory for a fresh replay')
    settings = await reference_settings(args, folder)
    files = [args.caldril, args.caldril.with_name('Caldril.TypeScript.Frontend.dll'),
             args.std / 'Caldril.TypeScript.Runtime.rhil']
    identity.update(binaries={p.name: sha256(p.read_bytes()).hexdigest() for p in files},
                    settings=sha256(encode(settings)).hexdigest(), options=settings['options'])
    save(folder / 'manifest.json', encode(identity))
    await run_workers(args, folder, programs, settings)
    rows = [assess(dict(**metadata[key], **json.loads(path_at(folder / 'cache', key).read_bytes())))
            for key in sorted(programs)]
    save(folder / 'outcomes.jsonl', b''.join(encode(row) + b'\n' for row in rows))
    stages = stage_score(rows)
    failed = sum(not row['passed'] for row in rows)
    # Positive controls do not establish coverage of a TypeScript rejection.
    no_negative = not stages['native']['semantic']
    report = dict(**identity, stages=stages, failed=failed, noNegativeControl=no_negative,
                  passed=not failed and not no_negative, outcomes=Counter(r['outcome'] for r in rows),
                  failures=Counter(reason for r in rows for reason in r['failures']),
                  missingCheckerCodes=Counter(f'TS{d[1]}' for r in rows for d in r['stages']['missing'] or []),
                  missingAtBoundaryCodes=Counter(f'TS{d[1]}' for r in rows for d in r['stages']['missingAtBoundary'] or []),
                  nativeRejectedRillProducedModule=stages['unsafeModules'], target=0)
    save(folder / 'summary.json', (json.dumps(report, indent=2, sort_keys=True) + '\n').encode())
    print('Raw checker coverage of native rejections', stages['semantic'])
    print('Native tsc rejects the program, and Caldril produced a module   ', stages['unsafeModules'], '   target 0')
    print('Allowance precondition', 'passed' if report['passed'] else 'failed', dict(report['failures']))
    if not report['passed'] and not args.report_only:
        raise SystemExit('Incomplete checker coverage or invalid controls. See summary.json and outcomes.jsonl')
    return report


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    scope = parser.add_mutually_exclusive_group(required=True)
    scope.add_argument('--isolation', type=Path, help='Historical isolation directory including programs/')
    scope.add_argument('--safety', type=Path, help='Complete safety directory including outcomes.jsonl')
    parser.add_argument('--captures', type=Path, help='Native capture directory for --safety')
    parser.add_argument('--only', type=Path, help='One isolatedHash (--isolation) or hash (--safety) per line')
    parser.add_argument('--out', type=Path, required=True, help='Empty directory for this replay')
    parser.add_argument('--native', type=Path, required=True)
    parser.add_argument('--caldril', type=Path, required=True)
    parser.add_argument('--std', type=Path, required=True)
    parser.add_argument('--timeout', type=int, default=75)
    parser.add_argument('--jobs', type=int, default=2)
    parser.add_argument('--recheck', action='store_true', help='Allow a rebuilt native host at the same upstream pin')
    parser.add_argument('--report-only', action='store_true', help='Record failed controls without a failing exit status')
    args = parser.parse_args()
    if min(args.timeout, args.jobs) < 1:
        parser.error('Timeout and jobs must be positive')
    try:
        asyncio.run(check(args))
    except (OSError, ValueError, KeyError) as error:
        parser.error(str(error))
