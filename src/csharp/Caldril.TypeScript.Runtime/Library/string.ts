// String's methods with the profile's code-point semantics (03-profile.md section 5, Strings):
// every length and position counts Unicode code points (@caldril-difference TSD-001), storage stays UTF-8,
// and a code point is 1 to 4 bytes. Lowering calls these exports for the members of `String`, through
// Caldril.TypeScript.Runtime/RuntimeLibrary.Strings.cs (34-runtime-library-in-typescript.md, section 14).
//
// They stand on the prelude's String methods, which a TypeScript string has under their own
// names: byte_length and byte_at, the code-point methods
// code_points, advance and index_of, starts_with_at, and cut, which copies the
// bytes between two code-point boundaries. Each is one VM intrinsic, called inline. An offset
// here is a byte offset; a position counts code points.
// - s.length is code_points over the whole string: O(1) once the VM has classified the string;
// - a position becomes a byte offset by advance: O(1) for ASCII, a native walk otherwise;
// - a search is index_of, a native byte search, and a found byte offset becomes a position by
//   code_points. For UTF-8 a byte match of a well-formed needle starts at a code-point boundary,
//   so a byte search finds exactly the code-point matches.
//
// Every string these make is cut at code-point boundaries (cut refuses any other offset), so it is
// UTF-8 whenever its inputs are, and a TypeScript string always is. Ill-formed text that reaches
// one by another path hard-traps (InvalidString) in the intrinsic that meets it.

import { RangeError, URIError } from "./errors.ts";

/** @intrinsic string_to_bytes_utf8 */
declare function toBytes(s: string): Uint8Array;
/** @intrinsic string_from_bytes_utf8 */
declare function fromBytes(b: Uint8Array): string;

// ToIntegerOrInfinity is written inline in each function, as the IR helpers had it:
// `x !== x ? 0 : Math.trunc(x)` (NaN is 0, an infinity stays, anything else is truncated).

// s.length: the code points of the whole string, which the VM counts once per string and caches.
export function length(s: string): number {
  return s.code_points(0, s.byte_length());
}

// The byte offset `count` code points after the boundary `from`, or the byte length when the
// string ends first. Every code point is at least a byte, so a count beyond the byte length,
// +Infinity included, saturates as the byte length does; advance itself takes an i32. `count` is
// never negative or NaN here.
function advanceBy(s: string, from: number, count: number): number {
  const end = s.byte_length();
  if (count > end) {
    return s.advance(from, end);
  }
  return s.advance(from, count);
}

// s.charAt(position): the code point at position, or "" outside the string.
export function charAt(s: string, position: number): string {
  const p = position !== position ? 0 : Math.trunc(position);
  if (p < 0) {
    return "";
  }
  const at = advanceBy(s, 0, p);
  if (at >= s.byte_length()) {
    return "";
  }
  return s.cut(at, s.advance(at, 1));
}

// s.at(index): the code point at index, as a string, counting from the
// end for a negative index; absent outside the string.
export function atOrAbsent(s: string, index: number): string | undefined {
  let k = index !== index ? 0 : Math.trunc(index);
  if (k < 0) {
    k = k + length(s);
  }
  if (k < 0) {
    return undefined;
  }
  const at = advanceBy(s, 0, k);
  if (at >= s.byte_length()) {
    return undefined;
  }
  return s.cut(at, s.advance(at, 1));
}

// s.codePointAt(position): the whole code point (never a surrogate half), or -1 outside the
// string. The profile's s.codePointAt(p) gives the absent value there, from this
// (RuntimeLibrary.Absent.cs).
export function codePointAt(s: string, position: number): number {
  const p = position !== position ? 0 : Math.trunc(position);
  if (p < 0) {
    return -1;
  }
  const at = advanceBy(s, 0, p);
  if (at >= s.byte_length()) {
    return -1;
  }
  const lead = s.byte_at(at);
  return lead < 128 ? lead : decodeAt(s, at);
}

