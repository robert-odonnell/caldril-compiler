#!/usr/bin/env python3
"""Run the fixed-settings safety workers on fixtures with no native program.

This is a separate source-set measurement. The original configuration failures
remain unavailable in the diagnostic, type, symbol and overload comparisons.
"""
import argparse
import asyncio
from collections import Counter
from hashlib import sha256
import json
from pathlib import Path
import subprocess
from tempfile import TemporaryDirectory

from collect import PIN, encode, fixtures, path_at, save
from safety import priority, project, reference_settings, run_workers, score
from safety_stages import stage_details, stage_score


# Call the very same virtual-file parser as testrunner.makeUnitsFromTest, before
# option validation. An overlay keeps the helper inside Go's internal import
# boundary and leaves the pinned checkout untouched.
PARSE_UNITS = r'''package main

import (
    "encoding/json"
    "os"

    "github.com/microsoft/TypeScript/tsc/internal/testrunner"
    "github.com/microsoft/TypeScript/tsc/internal/tspath"
    "github.com/microsoft/TypeScript/tsc/internal/vfs/osvfs"
)

type unit struct {
    Path string `json:"path"`
    Text string `json:"text"`
}

func main() {
    var names []string
    if err := json.NewDecoder(os.Stdin).Decode(&names); err != nil { panic(err) }
    encoder := json.NewEncoder(os.Stdout)
    for _, name := range names {
        path := tspath.RootedFilePathFromNormalized(os.Args[1] + "/" + name)
        contents, ok := osvfs.FS().ReadFile(path)
        if !ok { panic(name) }
        files, links, cwd, _, err := testrunner.ParseTestFilesAndSymlinks(
            contents, name, func(file, text string, _ map[string]string) (unit, error) {
                return unit{file, text}, nil
            })
        if err != nil { panic(err) }
        base := tspath.RootedDirectoryPathFromNormalized("/.src")
        if cwd != "" { base = tspath.ToRootedDirectoryPath(cwd, base) }
        for i, file := range files {
            files[i].Path = tspath.ToRootedFilePath(file.Path, base).AsString()
        }
        if err := encoder.Encode(map[string]any{
            "fixture":name, "files":files, "links":links,
        }); err != nil { panic(err) }
    }
}
'''


def parse_units(upstream, names):
    root = upstream.resolve() / 'tsc'
    with TemporaryDirectory() as tmp:
        source = Path(tmp) / 'main.go'
        source.write_text(PARSE_UNITS)
        overlay = Path(tmp) / 'overlay.json'
        overlay.write_bytes(encode({'Replace': {str(root / 'internal/rillunits/main.go'): str(source)}}))
        output = subprocess.check_output(
            ['go', 'run', '-overlay', overlay, './internal/rillunits', (root / 'testdata/tests/cases').as_posix()],
            cwd=root, input=encode(names))
    records = [json.loads(line) for line in output.splitlines()]
    if [item['fixture'] for item in records] != names:
        raise ValueError('Unexpected fixture parser output')
    return records


def failures(capture):
    rows = [dict(kind='native-config', name=c['name'], error=c['error'])
            for c in capture.get('configs') or [] if c.get('error')]
    if capture.get('error') or not capture.get('configs'):
        rows.append(dict(kind='native-fixture', name='', error=capture.get('error') or 'no configurations'))
    return rows


def inventory(root, upstream):
    if subprocess.check_output(['git', '-C', upstream, 'rev-parse', 'HEAD']).decode().strip() != PIN:
        raise ValueError(f'Expected upstream {PIN}')
    manifest = json.loads((root / 'manifest.json').read_bytes())
    keys = fixtures(upstream)
    if manifest['pin'] != PIN or len(keys) != 13212:
        raise ValueError('Wrong pin or incomplete upstream inventory')
    hashes = {}
    if 'provenance' in manifest:
        records = (root / 'provenance.jsonl').read_bytes()
        if sha256(records).hexdigest() != manifest['provenance']:
            raise ValueError('Wrong provenance for native captures')
        hashes = {row['fixture']: row['sha256'] for row in map(json.loads, records.splitlines())}
        if sorted(hashes) != keys:
            raise ValueError('Incomplete native capture inventory')
    missing = {}
    for fixture in keys:
        raw = path_at(root, fixture).read_bytes()
        capture = json.loads(raw)
        if capture['fixture'] != fixture or hashes and hashes[fixture] != sha256(raw).hexdigest():
            raise ValueError(f'Wrong native capture for {fixture}')
        if issues := failures(capture):
            missing[fixture] = issues
    return manifest, missing


