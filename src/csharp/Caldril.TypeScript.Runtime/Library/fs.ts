// spec: CMP-SOURCE-005(7). Files, as "caldril:fs". Needs the "fs" grant: its read right
// to read, its write right to write or append. Every failure throws an Error that names the operation
// and the path.
import { Error, RangeError } from "./errors.ts";
import { isInteger } from "./math.ts";
import { intAndBytes, intAndText, ints, Service } from "./service.ts";
import { includes, malformedAt } from "./string.ts";

/** @intrinsic string_from_bytes_utf8 */
declare function fromBytes(b: Uint8Array): string;
/** @intrinsic string_to_bytes_utf8 */
declare function toBytes(s: string): Uint8Array;

const service = new Service(2, -1782725430, 2, [
    "the file cannot be opened",
    "the program's fs grant does not allow it",
    "the file is not open",
    "the host reported an input or output error",
    "the request is malformed",
]);

// "write" makes a new file or empties the one there; "append" writes at the end.
export type OpenMode = "read" | "write" | "append";

// Where an offset counts from.
export type SeekFrom = "start" | "current" | "end";

function describe(operation: string, path: string): string {
    return `${operation} '${path}'`;
}

// An open file and its position. Close it when done.
export interface File {
    readonly path: string;
    // The next bytes, up to `count` of them; none at the end of the file.
    read(count: number): Uint8Array;
    // Writes every byte, or throws.
    write(bytes: Uint8Array): void;
    // Moves the position, and returns it counted from the start.
    seek(offset: number, from?: SeekFrom): number;
    // Closing a closed file does nothing.
    close(): void;
}

// Not exported, so a program gets one from open() only and never from a number.
class OpenFile implements File {
    private isOpen: boolean = true;

    constructor(readonly path: string, private readonly handle: number) {}

    read(count: number): Uint8Array {
        const what = this.checked("Reading");
        if (!isInteger(count) || count < 0 || count > 2147483647) throw new RangeError(`${what} failed: cannot read ${count} bytes`);
        return service.request(what, 3, ints(this.handle, count)).data();
    }

    write(bytes: Uint8Array): void {
        const what = this.checked("Writing");
        const written = service.request(what, 4, intAndBytes(this.handle, bytes)).int();
        if (written !== bytes.length) throw new Error(`${what} failed: ${written} of ${bytes.length} bytes were written`);
    }

    seek(offset: number, from: SeekFrom = "start"): number {
        const what = this.checked("Seeking in");
        if (!isInteger(offset) || offset < -2147483648 || offset > 2147483647) throw new RangeError(`${what} failed: ${offset} is not an offset`);
        return service.request(what, 5, ints(this.handle, offset, from === "start" ? 0 : from === "current" ? 1 : 2)).int();
    }

    close(): void {
        if (!this.isOpen) return;
        this.isOpen = false;
        service.request(describe("Closing", this.path), 2, ints(this.handle));
    }

    // The host gives a closed file's handle to the next file opened, so it is never sent again.
    private checked(operation: string): string {
        const what = describe(operation, this.path);
        if (!this.isOpen) throw new Error(`${what} failed: the file is closed`);
        return what;
    }
}

export function open(path: string, mode: OpenMode): File {
    const what = describe(mode === "read" ? "Opening" : mode === "write" ? "Opening for writing" : "Opening for appending", path);
    // A host reads a path as far as its first NUL, which would be another file.
    if (includes(path, "\0", 0)) throw new Error(`${what} failed: a path cannot contain a NUL character`);
    return new OpenFile(path, service.request(what, 1, intAndText(mode === "read" ? 1 : mode === "write" ? 2 : 3, path)).int());
}

export function readAllBytes(path: string): Uint8Array {
    const file = open(path, "read");
    try {
        const size = file.seek(0, "end");
        file.seek(0, "start");
        return file.read(size);
    } finally {
        file.close();
    }
}

export function writeAllBytes(path: string, bytes: Uint8Array): void {
    const file = open(path, "write");
    try {
        file.write(bytes);
    } finally {
        file.close();
    }
}

// Throws for a file that is not UTF-8.
export function readAllText(path: string): string {
    const bytes = readAllBytes(path);
    const bad = malformedAt(bytes);
    if (bad >= 0) throw new Error(`${describe("Reading", path)} failed: it is not UTF-8 text, from byte ${bad}`);
    return fromBytes(bytes);
}

export function writeAllText(path: string, text: string): void {
    writeAllBytes(path, toBytes(text));
}
