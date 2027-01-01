#!/usr/bin/env python3
"""Audit native checker captures against the pinned .types files, independently of Caldril.

Read every .types file, including alternative configurations and baselines
whose fixture was never captured. A row must occur in the right virtual file,
source line and traversal position with the exact printed expression and type.
"""
import argparse
from collections import Counter
from difflib import SequenceMatcher
import json
from pathlib import Path
import re
import subprocess

from collect import PIN, SUITES


# See tsc/internal/testutil/tsbaseline/{type_symbol_baseline,util}.go.
HEADER = re.compile(r'//// \[tests/cases/(.*)\] ////')
SECTION = re.compile(r'=== (.*) ===')
PREFIX = re.compile(r'/\.(?:ts|lib|src)/|bundled:///libs/|file:///\./(?:ts|lib|src)/')


def printed(text):
    return PREFIX.sub(lambda m: 'file:///' if m[0].startswith('file:') else '', text)


def sections(lines):
    result = []
    for line in lines:
        if header := SECTION.fullmatch(line):
            result.append((header[1], []))
        elif result:
            result[-1][1].append(line)
    return result


def legacy_copy(path):
    """Find the variant predating @checkOrder, preserving other options."""
    if 'checkorder=default' not in path.name:
        return None
    stem, _, variants = path.stem.rpartition('(')
    options = variants.removesuffix(')').split(',')
    if 'checkorder=default' not in options:
        return None
    options.remove('checkorder=default')
    suffix = '(' + ','.join(options) + ')' if options else ''
    candidate = path.with_name(stem + suffix + '.types')
    return candidate if candidate.is_file() else None


def legacy_mapping(path):
    """Map every row in the older copy to its zero-based row in the current section.

    The pin retains 25 older files after adding @checkOrder variants.
    23 are byte-identical. Two fixtures grew by insertions. Match the source
    lines and type rows together so a changed type cannot be silently ignored.
    """
    old = legacy_copy(path)
    if not old:
        return None
    before = old.read_bytes().decode('utf-8').split('\r\n')
    after = path.read_bytes().decode('utf-8').split('\r\n')
    if before[0] != after[0]:
        raise ValueError(f'Different fixture headers for {old} and {path}')
    mapping = []
    for (source, body), (current, lines) in zip(sections(before), sections(after), strict=True):
        if source != current:
            raise ValueError(f'Different sections for {old} and {path}')
        matcher = SequenceMatcher(None, body, lines, autojunk=False)
        row = 0
        indexes = []
        for op, _, _, start, end in matcher.get_opcodes():
            if op not in ('equal', 'insert'):
                raise ValueError(f'Changed or deleted rows in {old} at {source}')
            for line in lines[start:end]:
                if line.startswith('>') and ' : ' in line:
                    if op == 'equal':
                        indexes.append(row)
                    row += 1
        mapping.append(indexes)
    return ('identical' if before == after else 'subset'), mapping


def baseline_rows(lines, source):
    # Upstream weaves source lines, blank separators and type rows together.
    # A source line can itself start with ">" and contain " : " (conditional
    # types in particular). Match the source before treating it as a record.
    code = re.split(r'[\r\u2028\u2029]|\r?\n', printed(source))
    index = 0
    for at, line in enumerate(lines):
        if index < len(code) and code[index] == line:
            index += 1
        elif line.startswith('>') and ' : ' in line:
            yield index - 1, line
        elif line or (at + 1 < len(lines) and lines[at + 1].startswith('>') and
                      ' : ' in lines[at + 1] and (index >= len(code) or code[index] != lines[at + 1])):
            # Repeated or redirected @filename sections print different
            # source text but use the canonical file's query results. A
            # blank immediately preceding a record is always a source line.
            index += 1


def captured_rows(file):
    data = file['text'].encode('utf-16-le', 'surrogatepass')
    facts = file['facts']
    for (_, end, _, typ), (line, start) in zip(facts['types'], facts['sites'], strict=True):
        expr = data[2 * start:2 * end].decode('utf-16-le', 'surrogatepass')
        expr = re.sub(r'\r?\n', '', expr)
        yield line, printed(f'>{expr} : '), printed(typ)


def compare_section(path, lines, file, counts, indexes=None):
    expected = list(baseline_rows(lines, file['text']))
    captured = list(captured_rows(file))
    if indexes is not None:
        expected = [expected[i] for i in indexes]
        captured = [captured[i] for i in indexes if i < len(captured)]
    # A printed expression or type can contain " : ". Use the scanner's
    # expression extent to distinguish a changed display from a lost site.
    counts['sameSite'] += sum(line == pos and text.startswith(expr)
                              for (line, text), (pos, expr, _) in zip(expected, captured))
    actual = [(line, expr + typ) for line, expr, typ in captured]
    counts['records'] += len(expected)
    counts['captured'] += len(actual)
    counts['matched'] += sum(a == b for a, b in zip(expected, actual))
    if expected == actual:
        return None
    i = next((i for i, (a, b) in enumerate(zip(expected, actual)) if a != b),
             min(len(expected), len(actual)))
    if len(expected) != len(actual):
        reason = 'row-count'
    elif expected[i][0] != actual[i][0]:
        reason = 'source-line'
    elif Counter(expected) == Counter(actual):
        reason = 'row-order'
    elif expected[i][1].startswith(captured[i][1]):
        reason = 'type-display'
    else:
        reason = 'expression'

    def example(rows):
        if i < len(rows):
            line, text = rows[i]
            return [line, text[:300]]

    return dict(file=path, reason=reason, index=i, expected=len(expected), captured=len(actual),
                firstExpected=example(expected), firstCaptured=example(actual))


