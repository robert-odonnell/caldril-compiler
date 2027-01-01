"""Narrow surrounding context when whole-line and declaration cuts failed.

These are candidate generators only. The pin must still report just the
original diagnostic, at its original span, under the fixed compile options.
"""
import re

from isolation_candidates import BREAKS, MEMBERS, Regions, merge


def line(text, start, end):
    left = max(text.rfind(c, 0, start) for c in BREAKS) + 1
    right = min((i for c in BREAKS if (i := text.find(c, end)) >= 0), default=len(text))
    return left, right


def adjacent_item(text, start, end):
    """Include one delimiter when pruning a sibling in a comma list."""
    pos = end
    while pos < len(text) and text[pos].isspace():
        pos += 1
    if text.startswith(',', pos):
        return start, pos + 1
    pos = start
    while pos and text[pos - 1].isspace():
        pos -= 1
    if pos and text[pos - 1] == ',':
        return pos - 1, end
    return start, end


def structural(regions, target, diagnostics):
    path, _, start, end = target
    goal = path, start, end
    text = regions.text[path]
    left, right = line(text, start, end)
    siblings = [(p, a, b) for p, _, a, b in diagnostics
                if p in regions.text and 0 <= a < b <= len(regions.text[p])
                and (p != path or b <= start or end <= a)]
    statements = [regions.statement(goal)]
    # A variable initializer may rely on its enclosing method's scope.
    enclosing = sorted({(b - a, a, b) for a, b, _ in regions.declarations[path]
                        if a <= start and end <= b})
    statements.extend((path, a, b) for _, a, b in enclosing[-2:])
    # A shorthand binding can lack a symbol link back to its local.
    # Keep preceding variables with the same name when the token is bare.
    variable = text[start:end]
    definitions = []
    if re.fullmatch(r'[a-zA-Z_$][\w$]*', variable):
        definitions = [(path, a, b) for a, b, _ in regions.declarations[path]
                       if b <= start and re.match(r'\s*(?:let|var|const)\s+' + re.escape(variable) + r'\b',
                                                  text[a:b])]
    items = [(p, *adjacent_item(regions.text[p], a, b)) for p, a, b in siblings]
    lines = set()
    for p, a, b in siblings:
        x, y = line(regions.text[p], a, b)
        if p != path or y <= start or x >= end:
            lines.add((p, x, y))
    for root in dict.fromkeys(statements):
        deps = regions.dependencies(root)
        if not deps:
            continue
        if definitions:
            yield 'local', list(regions.outside(deps.union(definitions)))
        outside = list(regions.outside(deps))
        if lines:
            yield 'sibling-lines', outside + sorted(lines)
        if items:
            yield 'sibling-items', outside + items
        # Preserve the outer braces and scope of a function or interface
        # while discarding all other statements or members of its body.
        _, a, b = root
        if a < left and right < b:
            opening = text.rfind('{', a, left)
            closing = text.find('}', right, b)
            if a <= opening and closing >= right:
                yield 'body', outside + [(path, opening + 1, left), (path, right, closing)]
        # A single incompatible inherited member suffices for an indexer
        # diagnostic. Try each sibling independently, including those which
        # have no diagnostic of their own.
        if target[1] in (2411, 2413, 2430):
            # An incompatible override may fail independently for each
            # base. Remove one simple base at a time, including its comma.
            bases = re.match(r'\s*(?:<\w+>)?\s*extends\s+([\w<>, ]+)\s*\{', text[end:b])
            if bases and ',' in bases[1] and re.fullmatch(r'\w+(?:<\w+>)?(?:, *\w+(?:<\w+>)?)+ *', bases[1]):
                for base in re.finditer(r'\w+(?:<\w+>)?', bases[1]):
                    offset = end + bases.start(1)
                    item = adjacent_item(text, offset + base.start(), offset + base.end())
                    yield 'base', outside + [(path, *item)]
            members = sorted({(p, x, y) for p, u, v in deps
                              for x, y, kind in regions.declarations[p]
                              if kind in MEMBERS and u <= x < y <= v
                              and (p != path or y <= start or end <= x)})
            yield 'index-signature', outside + members
            for member in members:
                yield 'index-member', outside + [s for s in members if s != member]


