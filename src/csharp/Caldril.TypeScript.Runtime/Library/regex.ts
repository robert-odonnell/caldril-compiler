import { SyntaxError, TypeError } from "./errors.ts";

// INTRINSIC-012. A match is one array: the number of groups with the whole match, the number of
// names, the first row's index, each name's group, length and code points, then a row for each
// match: its code-point index and the byte span of every group.
/** @intrinsic regex_check */
declare function regexCheck(pattern: string, flags: string): number;
/** @intrinsic regex_match */
declare function regexMatch(pattern: string, flags: string, text: string, start: number, mode: number): number[] | undefined;

// @caldril-difference TSD-080
function find(expression: RegexValue, text: string, mode: number): number[] | undefined {
    return regexMatch(expression.pattern, expression.flags, text, 0, mode);
}

function groupName(spans: number[], from: number, size: number): string {
    let name = "";
    for (let i = from; i < from + size; ++i) name += String.fromCodePoint(spans[i]);
    return name;
}

type Groups = { [name: string]: string | undefined };

// 03-profile.html section 6: each evaluation makes an ordinary immutable value.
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

    constructor(pattern: string, flags: string) {
        const status = regexCheck(pattern, flags);
        if (status !== 0) {
            const code = status % 4294967296;
            const position = Math.floor(status / 4294967296);
            let reason = "Invalid regular expression syntax";
            if (code === 2) reason = "Invalid or duplicate regular expression flag";
            if (code === 3) reason = "Regular expression backreference is unsupported. Compare the captured group explicitly";
            if (code === 5) reason = "Unknown Unicode property in regular expression";
            if (code === 6) reason = "Regular expression exceeds the program size limit";
            if (code === 7) reason = "Unsupported Unicode in regular expression";
            throw new SyntaxError(reason + " at code-point position " + position);
        }
        this.pattern = pattern;
        this.global = flags.index_of("g", 0) >= 0;
        this.ignoreCase = flags.index_of("i", 0) >= 0;
        this.multiline = flags.index_of("m", 0) >= 0;
        this.dotAll = flags.index_of("s", 0) >= 0;
        this.unicode = flags.index_of("u", 0) >= 0;
        this.sticky = flags.index_of("y", 0) >= 0;
        let canonical = "";
        if (this.global) canonical += "g";
        if (this.ignoreCase) canonical += "i";
        if (this.multiline) canonical += "m";
        if (this.dotAll) canonical += "s";
        if (this.unicode) canonical += "u";
        if (this.sticky) canonical += "y";
        this.flags = canonical;
        this.source = sourceOf(pattern);
    }
}

export function create(pattern: string, flags: string): RegexValue {
    return new RegexValue(pattern, flags);
}

function sourceOf(pattern: string): string {
    const end = pattern.byte_length();
    if (end === 0) return "(?:)";
    let from = 0;
    let escaped = false;
    let inClass = false;
    const out: string[] = [];
    let at = 0;
    while (at < end) {
        const next = pattern.advance(at, 1);
        const cp = pattern.byte_at(at);
        let replacement: string | undefined;
        if (cp === 47 && !escaped && !inClass) replacement = "\\/";
        if (cp === 10) replacement = "\\n";
        if (cp === 13) replacement = "\\r";
        if (next - at === 3 && cp === 226 && pattern.byte_at(at + 1) === 128) {
            const tail = pattern.byte_at(at + 2);
            if (tail === 168) replacement = "\\u2028";
            if (tail === 169) replacement = "\\u2029";
        }
        if (replacement !== undefined) {
            out.push(pattern.cut(from, at));
            out.push(replacement);
            from = next;
        }
        if (!escaped) {
            if (cp === 91) inClass = true;
            if (cp === 93) inClass = false;
        }
        escaped = !escaped && cp === 92;
        at = next;
    }
    if (from === 0) return pattern;
    out.push(pattern.cut(from, end));
    return out.join("");
}

// 03-profile.html section 6. A match is an array of texts, so `captures` is one: it can be held as a
// string[] and written through it. A group that took no part has no text. Its number is in
// `missing` and its slot is a placeholder that no read returns.
// With g the elements are every matched text, and there is no index: it is -1.
export class RegexMatchValue {
    readonly captures: string[];
    readonly index: number;
    readonly input: string;
    readonly groups: Groups | undefined;
    missing: number[] | undefined;

    constructor(captures: string[], index: number, input: string, groups: Groups | undefined, missing: number[] | undefined) {
        this.captures = captures;
        this.index = index;
        this.input = input;
        this.groups = groups;
        this.missing = missing;
    }
}

function capture(text: string, spans: number[], at: number): string | undefined {
    const first = spans[at];
    return first < 0 ? undefined : text.cut(first, spans[at + 1]);
}

function materialize(text: string, spans: number[], row: number): RegexMatchValue {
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
    return new RegexMatchValue(captures, spans[row], text, groups, missing);
}

