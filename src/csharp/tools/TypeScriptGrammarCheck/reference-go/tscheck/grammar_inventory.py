#!/usr/bin/env python3
"""Audit the pinned checker grammar and scanner regexp diagnostic families by code.

A source reference is a candidate, not proof. A verified negative requires the
named xUnit theory to pass for this code and the native worker to reproduce its
declared code and UTF-16 span. Keep regex and checker uses of TS1005 separate.
"""
import argparse
import asyncio
from collections import Counter, defaultdict
import csv
from hashlib import sha256
import json
from pathlib import Path
import re
import subprocess
from xml.etree import ElementTree as xml

from collect import COMPILER, CONTROLS, PIN, TESTS, encode, save
from safety import Reference, reference_result, reference_settings

FRONT = COMPILER / 'src/csharp/Caldril.TypeScript.Frontend'
FAMILIES = ('grammar', 'regex')


def go_functions(file):
    # These pinned Go files use gofmt, with top-level functions at column zero.
    # Retain complete function bodies and original line numbers, including lines
    # inside closures. Skip tests, comments, quoted strings and package imports.
    text = file.read_text(encoding='utf-8')
    text = re.sub(r"""//[^\n]*|/\*.*?\*/|"(?:[^"\\\n]|\\.)*"|'(?:[^'\\\n]|\\.)*'|`[^`]*`""",
                  lambda m: ' ' + '\n' * m[0].count('\n'), text, flags=re.S)
    groups = defaultdict(list)
    name = ''
    for number, line in enumerate(text.splitlines(), 1):
        match = re.match(r'^func (?:\([^)]*\) )?(\w+)', line)
        if match:
            name = match[1]
        if name:
            groups[name].append((number, line))
        if line.startswith('}'):
            name = ''
    return groups


def references(folder, file, function, lines):
    """Select diagnostic references, including values passed into grammar helpers."""
    if folder == 'scanner':
        if file != 'regexp.go' and function not in ('ReScanSlashToken', 'scanEscapeSequence', 'scanUnicodeEscape'):
            return
        family, include_body = 'regex', True
    else:
        family = 'grammar'
        include_body = (file == 'grammarchecks.go' or function.startswith('checkGrammar') or
                        function in ('GetResolutionModeOverride', 'getVerbatimModuleSyntaxErrorMessage'))
    # Outside grammarchecks.go the pin passes message variants selected by
    # core.IfElse and by branch assignments. Follow the relevant variables,
    # excluding other diagnostics in those (often large) checking functions.
    variable = re.compile(r'\b(?:grammarErrorOnNode|checkGrammarModuleElementContext)\(\w+, (\w+)[,)]')
    inputs = {m[1] for _, line in lines for m in variable.finditer(line)}
    assignment = False
    for number, line in lines:
        if not include_body:
            match = re.search(r'\b(\w+)\s*:?=\s*(?:core\.IfElse\(|diagnostics\.)', line)
            if match and match[1] in inputs:
                assignment = True
            if not assignment and not re.search(r'\b(?:grammarError|checkGrammar)\w*\(', line):
                continue
            if assignment and not line.rstrip().endswith(','):
                assignment = False
        for key in re.findall(r'\bdiagnostics\.(\w+)', line):
            if key in ('Message', 'CategoryMessage'):
                continue
            related = any(s in line for s in ('AddRelatedInfo(', 'relatedMessage =', 'relatedInfo :='))
            yield family, key, related, f'{folder}/{file}:{number}@{function}'


def upstream_inventory(internal):
    dictionary = (internal / 'diagnostics/diagnostics_generated.go').read_text(encoding='utf-8')
    messages = {key: (int(num), category) for key, num, category in re.findall(
        r'^var (\w+) = &Message\{code: (\d+), category: Category(\w+)', dictionary, re.M)}
    result = {}
    for folder in ('checker', 'ast', 'scanner'):
        for file in sorted((internal / folder).glob('*.go')):
            if file.name.endswith('_test.go') or file.name.endswith('_generated.go'):
                continue
            for function, lines in go_functions(file).items():
                for family, name, related, site in references(folder, file.name, function, lines):
                    code, category = messages[name]
                    role = 'related' if related or category == 'Message' else category.lower()
                    row = result.setdefault((family, code), dict(family=family, code=code, role=role,
                                                                 identifier=name, sites=[]))
                    if (row['role'], row['identifier']) != (role, name):
                        raise ValueError(f'Conflicting uses of TS{code} at {site}')
                    row['sites'].append(site)
    return result


