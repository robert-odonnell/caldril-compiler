#!/usr/bin/env python3
"""Rank observed policy decisions by distinct projects with one or two blocking rules."""
import argparse
from collections import Counter, defaultdict
import csv
from hashlib import sha256
import json
from pathlib import Path

from collect import encode, path_at
from policy_projects import LOCAL_GROUPS
from profile_review import classify
from safety import project

GROUPS = (*LOCAL_GROUPS, 'Upstream')
APPROVALS = ('import-type', 'null-comparison', 'void-operator')
# Map explanations shared by an enforcement site, not diagnostic count or
# identical spans. Do not merge unmatched details into a synthetic rule.
# Usage is an editorial judgement about the construct, not a frequency estimate.
RULES = [
    ('logical-assignment', 'ordinary', "'&&=' takes boolean operands", "'||=' takes boolean operands"),
    ('enum-update', 'specialized', "'++' is not applied to an enum", "'--' is not applied to an enum"),
    ('builtin-constructor-value', 'specialized', "'Array' is not a value", "'BigInt' is not a value"),
    ('arguments-object', 'legacy', "'arguments' is not in the profile"),
    ('import-require', 'legacy', "'import x = require(...)'"),
    ('iterator-return', 'specialized', 'A Symbol.iterator method must return'),
    ('receiver-before-initialization', 'specialized', 'A constructor parameter default cannot use'),
    ('namespace-value', 'specialized', 'A source namespace is not a value'),
    ('using-of', 'specialized', "An 'await using' binding named 'of'"),
    ('cooked-template', 'specialized', 'Hexadecimal digit expected. A tagged template'),
    ('regex-flags', 'specialized', 'Invalid or duplicate regular expression flag'),
    ('json-known-keys', 'ordinary', 'JSON.stringify needs a value whose keys'),
    ('weak-keys', 'specialized', 'WeakMap keys and WeakSet elements'),
    ('unicode-line-breaks', 'specialized', 'U+0085 NEXT LINE', 'U+2028 LINE SEPARATOR', 'U+2029 PARAGRAPH SEPARATOR'),
    ('qualified-symbol', 'specialized', 'globalThis.Symbol has no qualified binding'),
    ('var', 'legacy', "'var' is not in the profile"),
    ('declare-value', 'declarations', "The modifier 'declare'"),
    ('any', 'ordinary', "'any' is not in the profile"),
    ('decorator', 'specialized', 'Decorators are not in'),
    ('function-properties', 'specialized', 'Functions as property bags'),
    ('ambient-namespace', 'declarations', 'Ambient namespace and module', 'An ambient namespace or module'),
    ('dynamic-import-or-meta', 'ordinary', "Dynamic 'import()' and 'import.meta'"),
    ('class-index', 'specialized', 'An index signature in a class'),
    ('random', 'ordinary', 'Math.random is outside'),
    ('computed-destructuring', 'ordinary', 'A computed key in destructuring'),
    ('object-accessor', 'ordinary', 'An object literal has no accessors'),
    ('reference-directive', 'declarations', 'Triple-slash reference directives'),
    ('non-task-await', 'specialized', "'await' takes a Promise"),
    ('array-hole', 'specialized', 'An array literal cannot have a hole'),
    ('boolean-condition', 'ordinary', 'A condition must be of type'),
    ('boolean-not', 'ordinary', "'!' takes a boolean operand"),
    ('boolean-operands', 'ordinary', "'||' takes boolean operands", "'&&' takes boolean operands"),
    ('field-definite-assignment', 'ordinary', 'A definite assignment assertion'),
    ('throw-non-class', 'specialized', 'Only an object of a class is thrown'),
    ('constructor-super-first', 'specialized', 'Constructors for derived classes', "A 'super' call must be the first"),
    ('for-in', 'ordinary', "'for…in' is not in"),
    ('overload-as-value', 'ordinary', 'An overloaded function used as a value'),
    ('array-invariance', 'ordinary', 'Profile rule: writable arrays are invariant'),
    ('interface-class-merge', 'declarations', 'Merging an interface into a class'),
    ('iterator-method', 'specialized', 'Symbol.iterator requires'),
    ('extends-null', 'specialized', "'extends null' is outside"),
    ('flat-depth', 'specialized', "'flat' requires a statically"),
    ('module-binding', 'ordinary', 'A module-level variable that'),
    ('string-index', 'ordinary', 'A string index is a numeric'),
    ('dictionary-key', 'ordinary', 'Dictionary keys are strings'),
    ('dictionary-spread', 'ordinary', 'Spreading a dictionary ('),
    ('dictionary-method', 'specialized', 'A dictionary stores data'),
    ('unary-plus', 'ordinary', "Unary '+' takes a number"),
    ('namespace-alias', 'declarations', "'import x = N.M'"),
    ('static-this', 'specialized', "Profile rule: in a static member"),
    ('destructure-super', 'specialized', 'Use a named base member'),
    ('field-type', 'ordinary', 'A field declares its type'),
    ('class-mixin', 'specialized', 'A class base computed by a call'),
    ('primitive-object', 'specialized', 'Using a primitive as an object'),
    ('numeric-comparison', 'ordinary', *[f"Operator '{op}' compares numeric" for op in ['<', '>', '<=', '>=']]),
    ('lone-surrogate', 'specialized', 'A lone surrogate'),
    ('print-object', 'ordinary', 'The profile refuses printing a value'),
    ('method-value', 'ordinary', 'Call the method '),
    ('template-array', 'ordinary', 'A template literal does not write an array'),
    ('template-object', 'ordinary', 'A template literal writes an object'),
    ('method-reassignment', 'specialized', 'Assigning to the method'),
    ('sort-default', 'ordinary', "'sort' without a comparator"),
    ('regex-test-flags', 'specialized', 'RegExp.test requires a pattern'),
    ('enum-constant', 'specialized', 'The enum member '),
    ('new-target', 'specialized', "'new.target' is not in"),
    ('symbol-declaration', 'specialized', "'Symbol' is only available", "'Symbol(...)' is only allowed"),
    ('array-spread-arguments', 'ordinary', 'A spread into fixed parameters'),
    ('method-variance', 'specialized', 'Profile rule: method parameters are not bivariant'),
    ('method-property', 'specialized', 'A method never satisfies'),
    ('promise-rejection', 'specialized', 'Promise.reject requires'),
    ('finally-return', 'specialized', "'return' cannot leave"),
    ('dictionary-conversion', 'ordinary', 'Converting a fixed-shape object to a dictionary'),
    ('global-augmentation', 'declarations', "A library's global augmentation", "Only interfaces and type aliases are in the profile inside 'declare global"),
    ('class-prototype', 'specialized', "A class has no 'prototype'"),
    ('locale-compare', 'ordinary', 'String.localeCompare requires'),
    ('declare-field-storage', 'declarations', 'The declare field '),
]
USAGE = {rule: category for rule, category, *_ in RULES} | dict.fromkeys(APPROVALS, 'ordinary') | {
    'loose-equality': 'legacy', 'merged-enum': 'declarations', 'mixed-enum': 'specialized',
    'enum-value': 'specialized', 'static-field-initializer': 'ordinary', 'static-field-write': 'specialized',
    'assertion': 'ordinary', 'tuple-invariance': 'ordinary', 'enum-number': 'specialized',
    'class-identity': 'ordinary', 'index-property-type': 'specialized',
}