// The scalar at a byte offset. Finding its end traps InvalidString when the bytes there are not
// well-formed UTF-8, so the bits below need no check of their own.
function decodeAt(s: string, at: number): number {
  const width = s.advance(at, 1) - at;
  let scalar = s.byte_at(at);
  if (width === 1) {
    return scalar;
  }
  scalar = scalar & (0x7f >> width);
  for (let i = 1; i < width; i = i + 1) {
    scalar = (scalar << 6) | (s.byte_at(at + i) & 0x3f);
  }
  return scalar;
}

// s.slice(start, end); an absent end is +Infinity.
export function slice(s: string, start: number, end: number): string {
  let from = start !== start ? 0 : Math.trunc(start);
  let to = end !== end ? 0 : Math.trunc(end);
  // Only a position counted from the end needs the length.
  if (from < 0 || to < 0) {
    const count = length(s);
    if (from < 0) {
      from = from + count;
    }
    if (from < 0) {
      from = 0;
    }
    if (to < 0) {
      to = to + count;
    }
    if (to < 0) {
      to = 0;
    }
  }
  if (from >= to) {
    return "";
  }
  const first = advanceBy(s, 0, from);
  return s.cut(first, advanceBy(s, first, to - from));
}

// s.substring(start, end); an absent end is +Infinity.
export function substring(s: string, start: number, end: number): string {
  let from = start !== start ? 0 : Math.trunc(start);
  let to = end !== end ? 0 : Math.trunc(end);
  if (from < 0) {
    from = 0;
  }
  if (to < 0) {
    to = 0;
  }
  if (from > to) {
    const swap = from;
    from = to;
    to = swap;
  }
  if (from === to) {
    return "";
  }
  const first = advanceBy(s, 0, from);
  return s.cut(first, advanceBy(s, first, to - from));
}

// s.indexOf(search, position); an absent position is 0. The search starts at the position's byte
// offset, and a match's byte offset becomes a position by counting from there.
export function indexOf(s: string, search: string, position: number): number {
  let p = position !== position ? 0 : Math.trunc(position);
  if (p < 0) {
    p = 0;
  }
  const end = s.byte_length();
  const at = s.advance(0, p > end ? end : p);
  const found = s.index_of(search, at);
  if (found < 0) {
    return -1;
  }
  // Short of the end, `at` is exactly p code points in; at the end the position was clamped to
  // the length.
  if (at < end) {
    return p + s.code_points(at, found);
  }
  return s.code_points(0, found);
}

// s.lastIndexOf(search, position); an absent or NaN position is +Infinity. The forward search
// repeated from each match, counting positions as it goes (a backward search waits
// for a measured need), so its cost is the forward search's. `+ 0` turns -0 into the 0 it returns.
export function lastIndexOf(s: string, search: string, position: number): number {
  let p = position !== position ? Infinity : Math.trunc(position) + 0;
  if (p < 0) {
    p = 0;
  }
  // An empty search matches at every position: the last is the position itself, clamped to the
  // length.
  if (search.byte_length() === 0) {
    const count = length(s);
    return p < count ? p : count;
  }
  const end = s.byte_length();
  // `index` is the position of byte offset `at`.
  let at = 0;
  let index = 0;
  let found = -1;
  while (true) {
    const match = s.index_of(search, at);
    if (match < 0) {
      break;
    }
    index = index + s.code_points(at, match);
    if (index > p) {
      break;
    }
    found = index;
    if (match >= end) {
      break;
    }
    at = s.advance(match, 1);
    index = index + 1;
  }
  return found;
}

// s.includes(search, position); an absent position is 0. Only whether there is a match matters,
// so no position is counted.
export function includes(s: string, search: string, position: number): boolean {
  let p = position !== position ? 0 : Math.trunc(position);
  if (p < 0) {
    p = 0;
  }
  return s.index_of(search, advanceBy(s, 0, p)) >= 0;
}