def cs_files(root):
    for path in sorted(root.rglob('*.cs')):
        relative = path.relative_to(root)
        if not {'obj', 'bin'}.intersection(relative.parts) and not path.name.endswith('.generated.cs'):
            yield relative.as_posix(), path.read_text(encoding='utf-8-sig')


def cs_inventory(front, tests):
    # Exclude generated Unicode tables, comments and diagnostic definitions
    # without callers. Never treat an integer in a test as a passed assertion.
    definitions, local = {}, {}
    uses, literals, mentions = defaultdict(set), defaultdict(set), defaultdict(set)
    sources = list(cs_files(front))
    for _, text in sources:
        for name, code in re.findall(r'\bstatic readonly Diagnostic (\w+)\s*=\s*new\(\s*(\d+),', text):
            definitions[name] = int(code)
        for name in re.findall(r'\bprivate static readonly Diagnostic (\w+)\s*=', text):
            if name in definitions:
                local[name] = definitions[name]
    for file, text in sources:
        for n, raw in enumerate(text.splitlines(), 1):
            line = raw.split('//', 1)[0]
            location = f'{file}:{n}'
            for name in re.findall(r'\bDiagnostic\.(\w+)', line):
                if name in definitions:
                    uses[definitions[name]].add(location)
            for name in local:
                if name in line and 'static readonly Diagnostic' not in line and re.search(r'\b' + name + r'\b', line):
                    uses[local[name]].add(location)
            for code in re.findall(r'\bnew Diagnostic\((\d+),|\bTypeScriptCodes\.Error\([^,]+, (\d+),', line):
                uses[int(code[0] or code[1])].add(location)
            if file.endswith('Checker.RegexDiagnostics.cs'):
                for code in re.findall(r'\bReport\([^\n]*?, (\d{4,5}),', line):
                    uses[int(code)].add(location)
            for code in re.findall(r'\b(?:TS)?(\d{4,5})\b', line):
                literals[int(code)].add(location)
    for file, text in cs_files(tests):
        for n, raw in enumerate(text.splitlines(), 1):
            for code in re.findall(r'\b(?:TS)?(\d{4,5})\b', raw.split('//', 1)[0]):
                mentions[int(code)].add(f'{file}:{n}')
    return uses, literals, mentions


def controls_at(folder, inventory):
    controls = {}
    for family in FAMILIES:
        path = folder / f'{family}-coverage.json'
        for case in json.loads(path.read_bytes()):
            key = family, case['code']
            if key not in inventory or key in controls or case['status'] not in ('compile', 'analysis', 'options', 'open'):
                raise ValueError(f'Invalid, duplicate or unknown control {key}')
            if type(case['code']) is not int:
                raise ValueError(f'Invalid code for control {key}')
            if case['status'] == 'open':
                if not case.get('reason'):
                    raise ValueError(f'Missing open-control rationale {key}')
            else:
                if not all(k in case for k in ('test', 'text', 'start', 'end')):
                    raise ValueError(f'Incomplete control {key}')
                if case.get('options') and case['status'] == 'compile':
                    raise ValueError(f'Compile control must use fixed settings {key}')
            if family == 'grammar' and case.get('test') == 'Checking/NativeSafetyTests.Grammar.cs':
                case.setdefault('method', 'GrammarErrorsBlockCompilation')
            controls[key] = case
    return controls


def test_key(case):
    # NativeSafetyTests is split across several partial class source files.
    name = '.'.join(Path(case['test']).with_suffix('').parts)
    return 'Caldril.TypeScript.Frontend.Tests.' + name.removesuffix('.Grammar'), case['method'], case['code']


def xunit_results(files, controls, caldril, folder=CONTROLS):
    results = {}
    required = {test_key(c): family for (family, _), c in controls.items() if c.get('test') and c.get('method')}
    tested = set()
    binary = caldril.read_bytes() if files else None
    for file in files:
        for assembly in xml.parse(file).iter('assembly'):
            for test in assembly.iter('test'):
                # xUnit v3 encodes string arguments with escaped quotes. Anchor
                # on the first theory argument to exclude codes inside source text.
                args = test.get('name', '').partition('(')[2].replace(chr(92) + '"', '"')
                code = re.match(r'code: "?(?:TS)?(\d+)"?[,)]', args)
                if not code:
                    continue
                key = test.attrib['type'], test.attrib['method'], int(code[1])
                if key not in required:
                    continue
                if key in results:
                    raise ValueError(f'Multiple xUnit outcomes for {key}')
                if Path(assembly.attrib['name']).resolve() != caldril.resolve():
                    raise ValueError('Use xUnit results for the supplied test assembly')
                results[key] = test.attrib['result']
                tested.add(required[key])
    for family in tested:
        if (folder / f'{family}-coverage.json').read_bytes() not in binary:
            raise ValueError(f'Embedded {family} controls differ from the source. Rebuild the tests')
    return results


