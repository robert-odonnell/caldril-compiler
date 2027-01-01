import { SyntaxError, TypeError } from "./errors.ts";

// RegExp as ECMAScript has it: text and positions in UTF-16 units, and an expression that remembers its lastIndex. regex.ts is the same
// by code points, for programs that count so.

// INTRINSIC-014. A match is one array: the number of groups with the whole match, the number of
// names, the first row's index, each name's group, length and code points, then a row for each
// match: its index and the span of every group, in units.
/** @intrinsic regex_unit_check */
declare function regexCheck(pattern: string, flags: string): number;
/** @intrinsic regex_unit_match */
declare function regexMatch(pattern: string, flags: string, text: string, start: number, mode: number): number[] | undefined;
/** @intrinsic string_unit_length */
declare function unitLength(text: string): number;
/** @intrinsic string_unit_slice */
declare function unitSlice(text: string, start: number, end: number): string;
/** @intrinsic string_unit_index_of */
declare function unitIndexOf(text: string, needle: string, from: number): number;

const first = 0;
const all = 1;
const pieces = 2;
const firstWhole = 3;
const allWhole = 4;

type Groups = { [name: string]: string | undefined };

export class RegexValue {
    readonly pattern: string;
    readonly flags: string;
    readonly source: string;
    readonly global: boolean;
    readonly ignoreCase: boolean;
    readonly multiline: boolean;
    readonly dotAll: boolean;
    readonly unicode: boolean;
    readonly sticky: boolean;
    lastIndex: number;
    readonly hasIndices: boolean;

    constructor(pattern: string, flags: string) {
        const status = regexCheck(pattern, flags);
        // spec: INTRINSIC-014(2)
        // A valid reference can be constructed and inspected. Asking the
        // matcher to run it still traps before any result is returned.
        const code = status % 4294967296;
        if (code !== 0 && code !== 3) {
            let reason = "Invalid regular expression: /" + pattern + "/" + flags;
            if (code === 6) reason = "The regular expression is too large";
            // spec: INTRINSIC-014(2). Without u the position counts
            // units up to and including the letter of the escape.
            if (code === 1 && flags.index_of("u", 0) < 0) {
                const end = (status - code) / 4294967296;
                const escape = end < 2 ? "" : unitSlice(pattern, end - 2, end);
                if (escape === "\\p" || escape === "\\P") reason = reason + ". This escape needs the u flag.";
            }
            throw new SyntaxError(reason);
        }
        this.pattern = pattern;
        this.global = flags.index_of("g", 0) >= 0;
        this.ignoreCase = flags.index_of("i", 0) >= 0;
        this.multiline = flags.index_of("m", 0) >= 0;
        this.dotAll = flags.index_of("s", 0) >= 0;
        this.unicode = flags.index_of("u", 0) >= 0;
        this.sticky = flags.index_of("y", 0) >= 0;
        this.hasIndices = flags.index_of("d", 0) >= 0;
        let canonical = this.hasIndices ? "d" : "";
        if (this.global) canonical += "g";
        if (this.ignoreCase) canonical += "i";
        if (this.multiline) canonical += "m";
        if (this.dotAll) canonical += "s";
        if (this.unicode) canonical += "u";
        if (this.sticky) canonical += "y";
        this.flags = canonical;
        this.source = sourceOf(pattern);
        this.lastIndex = 0;
    }
}

export function create(pattern: string, flags: string): RegexValue {
    return new RegexValue(pattern, flags);
}

// EscapeRegExpPattern: a slash outside a class and a line terminator, written so that the literal is the pattern again.
function sourceOf(pattern: string): string {
    const end = unitLength(pattern);
    if (end === 0) return "(?:)";
    let from = 0;
    let escaped = false;
    let inClass = false;
    const out: string[] = [];
    for (let at = 0; at < end; ++at) {
        const unit = unitSlice(pattern, at, at + 1);
        let replacement: string | undefined;
        if (unit === "/" && !escaped && !inClass) replacement = "\\/";
        if (unit === "\n") replacement = escaped ? "n" : "\\n";
        if (unit === "\r") replacement = escaped ? "r" : "\\r";
        if (unit === "\u2028") replacement = escaped ? "u2028" : "\\u2028";
        if (unit === "\u2029") replacement = escaped ? "u2029" : "\\u2029";
        if (replacement !== undefined) {
            out.push(unitSlice(pattern, from, at));
            out.push(replacement);
            from = at + 1;
        }
        if (!escaped) {
            if (unit === "[") inClass = true;
            if (unit === "]") inClass = false;
        }
        escaped = !escaped && unit === "\\";
    }
    if (from === 0) return pattern;
    out.push(unitSlice(pattern, from, end));
    return out.join("");
}

