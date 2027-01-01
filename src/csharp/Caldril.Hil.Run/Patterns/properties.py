"""Run in a directory containing the Unicode 17.0.0 data files.
Use the basenames from https://www.unicode.org/Public/17.0.0/{ucd,ucd/emoji,emoji}/.
Redirect standard output to Unicode.txt. See Unicode-LICENSE.txt.
"""
from collections import defaultdict


def rows(file):
    for line in open(file + '.txt', encoding='utf8'):
        line = line.partition('#')[0].strip()
        if line:
            yield [s.strip() for s in line.split(';')]


def span(pair):
    return range(int(pair.split('..')[0], 16), int(pair.split('..')[-1], 16) + 1)


def ranges(numbers):
    last = None
    for n in sorted(numbers):
        if last is None or last + 1 != n:
            if last is not None:
                yield f'{first:X}-{last:X}'
            first = n
        last = n
    if last is not None:
        yield f'{first:X}-{last:X}'


def emit(names, numbers):
    print(' '.join(names), ' '.join(ranges(numbers)), sep=':')


props = defaultdict(set)
for file in ('DerivedCoreProperties', 'PropList', 'DerivedNormalizationProps', 'emoji-data'):
    for code, name, *_ in rows(file):
        props[name].update(span(code))
for row in rows("UnicodeData"):
    if row[9] == "Y":
        props["Bidi_Mirrored"].add(int(row[0], 16))
wanted = """AHex Alpha Bidi_C Bidi_M CI Cased CWCF CWCM CWKCF CWL CWT CWU Dash DI Dep Dia
Emoji EComp EMod EBase EPres Ext ExtPict Gr_Base Gr_Ext Hex IDSB IDST IDC IDS Ideo Join_C LOE
Lower Math NChar Pat_Syn Pat_WS QMark Radical RI STerm SD Term UIdeo Upper VS WSpace XIDC XIDS""".split()
for short, name, *aliases in rows('PropertyAliases'):
    if short in wanted:
        wanted.remove(short)
        assert props[name], name
        emit(dict.fromkeys([short, name, *aliases]), props[name])
assert not wanted, wanted
scripts = defaultdict(set)
for code, name in rows('Scripts'):
    scripts[name].update(span(code))
scripts['Unknown'] = set(range(0x110000)).difference(*scripts.values())
extensions = defaultdict(set)
changed = set()
for code, names in rows('ScriptExtensions'):
    changed.update(span(code))
    for name in names.split():
        extensions[name].update(span(code))
for kind, short, name, *aliases in rows('PropertyValueAliases'):
    if kind == 'sc':
        for tag, values in [('sc=', scripts[name]), ('scx=', scripts[name] - changed | extensions[short])]:
            emit([tag + n for n in [short, name, *aliases]], values)
    elif kind == 'gc':
        print(' '.join([short, name, *aliases]) + ':=' + short)
for file in ('emoji-sequences', 'emoji-zwj-sequences'):
    for code, name, *_ in rows(file):
        print(name + ':+' + code)
for code, kind, mapping, *_ in rows('CaseFolding'):
    if kind in ('C', 'S'):
        print('fold:' + code + ' ' + mapping)
for code, lower, _, upper, condition, *_ in rows('SpecialCasing'):
    if not condition and ' ' in upper:
        print('upper:' + code + ' ' + upper)
# Store the end of each run implicitly, at the next change.
categories = ['Cn'] * 0x110000
for code, title, category, *_ in rows("UnicodeData"):
    n = int(code, 16)
    if title.endswith('First>'):
        first = n
    elif title.endswith('Last>'):
        categories[first:n+1] = [category] * (n - first + 1)
    else:
        categories[n] = category
for n, category in enumerate(categories):
    if not n or categories[n-1] != category:
        print(f'category:{n:X} {category}')