// s.startsWith(search, position); an absent position is 0.
export function startsWith(s: string, search: string, position: number): boolean {
  let p = position !== position ? 0 : Math.trunc(position);
  if (p < 0) {
    p = 0;
  }
  return s.starts_with_at(search, advanceBy(s, 0, p));
}

// s.endsWith(search, endPosition); an absent end is +Infinity. The match is the search's bytes
// ending at the end position's byte offset.
export function endsWith(s: string, search: string, endPosition: number): boolean {
  let e = endPosition !== endPosition ? 0 : Math.trunc(endPosition);
  if (e < 0) {
    e = 0;
  }
  const start = advanceBy(s, 0, e) - search.byte_length();
  if (start < 0) {
    return false;
  }
  return s.starts_with_at(search, start);
}

// The profile limits a string result to 2^29 - 24 code points.
const maximumStringLength = 536870888;

// The fill repeated whole times, then its leading code points up to the target.
export function pad(s: string, target: number, fill: string, atStart: boolean): string {
  target = target !== target ? 0 : Math.trunc(target);
  const count = target - length(s);
  if (count <= 0) {
    return s;
  }
  if (fill.byte_length() === 0) {
    return s;
  }
  if (target > maximumStringLength) {
    throw new RangeError("Invalid string length");
  }
  const size = length(fill);
  const whole = Math.floor(count / size);
  const padding = repeatWhole(fill, whole) + fill.cut(0, advanceBy(fill, 0, count - whole * size));
  if (atStart) {
    return padding + s;
  }
  return s + padding;
}

export function repeat(s: string, count: number): string {
  count = count !== count ? 0 : Math.trunc(count);
  if (count < 0 || count === Infinity) {
    throw new RangeError("Invalid count value");
  }
  if (count === 0 || s.byte_length() === 0) {
    return "";
  }
  if (count * length(s) > maximumStringLength) {
    throw new RangeError("Invalid string length");
  }
  return repeatWhole(s, count);
}

// Both callers have bounded the length of the result.
function repeatWhole(s: string, count: number): string {
  let n = count;
  let result = "";
  let piece = s;
  while (n > 0) {
    if (n % 2 === 1) {
      result = result + piece;
    }
    n = Math.floor(n / 2);
    if (n > 0) {
      piece = piece + piece;
    }
  }
  return result;
}

// Consume one non-ASCII whitespace scalar, or leave the offset at that scalar.
// A complete UTF-8 scalar can match the table only at a scalar boundary.
// advance validates the source sequence before the comparison.
function wideWhitespaceEnd(s: string, at: number): number {
  const spaces = "\u00a0\u1680\u2000\u2001\u2002\u2003\u2004\u2005\u2006\u2007\u2008\u2009\u200a\u2028\u2029\u202f\u205f\u3000\ufeff";
  const next = s.advance(at, 1);
  return spaces.index_of(s.cut(at, next), 0) < 0 ? at : next;
}

// The first non-whitespace byte for trimStart, and for parseFloat and parseInt (number.ts).
export function skipWhitespace(s: string): number {
  const end = s.byte_length();
  let at = 0;
  while (at < end) {
    const lead = s.byte_at(at);
    if (lead < 128) {
      if ((lead < 9 || lead > 13) && lead !== 32) {
        break;
      }
      at++;
    } else {
      const next = wideWhitespaceEnd(s, at);
      if (next === at) {
        break;
      }
      at = next;
    }
  }
  return at;
}

export function trimSides(s: string, atStart: boolean, atEnd: boolean): string {
  const end = s.byte_length();
  const first = atStart ? skipWhitespace(s) : 0;
  let last = end;
  if (atEnd) {
    while (last > first) {
      let back = last - 1;
      let lead = s.byte_at(back);
      if (lead < 128) {
        if ((lead < 9 || lead > 13) && lead !== 32) {
          break;
        }
      } else {
        while (lead < 192) {
          back--;
          lead = s.byte_at(back);
        }
        if (wideWhitespaceEnd(s, back) === back) {
          break;
        }
      }
      last = back;
    }
  }
  return first === 0 && last === end ? s : s.cut(first, last);
}

