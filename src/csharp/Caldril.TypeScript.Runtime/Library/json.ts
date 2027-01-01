import { RangeError, SyntaxError, TypeError } from "./errors.ts";
import { ordered } from "./key-order.ts";
import { max, sameNumber } from "./math.ts";
import { slice } from "./string.ts";

/** @intrinsic string_to_bytes_utf8 */
declare function encode(s: string): Uint8Array;
/** @intrinsic string_from_bytes_utf8 */
declare function decode(b: Uint8Array): string;

// spec: INTRINSIC-010. A success contains the finished value and, only
// for a reviver, the corresponding source record. Errors are numeric.
type Members = { [key: string]: unknown };
type Visit = (holder: unknown, key: string, value: unknown, source: string | null, root: boolean) => unknown;

/** @intrinsic read_json */
declare function readJson(text: string, dictionary: unknown, mode: number): unknown;

function parsed(text: string, mode: number): readonly unknown[] {
    const dictionary: Members = {};
    const answer = readJson(text, dictionary, mode);
    if (Array.isArray(answer)) return answer;
    if (answer === 2) throw new SyntaxError(mode === 0 ? "Invalid JSON text" : "Invalid JSON");
    if (answer === 3) throw new TypeError("JSON.parse result contains a string that UTF-8 cannot represent");
    // @caldril-difference TSD-062
    throw new RangeError("JSON.parse limit exceeded");
}

export function parseJson(text: string): unknown { return parsed(text, 0)[0]; }

export function parseOpen(text: string): unknown { return parsed(text, 1)[0]; }

function members(value: unknown): value is Members {
    return value !== null && typeof value === "object";
}

// spec: TS-JSON-001(46). A source record holds the original value
// and either its exact token or its children indexed by property name.
function child(record: unknown, key: string): unknown {
    if (!Array.isArray(record)) return null;
    const children: unknown = record[1];
    return members(children) && key in children ? children[key] : null;
}

function sameToken(a: unknown, b: unknown): boolean {
    return typeof a === "number" && typeof b === "number" ? sameNumber(a, b) : a === b;
}

function matches(record: unknown, value: unknown): boolean {
    return Array.isArray(record) && sameToken(record[0], value);
}

function revive(visit: Visit, holder: unknown, key: string, value: unknown, record: unknown, root: boolean): unknown {
    const same: unknown = matches(record, value) ? record : null;
    if (Array.isArray(value)) {
        const length = value.length;
        for (let i = 0; i < length; ++i) {
            const name = String(i);
            const item = i < value.length ? value[i] : undefined;
            revive(visit, value, name, item, child(same, name), false);
        }
    } else if (members(value)) {
        const names = ordered(Object.keys(value));
        for (const name of names) {
            const item = name in value ? value[name] : undefined;
            revive(visit, value, name, item, child(same, name), false);
        }
    }
    const token: unknown = Array.isArray(same) ? same[1] : null;
    return visit(holder, key, value, typeof token === "string" ? token : null, root);
}

// Parse completely before invoking any user code, even for the first leaf.
export function parseRevived(text: string, visit: Visit): unknown {
    const answer = parsed(text, 2);
    const value = answer[0];
    const root: Members = {};
    root[""] = value;
    return revive(visit, root, "", value, answer[1], true);
}

// spec: INTRINSIC-010. The VM never runs a conversion. An undefined
// answer means that a program frame must walk the original input.
/** @intrinsic render_value */
declare function renderValue(value: unknown, names: unknown, gap: string, style: number, level: number): unknown;

function rendered(value: unknown, names: string[] | null, gap: string, open: boolean): string | undefined {
    const answer = renderValue(value, names, gap, open ? 1 : 0, 0);
    if (typeof answer === "string") return answer;
    if (answer === 5) throw new TypeError("JSON.stringify cannot serialize a cycle");
    if (answer === 4) throw new RangeError("JSON.stringify limit exceeded");
    return undefined;
}

// TS-JSON-001(46). Keep conversion calls and their suspension points on
// ordinary program frames. Only this path needs a list of text fragments.
const sizeLimit = 16777216;

class CallbackWriter {
    private pieces: string[] = [];
    private size = 0;
    private bytes = 0;
    private unwritable = false;
    readonly names: string[] | null;
    open: OpenParts | undefined = undefined;
    replace: Visit | undefined = undefined;

    constructor(names: string[] | null) { this.names = names; }

    add(text: string, size: number): void {
        this.size += size;
        this.bytes += text.byte_length();
        if (this.size <= sizeLimit && this.bytes <= sizeLimit) this.pieces.push(text);
    }

    scalar(value: unknown, size: number): void {
        const text = rendered(value, null, "", false);
        if (text === undefined) this.refuse();
        else this.add(text, size);
    }

    member(key: string, count: number): void {
        if (count !== 0) this.add(",", 0);
        this.scalar(key, 4 + key.byte_length());
        this.add(":", 0);
    }

