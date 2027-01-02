//# level 4 The d flag does not change whether a regular expression matches
function check(s: string): boolean { return /a/d.test(s); }
console.log(check("a"), check("b"));
//= true false

//# regex-feature: a repeated lookaround
console.log(/(?=a)*b/.test("ab"));
//! This regular expression is not in Caldril at level 4. Invalid regular expression syntax. Escape literal brackets and braces as \], \{ or \}. Use complete escapes and repeat a consuming atom.

//# A `RegExp` is an immutable object, made by a literal or by `new RegExp(text, flags)`.
const made: RegExp = new RegExp("a+", "i");
console.log(/a+/i.test("xAA"), made.test("xAA"));
console.log(made.source, made.flags);
//= true true
//= a+ i

//# Each evaluation makes a new one.
function make(): RegExp { return /a/; }
const one = make();
console.log(one === make(), one === one);
//= false true

//# Case folding for capital sharp S depends on the Unicode flag.
console.log(/é/i.test("É"), /é/iu.test("É"));
console.log(/σ/i.test("ς"), /σ/iu.test("ς"));
console.log(/ẞ/i.test("ß"), /ẞ/iu.test("ß"));
//= true true
//= true true
//= false true

//# a fold to several scalars does not apply, so `/ß/i` does not match `"SS"`
console.log(/ß/i.test("SS"), /ß/iu.test("SS"));
//= false false

//# A literal is checked when the program compiles.
console.log(/a/q.test("a"));
//! TS1499

//# Lookahead and lookbehind match where the pattern does or does not stand, without taking any text.
console.log("1234567.5".replace(/\B(?=(?:\d{3})+(?!\d))(?<!\.\d*)/g, ","));
console.log("€20 $7 5".match(/(?<=[€$])\d+/gu)?.join(" "), "€20 $7 5".match(/(?<![€$\d])\d+/g)?.join(" "));
console.log("a1,b2;c3".split(/(?<=\d)[,;](?=\w)/).join("|"));
const strong = /^(?=.*\d)(?=.*[a-z])(?!.*\s).{6,}$/;
console.log(strong.test("abc123"), strong.test("abcdef"), strong.test("abc 123"));
//= 1,234,567.5
//= 20 7 5
//= a1|b2|c3
//= true false false

//# level 3 The captures of a lookaround are kept, those of a negative one never are, and a lookbehind reads towards its start.
const ahead = /(?=(\w+)(\d))a/.exec("abc1");
console.log(ahead?.[0], ahead?.[1], ahead?.[2]);
const behind = /(?<=(?<whole>\d+)(\d+))$/.exec("1053");
console.log(behind?.index, behind?.groups?.whole, behind?.[2]);
const not = /(?!(b))a/.exec("a");
console.log(not?.at(0), not?.at(1));
for (const m of "aXbXc".matchAll(/(?<=(\w))X(?=(\w))/g)) console.log(m.index, m[1], m[2]);
//= a abc 1
//= 4 1 053
//= a undefined
//= 1 a b
//= 3 b c

//# A search with lookarounds stays in proportion to the text.
const long = "a".repeat(20000);
console.log(/(?=(a*)*b)a/.test(long), /(?<=(?:a|aa)+)$/.test(long), long.match(/a(?=(a*))/g)?.length);
//= false true 20000

//# `\p{…}` matches a code point that has the property, and `\P{…}` one that does not.
console.log("né 日本 12".match(/\p{L}+/gu)?.join("|"), "né1".replace(/\P{L}/gu, "."));
console.log(/^\p{Lu}\p{Ll}+$/u.test("Élan"), /^[\p{Nd}_]+$/u.test("٣_5"), /^[^\p{L}]$/u.test("é"));
console.log(/^\p{Script=Greek}+$/u.test("αβγ"), /\p{sc=Deva}/u.test("\u0964"), /\p{scx=Deva}/u.test("\u0964"));
console.log(/^\p{Emoji_Presentation}$/u.test("😀"), /\p{Lu}/iu.test("a"), /^\p{sc=Sidetic}$/u.test("\u{10940}"));
console.log(new RegExp("^\\p{General_Category=Decimal_Number}$", "u").test("7"));
//= né|日本 né.
//= true true false
//= true false true
//= true true true
//= true

