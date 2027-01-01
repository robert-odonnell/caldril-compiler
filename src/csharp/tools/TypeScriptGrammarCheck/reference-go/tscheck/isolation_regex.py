"""Propose small, position-preserving regular expression witnesses.

Use the native syntax kind to find literals, including members of a packed
array. Keep one as an expression statement. These are reduction heuristics,
not a parser: the fixed-options native oracle must recertify every sample.
"""
import re

from isolation_candidates import Regions, BREAKS

LITERAL = 13
TRIVIA = re.compile(r'(?:\s|//[^\r\n\u2028\u2029]*|/\*[\s\S]*?\*/)*')
NAME = re.compile(r'(?:\(\?<|\\k<)([^>]*?)>')
PROPERTY = re.compile(r'\\[pP]\{[\w=]*\}?')


def patterns(text, code, a, b, left, right, end):
    """Yield a label, retained ranges and optional same-width repairs.

    left and right are the slashes. Offsets are after the BOM, in UTF-16.
    """
    delimiters = [(left, left + 1), (right, end)]
    if a > right:
        # Flag lists cannot contain blanks. First truncate, then move the
        # closing slash past unrelated flags, retaining the conflicting pair.
        yield 'flags', [(left, left + 1), (right, b)], []
        prefix = {1500: text[a:b], 1502: 'u' if text[a:b] == 'v' else 'v'}.get(code, '')
        yield 'flags', [(left, left + 1)], [(a - 1 - len(prefix), '/' + prefix)]
        return

    if code in (1499, 1500, 1509):
        # An inline modifier needs its own (? ... : ...) envelope.
        prefix = '(?' + (text[a:b] if code == 1500 else '')
        yield 'modifier', [(left, left + 1), (right, right + 1)], [(a - len(prefix), prefix), (b, ':)')]

    if code in (1514, 1515, 1532, 1005):
        for match in NAME.finditer(text, left + 1, right):
            x, y = match.span(1)
            if not x <= a <= b <= y:
                continue
            group = text[match.start()] == '('
            stop = text.find(')', y, right) if group else -1
            atom = [(match.start(), y + 1)] + ([(stop, stop + 1)] if stop >= 0 else [])
            yield 'name', delimiters + atom, []
            # Preserve only the invalid initial character or escape. Later
            # escapes in a malformed name can have independent diagnostics.
            if code in (1514, 1005):
                yield 'name-prefix', delimiters + [(match.start(), a)] + atom[1:], []
            if code in (1515, 1005) and (not group or code == 1515):
                # A duplicate declaration or reference may also require a
                # valid earlier declaration. Close a malformed sibling early.
                name = text[x:b]
                prev = text.find('(?<' + name, left + 1, match.start())
                if prev >= 0:
                    before = [(prev, prev + 3 + len(name))]
                    fixes = [(prev + 3 + len(name), '>)')]
                    if code == 1515:
                        atom = [(match.start(), b)]
                        fixes.append((b, '>)'))
                    yield 'name-pair', delimiters + before + atom, fixes
                    if code == 1005:
                        yield 'name-pair-prefix', delimiters + before + [(match.start(), a)], fixes
            break

    if code in (1518, 1523, 1524, 1525, 1526, 1527, 1528, 1529):
        for match in PROPERTY.finditer(text, left + 1, right):
            if match.start() + 3 <= a <= b <= match.end():
                context = delimiters + [match.span()]
                yield 'property', context, []
                # Avoid a second error for a missing Unicode mode or for
                # an empty sibling of the property name/value pair.
                fixes = []
                if end == right + 1:
                    if right - 1 >= match.end():
                        fixes = [(right - 1, '/u')]
                    elif right + 1 < len(text) and text[right + 1] not in BREAKS:
                        fixes = [(right + 1, 'u')]
                if code == 1523 and text[a:a + 2] == '=}':
                    fixes.append((a + 1, 'L}'))
                if code == 1525 and text[a - 2:a] == '{=':
                    fixes.append((a - 6, r'\p{gc='))
                if fixes:
                    yield 'unicode-property', context, fixes
                break

    opening = text.rfind('[^' if code == 1518 else '[', left + 1, a)
    closing = text.find(']', b, right)
    if opening >= 0 and closing >= 0:
        brackets = [(opening, opening + (2 if code == 1518 else 1)), (closing, closing + 1)]
        if code == 1516:
            brackets.append((b, min(b + 2, closing)))
        yield 'class-atom', delimiters + brackets, []
        if code == 1517 and end == right + 1 and text[a:b].startswith(r'\u{'):
            yield 'unicode-range', [(left, left + 1)] + brackets[:1], [(b, ']/u')]
        if code in (1005, 1508, 1519, 1520) and 'v' in text[right:end]:
            # One binary set operation suffices. Keep a missing operand
            # at the relevant end, or the extra operator/operand itself.
            op = max(text.rfind('--', left + 1, a), text.rfind('&&', left + 1, a))
            if code == 1520 and text[a:a + 2] in ('--', '&&'):
                yield 'set-start', delimiters + [(a - 1, a + 2)], [(a + 2, 'x]')]
            elif op >= 0:
                prefix = '[x' + text[op:op + 2]
                if code == 1520:
                    yield 'set-end', delimiters, [(a - 4, prefix), (a, ']')]
                else:
                    if code != 1508 or text[a] not in '-&':
                        prefix += 'x'
                    if code == 1005 and text[a:a + 1] in ('[', '\\'):
                        # Replace a malformed nested operand with a simple set.
                        suffix = '[]]'
                    else:
                        suffix = ']' if code == 1508 and text[a] == '-' else 'x]'
                    yield 'set-operator', delimiters, [(a - len(prefix), prefix), (b, suffix)]
        if code in (1005, 1519, 1520):
            yield 'class', delimiters + [(opening, closing + 1)], []

    if 'v' in text[right:end] and text.find(r'\q{', left + 1, a) >= 0:
        if code == 1535:
            # A nested escape can be illegal in a class string even though
            # it would start another string in an ordinary set operand.
            yield 'class-string', delimiters, [(a - 4, r'[\q{'), (b, '}]/v' if b + 2 > right else '}]')]
        if code == 1005 and a == right:
            yield 'class-string', delimiters, [(a - 7, r'[[a]\q{')]
    if code == 1125:
        start = text.rfind('\\', left + 1, a)
        if start >= 0:
            yield 'escape-prefix', delimiters + [(start, a)], []
    if code == 1487:
        yield 'octal', delimiters + [(a, min(right, b + 1))], []
    if code == 1533:
        pair = text.find('()', left + 1, right)
        if pair >= 0:
            yield 'backreference', delimiters + [(a - 1, b), (pair, pair + 2)], []

    if code in (1005, 1505, 1506, 1507):
        # A blank is a quantifiable atom. Keep the assertion before a
        # quantifier, or leave a literal atom before a malformed bound.
        start = text.rfind('{', left + 1, a)
        if code == 1507 and a > left + 1:
            yield 'quantifier', delimiters + [(max(a - 2, left + 1), b)], []
            yield 'quantifier', delimiters, [(a - 1, '|')]
        if code != 1507 and start >= 0:
            stop = re.compile(r'[\d,]*\}?').match(text, start + 1, right).end()
            bound = [(start, stop), (right, end)]
            yield 'bound', delimiters + bound, []
            fixes = []
            if start == left + 1 and left and text[left - 1] not in BREAKS:
                fixes.append((left - 1, '/ '))
            if code == 1005 and ',' in text[start + 1:stop]:
                fixes.append((start + 1, '1' * (stop - start - 1)))
            if code in (1505, 1506) and text[stop - 1] != '}':
                fixes.append((stop, '}'))
            if fixes:
                yield 'bound', bound + [(left, left + 1)], fixes

    yield 'atom', delimiters, []