def rule_for(d, sites):
    message = d['message']
    kinds = sites.get((d['path'], d['start'], d['end']), ())
    if 'no coercing equality' in message:
        # A file can also contain non-null == or !=. Never subtract those
        # when reviewing the much narrower null comparison allowance.
        return 'null-comparison' if any(k in ('null-equality', 'null-inequality') for k in kinds) else 'loose-equality'
    for rule, prefix in [('void-operator', "The 'void' operator"), ('import-type', 'Import types (')]:
        if message.startswith(prefix):
            if rule not in kinds:
                raise ValueError(f'No matching {rule} site at {d["path"]} {d["start"]}')
            return rule
    for rule, _, *prefixes in RULES:
        if message.startswith(tuple(prefixes)):
            return rule
    if 'Profile rule: method parameters are not bivariant' in message:
        return 'method-variance'
    if 'Profile rule: writable tuples are invariant' in message:
        return 'tuple-invariance'
    if "Profile rule: a number is not an enum's value" in message:
        return 'enum-number'
    if message.startswith('A value of type ') and 'is not an instance of the class' in message:
        return 'class-identity'
    if message.startswith('Property ') and 'cannot be narrower than the index type' in message:
        return 'index-property-type'
    if message.startswith('The enum '):
        if ' is declared once' in message:
            return 'merged-enum'
        if ' mixes number and string' in message:
            return 'mixed-enum'
        if ' is not a value' in message:
            return 'enum-value'
    if message.startswith('Profile rule: the static field '):
        if ' has no initializer' in message:
            return 'static-field-initializer'
        if ' is written through' in message:
            return 'static-field-write'
    if message.startswith('An assertion to ') and ' is outside' in message:
        return 'assertion'
    return None


