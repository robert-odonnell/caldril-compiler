#!/usr/bin/env python3
# Fetches the repositories of repositories.txt and the types of the packages they import, as far as they are not there yet:
#
#   pull.py <repositories> <types> [name ...]
#
# Each repository comes to <repositories>/<name>, at its commit and without its history, and its types to
# <types>/<name>/node_modules. Then `hil repository <repositories>/<name> --packages <types>/<name>/node_modules --out <file>`
# describes one, and files.txt is a small set of all.
#
# It only reads and downloads. Nothing of a repository or a package is run, and of a package only the declaration files and
# package.json are unpacked. A package has the version that the lock files name, or else the latest.
import collections, concurrent.futures, io, json, os, posixpath, re, shutil, subprocess, sys, tarfile, threading, urllib.error, urllib.request

HERE = os.path.dirname(os.path.abspath(__file__))
REGISTRY = 'https://registry.npmjs.org/'
TYPES = ('.d.ts', '.d.mts', '.d.cts')
# What the runtime has itself, and no package.
BUILT_IN = set('''assert async_hooks buffer child_process cluster console constants crypto dgram diagnostics_channel dns domain
    events fs http http2 https inspector module net os path perf_hooks process punycode querystring readline repl stream
    string_decoder sys timers tls trace_events tty url util v8 vm wasi worker_threads zlib test'''.split())
IMPORT = re.compile(r'''(?:\bfrom|\bimport|\bimport\s*\(|\brequire\s*\(|^\s*declare\s+module)\s*['"]([^'"\n]+)['"]''', re.M)
REFERENCE = re.compile(r'''^\s*///\s*<reference\s+types\s*=\s*["']([^"']+)["']''', re.M)
NAME = re.compile(r'^(@[\w.-]+/)?\w[\w.-]*$', re.A)
VERSION = re.compile(r'^(\d+)\.(\d+)\.(\d+)(-[\w.-]+)?(\+[\w.-]+)?$', re.A)


def git(directory, *arguments):
    environment = {**os.environ, 'GIT_LFS_SKIP_SMUDGE': '1', 'GIT_TERMINAL_PROMPT': '0'}
    return subprocess.run(['git', '-c', 'core.hooksPath=/dev/null', '-c', 'credential.helper=', '-C', directory, *arguments], capture_output=True, text=True, check=True, env=environment).stdout


def read(path):
    try:
        with open(path, encoding='utf-8', errors='replace') as file:
            return file.read()
    except OSError:
        return ''


def parsed(text):
    try:
        value = json.loads(text)
    except ValueError:
        return {}
    return value if isinstance(value, dict) else {}


# ---- repositories -------------------------------------------------------------------------------

def repository(address, commit, directory):
    if os.path.isdir(directory + '/.git'):
        if git(directory, 'rev-parse', 'HEAD').strip() == commit:
            return 'there'
        if git(directory, 'status', '--porcelain'):
            return 'left alone: it is at another commit and has changes'
    else:
        os.makedirs(directory, exist_ok=True)
        git(directory, 'init', '-q')
        git(directory, 'remote', 'add', 'origin', f'https://github.com/{address}.git')
    git(directory, 'fetch', '-q', '--depth', '1', 'origin', commit)
    git(directory, 'checkout', '-q', '--detach', commit)
    return 'fetched'


# ---- packages -----------------------------------------------------------------------------------

# The package that a name in an import means, or none where it is a file or the runtime's own.
def package(name):
    parts = name.split('/')
    named = '/'.join(parts[:2]) if name.startswith('@') else parts[0]
    return named if NAME.match(named) and named not in BUILT_IN and (not name.startswith('@') or len(parts) > 1) else None


def imports(text):
    return {named for named in map(package, IMPORT.findall(text) + REFERENCE.findall(text)) if named}


def order(version):
    major, minor, patch, preview, _ = VERSION.match(version).groups()
    return int(major), int(minor), int(patch), preview is None, preview or ''


# The versions of each package that the lock files of a repository name.
def locked(directory, files):
    found = collections.defaultdict(set)
    for file in files:
        name = posixpath.basename(file)
        text = read(f'{directory}/{file}') if name in ('pnpm-lock.yaml', 'yarn.lock', 'package-lock.json', 'bun.lock') else ''
        if name == 'pnpm-lock.yaml':
            pairs = re.findall(r"^  '?/?((?:@[\w.-]+/)?[\w.-]+)[@/](\d+\.\d+\.\d+[\w.+-]*?)(?:\(|_|'?:)", text, re.M)
        elif name == 'yarn.lock':
            pairs = re.findall(r'^"?((?:@[\w.-]+/)?[\w.-]+)@[^\n]*:\n(?:  [^\n]*\n)*?  version:? "?([^"\n]+)"?', text, re.M)
        elif name == 'package-lock.json':
            entries = parsed(text).get('packages') or {}
            pairs = [(entry.get('name') or path.rsplit('node_modules/', 1)[1], entry.get('version') or '') for path, entry in entries.items() if 'node_modules/' in path]
        else:
            pairs = re.findall(r'^\s*"[^"]+": \["((?:@[\w.-]+/)?[\w.-]+)@(\d[^"]*)"', text, re.M)
        for named, version in pairs:
            if VERSION.match(version):
                found[named].add(version)
    return found


