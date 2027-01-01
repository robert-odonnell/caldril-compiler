//# The standard String declarations reject this call to starts_with_at.
const s = "abc";
const i = 1;
console.log("before");
console.log(s.starts_with_at("a", 2 ** 31 + i));
//! TS2551

//# The standard String declarations reject this call to code_points.
const s = "abc";
const i = 1;
console.log("before");
console.log(s.code_points(0.25, 1));
//! TS2551

//# string method, case conversion uses unicode default mappings
const lower = "a".repeat(65);
const upper = "Z".repeat(65);
const mixed = "😀" + lower + "é中" + upper + "😀";
console.log(mixed.toUpperCase() === "😀" + "A".repeat(65) + "É中" + upper + "😀");
console.log(mixed.toLowerCase() === "😀" + lower + "é中" + "z".repeat(65) + "😀");
console.log("😀é中 ßŉﬀ 𐐨".toUpperCase());
console.log("ΟΔΟΣ ΣΑΣ Σ İ 1ʰΣ AΣʰ".toLowerCase());
//= true
//= true
//= 😀É中 SSʼNFF 𐐀
//= οδος σας σ i̇ 1ʰσ aςʰ

//# The standard String declarations reject this call to byte_length.
const s = "é😀z";
console.log(`${s.length} ${s.byte_length()} ${s.slice(1, 2)} ${s.cut(2, 6)}`);
//! TS2339
//! TS2339

//# string method, replacement callback
const s = "😀aa";
const f = (match: string, offset: number) => match + offset + "$&";
console.log(`${s.replace("a", f)} ${s.replaceAll("a", f)}`);
//= 😀a2$&a 😀a2$&a3$&

//# string method, trim recognizes the whole whitespace set at both ends
const spaces = "\u0009\u000a\u000b\u000c\u000d \u00a0\u1680\u2000\u2001\u2002\u2003\u2004\u2005\u2006\u2007\u2008\u2009\u200a\u2028\u2029\u202f\u205f\u3000\ufeff";
const keep = "\u0085\u180e\u200b😀";
const text = spaces + keep + spaces;
console.log(text.trim() === keep);
console.log(text.trimStart() === keep + spaces);
console.log(text.trimEnd() === spaces + keep);
console.log(spaces.trim() === "");
//= true
//= true
//= true
//= true

//# The standard String declarations reject this call to byte_length.
const s = "aéb";
console.log(s.byte_length(), s.byte_at(1), s.code_points(0, 4), s.advance(0, 2), s.index_of("b", 0), s.starts_with_at("é", 1), s.cut(1, 3), "1.5".parse_f64_or_nan(), s.concat("!"));
//! TS2339
//! TS2339
//! TS2551
//! TS2339
//! TS2551
//! TS2551
//! TS2339
//! TS2339

//# The standard String declarations reject this call to index_of.
const s = "aéb";
console.log(s.index_of("b", 0), s.indexOf("b"));
//! TS2551

//# The standard String declarations reject this call to byte_at.
const at: number = 0.5;
console.log("ab".byte_at(at));
//! TS2339

//# `replace` changes the first exact match and `replaceAll` changes all non-overlapping matches from left to right.
console.log("abab".replace("a", "x"), "abab".replaceAll("a", "x"), "aaa".replaceAll("aa", "x"), "a+a".replace("+", "."));
//= xbab xbxb xa a.a

//# An empty pattern matches between UTF-16 code units.
const result = "a😀".replaceAll("", "-");
console.log("a😀".replace("", "-"), result.length, result.charCodeAt(3), result.charCodeAt(5), result.split("-").join(""));
//= -a😀 7 55357 56832 a😀

//# A pair of dollar signs in a replacement produces one.
console.log("a".replaceAll("a", "$$"));
//= $

//# The standard String declarations reject this call to split.
console.log("a,b".split().length, "a,b".split(undefined)[0], "a,b".split(undefined, 1).length, "a,b".split(undefined, 0).length);
//! TS2554
//! TS2769
//! TS2769
//! TS2769

//# level 3 An empty separator splits a surrogate pair into two code units.
const xs = "a😀b".split("");
console.log(xs.join(""), xs[1].charCodeAt(0), xs[2].charCodeAt(0), xs.length);
//= a😀b 55357 56832 4

//# A regular expression literal with a backreference
console.log(/(a)\1/.test("aa"));
//! This regular expression is not in Caldril at level 4. Compare the captures after the match instead of using a backreference.