def candidates(source, target, diagnostics, config=None):
    """Yield (method, erased region count, source), labeling substitutions."""
    if not config:
        return
    path, code, a, b = target
    for i, file in enumerate(source['files']):
        if file['path'] == path:
            break
    else:
        return
    capture = config['files'][i]
    if capture['text'] != file['text']:
        return
    for x, end, kind, *_ in capture.get('facts', {}).get('types', ()):
        if kind == LITERAL and 0 <= x <= a <= b <= end:
            break
    else:
        return
    # Surrogate placeholders retain the width of each astral character.
    text = re.sub(r'[\U00010000-\U0010ffff]', '\ud800\udc00', file['text'].removeprefix('\ufeff'))
    if end > len(text):
        return
    left = TRIVIA.match(text, x, end).end()
    right = text.rfind('/', left + 1, end)
    if right < 0 or text[left] != '/' or a <= left:
        return
    regions = Regions(source, None)
    others = [(path, x, y) for p, _, x, y in diagnostics
              if p == path and left < x < y <= right and (y <= a or x >= b)]

    def proposals():
        yield from patterns(text, code, a, b, left, right, end)
        if others:
            retained = [(max(x, left), min(y, end)) for p, x, y in regions.outside(others) if p == path]
            yield 'siblings', retained, []
        yield 'literal', [(left, end)], []

    seen = set()
    for label, kept, fixes in proposals():
        if any(x < 0 or x + len(s) > len(text) or any(c in BREAKS for c in text[x:x + len(s)])
               or x < b and x + len(s) > a for x, s in fixes):
            continue
        protected = [(path, x, y) for x, y in kept + [(a, b)] if x < y]
        mask = [(p, x, y) for p, x, y in regions.outside(protected) if x < y]
        sample = regions.blank(mask)
        result = sample['files'][i]
        raw = bytearray(result['text'].removeprefix('\ufeff').encode('utf-16-le', 'surrogatepass'))
        for start, replacement in fixes:
            raw[start * 2:(start + len(replacement)) * 2] = replacement.encode('utf-16-le')
        try:
            result['text'] = ('\ufeff' if file['text'].startswith('\ufeff') else '') + raw.decode('utf-16-le')
        except UnicodeDecodeError:
            continue  # Never cut through a surrogate pair.
        if sample == source or result['text'] in seen:
            continue
        seen.add(result['text'])
        method = 'regex-' + ('substitute-' if fixes else '') + label
        yield method, len(mask), sample