def contexts(text, target):
    """Keep the source token verbatim. Repair only its surrounding context."""
    _, code, a, b = target
    before = text[max(0, a - 256):a]
    if code in (1507, 1530):
        # A blank before a quantifier would be an atom. Put the token
        # directly after the slash and retain the original Unicode mode.
        flags = re.search(r'/([a-z]*)', text[b:line(text, a, b)[1]])
        if flags:
            yield 'regex-token', '/', '/' + flags[1]
    elif code in (2307, 2591) and text[a:b].startswith(("'", '"')):
        # import = require also raises TS1202 for ES modules. Preserve the
        # same specifier at a static import or an import-type query.
        yield 'module', 'import {} from ', ';'
        yield 'module-type', 'type T=import(', ');'
    elif code == 2842:
        # Give the pattern a type to remove TS7031. Keep the property and
        # binding spelling, including numeric and quoted names.
        prop = re.search(r'''(\w+|\[\d+\]|"\w+"|'\w+')\s*:\s*$''', before)
        if prop:
            name = prop[1]
            yield 'typed-binding', 'type F=({' + name + ':', '}:{' + name + ':0})=>void'
            yield 'typed-signature', 'type F=({' + name + ':', '}:any)=>0'
    elif code == 1492:
        # A never-valued initializer eliminates invalid property or
        # iterator errors on the original null without changing the pattern.
        binding = re.search(r'\b((?:await\s+)?using)\b[^;{}]*$', before)
        if binding:
            yield 'binding', binding[1] + ' ', '=null!'
    elif code == 17013 and text[a:b] == 'new.target':
        if re.search(r'\bset\s+\w+\s*\([^()]*\)\s*\{[^{}]*$', before):
            yield 'setter', 'class C{set x(v:0){', '}}'
    elif code == 1540 and before.endswith('.'):
        yield 'module-keyword', 'declare module ', '{}'
    elif code == 2353 and re.search(r'\(\{\s*}\s*=\s*\{[^{}]*$', before):
        yield 'assignment', '({}={', ':0})'


def substitute(regions, target, prefix, suffix):
    """Fit single-line syntax in the existing UTF-16 slots and lines."""
    path, _, a, b = target
    text = regions.text[path]
    if any(c in prefix or c in suffix for c in BREAKS):
        return
    left = a - len(prefix.encode('utf-16-le')) // 2
    right = b + len(suffix.encode('utf-16-le')) // 2
    if left < 0 or right > len(text) or any(c in text[left:a] or c in text[b:right] for c in BREAKS):
        return
    return fit(regions, target, [prefix], [suffix])


def local_contexts(text, target):
    """Break dependencies on other declarations while keeping the failing use."""
    _, code, a, b = target
    if code not in (7023, 7022, 2454, 2565, 17011):
        return
    token = text[a:b]
    before = text[:a]
    after = text[b:b + 96]
    name = re.fullmatch(r'[a-zA-Z_$][\w$]*', token)
    if code == 7023:
        # Collapse a cycle of inferred return types to one self-call.
        if name and re.search(r'\bfunction\s+$', before):
            modifier = 'async ' if re.search(r'\basync\s+function\s+$', before) else ''
            # A pure tail call can infer never. Force the cycle to
            # participate in the type of an expression as well.
            yield 'recursive-function', [modifier + 'function '], ['(){', 'return +' + token + '()', '}']
        elif (name or token == '[Symbol.iterator]') and re.match(r'\s*\(', after):
            member = '.' + token if name else token
            yield 'recursive-method', ['class C{'], ['(){', 'return ', 'this', member, '()', '}}']
    elif code == 7022 and name and re.search(r'\bvar\s+$', before):
        yield 'recursive-variable', ['var '], ['=' + token]
    elif code == 2454 and name and re.search(r'\bvar\s+' + re.escape(token) + r'\s*:', before):
        # Substitute a non-nullable local type for the imported type.
        # A bare use still reads the same variable before assignment.
        yield 'unassigned-local', ['var ' + token, ':number;'], [';']
    elif code == 2565 and before.endswith('this.') and re.fullmatch(r'#?\w+', token):
        if re.search(re.escape(token) + r'\s*:\s*number\b', before):
            yield 'field-read', ['class C{', token + ':number;', 'constructor(){', 'this.'], [
                ';', 'this.' + token + '=0;', '}}']
    elif code == 17011 and token == 'super' and after.startswith('.'):
        # Supply a method on the base and a later valid constructor call.
        # Keep parameter initializers distinct from reads in the body.
        base = ['class B{', 'x(){}', '}', 'class D', ' extends B{']
        if re.search(r'constructor\s*\([^()]*=\s*$', before):
            return
        yield 'before-super', base + ['constructor(){'], ['.x();', 'super()', '}}']