def uncovered_rows(body, text):
    # Even missing captures contribute to the denominator.
    code = Counter(re.split(r'\r?\n', text))
    rows = 0
    for line in body:
        if code[line]:
            code[line] -= 1
        elif line.startswith('>') and ' : ' in line:
            rows += 1
    return rows


def audit(upstream, native, output):
    root = upstream / 'tsc/testdata'
    baselines = root / 'baselines/reference'
    inventory = {(suite, p.name): p for suite in SUITES for p in (baselines / suite).glob('*.types')}
    counts = Counter(baselines=len(inventory))

    def issue(kind, **data):
        counts[kind] += 1
        print(json.dumps(dict(reason=kind, **data), sort_keys=True), file=output)

    def compare(path, fixture=None, config=None, legacy=None):
        lines = path.read_bytes().decode('utf-8', 'replace').split('\r\n')
        header = HEADER.fullmatch(lines[0])
        if not header or not header[1].startswith(path.parent.name + '/') or '..' in Path(header[1]).parts:
            issue('invalid-header', baseline=path.name)
            return
        name = path.stem + Path(header[1]).suffix
        if config is None or header[1] != fixture or name != config['name']:
            error = 'missing-capture' if config is None else 'wrong-fixture'
            config = {}
        else:
            error = config.get('error')
        if legacy:
            name = legacy_copy(path).stem + Path(header[1]).suffix
            kind, mapping = legacy
            n = sum(map(len, mapping))
            issue('legacy-' + kind, fixture=header[1], name=name, current=path.name, records=n)
            counts['legacyRecords'] += n
        fixture = header[1]
        issues = []
        files = {printed(f['path']): f for f in config.get('files') or []}
        # The baseline visits TestFiles. The program may only have one
        # source file for two different paths to the same package version.
        redirects = {printed(k): printed(v) for k, v in config.get('redirects', {}).items()}
        visited = set()
        for section, (key, body) in enumerate(sections(lines)):
            indexes = mapping[section] if legacy else None
            counts['sections'] += 1
            target = redirects.get(key, key)
            if target != key:
                counts['redirectedSections'] += 1
            if target not in files:
                source = root / 'tests/cases' / fixture
                text = source.read_bytes().decode('utf-8', 'replace') if source.exists() else ''
                n = len(indexes) if legacy else uncovered_rows(body, text)
                counts['records'] += n
                counts['uncovered'] += n
                issues.append(dict(file=key, reason='missing-file', expected=n))
                continue
            file = files[target]
            if target in visited:
                counts['repeatedSections'] += 1
                counts['replayedRecords'] += len(indexes) if legacy else len(file['facts']['types'])
            visited.add(target)
            for query, start, end, _, detail in file['facts'].get('errors', []):
                if query == 'type':
                    issues.append(dict(file=key, reason='probe-failed', start=start, end=end, error=detail))
            if diff := compare_section(key, body, file, counts, indexes):
                issues.append(diff)
        # Supplemental files (for example /.lib/react16.d.ts) are still
        # queried by the checker comparison, outside the baseline's scope.
        if not legacy:
            for key in files.keys() - visited:
                counts['supplementalFiles'] += 1
                counts['supplementalRecords'] += len(files[key]['facts']['types'])
        if error or issues:
            issue('failed' if error else 'different', fixture=fixture, name=name,
                  error=error, sections=issues)
        else:
            counts['exact'] += 1

    for suite in SUITES:
        for path in sorted((native / suite).rglob('*.json')):
            data = json.loads(path.read_bytes())
            fixture = data['fixture']
            if fixture != path.relative_to(native).with_suffix('').as_posix():
                raise ValueError(f'Wrong capture for {path}')
            if data.get('error'):
                issue('native-failure', fixture=fixture, error=data['error'])
            for config in data.get('configs') or []:
                name = config['name']
                baseline = inventory.pop((suite, Path(name).stem + '.types'), None)
                if baseline:
                    compare(baseline, fixture, config)
                    old = legacy_copy(baseline)
                    if old and inventory.pop((suite, old.name), None):
                        try:
                            mapping = legacy_mapping(baseline)
                        except ValueError as error:
                            issue('legacy-unmapped', fixture=fixture, name=old.name, error=str(error))
                            compare(old)
                        else:
                            compare(baseline, fixture, config, mapping)
                else:
                    # Transpile cases and @noTypesAndSymbols tests have no .types
                    # denominator. Keep those additional probes visible separately.
                    n = sum(len(file['facts']['types']) for file in config.get('files') or [])
                    counts['additionalRecords'] += n
                    issue('no-baseline', fixture=fixture, name=name, records=n, error=config.get('error'))
    for baseline in sorted(inventory.values()):
        compare(baseline)
    return dict(sorted(counts.items()))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('upstream', type=Path)
    parser.add_argument('native', type=Path)
    parser.add_argument('output', type=Path)
    args = parser.parse_args()
    manifest = json.loads((args.native / 'manifest.json').read_bytes())
    revision = subprocess.check_output(['git', '-C', args.upstream, 'rev-parse', 'HEAD']).decode().strip()
    if manifest['pin'] != PIN or revision != PIN:
        parser.error(f'Both the checkout and capture must be at {PIN}')
    with args.output.open('w', encoding='utf-8') as output:
        totals = audit(args.upstream, args.native, output)
    print(json.dumps(totals, sort_keys=True))
    # Check the inventory too, so deleting or failing to read a baseline cannot
    # improve the score. These counts include repeated virtual-file sections.
    if totals['baselines'] != 13386 or totals.get('records') != 638280 or totals.get('exact') != totals['baselines']:
        raise SystemExit(1)