//# As a tag, `String.raw` interleaves literal raw pieces (line endings normalized to LF) with the profile text of each substitution.
console.log(String.raw`a\n${1}-${true}-${undefined}`);
//= a\n1-true-undefined

//# (line endings normalized to LF)
console.log(String.raw`a
b`.length);
//= 3

//# level 4 String.raw requires a tagged template
function f(pieces: TemplateStringsArray): string { return String.raw(pieces); }
console.log(f`a`);
//! = Caldril cannot yet compile `String.raw`. Use a string receiver with explicit string or number arguments.

//# `String.fromCodePoint(...codes)` builds a string from Unicode code points.
console.log(String.fromCodePoint(65, 0x1F600), String.fromCodePoint().length);
//= A😀 0

//# `String.fromCodePoint(...codes)`
const codes = [97, 98];
console.log(String.fromCodePoint(...codes));
//= ab

//# `trimStart` and `trimEnd` use the whitespace set above.
console.log(`[${"\u00A0\uFEFFa ".trimStart()}]`, `[${" a\u3000\u2028".trimEnd()}]`);
//= [a ] [ a]

//# `repeat`, `padStart` and `padEnd` use code-point lengths.
console.log("😀é".repeat(3).length, "😀".padStart(3, "-"), "😀".padEnd(3, "-"), "a".padStart(4, "😀é"));
//= 9 -😀 😀- 😀éa

//# `localeCompare` without a locale has one order: letters, then accents, then lower case before upper.
console.log("a".localeCompare("b"), "a".localeCompare("a"), "a".localeCompare("A"), "b".localeCompare("Á"));
console.log(["Zoe", "résumé", "zoe", "Résumé", "resume", "a b", "ab", "a-b", "10", "9", "straße", "strasse"].toSorted((a, b) => a.localeCompare(b)).join());
//= -1 0 -1 1
//= 10,9,a b,a-b,ab,resume,résumé,Résumé,strasse,straße,zoe,Zoe

//# `Math.hypot` uses a scaled, compensated sum.
console.log(Math.hypot(3, 4), Math.hypot(), Math.hypot(Infinity, NaN), Math.hypot(1, NaN), Math.hypot(3e200, 4e200) < Infinity);
//= 5 0 Infinity NaN true

//# `Math.fround` and `Math.f16round` round to binary32 and binary16 respectively, ties to even, and widen the result to binary64.
console.log(Math.fround(0.1), Math.f16round(0.1), Math.fround(16777217), Math.f16round(2049), Math.f16round(2051));
//= 0.10000000149011612 0.0999755859375 16777216 2048 2052

//# `Math.sumPrecise` of anything but a numeric iterable.
console.log(Math.sumPrecise("12"));
//! TS2345

//# math.sumPrecise of anything but a numeric iterable
Math.sumPrecise(...['123'] as [string]);
//! TS2345

//# math.sumPrecise of anything but a numeric iterable
globalThis.Math['sumPrecise'](new BigInt64Array(2));
//! TS2345

//# sums a numeric iterable exactly before rounding once to binary64
console.log(Math.sumPrecise([1e20, 0.1, -1e20]), Math.sumPrecise([1e308, 1e308, 1, -1e308, -1e308]), Math.sumPrecise(new Set([1, 2, 3])), Math.sumPrecise(new Map([[1, 2]]).values()) + 1);
//= 0.1 1 6 3

//# rounding once to binary64, ties to even.
console.log(Math.sumPrecise([2 ** 53, 1]) === 2 ** 53, Math.sumPrecise([2 ** 53 + 2, 1]) === 2 ** 53 + 4);
//= true true

//# alone the seed of the run fixes the numbers of `Math.random`: these are those of seed 1
console.log(Math.random(), Math.random());
const { random } = Math; const read = Math.random; const math = Math;
console.log(random(), read(), math.random(), globalThis.Math.random());
//= 0.7029218331588505 0.5204366199388569
//= 0.5741057000197225 0.39132860204190445 0.6971784165599615 0.1435720367444362

//# level 3 alone `Math.random` as a function value
class Dice { constructor(private readonly next: () => number = Math.random) {} roll(): number { return Math.floor(this.next() * 6) + 1; } }
const dice = new Dice(); console.log(dice.roll(), dice.roll(), new Dice(() => 0.5).roll());
console.log([10, 20].map(Math.random).join(), Array.from({ length: 1 }, Math.random)[0]);
function* draws(): Generator<number> { while (true) yield Math.random(); }
for (const x of draws()) { console.log(x); break; }
//= 5 4 4
//= 0.5741057000197225,0.39132860204190445 0.6971784165599615
//= 0.1435720367444362