def envelopes(safety, captures, out):
    # Recover only source, never type answers. Verify the actual input key.
    seen = set()
    with (safety / 'selected.jsonl').open('rb') as selected, out.open('wb') as target:
        for row in map(json.loads, selected):
            key = row['hash']
            if key in seen:
                continue
            captured = json.loads(path_at(captures, row['fixture']).read_bytes())
            data = project(next(c for c in captured['configs'] if c['name'] == row['name']))
            if sha256(encode(data)).hexdigest() != key:
                raise ValueError('Source hash mismatch')
            target.write(encode(dict(hash=key, **data)) + b'\n')
            seen.add(key)


def load_sites(path):
    index = {}
    with path.open('rb') as stream:
        for row in map(json.loads, stream):
            key = row['hash']
            if key in index:
                raise ValueError('Duplicate site record')
            sites = index[key] = defaultdict(set)
            for rule, file, start, end in row['sites']:
                sites[file, start, end].add(rule)
    return index


def collate(rows, sites, corpus=None):
    seen, incidence = set(), defaultdict(set)
    counts, unclassified = Counter(), Counter()
    eligible = []
    for row in rows:
        group, key = corpus or row['group'], row['hash']
        if group not in GROUPS:
            raise ValueError(f'Unknown corpus {group}')
        if (group, key) in seen:
            continue
        seen.add((group, key))
        counts[group, 'projects'] += 1
        if row['nativeUnderRill'] == 'accepted':
            counts[group, 'nativeAccepted'] += 1
        if row['outcome'] in ('limit', 'unsupported', 'internal-error', 'worker-failure'):
            counts[group, 'incomplete'] += 1
        ast = sites[key]
        # The safety gate needs every occurrence, even on a program whose
        # other errors prevented the profile from reporting this refusal.
        for kinds in ast.values():
            for kind in kinds:
                incidence[group, 'null-comparison' if kind in ('null-equality', 'null-inequality') else kind].add(key)
        if classify(row) != 'policy-review':
            continue
        counts[group, 'eligible'] += 1
        rules = set()
        for diagnostic in row['diagnostics']:
            rule = rule_for(diagnostic, ast)
            if rule is None:
                unclassified[group, diagnostic['message']] += 1
            rules.add(rule)
        if None in rules:
            # An unnamed second reason cannot be allowed to promote a
            # candidate into the one-rule list.
            counts[group, 'unclassified'] += 1
            continue
        counts[group, 'classified'] += 1
        eligible.append((group, key, rules, row['fixture']))
    if {key for _, key in seen} != set(sites):
        raise ValueError('Site and project inventories differ')
    return counts, eligible, incidence, unclassified


def rank(eligible, subtract=False):
    alone, present, pairs, samples = Counter(), Counter(), Counter(), {}
    for group, _, original, fixture in eligible:
        rules = original.difference(APPROVALS) if subtract else original
        for rule in rules:
            present[group, rule] += 1
        if len(rules) == 1:
            rule, = rules
            alone[group, rule] += 1
            samples.setdefault((group, rule), fixture)
        elif len(rules) == 2:
            pair = tuple(sorted(rules))
            pairs[group, pair] += 1
            samples.setdefault((group, pair), fixture)
    return alone, present, pairs, samples


