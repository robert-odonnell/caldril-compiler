// spec: CMP-SOURCE-005(7). Input, and output without a newline, as "caldril:console".
// Needs the "console" grant: its write right to write, its read right to read. The output goes the
// way console.log's does, so the two keep their order. A failure throws an Error that names the
// operation.
import { Error } from "./errors.ts";
import { ints, Service } from "./service.ts";
import { malformedAt } from "./string.ts";

/** @intrinsic string_from_bytes_utf8 */
declare function fromBytes(b: Uint8Array): string;
/** @intrinsic string_to_bytes_utf8 */
declare function toBytes(s: string): Uint8Array;

const service = new Service(1, 1999118142, 3, ["the host reported an input or output error", "the request is malformed"]);

// A request of one string field, given as its UTF-8 bytes.
function send(what: string, op: number, text: Uint8Array): void {
    const request = new Uint8Array(4 + text.length);
    request.set(ints(text.length));
    request.set(text, 4);
    service.request(what, op, request);
}

const writing = "Writing to standard output";

// Writes the text and no newline.
export function write(text: string): void {
    send(writing, 1, toBytes(text));
}

// Writes the bytes as they are. The service takes text, or one byte at a time, so the bytes that
// are not UTF-8 go singly.
export function writeBytes(bytes: Uint8Array): void {
    let rest = bytes;
    while (rest.length > 0) {
        const bad = malformedAt(rest);
        if (bad !== 0) send(writing, 1, bad < 0 ? rest : rest.subarray(0, bad));
        if (bad < 0) return;
        service.request(writing, 3, ints(rest[bad]));
        rest = rest.subarray(bad + 1);
    }
}

// Writes the text to standard error. The service writes whole lines there and ends each itself, so
// text that does not end with a newline is refused.
export function writeError(text: string): void {
    const what = "Writing to standard error";
    const bytes = toBytes(text);
    if (bytes.length === 0 || bytes[bytes.length - 1] !== 10) throw new Error(`${what} failed: the text must end with a newline`);
    send(what, 7, bytes.subarray(0, bytes.length - 1));
}

const reading = "Reading a line from standard input";

// An input byte read past the last line, or -1: the next line's first.
let held = -1;

// The next input byte, -1 when none has arrived yet, or -2 at the end of the input.
function nextByte(): number {
    const byte = held;
    held = -1;
    return byte >= 0 ? byte : service.request(reading, 6, ints()).int();
}

// The next line without its line ending, or undefined at the end of the input. Waits for one.
//
// The service answers a read at the end of the input with an empty line, so the first byte is asked
// for by itself, which tells the two apart. When none has arrived yet, the line is waited for, and an
// empty one is taken for the end if the input is over by then. So a final empty line is missed when
// it and the end of the input both arrive during that wait.
export function readLine(): string | undefined {
    const first = nextByte();
    if (first === -2) return undefined;
    if (first === 10) return "";
    const rest = service.request(reading, 4, ints()).data();
    if (first === -1 && rest.length === 0) {
        const next = nextByte();
        if (next === -2) return undefined;
        held = next;
    }
    // The service leaves carriage returns out of a line.
    if (first < 0 || first === 13) return lineOf(rest);
    const line = new Uint8Array(1 + rest.length);
    line[0] = first;
    line.set(rest, 1);
    return lineOf(line);
}

function lineOf(bytes: Uint8Array): string {
    const bad = malformedAt(bytes);
    if (bad >= 0) throw new Error(`${reading} failed: it is not UTF-8 text, from byte ${bad}`);
    return fromBytes(bytes);
}

// Writes the text and no newline, then reads a line.
export function prompt(text: string): string | undefined {
    write(text);
    return readLine();
}