// s.split(separator, limit) for a string separator; an absent limit is 2^32 - 1. An empty
// separator splits into code points (JavaScript: UTF-16 units, so "😀".split("") is one element
// here and two there).
export function split(s: string, separator: string | undefined, limit: number): string[] {
  const result: string[] = [];
  splitEach(s, separator, limit, piece => { result.push(piece); });
  return result;
}

export function splitEach(s: string, separator: string | undefined, limit: number, append: (piece: string) => void): void {
  // ToUint32(limit).
  let most = 0;
  if (limit - limit === 0) {
    most = Math.trunc(limit) % 4294967296;
    if (most < 0) {
      most = most + 4294967296;
    }
  }
  if (most === 0) {
    return;
  }
  if (separator === undefined) {
    append(s);
    return;
  }
  // Narrow once before the search loop.
  const by: string = separator;
  const end = s.byte_length();
  const size = by.byte_length();
  let at = 0;
  let emitted = 0;
  if (size === 0) {
    while (at < end && emitted < most) {
      const next = s.advance(at, 1);
      append(s.cut(at, next));
      emitted++;
      at = next;
    }
    return;
  }
  // `at` is where the current piece starts.
  while (true) {
    const found = s.index_of(by, at);
    if (found < 0) {
      break;
    }
    append(s.cut(at, found));
    emitted++;
    if (emitted >= most) {
      return;
    }
    at = found + size;
  }
  append(s.cut(at, end));
}

// s.replace(pattern, replacement) and s.replaceAll(pattern, replacement) for a string pattern,
// with literal replacement text. An empty pattern matches at
// every code-point boundary, the start and the end included.
export function replace(s: string, pattern: string, replacement: string, all: boolean): string {
  if (replacement.index_of("$$", 0) >= 0 || replacement.index_of("$&", 0) >= 0 ||
      replacement.index_of("$`", 0) >= 0 || replacement.index_of("$'", 0) >= 0) {
    throw new RangeError("Replacement directives ($$, $&, $` and $') are outside the string-pattern profile. Construct the replacement text explicitly.");
  }
  return replaceCallback(s, pattern, () => replacement, all);
}

export function replaceCallback(s: string, pattern: string,
    replacement: (match: string, offset: number, input: string) => string, all: boolean): string {
  const end = s.byte_length();
  const size = pattern.byte_length();
  const width = length(pattern);
  let offset = 0;
  const parts: string[] = [];
  let copied = 0;
  let search = 0;
  while (search <= end) {
    const match = s.index_of(pattern, search);
    if (match < 0) {
      break;
    }
    const prefix = s.cut(copied, match);
    offset += length(prefix);
    parts.push(prefix, replacement(pattern, offset, s));
    offset += width;
    copied = match + size;
    if (!all) {
      break;
    }
    search = copied;
    if (size === 0) {
      if (search === end) {
        break;
      }
      search = s.advance(search, 1);
    }
  }
  parts.push(s.cut(copied, end));
  return joined(parts, 0, parts.length);
}

// The strings parts[from..to) one after another, halving the range as Array.join does, so the
// bytes copied grow as n log n, never n^2.
function joined(parts: string[], from: number, to: number): string {
  if (from >= to) {
    return "";
  }
  if (from + 1 === to) {
    return parts[from];
  }
  const middle = Math.floor((from + to) / 2);
  return joined(parts, from, middle) + joined(parts, middle, to);
}

// s[i]: the code point at i, which must be an integer from 0 to the length less one, as an array
// index must; anything else traps (InvalidString, by reading the byte there), as an array read
// outside the array does (profile Q2).
export function indexed(s: string, i: number): string {
  const at = Math.trunc(i) === i && i >= 0 ? advanceBy(s, 0, i) : -1;
  return codePointStringAt(s, at);
}