    refuse(): void { this.unwritable = true; }
    refused(): boolean { return this.unwritable; }
    full(): boolean { return this.size > sizeLimit || this.unwritable; }

    finish(): string {
        if (this.size > sizeLimit || this.bytes > sizeLimit) throw new RangeError("JSON.stringify limit exceeded");
        return this.pieces.join("");
    }
}

// What only the program that calls knows of an object that an unknown holds. Given a key, what its `toJSON(key)`
// gives, or the object itself where its type declares none. Given null, the object as a JsonObject: itself where it
// is stored as one, a copy of a dictionary of another type, or null for what is not written.
// @caldril-difference TSD-065: a Map is not written.
// With a key, convert a value or read a property of the original holder.
// With null, list the enumerable keys without reading their values.
type OpenParts = (value: unknown, key: string | null, mode: number) => unknown;
type Parts = (value: unknown, key: string | null) => unknown;

// What the writer reads of an object. It writes none of it, at any depth.
type ReadMembers = { readonly [key: string]: unknown };
function isWritten(parts: unknown): parts is ReadMembers { return parts != null; }

function json(value: unknown, key: string, parts: Parts | undefined): unknown {
    return parts === undefined || value == null || typeof value !== "object" || Array.isArray(value) ? value : parts(value, key);
}

// spec: TS-JSON-001(46). First ask for toJSON. The replacer can
// rescue even a function or bigint. Filter only the returned value.
function replaced(parts: OpenParts, replace: Visit | undefined, holder: unknown, key: string, item: unknown): unknown {
    const converted = parts(item, key, 0);
    const value = replace === undefined ? converted : replace(holder, key, converted, null, false);
    return parts(value, key, 2);
}

// Of a JsonValue there are no `parts` to ask for: each object in it is a JsonObject.
function write(writer: CallbackWriter, value: unknown, path: unknown[], parts: Parts | undefined): void {
    if (writer.full()) return;
    if (value == null) { writer.add("null", 1); return; }
    if (typeof value === "boolean") { writer.add(value ? "true" : "false", 1); return; }
    if (typeof value === "number") { writer.scalar(value, 9); return; }
    if (typeof value === "string") { writer.scalar(value, 5 + value.byte_length()); return; }
    if (typeof value !== "object") { writer.refuse(); return; }
    for (const parent of path) {
        if (value === parent) throw new TypeError("JSON.stringify cannot serialize a cycle");
    }
    // spec: INTRINSIC-010(3,4). The limit counts containers on this path.
    if (path.length === 128) throw new RangeError("JSON.stringify limit exceeded");
    path.push(value);
    const held: unknown = value;
    if (Array.isArray(value)) {
        writer.add("[", 5);
        const open = writer.open;
        if (open !== undefined) {
            const length = value.length;
            for (let i = 0; i < length; ++i) {
                if (i !== 0) writer.add(",", 0);
                const item = i < value.length ? value[i] : undefined;
                write(writer, replaced(open, writer.replace, held, `${i}`, item), path, parts);
            }
        } else if (parts === undefined) {
            for (let i = 0; i < value.length; ++i) {
                if (i !== 0) writer.add(",", 0);
                write(writer, value[i], path, parts);
            }
        } else {
            for (let i = 0; i < value.length; ++i) {
                if (i !== 0) writer.add(",", 0);
                write(writer, json(value[i], `${i}`, parts), path, parts);
            }
        }
        writer.add("]", 0);
    } else if (writer.open !== undefined) {
        writeOpen(writer, held, path, writer.open);
    } else {
        const members: unknown = parts === undefined ? held : parts(held, null);
        if (isWritten(members)) writeMembers(writer, members, path, parts);
        else writer.refuse();
    }
    path.pop();
}

// spec: TS-JSON-001(46). Snapshot names once. A toJSON call can
// change the next value. An explicit list can name inherited getters.
function writeOpen(writer: CallbackWriter, holder: unknown, path: unknown[], parts: OpenParts): void {
    const keys = writer.names === null ? parts(holder, null, 0) : writer.names;
    if (!Array.isArray(keys)) { writer.refuse(); return; }
    writer.add("{", 5);
    let count = 0;
    for (let i = 0; i < keys.length; ++i) {
        if (writer.full()) return;
        const key: unknown = keys[i];
        if (typeof key !== "string") { writer.refuse(); return; }
        const item = parts(holder, key, 1);
        const value = replaced(parts, writer.replace, holder, key, item);
        if (value === undefined) continue;
        writer.member(key, count);
        write(writer, value, path, undefined);
        count += 1;
    }
    writer.add("}", 0);
}

function writeMembers(writer: CallbackWriter, object: ReadMembers, path: unknown[], parts: Parts | undefined): void {
    const names = writer.names;
    const keys = names == null ? Object.keys(object) : named(object, names);
    writer.add("{", 5);
    let count = 0;
    for (const key of keys) {
        if (writer.full()) return;
        const value = json(object[key], key, parts);
        // A dictionary in an unknown can hold undefined, and toJSON can give it. JSON leaves the member out.
        if (value === undefined) continue;
        writer.member(key, count);
        write(writer, value, path, parts);
        count += 1;
    }
    writer.add("}", 0);
}