export function toText(expression: RegexValue): string {
    return "/" + expression.source + "/" + expression.flags;
}

// A match is an array of texts, so `captures` is one: it can be held as a string[] and written through it. A group that took no part
// has no text. Its number is in `missing` and its slot is a placeholder that no read returns.
// With g the elements are every matched text, and there is no index: it is -1.
export class RegexMatchValue {
    readonly captures: string[];
    readonly index: number;
    readonly input: string;
    readonly groups: Groups | undefined;
    missing: number[] | undefined;
    readonly indices: RegexIndicesValue | undefined;

    constructor(captures: string[], index: number, input: string, groups: Groups | undefined, missing: number[] | undefined, indices: RegexIndicesValue | undefined) {
        this.captures = captures;
        this.index = index;
        this.input = input;
        this.groups = groups;
        this.missing = missing;
        this.indices = indices;
    }
}

function firstRow(spans: number[]): number { return spans[2]; }

function stride(spans: number[]): number { return 1 + 2 * spans[0]; }

function capture(text: string, spans: number[], at: number): string | undefined {
    const from = spans[at];
    return from < 0 ? undefined : unitSlice(text, from, spans[at + 1]);
}

function groupName(spans: number[], from: number, size: number): string {
    let name = "";
    for (let i = from; i < from + size; ++i) name += String.fromCodePoint(spans[i]);
    return name;
}

type NamedIndices = { [name: string]: number[] | undefined };

// spec: INTRINSIC-014(5)
// A named group and its numbered slot refer to the same pair.
export class RegexIndicesValue {
    readonly items: (number[] | undefined)[];
    readonly groups: NamedIndices | undefined;

    constructor(spans: number[], row: number) {
        const pairs: (number[] | undefined)[] = [];
        for (let i = 0; i < spans[0]; ++i) {
            const at = row + 1 + 2 * i;
            if (spans[at] < 0) pairs.push(undefined);
            else pairs.push([spans[at], spans[at + 1]]);
        }
        this.items = pairs;
        if (spans[1] !== 0) {
            const names: NamedIndices = {};
            let name = 3;
            for (let i = 0; i < spans[1]; ++i) {
                const width = spans[name + 1];
                const key = groupName(spans, name + 2, width);
                const pair = pairs[spans[name]];
                if (pair !== undefined || names[key] === undefined) names[key] = pair;
                name += 2 + width;
            }
            this.groups = names;
        }
    }
}

function materialize(text: string, spans: number[], row: number, indices: boolean): RegexMatchValue {
    const count = spans[0];
    const names = spans[1];
    const captures: string[] = [];
    let missing: number[] | undefined;
    for (let i = 0; i < count; ++i) {
        const value = capture(text, spans, row + 1 + 2 * i);
        captures.push(value ?? "");
        if (value === undefined) {
            if (missing === undefined) missing = [i];
            else missing.push(i);
        }
    }
    let groups: Groups | undefined;
    if (names !== 0) {
        const values: Groups = {};
        let name = 3;
        for (let i = 0; i < names; ++i) {
            const width = spans[name + 1];
            const key = groupName(spans, name + 2, width);
            const value = capture(text, spans, row + 1 + 2 * spans[name]);
            if (value !== undefined || values[key] === undefined) values[key] = value;
            name += 2 + width;
        }
        groups = values;
    }
    return new RegexMatchValue(captures, spans[row], text, groups, missing, indices ? new RegexIndicesValue(spans, row) : undefined);
}