// The code point whose lead byte is at byte offset `at`, as a string: one step of
// `for (const c of s)`, which then advances by its byte length. Reading the lead byte traps
// outside the string (InvalidString), as s[i] must; an ASCII byte is its own code point, and any
// other sequence is measured, and so validated, by advance.
export function codePointStringAt(s: string, at: number): string {
  const lead = s.byte_at(at);
  if (lead < 0x80) {
    return s.cut(at, at + 1);
  }
  return s.cut(at, s.advance(at, 1));
}

// The IR encoder needs a byte array. Only a checked scalar reaches it.
export function checkedCodePoint(value: number): number {
  if (Math.trunc(value) !== value || value < 0 || value > 0x10ffff) {
    throw new RangeError("Invalid code point");
  }
  if (value >= 0xd800 && value <= 0xdfff) {
    throw new RangeError("a lone surrogate code point has no UTF-8 form");
  }
  return value;
}

// The compiler initializes both fields from the source segments before calling a tag.
export class TemplatePieces {
    readonly cooked: readonly string[] = [];
    readonly raw: readonly string[] = [];
}

// TS-VALUE-006(10). The arrays of the templates evaluated so far. Every evaluation of a template sees its
// one array, so an assertion that would make it writable fails.
const templateArrays: (readonly string[])[] = [];

export function keepTemplate(cooked: readonly string[], raw: readonly string[]): void {
    templateArrays.push(cooked, raw);
}

export function isTemplateArray(value: readonly string[]): boolean {
    return templateArrays.includes(value);
}

// The offset of the first byte that is not UTF-8, or -1. The intrinsic
// string_from_bytes_utf8 traps for such a byte, and a program cannot catch a trap.
export function malformedAt(bytes: Uint8Array): number {
    const end = bytes.length;
    let i = 0;
    while (i < end) {
        const lead = bytes[i];
        if (lead < 128) {
            ++i;
            continue;
        }
        const size = lead >= 194 && lead <= 223 ? 2 : lead >= 224 && lead <= 239 ? 3 : lead >= 240 && lead <= 244 ? 4 : 0;
        if (size === 0 || i + size > end) return i;
        // The second byte's range excludes overlong forms, surrogates and code points past U+10FFFF.
        const second = bytes[i + 1];
        if (second < (lead === 224 ? 160 : lead === 240 ? 144 : 128) || second > (lead === 237 ? 159 : lead === 244 ? 143 : 191)) return i;
        for (let k = 2; k < size; ++k)
            if (bytes[i + k] < 128 || bytes[i + k] > 191) return i;
        i += size;
    }
    return -1;
}

// spec: TS-TEXT-013
// The text of a URI, and of a part of one. An escape is '%' and the two hexadecimal digits of a byte of the text's UTF-8 form.
// Every other character than a letter, a digit and "-_.!~*'()" is written as escapes; those that divide a URI stay in a whole one.
const uriMarks = "-_.!~*'()";
const uriDividers = ";/?:@&=+$,#";

export function encodeUri(text: string, isWhole: boolean): string {
    const kept = isWhole ? uriMarks + uriDividers : uriMarks;
    const digits = "0123456789ABCDEF";
    const end = text.byte_length();
    let made = "";
    let from = 0;
    for (let at = 0; at < end; at++) {
        const byte = text.byte_at(at);
        if (byte >= 97 && byte <= 122 || byte >= 48 && byte <= 57 || byte >= 65 && byte <= 90 || byte < 128 && kept.index_of(text.cut(at, at + 1), 0) >= 0) {
            continue;
        }
        // The bytes of a character over ASCII are escaped together, so each cut is at a character's edge.
        const next = byte < 128 ? at + 1 : text.advance(at, 1);
        made += text.cut(from, at);
        for (; at < next; at++) {
            const part = text.byte_at(at);
            const high = part >> 4;
            const low = part & 15;
            made += "%" + digits.cut(high, high + 1) + digits.cut(low, low + 1);
        }
        at = next - 1;
        from = next;
    }
    return from === 0 ? text : made + text.cut(from, end);
}