class Packages:
    def __init__(self, cache):
        self.cache, self.lock, self.fetched = cache, threading.Lock(), {}

    @staticmethod
    def download(address):
        for _ in range(3):
            try:
                with urllib.request.urlopen(urllib.request.Request(address, headers={'User-Agent': 'types-reader'}), timeout=90) as answer:
                    return answer.read()
            except urllib.error.HTTPError as error:
                if error.code in (403, 404, 410):
                    return None
            except OSError:
                pass
        return None

    def version(self, name, known, is_imported):
        # From 7 on the package of TypeScript has no types of the compiler for others to use.
        if name == 'typescript':
            return max((one for one in known if order(one)[0] < 7), key=order, default='5.9.3')
        if known:
            return max(known, key=order)
        # What only the types of a package name, and no lock file has, is mostly an example.
        latest = parsed(self.download(REGISTRY + name.replace('/', '%2F') + '/latest') or b'{}').get('version', '') if is_imported else ''
        return latest if VERSION.match(latest) else None

    # The directory with the types of a package, which is made once, whoever asks.
    def fetch(self, name, version):
        directory = f'{self.cache}/{name}@{version}'
        with self.lock:
            is_first = directory not in self.fetched
            done = self.fetched.setdefault(directory, threading.Event())
        if not is_first:
            done.wait()
            return directory
        try:
            if not os.path.exists(directory + '/.done'):
                self.unpack(self.download(f'{REGISTRY}{name}/-/{name.split("/")[-1]}-{version}.tgz'), directory)
            return directory
        finally:
            done.set()

    @staticmethod
    def unpack(data, directory):
        os.makedirs(directory, exist_ok=True)
        try:
            with tarfile.open(fileobj=io.BytesIO(data or b''), mode='r:gz') as archive:
                for member in archive:
                    # The first directory is the package's own, whatever it is called.
                    parts = posixpath.normpath(member.name).split('/')[1:]
                    if not member.isfile() or not parts or '..' in parts or not (parts[-1].endswith(TYPES) or parts[-1] == 'package.json'):
                        continue
                    path = os.path.join(directory, *parts)
                    os.makedirs(os.path.dirname(path), exist_ok=True)
                    with open(path, 'wb') as file:
                        shutil.copyfileobj(archive.extractfile(member), file)
        except (tarfile.TarError, OSError, EOFError):
            pass  # A package that is not there, or is no archive, has no types.
        open(directory + '/.done', 'w').close()


def declarations(directory):
    return [os.path.join(at, file) for at, _, files in os.walk(directory) for file in files if file.endswith(TYPES)]


def types(directory, commit, target, packages, pool):
    if read(target + '/commit').strip() == commit:
        return 'there'
    files = git(directory, 'ls-files').split('\n')
    known, own, wanted = locked(directory, files), set(), {'@types/node'}
    for file in files:
        if posixpath.basename(file) == 'package.json':
            manifest = parsed(read(f'{directory}/{file}'))
            own.add(manifest.get('name'))
            for field in ('dependencies', 'devDependencies'):
                wanted |= {name for name in manifest.get(field) or {} if name.startswith('@types/')}
        elif file.endswith(('.ts', '.tsx', '.mts', '.cts')):
            wanted |= imports(read(f'{directory}/{file}'))
    if 'deno.json' in files:
        wanted.add('@types/deno')
    # What the repository has under that name in a directory of its own comes from there.
    wanted -= own

    def bring(name):
        version = packages.version(name, known.get(name, ()), name in wanted)
        if version is None:
            return name, None, [], set()
        place = packages.fetch(name, version)
        found = declarations(place)
        return name, place, found, {more for file in found for more in imports(read(file))}

    found, seen, todo = {}, set(), set(wanted)
    while todo:
        seen |= todo
        more = set()
        for name, place, has, asked in pool.map(bring, sorted(todo)):
            more |= asked
            if has:
                found[name] = place
            elif not name.startswith('@types/'):
                apart = '@types/' + name.lstrip('@').replace('/', '__')
                more.add(apart)
                if name in wanted:
                    wanted.add(apart)
        todo = more - seen - own
    shutil.rmtree(target, ignore_errors=True)
    for name, place in found.items():
        # One copy of a version is enough for all.
        shutil.copytree(place, f'{target}/node_modules/{name}', copy_function=os.link)
    with open(target + '/commit', 'w') as file:
        file.write(commit + '\n')
    return f'types of {len(found)} packages'


def main():
    if len(sys.argv) < 3:
        sys.exit('pull.py <repositories> <types> [name ...]')
    repositories, target, only = os.path.abspath(sys.argv[1]), os.path.abspath(sys.argv[2]), set(sys.argv[3:])
    listed = [line.split() for line in read(HERE + '/repositories.txt').splitlines() if line and not line.startswith('#')]
    if unknown := only - {address.split('/')[1] for address, _ in listed}:
        sys.exit(f'not in repositories.txt: {", ".join(sorted(unknown))}')
    failed, packages = 0, Packages(target + '/.cache')
    with concurrent.futures.ThreadPoolExecutor(24) as pool:
        for address, commit in listed:
            name = address.split('/')[1]
            if only and name not in only:
                continue
            directory = f'{repositories}/{name}'
            try:
                state = repository(address, commit, directory)
                if not state.startswith('left'):
                    state += ', ' + types(directory, commit, f'{target}/{name}', packages, pool)
            except subprocess.CalledProcessError as error:
                failed, state = failed + 1, 'failed: ' + error.stderr.strip()
            print(f'{name}: {state}', flush=True)
    sys.exit(1 if failed else 0)


main()