// Those of the names that the object has, each once.
function named(object: ReadMembers, names: string[]): string[] {
    const found: string[] = [];
    for (const name of names) {
        if (Object.hasOwn(object, name) && !found.includes(name)) found.push(name);
    }
    return found;
}

export function stringifyJson(value: JsonValue): string {
    const text = rendered(value, null, "", false);
    if (text !== undefined) return text;
    const writer = new CallbackWriter(null);
    write(writer, value, [], undefined);
    return writer.finish();
}

// The text of an unknown value, null where some part of it is not JSON data, and undefined where toJSON gives undefined.
export function stringifyUnknown(value: unknown, parts: Parts): string | null | undefined {
    return stringifyNamed(value, parts, null, "");
}

// The HIL also asks the reader about primitives. A symbol or function
// disappears in an object and makes a null in an array.
export function stringifyOpen(value: unknown, parts: OpenParts): string | null | undefined {
    return stringifyOpenNamed(value, parts, null);
}

// spec: TS-JSON-001(46). Apply the same list at every object in the tree.
export function stringifyOpenNamed(value: unknown, parts: OpenParts, names: string[] | null): string | null | undefined {
    return writeRoot(value, parts, names, undefined);
}

export function stringifyReplaced(value: unknown, parts: OpenParts, replace: Visit): string | null | undefined {
    return writeRoot(value, parts, null, replace);
}

function writeRoot(value: unknown, parts: OpenParts, names: string[] | null, replace: Visit | undefined): string | null | undefined {
    if (replace === undefined && value !== undefined) {
        const text = rendered(value, names, "", true);
        if (text !== undefined) return text;
    }
    const root: Members = {};
    root[""] = value;
    const given = replaced(parts, replace, root, "", value);
    if (given === undefined) return undefined;
    const writer = new CallbackWriter(names);
    writer.open = parts;
    writer.replace = replace;
    write(writer, given, [], undefined);
    return writer.refused() ? null : writer.finish();
}

export function stringifyNamed(value: unknown, parts: Parts, names: string[] | null, space: unknown): string | null | undefined {
    let gap = "";
    if (typeof space === "string") gap = slice(space, 0, 10);
    else if (typeof space === "number") {
        for (let i = 1; i <= space && i <= 10; ++i) gap += " ";
    }
    if (value !== undefined) {
        const text = rendered(value, names, gap, false);
        if (text !== undefined) return text;
    }
    const given = json(value, "", parts);
    if (given === undefined) return undefined;
    const writer = new CallbackWriter(names);
    write(writer, given, [], parts);
    return writer.refused() ? null : indentJson(writer.finish(), gap);
}

class IndentedText {
    private bytes: Uint8Array = new Uint8Array(256);
    private used: number = 0;

    private fit(width: number): void {
        const needed = this.used + width;
        if (needed > sizeLimit) throw new RangeError("JSON.stringify limit exceeded");
        if (needed > this.bytes.length) {
            const grown = new Uint8Array(max(needed, this.bytes.length * 2));
            grown.set(this.bytes);
            this.bytes = grown;
        }
    }

    add(byte: number): void {
        this.fit(1);
        this.bytes[this.used] = byte;
        this.used += 1;
    }

    line(gap: Uint8Array, depth: number): void {
        this.add(10);
        this.fit(gap.length * depth);
        for (let i = 0; i < depth; ++i) {
            this.bytes.set(gap, this.used);
            this.used += gap.length;
        }
    }

    finish(): string { return decode(this.bytes.subarray(0, this.used)); }
}

// A text that stringify wrote, with each element and member on a line of its own.
export function indentJson(text: string, gap: string): string {
    if (gap === "") return text;
    const step = encode(slice(gap, 0, 10));
    const source = encode(text);
    const written = new IndentedText();
    let depth = 0;
    let quoted = false;
    for (let i = 0; i < source.length; ++i) {
        const byte = source[i]!;
        if (quoted) {
            written.add(byte);
            if (byte === 92) { i += 1; written.add(source[i]!); }
            else if (byte === 34) quoted = false;
        } else if (byte === 123 || byte === 91) {
            written.add(byte);
            const next = source[i + 1]!;
            if (next === byte + 2) { i += 1; written.add(next); }
            else { depth += 1; written.line(step, depth); }
        } else if (byte === 125 || byte === 93) {
            depth -= 1;
            written.line(step, depth);
            written.add(byte);
        } else {
            written.add(byte);
            if (byte === 44) written.line(step, depth);
            else if (byte === 58) written.add(32);
            else if (byte === 34) quoted = true;
        }
    }
    return written.finish();
}

export function indentJsonBy(text: string, spaces: number): string {
    let gap = "";
    for (let i = 1; i <= spaces && i <= 10; ++i) gap += " ";
    return indentJson(text, gap);
}