function hexadecimal(text: string, at: number): number {
    if (at >= text.byte_length()) return -1;
    const digit = text.byte_at(at);
    return digit >= 48 && digit <= 57 ? digit - 48 : digit >= 65 && digit <= 70 ? digit - 55 : digit >= 97 && digit <= 102 ? digit - 87 : -1;
}

function malformedUri(): URIError {
    return new URIError("URI malformed");
}

export function decodeUri(text: string, isWhole: boolean): string {
    const end = text.byte_length();
    let made = "";
    let from = 0;
    let at = text.index_of("%", 0);
    while (at >= 0) {
        made += text.cut(from, at);
        // Escapes that follow each other are decoded together: a character over ASCII has two to four.
        const bytes: number[] = [];
        while (at < end && text.byte_at(at) === 37) {
            const high = hexadecimal(text, at + 1);
            const low = hexadecimal(text, at + 2);
            if (high < 0 || low < 0) throw malformedUri();
            const byte = high * 16 + low;
            const keeps = isWhole && byte < 128 && uriDividers.index_of(fromBytes(new Uint8Array([byte])), 0) >= 0;
            if (keeps) bytes.push(37, text.byte_at(at + 1), text.byte_at(at + 2));
            else bytes.push(byte);
            at += 3;
        }
        const run = new Uint8Array(bytes);
        if (malformedAt(run) >= 0) throw malformedUri();
        made += fromBytes(run);
        from = at;
        at = text.index_of("%", at);
    }
    return from === 0 ? text : made + text.cut(from, end);
}

// s.localeCompare(other): one order of text on every machine, with no locale. Letters are compared first, whatever their
// case and accents; texts whose letters are equal go by accents, and those by case, lower before upper. Only the same
// text gives 0, so that a sort has one result. Space and punctuation come before digits, and digits before letters.
// Letters of other scripts than Latin follow in the order of their code points.
const punctuation = "_-,;:!?.'\"()[]{}@*/\\&#%`^+<=>|~$";
// For U+00DF to U+017F: the letter below the accent, and the accent as U+0300 + (code - 48). `/` is a letter of its own.
const latinLetters = "saaaaaaaceeeeiiiidnooooo ouuuuytyaaaaaaccccccccddddeeeeeeeeeegggggggghhhhiiiiiiiiiiiijjkkqllllllllllnnnnnnnnnoooooooorrrrrrssssssssttttttuuuuuuuuuuuuwwyyyzzzzzzs";
const latinAccents = "/01238:/W01280128/3012380/01281/84466XX112277<<<<//446677XX<<226677WW22//334466XX7///22WW/11WW<<////11WW<<///4466;;//11WW<<1122WW<<WW<<//334466::;;XX222281177<</";

// The order of an ASCII character by itself. An upper-case letter has that of its lower case.
function asciiOrder(c: number): number {
  if (c >= 97 && c <= 122) {
    return c + 100;
  }
  if (c >= 65 && c <= 90) {
    return c + 132;
  }
  if (c >= 48 && c <= 57) {
    return c + 100;
  }
  if (c <= 32) {
    return c;
  }
  for (let i = 0; i < punctuation.byte_length(); i++) {
    if (punctuation.byte_at(i) === c) {
      return 40 + i;
    }
  }
  return 39;
}

// Punctuation and signs outside ASCII come after the ASCII ones and before the digits.
function isSign(c: number): boolean {
  return c < 0xc0 || c === 0xf7 || c >= 0x2000 && c < 0x2c00 || c >= 0x3000 && c < 0x3040;
}

// The code point that starts at a byte offset, also where it is half a surrogate pair.
function codeAt(s: string, at: number): number {
  const c = s.byte_at(at);
  if (c < 0x80) {
    return c;
  }
  if (c < 0xe0) {
    return (c - 0xc0) * 64 + s.byte_at(at + 1) - 0x80;
  }
  if (c < 0xf0) {
    return (c - 0xe0) * 4096 + (s.byte_at(at + 1) - 0x80) * 64 + s.byte_at(at + 2) - 0x80;
  }
  return (c - 0xf0) * 262144 + (s.byte_at(at + 1) - 0x80) * 4096 + (s.byte_at(at + 2) - 0x80) * 64 + s.byte_at(at + 3) - 0x80;
}