def surrounding(text, target):
    """Try contexts that need multiple lines. Each chunk must fit unbroken."""
    _, code, a, b = target
    token = text[a:b]
    yield from local_contexts(text, target)
    if code not in (2842, 4105, 2322):
        return
    before = text[:a]
    if code == 2842:
        prop = re.search(r'''(\w+|\[\d+\]|"\w+"|'\w+')\s*:\s*$''', before[-256:])
        if prop:
            yield 'signature', ['type F=', '({', prop[1] + ':'], ['}:any)', '=>', '0']
    elif code == 4105 and (member := re.search(r'''\[['"](\w+)['"]\]$''', token)):
        # Definite assignment suppresses TS2564, while preserving the
        # visibility and type of each original private field.
        parts = []
        for name, field, kind in re.findall(r'class\s+(\w+)\s*{\s*private\s+(\w+):\s*(\w+);\s*}', before):
            if field == member[1]:
                parts.extend(['class ' + name + '{', 'private ' + field + '!:' + kind, '}'])
        constraint = re.search(r'<(\w+\s+extends\s+[\w |&]+)>\s*=\s*[^;]*$', before)
        if parts and constraint:
            yield 'private-field', [*parts, 'type X<', constraint[1], '>='], [';']
    elif code == 2322:
        if token == 'return' and 'AsyncIterator<' in before and text[b:].lstrip().startswith('Promise.resolve('):
            annotation = re.search(r'AsyncIterator(<[^>]*>)\s*{\s*$', before)
            result = re.match(r'\s*(Promise\.resolve\([^;]+\);)', text[b:])
            if annotation and result:
                yield 'generator', ['async function* f():', 'AsyncGenerator' + annotation[1] + '{'], [' ' + result[1], '}']
        if re.fullmatch(r'\w+', token) and re.search(r'\(\{\s*$', before) and re.match(r'\s*=\s*undefined', text[b:]):
            shape = re.search(r'const (\w+):\s*{([^{}]+)}\s*=\s*{\s*}', before)
            binding = re.search(r'let ' + re.escape(token) + r'\s*:\s*\w+;', before)
            if shape and binding:
                yield 'binding-default', [shape[0] + ';', binding[0], '({', token + ':'], ['=undefined}=' + shape[1] + ');']
        # Keep the narrowing of done and the generic callback. Drop the
        # enclosing generator, its iterator and the cleanup in the catch.
        if token == 'value' and re.match(r':\s*await callback\(result\.value\)', text[b:]) and 'IteratorResult<' in before:
            yield 'iterator-result', ['async function f<T,U,R>(', 'callback:(v:T)=>U|Promise<U>,',
                                      'result:IteratorResult<T,R>', '):Promise<IteratorResult<U,R>>{',
                                      'if(result.done)', 'return result;', 'return {'], [
                ':await callback(result.value),done:false};', '}']


def fit(regions, target, prefix, suffix):
    """Pack syntax into available slots. Skip narrow lines, never overwrite breaks."""
    path, _, a, b = target
    text = regions.text[path]
    edits = []
    for chunks, pos, backward in ((reversed(prefix), a, True), (suffix, b, False)):
        for chunk in chunks:
            if not chunk or any(c in chunk for c in BREAKS):
                return
            value = chunk.encode('utf-16-le')
            width = len(value) // 2
            while True:
                left, right = (pos - width, pos) if backward else (pos, pos + width)
                if left < 0 or right > len(text):
                    return
                if not any(c in text[left:right] for c in BREAKS):
                    break
                pos += -1 if backward else 1
            edits.append((left, right, value))
            pos = left if backward else right
    mask = merge(regions.outside([(path, a, b)]))
    result = regions.blank(mask)
    file = next(f for f in result['files'] if f['path'] == path)
    bom = '\ufeff' if file['text'].startswith('\ufeff') else ''
    data = bytearray(file['text'].removeprefix(bom).encode('utf-16-le', 'surrogatepass'))
    for left, right, value in edits:
        data[2*left:2*right] = value
    file['text'] = bom + data.decode('utf-16-le', 'surrogatepass')
    return len(mask), result


def candidates(source, target, diagnostics, config=None):
    path, _, a, b = target
    regions = Regions(source, config)
    if path not in regions.text or not 0 <= a < b <= len(regions.text[path]):
        return
    for method, mask in structural(regions, target, diagnostics):
        cuts = merge(mask)
        if cuts and all(p != path or end <= a or start >= b for p, start, end in cuts):
            sample = regions.blank(cuts)
            if sample != source:
                yield 'prune-' + method, len(cuts), sample
    for method, prefix, suffix in contexts(regions.text[path], target):
        result = substitute(regions, target, prefix, suffix)
        if result and result[1] != source:
            yield 'context-' + method, *result
    for method, prefix, suffix in surrounding(regions.text[path], target):
        result = fit(regions, target, prefix, suffix)
        if result and result[1] != source:
            yield 'context-' + method, *result