//# alone an isolate has numbers of its own, which its place among those its parent started fixes
for (let i = 0; i < 2; i++) { console.log(runIsolated(() => String(Math.random()))); console.log(Math.random()); }
//= 0.0878645436097566
//= 0.7029218331588505
//= 0.8911822336464305
//= 0.5204366199388569

//# alone an isolate that an isolate starts, without any grant for the numbers
console.log(runIsolated(() => runIsolated(() => String(Math.random())), { grants: ["spawn"] }));
//= 0.08271455039396736

//# every number is from 0 up to and without 1
let low = 1; let high = 0; let sum = 0;
for (let i = 0; i < 10000; i++) { const x = Math.random(); low = Math.min(low, x); high = Math.max(high, x); sum += x; }
console.log(low >= 0, low < 0.01, high < 1, high > 0.99, Math.abs(sum / 10000 - 0.5) < 0.02);
//= true true true true true

//# parts of a string, positions from the end and outside the string
const s = "aé😀b";
console.log(s.slice(1, 4), s.slice(-3), s.substring(4, 1), s.substring(-1, 2), s.indexOf("b"), s.lastIndexOf("z"));
console.log(s.at(-1), s.at(9), `[${s.charAt(9)}]`, s.codePointAt(2), s.codePointAt(9));
//= é😀 😀b é😀 aé 4 -1
//= b undefined [] 128512 undefined

//# repeat, padding and split at their limits
function many(n: number): string { try { return "ab".repeat(n); } catch (e) { return e instanceof RangeError ? "RangeError" : "other"; } }
console.log(many(1.5), many(-1), many(Infinity), "ab".padStart(5, "xyz"), `[${"ab".padEnd(4)}]`, "ab".padStart(1), "a,,b".split(",").length);
//= ab RangeError RangeError xyzab [ab  ] ab 3

//# The text of a URI is written with escapes and read back
for (const s of ["a b&c=d/é", "ü😀-_.!~*'()", ";/?:@&=+$,#", "%a%20", ""]) console.log(encodeURIComponent(s), encodeURI(s), decodeURIComponent(encodeURIComponent(s)) === s, decodeURI(encodeURI(s)) === s);
console.log(decodeURIComponent("a%20b%c3%A9%3b%2F"), decodeURI("a%20b%c3%A9%3b%2F"), encodeURIComponent(5), encodeURIComponent(true));
const query = { a: 1, "b c": "x&y" }; const text = Object.entries(query).map(([k, v]) => `${encodeURIComponent(k)}=${encodeURIComponent(v)}`).join("&");
console.log(text, text.split("&").map(p => p.split("=").map(decodeURIComponent).join(":")).join());
//= a%20b%26c%3Dd%2F%C3%A9 a%20b&c=d/%C3%A9 true true
//= %C3%BC%F0%9F%98%80-_.!~*'() %C3%BC%F0%9F%98%80-_.!~*'() true true
//= %3B%2F%3F%3A%40%26%3D%2B%24%2C%23 ;/?:@&=+$,# true true
//= %25a%2520 %25a%2520 true true
//=   true true
//= a bé;/ a bé%3b%2F 5 true
//= a=1&b%20c=x%26y a:1,b c:x&y

//# An escape that is not of a character throws an error named URIError
for (const s of ["%", "%zz", "%ff", "%C3x", "%C3é", "%ED%A0%80", "%C0%80"]) for (const f of [decodeURIComponent, decodeURI])
  try { console.log("no", f(s)); } catch (e) { console.log(e instanceof Error && e.name, String(e)); }
//= URIError URIError: URI malformed
//= URIError URIError: URI malformed
//= URIError URIError: URI malformed
//= URIError URIError: URI malformed
//= URIError URIError: URI malformed
//= URIError URIError: URI malformed
//= URIError URIError: URI malformed
//= URIError URIError: URI malformed
//= URIError URIError: URI malformed
//= URIError URIError: URI malformed
//= URIError URIError: URI malformed
//= URIError URIError: URI malformed
//= URIError URIError: URI malformed
//= URIError URIError: URI malformed