function codeSize(c: number): number {
  return c < 0x80 ? 1 : c < 0x800 ? 2 : c < 0x10000 ? 3 : 4;
}

// What a lower-case text is compared by: its letters, or its accents, where each letter stands before the accents on it.
function orderOf(s: string, isAccents: boolean): number[] {
  const order: number[] = [];
  const end = s.byte_length();
  let at = 0;
  while (at < end) {
    const c = codeAt(s, at);
    at = at + codeSize(c);
    if (c >= 0x300 && c < 0x370) {
      if (isAccents) {
        order.push(c);
      }
    } else if (c >= 0xdf && c < 0x180 && c !== 0xf7) {
      const letter = latinLetters.byte_at(c - 0xdf);
      const accent = latinAccents.byte_at(c - 0xdf);
      // These are two letters in one: ß, æ, œ, þ and ĳ.
      const second = c === 0xdf ? 115 : c === 0xe6 || c === 0x153 ? 101 : c === 0xfe ? 104 : c === 0x133 ? 106 : 0;
      order.push(isAccents ? 1 : asciiOrder(letter));
      if (second !== 0) {
        order.push(isAccents ? 1 : asciiOrder(second));
      }
      if (isAccents) {
        order.push(accent === 47 ? 0x400 + c : 0x300 + accent - 48);
      }
    } else if (isAccents) {
      order.push(1);
    } else {
      order.push(c < 0x80 ? asciiOrder(c) : isSign(c) ? 100 + c / 0x10000 : 1000 + c);
    }
  }
  return order;
}

function compareOrders(a: number[], b: number[]): number {
  for (let i = 0; i < a.length && i < b.length; i++) {
    const x = a[i];
    const y = b[i];
    if (x !== y) {
      return x < y ? -1 : 1;
    }
  }
  return a.length === b.length ? 0 : a.length < b.length ? -1 : 1;
}

export function collate(a: string, b: string): number {
  const m = a.byte_length();
  const n = b.byte_length();
  let cased = 0;
  let i = 0;
  let isAscii = true;
  while (i < m && i < n) {
    const x = a.byte_at(i);
    const y = b.byte_at(i);
    if (x >= 0x80 || y >= 0x80) {
      isAscii = false;
      break;
    }
    if (x !== y) {
      const p = asciiOrder(x);
      const q = asciiOrder(y);
      if (p !== q) {
        return p < q ? -1 : 1;
      }
      if (cased === 0) {
        cased = x > y ? -1 : 1;
      }
    }
    i = i + 1;
  }
  if (isAscii && m === n) {
    return cased;
  }
  if (isAscii && (m < n ? b.byte_at(m) : a.byte_at(n)) < 0x80) {
    return m < n ? -1 : 1;
  }
  const x = a.toLowerCase();
  const y = b.toLowerCase();
  const letters = compareOrders(orderOf(x, false), orderOf(y, false));
  if (letters !== 0) {
    return letters;
  }
  const accents = compareOrders(orderOf(x, true), orderOf(y, true));
  if (accents !== 0) {
    return accents;
  }
  // The same letters and accents: the first that differs is in another case, or is written with another code point.
  let at = 0;
  while (at < m && at < n) {
    const c = codeAt(a, at);
    const d = codeAt(b, at);
    if (c !== d) {
      const isUpper = isRaised(c);
      return isUpper === isRaised(d) ? (c < d ? -1 : 1) : isUpper ? 1 : -1;
    }
    at = at + codeSize(c);
  }
  return m === n ? 0 : m < n ? -1 : 1;
}

function isRaised(c: number): boolean {
  if (c >= 0xd800 && c < 0xe000) {
    return false;
  }
  const text = String.fromCodePoint(c);
  return text.toLowerCase() !== text;
}