function isMissing(match: RegexMatchValue, index: number): boolean {
    const missing = match.missing;
    return missing !== undefined && missing.includes(index);
}

// The compiler traps where these three give undefined: the text belongs to a group that took no part.

// match[index]. Outside the match it traps, as every array does.
export function captured(match: RegexMatchValue, index: number): string | undefined {
    const text = match.captures[index];
    return isMissing(match, index) ? undefined : text;
}

// The match as the string[] it is.
export function texts(match: RegexMatchValue): string[] | undefined {
    return match.missing === undefined ? match.captures : undefined;
}

// match.slice(start, end), which copies only its own range.
export function slice(match: RegexMatchValue, start: number, end: number): string[] | undefined {
    const length = match.captures.length;
    const from = boundary(start, length);
    const to = boundary(end, length);
    const missing = match.missing;
    if (missing !== undefined)
        for (const index of missing)
            if (index >= from && index < to) return undefined;
    return match.captures.slice(from, to);
}

function boundary(value: number, length: number): number {
    const whole = value !== value ? 0 : Math.trunc(value);
    if (whole < 0) return length + whole < 0 ? 0 : length + whole;
    return whole > length ? length : whole;
}

// The array of `match ?? texts`, for a pattern to read as it reads a match.
export function matchOf(texts: string[]): RegexMatchValue {
    return new RegexMatchValue(texts, 0, "", undefined, undefined);
}

// match.at(index), and a pattern's element with a default: undefined is in the type.
export function captureAt(match: RegexMatchValue, index: number): string | undefined {
    const whole = index !== index ? 0 : Math.trunc(index);
    const from = whole < 0 ? match.captures.length + whole : whole;
    return from < 0 || from >= match.captures.length || isMissing(match, from) ? undefined : match.captures[from];
}

export function setCapture(match: RegexMatchValue, index: number, text: string): void {
    match.captures[index] = text;
    const missing = match.missing;
    if (missing === undefined || !missing.includes(index)) return;
    match.missing = missing.length === 1 ? undefined : missing.filter(group => group !== index);
}

function firstRow(spans: number[]): number { return spans[2]; }

// 03-profile.html section 6
function requireStateless(expression: RegexValue): void {
    if (expression.global || expression.sticky)
        throw new TypeError("RegExp.test and RegExp.exec require a pattern without g or y. Use matchAll with g.");
}

export function test(expression: RegexValue, text: string): boolean {
    requireStateless(expression);
    return find(expression, text, 3) !== undefined;
}

export function exec(expression: RegexValue, text: string): RegexMatchValue | null {
    requireStateless(expression);
    return matchFirst(text, expression);
}

// `/a/g.test(text)` and `/a/g.exec(text)`: the pattern is made there and has no last match, so the search starts at the front.
export function testNew(expression: RegexValue, text: string): boolean {
    return find(expression, text, 3) !== undefined;
}

export function execNew(expression: RegexValue, text: string): RegexMatchValue | null {
    return matchFirst(text, expression);
}

export function search(text: string, expression: RegexValue): number {
    const spans = find(expression, text, 3);
    return spans === undefined ? -1 : spans[firstRow(spans)];
}

function matchFirst(text: string, expression: RegexValue): RegexMatchValue | null {
    const spans = find(expression, text, 0);
    return spans === undefined ? null : materialize(text, spans, firstRow(spans));
}

// 03-profile.html section 6. The pattern's own flags decide, however it was made.
export function match(text: string, expression: RegexValue): RegexMatchValue | null {
    if (!expression.global) return matchFirst(text, expression);
    const spans = find(expression, text, 4);
    if (spans === undefined) return null;
    const found: string[] = [];
    for (let row = firstRow(spans); row < spans.length; row += 3)
        found.push(text.cut(spans[row + 1], spans[row + 2]));
    return new RegexMatchValue(found, -1, text, undefined, undefined);
}

export function matchAllSpans(text: string, expression: RegexValue): number[] | undefined {
    if (!expression.global) throw new TypeError("String.matchAll requires the g flag.");
    return find(expression, text, 1);
}

export function matchAllNext(text: string, spans: number[], row: number): RegexMatchValue {
    return materialize(text, spans, row);
}

function pieceLimit(limit: number): number {
    if (limit - limit !== 0) return 0;
    const most = Math.trunc(limit) % 4294967296;
    return most < 0 ? most + 4294967296 : most;
}