function isMissing(match: RegexMatchValue, index: number): boolean {
    const missing = match.missing;
    return missing !== undefined && missing.includes(index);
}

// match[index]: undefined for a group that took no part, and outside the match.
export function captured(match: RegexMatchValue, index: number): string | undefined {
    if (index < 0 || index >= match.captures.length || Math.trunc(index) !== index) return undefined;
    return isMissing(match, index) ? undefined : match.captures[index];
}

export function captureAt(match: RegexMatchValue, index: number): string | undefined {
    const at = index !== index ? 0 : Math.trunc(index);
    return captured(match, at < 0 ? match.captures.length + at : at);
}

// A missing group's placeholder is exactly what join writes for undefined.
export function joined(match: RegexMatchValue, separator: string): string {
    return match.captures.join(separator);
}

// spec: TS-REGEXP-004(9). A write fills just that group. A later
// string array view sees the same slots, including appended items.
export function putCapture(match: RegexMatchValue, index: number, value: string): void {
    match.captures[index] = value;
    const missing = match.missing;
    if (missing === undefined) return;
    const at = missing.indexOf(index);
    if (at < 0) return;
    missing.splice(at, 1);
    if (!missing.length) match.missing = undefined;
}

// spec: TS-REGEXP-004(11). Slice and the rest of a pattern
// promise texts only for the positions that the result contains.
export function captureSlice(match: RegexMatchValue, start: number, end: number): string[] | undefined {
    const length = match.captures.length;
    const n = start !== start ? 0 : Math.trunc(start);
    const from = n < 0 ? (n < -length ? 0 : length + n) : (n > length ? length : n);
    const result = match.captures.slice(from, end);
    const missing = match.missing;
    if (missing !== undefined)
        for (const index of missing) if (index >= from && index < from + result.length) return undefined;
    return result;
}

// spec: TS-REGEXP-007(1). An ordinary array in a choice with a
// match has no index, just like the result of a global search.
export function asCaptures(list: string[]): RegexMatchValue {
    return new RegexMatchValue(list, -1, "", undefined, undefined, undefined);
}

// The match as the string[] it is, where every group took part.
export function texts(match: RegexMatchValue): string[] | undefined {
    return match.missing === undefined ? match.captures : undefined;
}

export function count(match: RegexMatchValue): number {
    return match.captures.length;
}

// What a function that replaces a match is given in this place: the groups, the index, the text, and the named groups.
export function argument(match: RegexMatchValue, position: number): unknown {
    const count = match.captures.length;
    if (position < count) return captured(match, position);
    if (position === count) return match.index;
    if (position === count + 1) return match.input;
    if (position === count + 2) return match.groups;
    return undefined;
}

export function callbackRest(match: RegexMatchValue, from: number): unknown[] {
    const values: unknown[] = [];
    const length = match.captures.length + (match.groups === undefined ? 2 : 3);
    for (let i = from; i < length; ++i) values.push(argument(match, i));
    return values;
}

// RegExpBuiltinExec up to its result: the search starts at lastIndex with g or y, which then says where the match ended.
function find(expression: RegexValue, text: string, mode: number): number[] | undefined {
    const remembers = expression.global || expression.sticky;
    let start = 0;
    if (remembers) {
        const last = expression.lastIndex;
        if (last > 0) start = Math.trunc(last);
        if (start > unitLength(text)) {
            expression.lastIndex = 0;
            return undefined;
        }
    }
    const spans = regexMatch(expression.pattern, expression.flags, text, start, mode);
    if (remembers) expression.lastIndex = spans === undefined ? 0 : spans[firstRow(spans) + 2];
    return spans;
}

export function test(expression: RegexValue, text: string): boolean {
    return find(expression, text, firstWhole) !== undefined;
}

export function exec(expression: RegexValue, text: string): RegexMatchValue | null {
    const spans = find(expression, text, first);
    return spans === undefined ? null : materialize(text, spans, firstRow(spans), expression.hasIndices);
}

export function search(text: string, expression: RegexValue): number {
    const spans = regexMatch(expression.pattern, expression.flags, text, 0, firstWhole);
    return spans === undefined ? -1 : spans[firstRow(spans)];
}