def sample(case, settings):
    path = case.get('path', 'main.ts')
    files = [dict(path=path, text=case['text']), *case.get('files', [])]
    return dict(files=files, main=case.get('main', path), library=settings['library'],
                options=settings['options'] | case.get('options', {}))


def native_result(case, response):
    if (reference_result(response) == 'unmeasured' or response.get('libraryDiagnostics') != []
            or response.get('program') != []):
        return 'unmeasured'
    expected = [case.get('path', 'main.ts'), case.get('expectedCode', case['code']), case['start'], case['end']]
    errors = response['syntax'] + response['diagnostics']
    if expected not in errors:
        return 'mismatch'
    if expected[1] != case['code']:
        return 'other-primary'
    if expected not in response['syntax' if case.get('phase') == 'syntax' else 'diagnostics']:
        return 'wrong-phase'
    return 'isolated' if len(errors) == 1 else 'multiple'


async def replay(args, controls):
    settings = await reference_settings(args, args.out)
    identity = dict(settings=sha256(encode(settings)).hexdigest(), options=settings['options'],
                    native=sha256(args.native.read_bytes()).hexdigest(),
                    compiler=sha256(args.caldril.with_name('Caldril.TypeScript.Frontend.dll').read_bytes()).hexdigest(),
                    tests=sha256(args.caldril.read_bytes()).hexdigest())
    rows = {}
    with (args.out / 'native.log').open('ab', buffering=0) as log:
        worker = Reference(args, log)
        try:
            for key, case in sorted(controls.items()):
                if not all(k in case for k in ('text', 'start', 'end')):
                    continue
                request = encode(sample(case, settings))
                response = json.loads(await worker.request(request))
                rows[key] = dict(family=key[0], code=key[1], hash=sha256(request).hexdigest(),
                                 result=native_result(case, response), nativeCompileResult=response)
        finally:
            await worker.close()
    save(args.out / 'native.jsonl', b''.join(encode(row) + b'\n' for row in rows.values()))
    return identity, rows


def classify(row, case, result, native):
    if row['role'] != 'error':
        return row['role']
    if not case:
        return 'no-control'
    if case['status'] == 'open':
        return 'open'
    if result != 'Pass':
        return 'test-' + result.lower()
    if native not in ('isolated', 'multiple'):
        return 'native-' + native
    return case['status']


def companions(case, answer):
    if answer.get('result') != 'multiple':
        return ''
    data = answer['nativeCompileResult']
    errors = data['syntax'] + data['diagnostics']
    errors.remove([case.get('path', 'main.ts'), case['code'], case['start'], case['end']])
    return ' '.join(f'TS{code}' for _, code, _, _ in errors)


def combine(inventory, evidence, controls, results, answers):
    uses, literals, mentions = evidence
    rows = []
    for key, record in sorted(inventory.items()):
        family, code = key
        case = controls.get(key, {})
        sites = uses[code]
        if family == 'regex':
            sites = {s for s in sites if 'RegexDiagnostics' in s or 'SyntaxTree.cs:' in s}
        else:
            sites = {s for s in sites if 'RegexDiagnostics' not in s}
        possible = sorted(literals[code] - uses[code])
        result = 'Absent'
        if case.get('test') and case.get('method'):
            result = results.get(test_key(case), 'Absent')
        native = answers.get(key, {}).get('result', 'absent')
        rows.append(dict(family=family, code=f'TS{code}', role=record['role'],
                         coverage=classify(record, case, result, native), native=native, xunit=result,
                         control=case.get('status', ''), test=case.get('test', ''), method=case.get('method', ''),
                         phase=case.get('phase', ''), companion_codes=companions(case, answers.get(key, {})),
                         reason=case.get('reason', ''), identifier=record['identifier'],
                         upstream_sites=' '.join(record['sites']), rill_candidates=' '.join(sorted(sites)),
                         literal_only=' '.join(possible) if not sites else '',
                         test_mentions=' '.join(sorted(mentions[code]))))
    return rows


