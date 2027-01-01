#!/usr/bin/env python3
"""Collect checker results for every pinned compiler, conformance and transpile fixture."""
import argparse
import asyncio
from hashlib import sha256
import json
import os
import posixpath
from pathlib import Path
import re
import subprocess
import sys
import time

PIN = '502a981024b79219b447ed5f376a529df50118e3'
SUITES = 'compiler', 'conformance', 'transpile'
COMPILER = Path(__file__).resolve().parents[6]
TESTS = COMPILER / 'tests/Caldril.TypeScript.Frontend.Tests'
CONTROLS = TESTS / 'Checking'
RESPONSE_PREFIX = b'CALDRIL '


def fixtures(root):
    cases = root / 'tsc/testdata/tests/cases'
    return sorted(p.relative_to(cases).as_posix() for suite in SUITES
                  for p in (cases / suite).rglob('*') if p.suffix in ('.ts', '.tsx'))


def path_at(directory, key):
    return directory / (key + '.json')


def save(path, data):
    path.parent.mkdir(exist_ok=True, parents=True)
    temp = path.with_suffix('.tmp')
    temp.write_bytes(data)
    temp.replace(path)


def encode(result):
    # Escaped JSON preserves lone UTF-16 surrogates in input files.
    return json.dumps(result, separators=(',', ':')).encode()


# Follow tsc/internal/testrunner/test_case_parser.go at 502a981. The
# compiler's Program omits package manifests and symlinks that influenced
# resolution. Supply their source inputs to Caldril, never the resolved paths.
def virtual_files(source):
    def rooted(name):
        name = name.replace('\\', '/')
        if re.match('^[A-Za-z]:/', name):
            return posixpath.normpath(name)
        return posixpath.normpath(posixpath.join(directory, name))

    packages, links, javascript = {}, {}, []
    names = []
    isolated = no_implicit_refs = last_references = False
    directory, name = '/.src', ''
    directive = re.compile(r'^//[ \t\r\f]*@(\w+)[ \t\r\f]*:[ \t\r\f]*([^\r\n]*)')
    for line in source.replace('\r\n', '\n').split('\n'):
        match = directive.match(line)
        if not match:
            if name in packages:
                packages[name].append(line)
            if isolated and ('require(' in line or re.search(r'reference\spath', line)):
                last_references = True
            continue
        key, value = match[1].lower(), match[2].strip()
        if key == 'filename':
            name = value
            names.append(name)
            last_references = False
            if name.lower().endswith(('.js', '.mjs', '.cjs', '.jsx')):
                javascript.append(name)
            if posixpath.basename(name.replace('\\', '/')) == 'package.json':
                packages[name] = []
        elif key == 'checkorder':
            isolated = 'isolated' in value.lower()
        elif key == 'noimplicitreferences':
            no_implicit_refs = bool(value)
        elif key == 'currentdirectory':
            directory = posixpath.normpath(posixpath.join('/.src', value))
        elif key == 'link' and '->' in value:
            target, link = value.rsplit('->', 1)
            links[link.strip()] = target.strip()
        elif key == 'symlink' and name:
            for link in value.split(','):
                if link.strip():
                    links[link.strip()] = name
    result = dict(currentDirectory=directory, uncheckedJs=[rooted(name) for name in javascript],
                  packages={rooted(k): '\n'.join(lines).lstrip('\n') for k, lines in packages.items()},
                  symlinks={rooted(k): rooted(v) for k, v in links.items()})
    # compiler_runner.go visits toBeCompiled then otherFiles for baseline
    # queries. All isolated fixtures at this pin use the non-tsconfig branch.
    if isolated and len(names) > 1:
        if no_implicit_refs or last_references:
            names.insert(0, names.pop())
        result['inputOrder'] = [rooted(name) for name in names]
    return result