//# A property escape in a literal has the flag `u`, as in TypeScript.
console.log(/\p{L}/.test("a"));
//! TS1530

//# A property that ECMAScript does not name is refused
console.log(/\p{Greek}/u.test("a"));
//! TS1529

//# `new RegExp` throws a `SyntaxError` for a property that does not exist, and for a repeated lookaround.
for (const pattern of ["\\p{Greek}", "\\p{RGI_Emoji}", "\\pL", "\\p{sc=greek}", "(?=a)*", "(?<=a", "(?<=(a)\\1)"]) {
    try { new RegExp(pattern, "u"); console.log("made", pattern); }
    catch (error) { console.log(error instanceof SyntaxError ? error.message : "other"); }
}
//= Invalid regular expression: /\p{Greek}/u
//= Invalid regular expression: /\p{RGI_Emoji}/u
//= Invalid regular expression: /\pL/u
//= Invalid regular expression: /\p{sc=greek}/u
//= Invalid regular expression: /(?=a)*/u
//= Invalid regular expression: /(?<=a/u
//= made (?<=(a)\1)

//# level 4 An optional test on a constructed global pattern advances and resets lastIndex
const p = new RegExp("a", "g");
console.log(p?.test("a"), p.lastIndex, p?.test("a"), p.lastIndex);
//= true 1 false 0

//# `test` and `exec` always start at the beginning of the text.
const pattern = /a/;
console.log(pattern.test("aa"), pattern.test("aa"));
console.log(pattern.exec("aa")?.index, pattern.exec("aa")?.index);
//= true true
//= 0 0

//# level 4 A sticky pattern starts exactly at lastIndex
const p = /a/y;
console.log(p.test("ba"), p.lastIndex);
p.lastIndex = 1;
console.log(p.test("ba"), p.lastIndex);
//= false 0
//= true 2

//# Global and sticky patterns retain and reset lastIndex.
function tried(pattern: RegExp): void {
    try { console.log("test", pattern.test("a"), pattern.lastIndex); } catch (error) { console.log("test", error instanceof TypeError); }
    try { console.log("exec", pattern.exec("a") === null, pattern.lastIndex); } catch (error) { console.log("exec", error instanceof TypeError); }
}
tried(/a/g);
tried(/a/y);
//= test true 1
//= exec true 0
//= test true 1
//= exec true 0

//# level 3 A match is an array of its captures, `RegExpMatchArray`, with `index`, `input` and `groups`.
const m: RegExpMatchArray | null = /(?<left>\w)-(\w)/.exec("ab-cd");
if (m) {
    console.log(m.length, m[0], m[1], m[2]);
    console.log(m.index, m.input);
    console.log(m.groups?.left);
}
//= 3 b-c b c
//= 1 ab-cd
//= b

//# level 3 Its element 0 is the whole match, and every element has the type `string`
const m = /(a)b/.exec("xab");
if (m) {
    const whole: string = m[0];
    const first: string = m[1];
    console.log(whole.toUpperCase(), first.toUpperCase());
}
//= AB A

//# level 3 An element of a group that took no part is `undefined`, as in JavaScript
const m = /(a)|(b)/.exec("a");
if (m) { const text = m[2]; console.log(text); }
//= undefined

//# level 3 and its use as text traps
const m = /(a)|(b)/.exec("a");
if (m) { const text = m[2]; console.log(text.length); }
//^ trap TypeMismatch: main.ts:2:23: LibraryHolds for string

//# level 4 String.match accepts a pattern given as a string
const t = "abc"; const p = "b"; console.log(t.match(p) !== null);
//= true