// The pieces with every capture between them. Undefined where a capture took no part: a string[]
// has no place for it, and the compiler traps.
export function split(text: string, expression: RegexValue, limit: number): string[] | undefined {
    const found: string[] = [];
    const most = pieceLimit(limit);
    if (most === 0) return found;
    const spans = find(expression, text, 2);
    if (spans === undefined) return [text];
    if (text.byte_length() === 0) return found;
    let from = 0;
    const count = spans[0];
    for (let row = firstRow(spans); row < spans.length; row += 1 + 2 * count) {
        found.push(text.cut(from, spans[row + 1]));
        if (found.length === most) return found;
        from = spans[row + 2];
        for (let group = 1; group < count; ++group) {
            const piece = capture(text, spans, row + 1 + 2 * group);
            if (piece === undefined) return undefined;
            found.push(piece);
            if (found.length === most) return found;
        }
    }
    found.push(text.cut(from, text.byte_length()));
    return found;
}

// The same pieces, given one at a time to a destination whose elements are not plain strings.
export function splitEach(text: string, expression: RegexValue, limit: number, append: (piece: string | undefined) => void): void {
    const most = pieceLimit(limit);
    if (most === 0) return;
    const spans = find(expression, text, 2);
    if (spans === undefined) {
        append(text);
        return;
    }
    if (text.byte_length() === 0) return;
    let from = 0;
    let emitted = 0;
    const count = spans[0];
    for (let row = firstRow(spans); row < spans.length; row += 1 + 2 * count) {
        append(text.cut(from, spans[row + 1]));
        if (++emitted === most) return;
        from = spans[row + 2];
        for (let group = 1; group < count; ++group) {
            append(capture(text, spans, row + 1 + 2 * group));
            if (++emitted === most) return;
        }
    }
    append(text.cut(from, text.byte_length()));
}

function digit(value: number): boolean { return value >= 48 && value <= 57; }

function substitute(out: string[], replacement: string, text: string,
    spans: number[], row: number): void {
    const count = spans[0];
    const names = spans[1];
    const end = replacement.byte_length();
    let from = 0;
    let at = 0;
    let close = -2;
    while (at + 1 < end) {
        if (replacement.byte_at(at) !== 36) {
            ++at;
            continue;
        }
        const next = replacement.byte_at(at + 1);
        let to = at + 2;
        let piece: string | undefined;
        if (next === 36) piece = "$";
        else if (next === 38) piece = text.cut(spans[row + 1], spans[row + 2]);
        else if (next === 96) piece = text.cut(0, spans[row + 1]);
        else if (next === 39) piece = text.cut(spans[row + 2], text.byte_length());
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
            if (close !== -1 && close < to) close = replacement.index_of(">", to);
            if (close >= 0) {
                const key = replacement.cut(to, close);
                piece = "";
                to = close + 1;
                let known = false;
                let name = 3;
                for (let i = 0; i < names; ++i) {
                    const width = spans[name + 1];
                    if (key === groupName(spans, name + 2, width)) {
                        known = true;
                        const value = capture(text, spans, row + 1 + 2 * spans[name]);
                        if (value !== undefined) {
                            piece = value;
                            break;
                        }
                    }
                    name += 2 + width;
                }
                // spec: TS-REGEXP-011(5)
                if (!known) throw new TypeError("The replacement names the group '" + key + "', which the pattern does not have.");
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

function replaceUsing(text: string, expression: RegexValue, all: boolean,
    emit: (out: string[], spans: number[], row: number) => void): string {
    if (all && !expression.global) throw new TypeError("String.replaceAll requires the g flag.");
    const spans = find(expression, text, expression.global ? 1 : 0);
    if (spans === undefined) return text;
    const out: string[] = [];
    const stride = 1 + 2 * spans[0];
    let from = 0;
    for (let row = firstRow(spans); row < spans.length; row += stride) {
        const start = spans[row + 1];
        if (from !== start) out.push(text.cut(from, start));
        emit(out, spans, row);
        from = spans[row + 2];
    }
    if (from !== text.byte_length()) out.push(text.cut(from, text.byte_length()));
    return out.join("");
}

export function replace(text: string, expression: RegexValue, replacement: string, all: boolean): string {
    if (replacement.index_of("$", 0) < 0) {
        return replaceUsing(text, expression, all, out => {
            if (replacement !== "") out.push(replacement);
        });
    }
    return replaceUsing(text, expression, all, (out, spans, row) => {
        substitute(out, replacement, text, spans, row);
    });
}

export function replaceBasic(text: string, expression: RegexValue,
    replacement: (match: string) => string, all: boolean): string {
    return replaceUsing(text, expression, all, (out, spans, row) => {
        out.push(replacement(text.cut(spans[row + 1], spans[row + 2])));
    });
}

export function replaceCallback(text: string, expression: RegexValue,
    replacement: (match: RegexMatchValue) => string, all: boolean): string {
    return replaceUsing(text, expression, all, (out, spans, row) => {
        out.push(replacement(materialize(text, spans, row)));
    });
}

export function callbackArgument(match: RegexMatchValue, position: number): unknown {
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
    for (let i = from; i < length; ++i) values.push(callbackArgument(match, i));
    return values;
}