export function match(text: string, expression: RegexValue): RegexMatchValue | null {
    if (!expression.global) return exec(expression, text);
    expression.lastIndex = 0;
    const spans = regexMatch(expression.pattern, expression.flags, text, 0, allWhole);
    if (spans === undefined) return null;
    const found: string[] = [];
    for (let row = firstRow(spans); row < spans.length; row += 3) found.push(unitSlice(text, spans[row + 1], spans[row + 2]));
    return new RegexMatchValue(found, -1, text, undefined, undefined, undefined);
}

// Every match from lastIndex, which stays as it is. The iterator of matchAll works on a copy of the expression, and nothing of a text
// changes, so that all are found at once is not to be seen.
export function matchAll(text: string, expression: RegexValue): RegexMatchValue[] {
    if (!expression.global) throw new TypeError("String.prototype.matchAll called with a non-global RegExp argument");
    const found: RegexMatchValue[] = [];
    const start = expression.lastIndex > 0 ? Math.trunc(expression.lastIndex) : 0;
    if (start > unitLength(text)) return found;
    const spans = regexMatch(expression.pattern, expression.flags, text, start, all);
    if (spans === undefined) return found;
    for (let row = firstRow(spans); row < spans.length; row += stride(spans)) found.push(materialize(text, spans, row, expression.hasIndices));
    return found;
}

// The matches that a replacement is for: every one with g, or else the next.
function toReplace(text: string, expression: RegexValue, isAll: boolean): number[] | undefined {
    if (isAll && !expression.global) throw new TypeError("replaceAll must be called with a global RegExp");
    if (!expression.global) return find(expression, text, first);
    expression.lastIndex = 0;
    return regexMatch(expression.pattern, expression.flags, text, 0, all);
}

export function replaced(text: string, expression: RegexValue, isAll: boolean): RegexMatchValue[] {
    const found: RegexMatchValue[] = [];
    const spans = toReplace(text, expression, isAll);
    if (spans === undefined) return found;
    for (let row = firstRow(spans); row < spans.length; row += stride(spans)) found.push(materialize(text, spans, row, expression.hasIndices));
    return found;
}

export function replace(text: string, expression: RegexValue, replacement: string, isAll: boolean): string {
    const spans = toReplace(text, expression, isAll);
    if (spans === undefined) return text;
    const isPlain = replacement.index_of("$", 0) < 0;
    const out: string[] = [];
    let from = 0;
    for (let row = firstRow(spans); row < spans.length; row += stride(spans)) {
        out.push(unitSlice(text, from, spans[row + 1]));
        if (isPlain) out.push(replacement);
        else substitute(out, replacement, text, spans, row);
        from = spans[row + 2];
    }
    out.push(unitSlice(text, from, unitLength(text)));
    return out.join("");
}

// The same for a text that is looked for as it is.
export function replacedText(text: string, search: string, isAll: boolean): RegexMatchValue[] {
    const found: RegexMatchValue[] = [];
    const end = unitLength(text);
    const size = unitLength(search);
    const step = size === 0 ? 1 : size;
    for (let from = 0; from <= end;) {
        const at = unitIndexOf(text, search, from);
        if (at < 0) break;
        found.push(new RegexMatchValue([search], at, text, undefined, undefined, undefined));
        if (!isAll) break;
        from = at + step;
    }
    return found;
}

export function replaceText(text: string, search: string, replacement: string, isAll: boolean): string {
    const isPlain = replacement.index_of("$", 0) < 0;
    const out: string[] = [];
    const size = unitLength(search);
    let from = 0;
    for (const match of replacedText(text, search, isAll)) {
        out.push(unitSlice(text, from, match.index));
        if (isPlain) out.push(replacement);
        else substitute(out, replacement, text, [1, 0, 3, match.index, match.index, match.index + size], 3);
        from = match.index + size;
    }
    out.push(unitSlice(text, from, unitLength(text)));
    return out.join("");
}

function digit(value: number): boolean { return value >= 48 && value <= 57; }