//# `groups` holds the named captures, each `string | undefined`, or is `undefined` when the pattern names none.
const named = /(?<x>a)|(?<y>b)/.exec("a");
const plain = /(a)/.exec("a");
if (named && named.groups) {
    const x: string | undefined = named.groups.x;
    const y: string | undefined = named.groups.y;
    console.log(x, y);
}
if (plain) console.log(plain.groups === undefined);
//= a undefined
//= true

//# `RegExpExecArray` is another name for `RegExpMatchArray`.
const executed: RegExpExecArray | null = /a/.exec("a");
const matched: RegExpMatchArray | null = executed;
const again: RegExpMatchArray | null = "a".match(/a/);
console.log(matched?.[0], again?.[0]);
//= a a

//# level 4 search and exec count UTF-16 code units
console.log("😀a".search(/a/), /a/.exec("😀a")?.index);
//= 2 2

//# level 4 empty matches advance a UTF-16 unit without u, a code point with u
const at: number[] = [];
for (const m of "😀a".matchAll(/(?:)/g)) at.push(m.index);
console.log(at.join(" "));
console.log("😀a".replaceAll(/(?:)/g, "-"));
console.log("😀a".replaceAll(/(?:)/gu, "-"));
//= 0 1 2 3
//= -�-�-a-
//= -😀-a-

//# `match` gives `RegExpMatchArray | null` for every pattern.
const all: RegExpMatchArray | null = "aba".match(/a/g);
const none: RegExpMatchArray | null = "aba".match(/x/);
console.log(all?.join(), none === null);
//= a,a true

//# The pattern's own flags decide what it holds: the captures of the first match, or with `g` the text of every match.
function texts(pattern: RegExp): string { return "a1 a2".match(pattern)?.join() ?? "none"; }
console.log(texts(/a(\d)/));
console.log(texts(/a(\d)/g));
//= a1,1
//= a1,a2

//# A global match result has no index.
const m = "a".match(/a/g);
if (m) { console.log(m[0]); console.log(m.index); }
//= a
//= undefined

//# readonly array parameter, search and fresh results use the read type
function read<T extends (number | string)[]>(p: T): void {
  console.log(p.join(":"), p.includes("no"), p.indexOf(3), p.at(-1));
  console.log(p.slice(1).join(","), p.concat("end").join(","), p.reduce((a, x) => "ok"));
  console.log(p.some(x => x === 2), p.every(x => x !== "no"), p.find(x => x === 2), p.findIndex(x => x === 3));
}
const xs: number[] = [1, 2, 3];
read(xs);
console.log(xs.join(","));
//= 1:2:3 false 2 3
//= 2,3 1,2,3,end ok
//= true true 2 2
//= 1,2,3

//# `matchAll` and `replaceAll` need `g` and otherwise throw `TypeError`.
try { "a".matchAll(/a/); console.log("made"); } catch (error) { console.log(error instanceof TypeError); }
//= true

//# `matchAll` and `replaceAll` need `g` and otherwise throw `TypeError`.
try { console.log("a".replaceAll(/a/, "b")); } catch (error) { console.log(error instanceof TypeError); }
//= true

//# `split` puts the captures between the pieces.
console.log("a-b+c".split(/([-+])/).join("|"));
//= a|-|b|+|c

//# Its result is `string[]`.
const pieces: string[] = "a,b".split(/,/);
console.log(pieces.length);
//= 2

//# level 3 When a capture group took no part in a match of the separator, `split` traps
const pieces = "a-b".split(/(-)|(\+)/);
console.log(pieces.length);
//^ trap TypeMismatch: main.ts:1:16: LibraryHolds, a group of the pattern took no part

//# level 3 unless its result goes straight into a place declared `(string | undefined)[]`, which receives `undefined` for that group
const pieces: (string | undefined)[] = "a-b".split(/(-)|(\+)/);
console.log(pieces.length, pieces[2] === undefined);
//= 4 true