def publish(sources, out):
    out.mkdir(parents=True, exist_ok=True)
    totals, eligible, affected, unclassified = Counter(), [], {}, Counter()
    for folder, site_path, group in sources:
        with (folder / 'outcomes.jsonl').open('rb') as stream:
            measured = collate(map(json.loads, stream), load_sites(site_path), group)
        totals.update(measured[0])
        eligible.extend(measured[1])
        affected.update(measured[2])
        unclassified.update(measured[3])
    groups = [g for g in GROUPS if totals[g, 'projects']]
    summary = {g: {field: totals[g, field] for field in ('projects', 'nativeAccepted', 'incomplete', 'eligible', 'classified', 'unclassified')}
               for g in groups}
    for group in groups:
        for rule in APPROVALS:
            values = sorted(affected.get((group, rule), set()))
            (out / f'{group}-{rule}.txt').write_text(''.join(k+'\n' for k in values))
        summary[group]['onlyApproved'] = sum(g == group and rules.issubset(APPROVALS) for g, _, rules, _ in eligible)
    def measured(group, count):
        return 'NA' if totals[group, 'projects'] == totals[group, 'incomplete'] else count

    for subtract in (False, True):
        alone, present, pairs, samples = rank(eligible, subtract)
        suffix = '-after-approvals' if subtract else ''
        # Give observed sole blockers in local projects priority. Never
        # add the original and adapted versions into one frequency.
        def ordered(counter, keys):
            return sorted(keys, key=lambda k: (*(-counter[g, k] for g in groups), k))

        with (out / f'policy-rules{suffix}.csv').open('w', newline='', encoding='utf-8') as stream:
            writer = csv.writer(stream, lineterminator='\n')
            writer.writerow(['rule', 'usage', *[g+' sole' for g in groups], *[g+' present' for g in groups], 'example'])
            keys = {r for _, r in present} | (set() if subtract else set(APPROVALS))
            for rule in ordered(alone, keys):
                sample = next((samples[g, rule] for g in groups if (g, rule) in samples), '')
                writer.writerow([rule, USAGE[rule], *[measured(g, alone[g, rule]) for g in groups],
                                 *[measured(g, present[g, rule]) for g in groups], sample])
        with (out / f'policy-pairs{suffix}.csv').open('w', newline='', encoding='utf-8') as stream:
            writer = csv.writer(stream, lineterminator='\n')
            writer.writerow(['first', 'second', *groups, 'example'])
            for pair in ordered(pairs, {p for _, p in pairs}):
                example = next(samples[g, pair] for g in groups if (g, pair) in samples)
                writer.writerow([*pair, *[measured(g, pairs[g, pair]) for g in groups], example])
        for group in groups:
            summary[group]['afterApprovals' if subtract else 'observed'] = dict(
                single=sum(n for (g, _), n in alone.items() if g == group),
                pair=sum(n for (g, _), n in pairs.items() if g == group))
    with (out / 'unclassified.csv').open('w', newline='', encoding='utf-8') as stream:
        writer = csv.writer(stream, lineterminator='\n')
        writer.writerow(['group', 'message', 'occurrences'])
        for item, count in sorted(unclassified.items()):
            writer.writerow([*item, count])
    (out / 'summary.json').write_text(json.dumps(summary, indent=2, sort_keys=True) + '\n')
    print(json.dumps(summary))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--safety', type=Path, required=True)
    parser.add_argument('--sites', type=Path)
    parser.add_argument('--local', type=Path)
    parser.add_argument('--local-sites', type=Path)
    parser.add_argument('--captures', type=Path)
    parser.add_argument('--out', type=Path, required=True)
    args = parser.parse_args()
    if args.captures:
        envelopes(args.safety, args.captures, args.out)
    else:
        if not args.sites or bool(args.local) != bool(args.local_sites):
            parser.error('Supply --sites and pair --local with --local-sites')
        sources = [(args.safety, args.sites, 'Upstream')]
        if args.local:
            sources.append((args.local, args.local_sites, None))
        publish(sources, args.out)
