// Requests to the host's world services (CONTRACT-SERVICE-002, -003), which args.ts, clock.ts and
// fs.ts share. Every field is little-endian: a number is an i32, and bytes or a string is its length
// and then that many bytes. The isolate's own grant is looked up at each request: without it the
// request traps GrantMissing.
import { Error } from "./errors.ts";

/** @intrinsic service_request */
declare function send(grant: number, contractId: number, version: number, op: number, request: Uint8Array, deadlineMs: number): number | Uint8Array;
/** @intrinsic string_to_bytes_utf8 */
declare function encode(s: string): Uint8Array;
/** @intrinsic string_from_bytes_utf8 */
declare function decode(b: Uint8Array): string;

export class Service {
    // `errors` says what each of the service's own error codes means, from code 1.
    constructor(private readonly grant: number, private readonly contractId: number, private readonly version: number,
        private readonly errors: readonly string[]) {}

    // The response, or an Error that says what failed, whose cause is the error code.
    request(what: string, op: number, request: Uint8Array): Response {
        const response = send(this.grant, this.contractId, this.version, op, request, 0);
        if (typeof response !== "number") return new Response(what, response);
        throw new Error(`${what} failed: ${this.meaning(response)}`, { cause: response });
    }

    // A negative code is an outcome of the request itself (CONTRACT-SERVICE-004).
    private meaning(code: number): string {
        if (code > 0 && code <= this.errors.length) return this.errors[code - 1];
        if (code === -2) return "the service is busy";
        if (code === -3) return "too many requests are in progress";
        if (code === -4) return "the request was cancelled";
        if (code === -5) return "the request took too long";
        return `error ${code}`;
    }
}

export class Response {
    private readonly view: DataView;

    constructor(private readonly what: string, private readonly bytes: Uint8Array) {
        this.view = new DataView(bytes.buffer);
    }

    int(): number {
        this.require(4);
        return this.view.getInt32(0, true);
    }

    // An i64 as a number, exact to 2^53.
    long(): number {
        this.require(8);
        return this.view.getInt32(4, true) * 4294967296 + this.view.getUint32(0, true);
    }

    data(): Uint8Array {
        const size = this.int();
        if (size < 0) throw this.unreadable();
        this.require(4 + size);
        return this.bytes.slice(4, 4 + size);
    }

    text(): string {
        return decode(this.data());
    }

    private require(size: number): void {
        if (this.bytes.length < size) throw this.unreadable();
    }

    private unreadable(): Error {
        return new Error(`${this.what} failed: the service's answer is malformed`);
    }
}

export function ints(...values: number[]): Uint8Array {
    const request = new Uint8Array(4 * values.length);
    const view = new DataView(request.buffer);
    for (let i = 0; i < values.length; ++i) view.setInt32(4 * i, values[i], true);
    return request;
}

export function intAndBytes(value: number, bytes: Uint8Array): Uint8Array {
    const request = new Uint8Array(8 + bytes.length);
    const view = new DataView(request.buffer);
    view.setInt32(0, value, true);
    view.setInt32(4, bytes.length, true);
    request.set(bytes, 8);
    return request;
}

export function intAndText(value: number, text: string): Uint8Array {
    return intAndBytes(value, encode(text));
}
