#!/usr/bin/env python3
"""Group the inventory by observable differences and select whole fixtures for replay."""
import argparse
from collections import Counter, defaultdict
import csv
import json
from pathlib import Path
import re


def changed_text(left, right):
    """Remove the exact common context. Keep the full strings in outstanding.jsonl."""
    offset = 0
    limit = min(len(left), len(right))
    while offset < limit and left[offset] == right[offset]:
        offset += 1
    end = 0
    while end < limit - offset and left[-1-end] == right[-1-end]:
        end += 1
    return left[offset:len(left)-end], right[offset:len(right)-end], left[max(0, offset-64):offset]


def display_family(left, right, reason):
    """One symptom per comparison. Never use fixture names to infer the cause."""
    if reason in ('union-order', 'spacing') or '-to-' in reason:
        return reason
    a, b, prefix = changed_text(left, right)
    if (a.startswith(("'", '`')) and b.startswith('"') or
            b.startswith(("'", '`')) and a.startswith('"')):
        return 'literal-quotes'
    if any(token in a or token in b or prefix.endswith(token) for token in ('\\u', '\\x', '\\0')):
        return 'literal-escapes'
    if a.startswith('default') or b.startswith('default'):
        return 'default-name'
    if a.startswith('globalThis.') or b.startswith('globalThis.'):
        return 'global-qualification'
    if re.search(r"""\bimport\(["'][^"']*$""", prefix):
        return 'module-path'
    if 'import(' in a or 'import(' in b:
        return 'import-qualification'
    if '...' in a or '...' in b:
        return 'ellipsis'
    if re.search(r'\bclass\b', prefix) and ';' in a + b:
        return 'class-member-text'
    if re.search(r'\b(?:keyof|infer)\b|\[\w+ in ', a + ' ' + b):
        return 'mapped-or-conditional'
    if a.startswith('[') or b.startswith('[') or prefix.endswith('[') and ']' in a + b:
        return 'bracketed-name-or-index'
    if a.strip() == '| undefined' or b.strip() == '| undefined':
        return 'optional-undefined'
    if 'typeof ' in a or 'typeof ' in b or prefix.endswith('typeof '):
        return 'type-query'
    if a.startswith('get ') or b.startswith('get ') or a.startswith('set ') or b.startswith('set '):
        return 'accessors'
    if re.fullmatch(r'_\d+', a or b) and not (a and b):
        return 'numbered-name'
    if any(re.fullmatch(r'(?:[\w$]+\.)+', text) for text in (a, b)):
        return 'qualified-name'
    if re.fullmatch(r'[\w$]+', a) and re.fullmatch(r'[\w$]+', b):
        return 'word-substitution'
    return reason


def family(row):
    _, _, _, _, metric, _, _, _, kind, _, reason, expected, actual = row
    if metric in ('syntax', 'diagnostics'):
        return f'{reason}-TS{kind}' if kind else f'{reason}-uncoded'
    if metric not in ('types', 'signatures') or expected is None or actual is None:
        return reason
    if metric == 'signatures' and expected[1] != actual[1]:
        return 'type-arguments'
    return display_family(expected[0], actual[0], reason)


def read_sites(folder):
    # Reconcile every original bucket so grouping cannot silently omit a
    # direction, observation, group, unavailable configuration or duplicate.
    totals = json.loads((folder / 'inventory.json').read_bytes())
    expected = Counter({tuple(r[:4]): r[4] for r in totals['groups']})
    seen = Counter()
    with (folder / 'outstanding.jsonl').open('rb') as stream:
        for line, row in enumerate(map(json.loads, stream), 1):
            group, metric, kind, reason = row[3], row[4], row[8], row[10]
            code = 'TS' + str(kind) if metric in ('syntax', 'diagnostics') else ''
            seen[group, metric, reason, code] += 1
            yield line, row, (group, metric, family(row))
    if seen != expected or sum(seen.values()) != totals['observations']:
        raise ValueError('Family counts do not reconcile with the inventory')


def summarize(folder):
    counts, fixtures, configurations = Counter(), defaultdict(set), defaultdict(set)
    examples = {}
    for line, row, key in read_sites(folder):
        counts[key] += 1
        fixtures[key].add(row[1])
        configurations[key].add(tuple(row[1:3]))
        examples.setdefault(key, (line, *row[:3], *row[5:10]))
    with (folder / 'families.csv').open('w', newline='') as stream:
        writer = csv.writer(stream, lineterminator='\n')
        writer.writerow('group metric family fixtures configurations observations example_line build fixture config path start end kind ordinal'.split())
        for key in sorted(counts, key=lambda k: (k[0], -len(fixtures[k]), -counts[k], k[1:])):
            writer.writerow([*key, len(fixtures[key]), len(configurations[key]), counts[key], *examples[key]])
    return len(counts)


def select(folder, key):
    matches = sorted({row[1] for _, row, category in read_sites(folder) if category == key})
    if not matches:
        raise ValueError('No sites match this group, metric and family')
    return matches


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('inventory', type=Path)
    parser.add_argument('--select', nargs=3, metavar=('GROUP', 'METRIC', 'FAMILY'),
                        help='Print a fixture list for --only instead of writing families.csv')
    args = parser.parse_args()
    if args.select:
        for fixture in select(args.inventory, tuple(args.select)):
            print(fixture)
    else:
        print('Difference families', summarize(args.inventory))