def inputs(config):
    # Never send native diagnostics, rendered types or symbol resolutions to Caldril.
    project = dict(name=config['name'], libs=config['libs'], options=config['options'],
                files=[{k: v for k, v in f.items() if k in ('path', 'text', 'external', 'skip')}
                       for f in config['files']])
    # The native runner encodes configuration values in its configured
    # filename. Every checkOrder fixture at the pin varies this option.
    match = re.search(r'[(,]checkorder=([a-z]+)[,)]', config['name'])
    if match:
        project['checkOrder'] = match[1]
    return project


class Worker:
    def __init__(self, args, log):
        self.child = None
        self.args, self.log = args, log
        self.seen = False

    async def start(self):
        if self.args.native:
            command = [self.args.native, '-test.run', '^TestRillChecker$', '-test.timeout', '0']
        else:
            command = ['dotnet', self.args.caldril, '-class',
                       'Caldril.TypeScript.Frontend.Tests.Checking.NativeCheckerTests', '-noColor']
        self.child = await asyncio.create_subprocess_exec(
            *command, stdin=asyncio.subprocess.PIPE, stdout=asyncio.subprocess.PIPE,
            limit=256 * 1024 * 1024, stderr=self.log,
            env=dict(os.environ, RILL_TS_UPSTREAM=str(self.args.upstream),
                     RILL_TS_CHECKER_STREAM='1', DOTNET_PROCESSOR_COUNT='1',
                     GOMAXPROCS='1', TS_TEST_PROGRAM_SINGLE_THREADED='true'))

    async def close(self):
        process = self.child
        if process is None:
            return
        self.child = None
        if process.returncode is None:
            process.kill()
        await process.communicate()

    async def exchange(self, data):
        if self.child is None:
            await self.start()
        process = self.child
        process.stdin.write(data + b'\n')
        await process.stdin.drain()
        while line := await process.stdout.readline():
            if line.startswith(RESPONSE_PREFIX):
                self.seen = True
                return line.removeprefix(RESPONSE_PREFIX).rstrip()
            self.log.write(line)
        raise BrokenPipeError('exit ' + str(await process.wait()))

    async def request(self, data):
        try:
            return await asyncio.wait_for(self.exchange(data), self.args.timeout)
        except (TimeoutError, BrokenPipeError, ConnectionResetError) as error:
            await self.close()
            if not self.seen and not isinstance(error, TimeoutError):
                raise RuntimeError(f'Worker stopped before first response. See {self.log.name}') from error
            message = 'timeout' if isinstance(error, TimeoutError) else f'worker stopped ({error})'
            return encode(dict(error=message))

    async def fixture(self, key, reference):
        if self.args.native:
            raw = await self.request(key.encode())
            if not raw.startswith(b'{"fixture":'):
                result = json.loads(raw)
                result['fixture'] = key
                return encode(result)
            return raw
        result = dict(fixture=key, configs=[])
        case = self.args.upstream / 'tsc/testdata/tests/cases' / key
        extra = virtual_files(case.read_bytes().decode('utf-8-sig', errors='replace'))
        for config in reference.get('configs') or []:
            trial = dict(name=config['name'])
            if config.get('error'):
                trial['error'] = 'no native program'
            else:
                trial.update(json.loads(await self.request(encode(inputs(config) | extra))))
            result['configs'].append(trial)
        return encode(result)


