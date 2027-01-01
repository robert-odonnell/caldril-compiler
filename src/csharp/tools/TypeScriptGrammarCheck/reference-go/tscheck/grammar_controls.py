#!/usr/bin/env python3
"""Run fixed-setting grammar controls against native TypeScript and production compilation."""
import argparse
import asyncio
from collections import Counter
from hashlib import sha256
import json
from pathlib import Path

from collect import CONTROLS, PIN, encode, save
from safety import reference_settings, run_workers


def controls(rows):
    """Keep settings, expectations and diagnostics out of the compiler request."""
    result, inputs = [], {}
    for row in rows:
        if row['status'] != 'compile':
            continue
        if row.get('options'):
            raise ValueError('Compile controls must use the fixed compiler settings')
        main = row.get('path', 'main.ts')
        files = [dict(path=main, text=row['text']),
                 *(dict(path=f['path'], text=f['text']) for f in row.get('files', []))]
        data = encode(dict(main=main, files=files))
        key = sha256(data).hexdigest()
        inputs[key] = data
        result.append(dict(row, hash=key))
    if not result:
        raise ValueError('Missing compile controls')
    return result, inputs


def evaluate(row, answer):
    path, code = row.get('path', 'main.ts'), row['code']
    target = [path, code, row['start'], row['end']]
    syntax = row.get('phase') == 'syntax'
    native = answer.get('nativeCompileResult', {})
    errors = native.get('diagnostics', [])
    parse = native.get('syntax', [])
    public = any([d['path'], d['tsCode'], d['start'], d['end']] ==
                 [path, f'TS{code}', *target[2:]] for d in answer.get('diagnostics', []))
    observed = answer.get('nativeUnderRill') == 'rejected' and target in (parse if syntax else errors)
    isolated = observed and len(parse) + len(errors) == 1 and not native.get('libraryDiagnostics')
    raw = target in (answer.get('checkerErrors') or []) if not syntax else None
    passed = (observed and (raw if not syntax else public) and (public or not row.get('public', False))
              and answer.get('outcome') in ('rejected', 'refused') and answer.get('enteredLowering') is False)
    return dict(row, **answer, observed=observed, isolated=isolated,
                checkerMatch=raw, publicMatch=public, passed=passed)


async def check(args):
    folder = args.out
    folder.mkdir(parents=True, exist_ok=True)
    cases, inputs = controls(json.loads(args.controls.read_bytes()))
    settings = await reference_settings(args, folder)
    libraries = [args.std / 'Caldril.TypeScript.Runtime.rhil']
    identity = dict(pin=PIN, controls=sha256(args.controls.read_bytes()).hexdigest(),
                    nativeCompiler=sha256(args.native.read_bytes()).hexdigest(),
                    binaries={p.name: sha256(p.read_bytes()).hexdigest() for p in
                              [args.caldril, args.caldril.with_name('Caldril.TypeScript.Frontend.dll'), *libraries]},
                    settings=sha256(encode(settings)).hexdigest(), options=settings['options'])
    manifest = folder / 'manifest.json'
    if (folder / 'cache').exists() and (not manifest.exists() or json.loads(manifest.read_bytes()) != identity):
        raise ValueError('Select a fresh output directory for changed inputs')
    save(manifest, encode(identity))
    (folder / 'cache').mkdir(exist_ok=True)
    await run_workers(args, folder, inputs, settings)
    rows = [evaluate(row, json.loads((folder / 'cache' / (row['hash'] + '.json')).read_bytes()))
            for row in cases]
    save(folder / 'outcomes.jsonl', b''.join(encode(row) + b'\n' for row in rows))
    emitted = [row for row in rows if row['nativeUnderRill'] == 'rejected' and row['outcome'] == 'module']
    result = dict(cases=len(cases), distinctInputs=len(inputs), distinctCodes=len({r['code'] for r in cases}),
                  failedCodes=[r['code'] for r in rows if not r['passed']],
                  nativeMatches=sum(r['observed'] for r in rows), isolated=sum(r['isolated'] for r in rows),
                  isolatedPassed=sum(r['isolated'] and r['passed'] for r in rows),
                  checkerMatches=sum(r['checkerMatch'] is True for r in rows),
                  publicMatches=sum(r['publicMatch'] for r in rows),
                  syntax=sum(r['checkerMatch'] is None for r in rows),
                  outcomes=Counter(r['outcome'] for r in rows),
                  nativeRejectedRillProducedModule=len(emitted),
                  distinctEmittedInputs=len({r['hash'] for r in emitted}), target=0)
    save(folder / 'summary.json', (json.dumps(result, sort_keys=True, indent=2) + '\n').encode())
    print(json.dumps(result, sort_keys=True))
    if result['failedCodes']:
        raise SystemExit('Grammar control failed')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--controls', type=Path, default=CONTROLS / 'grammar-coverage.json')
    for arg in ('out', 'caldril', 'native', 'std'):
        parser.add_argument('--' + arg, type=Path, required=True)
    parser.add_argument('--jobs', type=int, default=2)
    parser.add_argument('--timeout', type=int, default=90)
    args = parser.parse_args()
    if min(args.timeout, args.jobs) < 1:
        parser.error('Timeout and jobs must be positive')
    asyncio.run(check(args))