// GetSubstitution. A dollar sign and what follows it are ASCII, so the replacement is read by its bytes.
function substitute(out: string[], replacement: string, text: string, spans: number[], row: number): void {
    const count = spans[0];
    const names = spans[1];
    const end = replacement.byte_length();
    let from = 0;
    let at = 0;
    while (at + 1 < end) {
        if (replacement.byte_at(at) !== 36) {
            ++at;
            continue;
        }
        const next = replacement.byte_at(at + 1);
        let to = at + 2;
        let piece: string | undefined;
        if (next === 36) piece = "$";
        else if (next === 38) piece = unitSlice(text, spans[row + 1], spans[row + 2]);
        else if (next === 96) piece = unitSlice(text, 0, spans[row + 1]);
        else if (next === 39) piece = unitSlice(text, spans[row + 2], unitLength(text));
        else if (digit(next)) {
            let group = next - 48;
            if (to < end) {
                const second = replacement.byte_at(to);
                const pair = group * 10 + second - 48;
                if (digit(second) && pair > 0 && pair < count) {
                    group = pair;
                    ++to;
                }
            }
            if (group > 0 && group < count) piece = capture(text, spans, row + 1 + 2 * group) ?? "";
        } else if (next === 60 && names > 0) {
            const close = replacement.index_of(">", to);
            if (close >= 0) {
                piece = named(replacement.cut(to, close), text, spans, row);
                to = close + 1;
            }
        }
        if (piece === undefined) {
            ++at;
        } else {
            out.push(replacement.cut(from, at));
            out.push(piece);
            at = to;
            from = at;
        }
    }
    if (from < end) out.push(replacement.cut(from, end));
}

function named(key: string, text: string, spans: number[], row: number): string {
    let name = 3;
    for (let i = 0; i < spans[1]; ++i) {
        const width = spans[name + 1];
        if (key === groupName(spans, name + 2, width)) {
            const value = capture(text, spans, row + 1 + 2 * spans[name]);
            if (value !== undefined) return value;
        }
        name += 2 + width;
    }
    return "";
}

function pieceLimit(limit: number): number {
    let most = limit - limit !== 0 ? 0 : Math.trunc(limit) % 4294967296;
    if (most < 0) most += 4294967296;
    return most;
}

// The pieces with every capture between them. Undefined where a capture took no part: a string[] has no place for it.
export function split(text: string, expression: RegexValue, limit: number): string[] | undefined {
    const found: string[] = [];
    const most = pieceLimit(limit);
    if (most === 0) return found;
    const spans = regexMatch(expression.pattern, expression.flags, text, 0, pieces);
    if (spans === undefined) return [text];
    const end = unitLength(text);
    if (end === 0) return found;
    let from = 0;
    for (let row = firstRow(spans); row < spans.length; row += stride(spans)) {
        found.push(unitSlice(text, from, spans[row + 1]));
        if (found.length === most) return found;
        from = spans[row + 2];
        for (let group = 1; group < spans[0]; ++group) {
            const piece = capture(text, spans, row + 1 + 2 * group);
            if (piece === undefined) return undefined;
            found.push(piece);
            if (found.length === most) return found;
        }
    }
    found.push(unitSlice(text, from, end));
    return found;
}

// spec: TS-REGEXP-010(2). The destination admits unmatched groups.
// Keep the ordinary string[] path free of extra arrays and callbacks.
export function splitCaptures(text: string, expression: RegexValue, limit: number): (string | undefined)[] {
    const found: (string | undefined)[] = [];
    const most = pieceLimit(limit);
    if (most === 0) return found;
    const spans = regexMatch(expression.pattern, expression.flags, text, 0, pieces);
    if (spans === undefined) {
        found.push(text);
        return found;
    }
    const end = unitLength(text);
    if (end === 0) return found;
    let from = 0;
    for (let row = firstRow(spans); row < spans.length; row += stride(spans)) {
        found.push(unitSlice(text, from, spans[row + 1]));
        if (found.length === most) return found;
        from = spans[row + 2];
        for (let group = 1; group < spans[0]; ++group) {
            found.push(capture(text, spans, row + 1 + 2 * group));
            if (found.length === most) return found;
        }
    }
    found.push(unitSlice(text, from, end));
    return found;
}