async def collect(args):
    root = args.upstream
    if subprocess.check_output(['git', '-C', root, 'rev-parse', 'HEAD']).decode().strip() != PIN:
        sys.exit(f'Expected upstream {PIN}')
    keys = fixtures(root)
    if len(keys) != 13212:
        sys.exit(f'Expected 13212 upstream fixtures, found {len(keys)}')
    if args.only:
        selected = set(args.only.read_text().splitlines())
        if unknown := selected.difference(keys):
            sys.exit(f'Unknown fixtures {sorted(unknown)[:3]}')
        keys = [key for key in keys if key in selected]
    if args.filter:
        keys = [key for key in keys if re.search(args.filter, key)]
    if not keys:
        sys.exit('No fixtures selected')
    if args.sample:
        keys = sorted(keys, key=lambda key: sha256(key.encode()).digest())[:args.sample]
    directory = args.output / ('native' if args.native else args.label)
    if args.caldril and directory == args.output / 'native':
        sys.exit('Use a separate directory for Caldril')
    directory.mkdir(exist_ok=True, parents=True)
    executable = args.native or args.caldril
    binaries = [executable] if args.native else [executable, executable.with_name('Caldril.TypeScript.Frontend.dll')]
    version = {p.name: sha256(p.read_bytes()).hexdigest() for p in binaries}
    manifest = directory / 'manifest.json'
    identity = dict(pin=PIN, binaries=version)
    if args.caldril:
        identity['reference'] = json.loads((args.output / 'native/manifest.json').read_bytes())
    if manifest.exists() and json.loads(manifest.read_bytes()) != identity:
        sys.exit(f'{directory} belongs to different binaries. Choose a new run or label.')
    save(manifest, encode(identity))
    todo = [k for k in keys if args.force or not path_at(directory, k).exists()]
    # Vary which suites run first on independent workers while keeping a stable order.
    todo.sort(key=lambda k: sha256(k.encode()).digest(), reverse=True)
    start = time.monotonic()
    total = len(todo)
    finished = 0
    print(f'{directory}: {len(keys)} selected, {total} pending', flush=True)

    async def run(index):
        nonlocal finished
        with (directory / f'worker-{index}.log').open('ab', buffering=0) as log:
            worker = Worker(args, log)
            try:
                while todo:
                    key = todo.pop()
                    source = path_at(args.output / 'native', key)
                    reference = None
                    if args.caldril:
                        if args.follow:
                            deadline = time.monotonic() + args.follow
                            while not source.exists() and time.monotonic() < deadline:
                                await asyncio.sleep(.2)
                        reference = json.loads(source.read_bytes())
                        if reference['fixture'] != key:
                            raise ValueError(key)
                    log.write(b'\n' + key.encode() + b'\n')
                    result = await worker.fixture(key, reference)
                    save(path_at(directory, key), result)
                    finished += 1
                    if finished in (1, 10, 50, total) or finished % 500 == 0:
                        elapsed = time.monotonic() - start
                        print(f'{finished}/{total} {elapsed:.1f}s {key}', flush=True)
            finally:
                await worker.close()

    async with asyncio.TaskGroup() as group:
        for i in range(args.jobs):
            group.create_task(run(i))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('output', type=Path)
    parser.add_argument('--upstream', default=os.getenv('RILL_TS_UPSTREAM'), type=Path,
                        required='RILL_TS_UPSTREAM' not in os.environ)
    side = parser.add_mutually_exclusive_group(required=True)
    side.add_argument('--native', type=Path)
    side.add_argument('--caldril', type=Path)
    parser.add_argument('--label', default='caldril', help='subdirectory for Caldril output')
    parser.add_argument('--jobs', default=2, type=int)
    parser.add_argument('--timeout', default=60, type=float, help='seconds per native fixture or Caldril project')
    parser.add_argument('--follow', type=float, help='wait this many seconds per pending oracle result')
    parser.add_argument('--only', type=Path, help='file of fixture names, one per line')
    parser.add_argument('--filter', help='regular expression over suite-relative paths')
    parser.add_argument('--sample', type=int, help='first N cases by SHA-256 of path')
    parser.add_argument('--force', action='store_true', help='recollect selected completed cases')
    args = parser.parse_args()
    if min(args.jobs, args.timeout) <= 0 or not re.fullmatch('[a-zA-Z0-9_-]+', args.label):
        parser.error('Use a positive timeout, positive job count and simple run label')
    args.upstream = args.upstream.resolve()
    asyncio.run(collect(args))
