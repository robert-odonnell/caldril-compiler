"""Additional blank-only reductions using the pinned native AST capture.

The capture was made under fixture options. Its declarations and bindings
are hints for finding candidates, never the authority on their diagnostics.
"""
from bisect import bisect_left
from collections import defaultdict
import re


# SyntaxKind values in the pinned TypeScript checkout. The capture records
# full declaration spans (including leading trivia) on symbol occurrences.
VARIABLE = 261
DECLARATIONS = {VARIABLE, 263, 264, 265, 266, 267, 268}  # function through module
MEMBERS = {172, 173, 174, 175}  # property and method signatures/declarations
BREAKS = '\r\n\u2028\u2029'
VARIABLE_PREFIX = re.compile(r'\b(?:export\s+)?(?:declare\s+)?(?:var|let|const)\s*$')


def merge(ranges):
    merged = []
    for path, start, end in sorted(ranges):
        if start >= end:
            continue
        if merged and merged[-1][0] == path and merged[-1][2] >= start:
            end = max(end, merged[-1][2])
            start = merged.pop()[1]
        merged.append((path, start, end))
    return merged


class Regions:
    def __init__(self, source, config):
        self.source = source
        # Each character in this view occupies exactly one UTF-16 unit.
        # Copy retained text from the original bytes, never from this view.
        self.text = {f['path']: re.sub(r'[\U00010000-\U0010ffff]', '  ', f['text'].removeprefix('\ufeff'))
                     for f in source['files']}
        self.declarations = defaultdict(set)
        self.references = defaultdict(list)
        if config is not None:
            files = list(zip(config['files'], source['files'], strict=True))
            paths = {f['path']: s['path'] for f, s in files}
            for file, original in files:
                if file['text'] != original['text']:
                    raise ValueError('Capture does not describe this input')
                for start, end, _, symbol, _ in file.get('facts', {}).get('symbols', ()):
                    if not symbol:
                        continue
                    for name, a, b, kind in symbol[1] or ():
                        if name not in paths or kind not in DECLARATIONS | MEMBERS:
                            continue
                        path = paths[name]
                        if not 0 <= a < b <= len(self.text[path]):
                            continue
                        if kind == VARIABLE:
                            # VariableDeclaration omits the statement keyword.
                            prefix = VARIABLE_PREFIX.search(self.text[path], max(0, a - 64), a)
                            if prefix:
                                a = prefix.start()
                                if self.text[path].startswith(';', b):
                                    b += 1
                        self.declarations[path].add((a, b, kind))
                        self.references[original['path']].append((end, start, (path, a, b)))
        for entries in self.references.values():
            entries.sort()

    def statement(self, span, *, members=False):
        path, start, end = span
        enclosing = [(b - a, a, b) for a, b, k in self.declarations[path]
                     if a <= start and end <= b and (members or k in DECLARATIONS)]
        if enclosing:
            _, a, b = min(enclosing)
            return path, a, b
        # Non-declaration statements are not in the symbol table. Prefer
        # neighbouring semicolons to losing the whole line of a packed test.
        text = self.text[path]
        a = max(text.rfind(c, 0, start) for c in BREAKS + ';') + 1
        b = min((i + (c == ';') for c in BREAKS + ';' if (i := text.find(c, end)) >= 0),
                default=len(text))
        return path, a, b

    def dependencies(self, root):
        """Keep only transitively referenced declarations, including cycles."""
        pending, seen = [root], {root}
        while pending:
            path, a, b = pending.pop()
            refs = self.references[path]
            # Captured starts include trivia. A token belongs to the
            # statement if it ends inside it and does not straddle its start.
            for i in range(bisect_left(refs, (a + 1,)), len(refs)):
                end, start, declaration = refs[i]
                if end > b:
                    break
                if start < a or declaration in seen:
                    continue
                other, x, y = declaration
                if path == other and a <= x and y <= b:
                    continue
                # A property declaration is not a standalone statement.
                owner = self.statement(declaration)
                if owner not in seen:
                    seen.add(owner)
                    pending.append(owner)
                    if len(seen) >= 256:
                        return
        return seen

    def outside(self, kept):
        positions = dict.fromkeys(self.text, 0)
        for path, start, end in merge(kept):
            yield path, positions[path], start
            positions[path] = end
        for path, start in positions.items():
            yield path, start, len(self.text[path])

    def blank(self, ranges):
        changed = defaultdict(list)
        for path, a, b in ranges:
            changed[path].append((a, b))
        files = []
        for file in self.source['files']:
            path, text = file['path'], file['text']
            if path in changed:
                bom = '\ufeff' if text.startswith('\ufeff') else ''
                data = bytearray(text.removeprefix('\ufeff').encode('utf-16-le', 'surrogatepass'))
                for a, b in changed[path]:
                    erased = re.sub(r'[^\r\n\u2028\u2029]', ' ', self.text[path][a:b])
                    data[2*a:2*b] = erased.encode('utf-16-le')
                text = bom + data.decode('utf-16-le', 'surrogatepass')
            files.append(dict(file, text=text))
        return dict(self.source, files=files)


def candidates(source, target, diagnostics, config=None):
    """Yield deterministic (method, blanked region count, source) triples."""
    regions = Regions(source, config)

    def span(d):
        path, _, a, b = d
        if path in regions.text and 0 <= a <= b <= len(regions.text[path]):
            return path, a, b

    goal = span(target)
    if not goal:
        return

    def separate(r):
        path, a, b = r
        return path != goal[0] or b <= goal[1] or a >= goal[2]

    other = [s for d in diagnostics if (s := span(d)) and separate(s)]
    members = {regions.statement(s, members=True) for s in other}
    statements = {regions.statement(s) for s in other}
    root = regions.statement(goal)

    def masks():
        alone = list(regions.outside([root]))
        yield 'statement', alone
        deps = regions.dependencies(root)
        if deps:
            outside = list(regions.outside(deps))
            yield 'dependencies', outside
            yield 'dependencies-pruned', [*outside, *members]
        yield 'members', members
        yield 'statements', statements
        yield 'statement-pruned', [*alone, *members]
        # Indexed recursive fields can themselves produce a second error.
        # Keep the base type while dropping a literal indexed access.
        path, a, b = root
        accesses = [(path, a + m.start(), a + m.end()) for m in
                    re.finditer(r'''\[\s*(?:"\w+"|'\w+'|\d+)\s*\]''', regions.text[path][a:b])]
        if accesses:
            yield 'unindexed', [*alone, *accesses, *members]
            yield 'unindexed-all', [*alone, *accesses]
        for r in sorted(members | statements):
            yield 'region', [r]

    seen = set()
    for method, mask in masks():
        removed = tuple(merge(r for r in mask if separate(r) and regions.text[r[0]][r[1]:r[2]].strip()))
        if removed and removed not in seen:
            seen.add(removed)
            yield method, len(removed), regions.blank(removed)