def recover(units, missing):
    programs, targets, excluded = {}, [], []
    for record in units:
        fixture = record['fixture']
        row = dict(fixture=fixture, name='', unavailable=missing[fixture])
        # As in harnessutil.CompileFilesEx, a second virtual file of the
        # same name replaces the text. Keep the original root position.
        files = {}
        for file in record['files']:
            path = file['path']
            if path in files:
                row.setdefault('overwritten', []).append(path)
            files[path] = file
        metadata = [p for p in files if Path(p).name.lower() in ('package.json', 'tsconfig.json')]
        sources = [f for p, f in files.items() if p not in metadata]
        other = [f['path'] for f in sources if not f['path'].lower().endswith(('.ts', '.tsx', '.mts', '.cts'))]
        if metadata:
            row['metadata'] = metadata
        if other or not sources or record['links']:
            reason = 'non-typescript' if other else 'no-sources' if not sources else 'symlinks'
            excluded.append(dict(**row, reason=reason, other=other, links=record['links']))
            continue
        inputs = project(dict(files=sources))
        data = encode(inputs)
        key = sha256(data).hexdigest()
        programs[key] = data
        targets.append(dict(**row, hash=key, main=inputs['main'], group='unavailable'))
    if len(excluded) + len(targets) != len(missing):
        raise ValueError('Incomplete supplemental inventory')
    return programs, targets, excluded


def failed(row, strict):
    rejected = row['nativeUnderRill'] == 'rejected' or row.get('checkerErrors') or row.get('beforeProfileErrors')
    if rejected and (row['outcome'] == 'module' or row.get('enteredLowering')):
        return True
    return (row['nativeUnderRill'] == 'unmeasured' or
            row['outcome'] in ('worker-failure', 'unsupported', 'internal-error') or
            strict and row['outcome'] == 'limit')


async def check(args):
    result = args.out
    result.mkdir(exist_ok=True, parents=True)
    manifest, missing = inventory(args.directory / 'native', args.upstream)
    programs, targets, excluded = recover(parse_units(args.upstream, list(missing)), missing)
    settings = await reference_settings(args, result)
    binaries = [args.caldril, args.caldril.with_name('Caldril.TypeScript.Frontend.dll'),
                args.std / 'Caldril.TypeScript.Runtime.rhil']
    identity = dict(pin=PIN, reference=manifest, settings=sha256(encode(settings)).hexdigest(),
                    options=settings['options'], nativeCompiler=sha256(args.native.read_bytes()).hexdigest(),
                    binaries={p.name: sha256(p.read_bytes()).hexdigest() for p in binaries},
                    inventory=sha256(encode([targets, excluded])).hexdigest())
    if (result / 'manifest.json').exists() and json.loads((result / 'manifest.json').read_bytes()) != identity:
        raise ValueError('Choose a new output directory for changed inputs or workers')
    save(result / 'manifest.json', encode(identity))
    save(result / 'excluded.jsonl', b''.join(encode(row) + b'\n' for row in excluded))
    save(result / 'inputs.jsonl', b''.join(data + b'\n' for data in programs.values()))
    await run_workers(args, result, programs, settings)
    rows = []
    for item in targets:
        value = json.loads((result / 'cache' / (item['hash'] + '.json')).read_bytes())
        rows.append(dict(**item, **value, stages=stage_details(value)))
    save(result / 'outcomes.jsonl', b''.join(encode(row) + b'\n' for row in sorted(rows, key=priority)))
    # Several original configurations can have the same source set. Count
    # one result per fixture and keep all failed configurations as metadata.
    library_errors = sorted({tuple(d) for row in rows for d in row['nativeCompileResult'].get('libraryDiagnostics', [])})
    summary = dict(pin=PIN, libraryDiagnostics=library_errors, failures=Counter(r['kind'] for issues in missing.values() for r in issues),
                   fixtures=len(missing), excluded=Counter(e['reason'] for e in excluded),
                   attemptedFixtures=len(rows), distinctInputs=len(programs),
                   resourceLimits=[r['fixture'] for r in rows if r['outcome'] == 'limit'],
                   outcomes=Counter(r['outcome'] for r in rows), stages=stage_score(rows), **score(rows))
    save(result / 'summary.json', (json.dumps(summary, indent=2, sort_keys=True) + '\n').encode())
    print(json.dumps({k: v for k, v in summary.items() if k != 'stages'}, indent=2))
    if not args.report_only and any(failed(row, args.strict) for row in rows):
        raise SystemExit('Rejected program reached lowering, probe failed, or resource limit in strict mode')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    for arg in ('upstream', 'native', 'caldril', 'std', 'out'):
        parser.add_argument('--' + arg, type=Path, required=True)
    parser.add_argument('--timeout', type=int, default=60, help='Seconds per worker request')
    parser.add_argument('--jobs', type=int, default=1)
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument('--strict', action='store_true', help='Also fail on compiler resource limits')
    mode.add_argument('--report-only', action='store_true')
    args = parser.parse_args()
    if args.jobs < 1 or args.timeout < 1:
        parser.error('--jobs and --timeout must be positive')
    asyncio.run(check(args))