//# A replacement string may use `$$`, `$&`, dollar-backtick, `$'`, `$1` to `$99` and `$<name>`.
console.log("xby".replace(/b/, "$$"));
console.log("xby".replace(/b/, "[$&]"));
console.log("xby".replace(/b/, "[$`]"));
console.log("xby".replace(/b/, "[$']"));
console.log("xby".replace(/(b)/, "[$1]"));
console.log("abcdefghijk".replace(/(a)(b)(c)(d)(e)(f)(g)(h)(i)(j)(k)/, "$11"));
console.log("xby".replace(/(?<name>b)/, "[$<name>]"));
//= x$y
//= x[b]y
//= x[x]y
//= x[y]y
//= x[b]y
//= k
//= x[b]y

//# A replacement function receives the match, each capture, the index, the text and, when the pattern names captures, the groups.
const plain = "xab".replace(/(a)(b)/, (...all: unknown[]) => { console.log(all.length, all.join(" ")); return "R"; });
console.log(plain);
"xab".replace(/(?<n>a)(b)/, (match: string, one: string, two: string, index: number, text: string, groups: { [name: string]: string | undefined }) => {
    console.log(6, groups.n);
    return "";
});
//= 5 ab a b 1 xab
//= xR
//= 6 a

//# level 4 A replacement callback cannot narrow every rest argument to string
'a'.replace(/(a)/, (m: string, ...rest: string[]) => m + rest.length);
//! = Caldril cannot yet compile a replacement function with a narrower rest type. Write a function with the exact parameter and return types required here and call the original inside it.

//# level 3 Declare a capture `string`, which traps when the group took no part
console.log("a".replace(/(a)|(b)/, (match: string, one: string, two: string) => two));
//^ trap TypeMismatch: main.ts:1:13: expected String

//# or `string | undefined`
console.log("a".replace(/(a)|(b)/, (match: string, one: string | undefined, two: string | undefined) => two ?? "none"));
//= none

//# A rest parameter must be `unknown[]`, since it takes captures, the index and the text together.
console.log("ab".replace(/(a)/, (match: string, ...rest: unknown[]) => rest.join(" ") + "|"));
//= a 0 ab|b

//# A default of another type than `string` is read as what it is
const m = /(a)|(b)/.exec("a");
if (m) {
  const x: string | number = m[2] ?? 5;
  const u: unknown = x;
  const kind = (value: string | number): string => typeof value;
  console.log(x, `${x}`, String(x), typeof x, u === 5, kind(x));
}
//= 5 5 5 number true number
//# replacement strings, a group that the pattern lacks and one without a text
console.log("abc".replace(/(b)/, "$2"), "abc".replace(/b/, "[$<x>]"), "abc".replace(/(z)|b/, "[$1]"), "abc".replace(/(?<x>z)|b/, "[$<x>]"));
//= a$2c a[$<x>]c a[]c a[]c

//# level 4 An unknown named group contributes empty text to a replacement
console.log("2026-12".replace(/(?<year>\d+)-(?<month>\d+)/, "$<mouth>/$<year>"));
//= /2026

//# An unknown named replacement contributes the empty string.
const order = ["$<month>/$<year>", "$<mouth>/$<year>"];
for (const one of order) {
  try { console.log("2026-12".replace(/(?<year>\d+)-(?<month>\d+)/, one)); }
  catch (error) { console.log(error instanceof TypeError); }
}
//= 12/2026
//= /2026

//# test and exec of a pattern with g that is made at the call start at the beginning, as every call makes a new pattern
for (const s of ["ab", "ba", "c"]) console.log(/a/g.test(s), /a/g.exec(s)?.index, new RegExp("b", "g").test(s));
//= true 0 true
//= true 1 true
//= false undefined false

//# level 4 A stored global pattern keeps its lastIndex across test and exec
const p = /a/g;
console.log(p.test("aba"), p.lastIndex, p.exec("aba")?.index, p.lastIndex, p.test("aba"), p.lastIndex);
//= true 1 2 3 false 0

//# alone A property escape in a constant constructor needs the Unicode flag
// spec: INTRINSIC-014(2)
console.log(new RegExp("^\\p{General_Category=Decimal_Number}$").test("7"));
//! needs the u flag
