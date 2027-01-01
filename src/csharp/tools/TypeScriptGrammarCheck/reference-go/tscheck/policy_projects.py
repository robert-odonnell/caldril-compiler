#!/usr/bin/env python3
"""Collect Exercism projects for policy review without compiling or executing them.

Write the capture outside the compiler checkout.
"""
import argparse
from collections import Counter
import json
from pathlib import Path
import re
from tempfile import NamedTemporaryFile

from collect import encode

LOCAL_GROUPS = ('Exercism', 'Exercism-original')


def directory(root, *names):
    for name in names:
        root = root / name
        if root.is_symlink() or not root.is_dir():
            raise ValueError(f'Missing or unsafe project directory: {root}')
    return root


def read(path):
    if path.is_symlink() or not path.is_file():
        raise ValueError(f'Missing or unsafe project file: {path}')
    # Match the compiler's BOM handling without translating CRLFs.
    return path.read_bytes().decode('utf-8-sig')


def files(root, names):
    # Each Exercism project has a flat source directory. Never follow a path
    # supplied by a manifest outside the directory containing the sources.
    if not names:
        raise ValueError(f'Empty source list: {root}')
    for name in names:
        if not isinstance(name, str) or not re.fullmatch(r'[A-Za-z0-9_][A-Za-z0-9_.-]*\.ts', name):
            raise ValueError(f'Unsafe source name in {root}: {name!r}')
    if len({name.casefold() for name in names}) != len(names):
        raise ValueError(f'Duplicate declared source in {root}')
    actual = {p.name for p in root.glob('*.ts')}
    if actual != set(names):
        raise ValueError(f'Source list mismatch in {root}: missing {sorted(set(names) - actual)}, '
                         f'undeclared {sorted(actual - set(names))}')
    return [dict(path=name, text=read(root / name)) for name in names]


def exercism(compiler):
    root = directory(compiler, 'tests', 'Caldril.TypeScript.Frontend.Tests', 'Exercism')
    # Read only the simple manifest layout used by ExercismCorpusTests.
    # A new directive needs an explicit decision about project inputs.
    projects = []
    for child in root.iterdir():
        if child.is_dir() or child.is_symlink():
            project = directory(root, child.name)
            projects.append(project)
            variant = project / 'original'
            if variant.exists() or variant.is_symlink():
                projects.append(directory(project, 'original'))
    if not projects:
        raise ValueError(f'No Exercism projects in {root}')
    for project in sorted(projects, key=lambda p: p.relative_to(root).as_posix()):
        manifests = list(project.glob('*.rproj'))
        if len(manifests) != 1:
            raise ValueError(f'Expected one project manifest in {project}')
        lines = read(manifests[0]).splitlines()
        if (len(lines) < 5 or not lines[0].startswith('module: ') or lines[1] != 'language: typescript'
                or not lines[2].startswith('main: ') or lines[3] != 'files:'
                or any(not line.startswith('  ') for line in lines[4:])):
            raise ValueError(f'Unexpected Exercism manifest layout: {manifests[0]}')
        main = lines[2].removeprefix('main: ')
        names = [line.strip() for line in lines[4:]]
        if main not in names:
            raise ValueError(f'Undeclared entry file in {manifests[0]}')
        corpus = 'Exercism-original' if project.parent != root else 'Exercism'
        yield dict(corpus=corpus, id=project.relative_to(root).as_posix(), main=main,
                   files=files(project, names))


def generate(compiler, out):
    if out.resolve().is_relative_to(compiler.resolve()):
        raise ValueError(f'Use a scratch output outside {compiler}')
    rows = list(exercism(compiler))
    out.parent.mkdir(parents=True, exist_ok=True)
    stream = NamedTemporaryFile(dir=out.parent, delete=False)
    temp = Path(stream.name)
    try:
        with stream:
            for row in rows:
                stream.write(encode(row) + b'\n')
        temp.replace(out)
    finally:
        temp.unlink(missing_ok=True)
    return dict(Counter(row['corpus'] for row in rows))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--compiler', type=Path, required=True, help='caldril-compiler checkout')
    parser.add_argument('--out', type=Path, required=True, help='scratch JSON Lines output')
    args = parser.parse_args()
    try:
        print(json.dumps(generate(args.compiler, args.out), sort_keys=True))
    except (ValueError, OSError) as error:
        parser.error(str(error))