def summary(rows):
    return dict(entries=len(rows), codes=len({r['code'] for r in rows}),
                upstreamReferences=sum(len(r['upstream_sites'].split()) for r in rows),
                roles=Counter(r['role'] for r in rows),
                coverage=Counter(r['coverage'] for r in rows), xunit=Counter(r['xunit'] for r in rows),
                native=Counter(r['native'] for r in rows),
                verifiedIsolated=Counter(r['coverage'] for r in rows if r['native'] == 'isolated' and
                                         r['coverage'] in ('compile', 'analysis', 'options')),
                noCandidate=[r['code'] for r in rows if not r['rill_candidates']],
                pending=[r['code'] for r in rows if r['role'] == 'error'
                         and r['coverage'] not in ('compile', 'analysis', 'options')])


def unverified(row, require_tests):
    if row['role'] == 'error' and not row['control']:
        return True
    if row['control'] and row['control'] != 'open' and row['role'] == 'error':
        return row['native'] not in ('isolated', 'multiple') or (require_tests and row['xunit'] != 'Pass')
    # Even explicitly documented guards must keep their expected fallback
    # diagnostics if they have a theory. They do not count as code matches.
    if row['method'] and require_tests:
        return row['xunit'] != 'Pass' or row['native'] not in ('isolated', 'multiple', 'other-primary')
    return False


def main(args):
    pin = subprocess.check_output(['git', '-C', args.upstream, 'rev-parse', 'HEAD'], text=True).strip()
    if pin != PIN:
        raise ValueError(f'Expected TypeScript {PIN}')
    subprocess.run(['git', '-C', args.upstream, 'diff', '--quiet', 'HEAD', '--',
                    'tsc/internal/ast', 'tsc/internal/checker', 'tsc/internal/diagnostics', 'tsc/internal/scanner'], check=True)
    args.out.mkdir(parents=True, exist_ok=True)
    inventory = upstream_inventory(args.upstream / 'tsc/internal')
    counts = Counter(family for family, _ in inventory)
    sites = Counter()
    for row in inventory.values():
        sites[row['family']] += len(row['sites'])
    if counts != {'grammar': 256, 'regex': 51} or sites != {'grammar': 356, 'regex': 82}:
        raise ValueError(f'Unexpected pinned diagnostic counts {counts} or references {sites}')
    controls = controls_at(CONTROLS, inventory)
    results = xunit_results(args.xunit, controls, args.caldril)
    identity, answers = asyncio.run(replay(args, controls)) if args.native else ({}, {})
    rows = combine(inventory, cs_inventory(FRONT, TESTS), controls, results, answers)
    with (args.out / 'grammar-inventory.csv').open('w', newline='', encoding='utf-8') as stream:
        writer = csv.DictWriter(stream, fieldnames=rows[0], lineterminator='\n')
        writer.writeheader()
        writer.writerows(rows)
    totals = dict(pin=pin, **identity,
                  controls={p.name: sha256(p.read_bytes()).hexdigest() for p in sorted(CONTROLS.glob('*-coverage.json'))},
                  overall=summary(rows),
                  **{f: summary([r for r in rows if r['family'] == f]) for f in FAMILIES})
    save(args.out / 'summary.json', (json.dumps(totals, indent=2, sort_keys=True) + '\n').encode())
    print(json.dumps(totals['overall']['coverage'], sort_keys=True))
    if args.native and any(unverified(r, bool(args.xunit)) for r in rows):
        raise SystemExit('Some grammar controls are missing or do not match the supplied evidence')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--upstream', required=True, type=Path)
    parser.add_argument('--out', required=True, type=Path)
    parser.add_argument('--xunit', type=Path, action='append', default=[])
    parser.add_argument('--native', type=Path)
    parser.add_argument('--caldril', type=Path)
    parser.add_argument('--std', type=Path)
    parser.add_argument('--timeout', type=int, default=60)
    args = parser.parse_args()
    if len([p for p in (args.native, args.caldril, args.std) if p]) not in (0, 3):
        parser.error('--native, --caldril and --std are required together')
    if args.timeout < 1:
        parser.error('Timeout must be positive')
    if args.xunit and not args.caldril:
        parser.error('--xunit requires the test assembly and a native replay')
    main(args)
