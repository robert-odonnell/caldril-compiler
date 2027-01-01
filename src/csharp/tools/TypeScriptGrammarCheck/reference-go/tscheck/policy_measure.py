#!/usr/bin/env python3
"""Check local project manifests with the same independent native and compile workers."""
import argparse
import asyncio
from collections import Counter
from hashlib import sha256
import json
from pathlib import Path

from collect import PIN, encode, save
from policy_projects import LOCAL_GROUPS
from profile_review import summarize
from safety import project, reference_settings, run_workers, score
from safety_stages import stage_details, stage_score


def projects(lines):
    programs, selected = {}, {}
    for row in map(json.loads, lines):
        if row['corpus'] not in LOCAL_GROUPS:
            raise ValueError(f"Unknown corpus {row['corpus']}")
        identity = row['corpus'], row['id']
        if identity in selected or not row['files']:
            raise ValueError(f'Invalid or duplicate project {identity}')
        data = project(row)
        data['main'] = row['main']
        if not any(f['path'] == data['main'] for f in data['files']):
            raise ValueError(f'Missing main source for {identity}')
        body = encode(data)
        key = sha256(body).hexdigest()
        programs[key] = body
        selected[identity] = dict(hash=key, group=row['corpus'], fixture=row['id'], name='', main=data['main'])
    if not programs:
        raise ValueError('No projects')
    return programs, selected


async def check(args):
    folder = args.out
    folder.mkdir(parents=True, exist_ok=True)
    with args.input.open('rb') as source:
        programs, metadata = projects(source)
    settings = await reference_settings(args, folder)
    files = [args.native, args.caldril, args.caldril.with_name('Caldril.TypeScript.Frontend.dll'),
             args.std / 'Caldril.TypeScript.Runtime.rhil']
    identity = dict(pin=PIN, settings=sha256(encode(settings)).hexdigest(), options=settings['options'],
                    binaries={f.name: sha256(f.read_bytes()).hexdigest() for f in files})
    manifest = folder / 'manifest.json'
    if manifest.exists() and json.loads(manifest.read_bytes()) != identity:
        raise ValueError('Choose a fresh directory for new binaries or settings')
    save(manifest, encode(identity))
    # Local source stays private. Keep input envelopes separate from results.
    save(folder / 'inputs.jsonl', b''.join(encode(dict(hash=key, **json.loads(body))) + b'\n'
                                            for key, body in sorted(programs.items())))
    await run_workers(args, folder, programs, settings)
    rows = []
    for item in metadata.values():
        answer = json.loads((folder / 'cache' / (item['hash'] + '.json')).read_bytes())
        rows.append(dict(**item, **answer, stages=stage_details(answer)))
    save(folder / 'outcomes.jsonl', b''.join(encode(row) + b'\n' for row in rows))
    result = {}
    for group in sorted({r['group'] for r in rows}):
        cases = [r for r in rows if r['group'] == group]
        out = folder / group
        out.mkdir(exist_ok=True)
        result[group] = dict(projects=len(cases), outcomes=Counter(r['outcome'] for r in cases),
                             profileReview=summarize(cases, out), stages=stage_score(cases), **score(cases))
        print(group, len(cases), result[group]['nativeUnderRill'], result[group]['profileReview'])
    save(folder / 'summary.json', (json.dumps(result, indent=2, sort_keys=True) + '\n').encode())
    if any(s['inconclusive'] or s['nativeRejectedRillProducedModule'] for s in result.values()):
        raise SystemExit('A native rejection produced a module or a project was unmeasured')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    for field in ('input', 'out', 'native', 'caldril', 'std'):
        parser.add_argument('--' + field, type=Path, required=True)
    parser.add_argument('--jobs', type=int, default=2)
    parser.add_argument('--timeout', type=int, default=240)
    args = parser.parse_args()
    if min(args.jobs, args.timeout) < 1:
        parser.error('Jobs and timeout must be positive')
    asyncio.run(check(args))
