// Profile section 6, Isolates. The compiler supplies the spawn, the mailboxes and the waits
// (Lowerer.Isolates.cs); this file holds what they decide. A crossing answer starts with "+"
// when it is the caller's reply, and with "!" when it is the reason there is none.

import { Error, RangeError } from "./errors.ts";
import { isInteger } from "./math.ts";
import { charAt, codePointAt, length, slice } from "./string.ts";

// How this isolate asks its caller. Module state is fresh in every isolate, so the program's
// first isolate, and a child whose caller gave no onRequest, have none.
let ask: ((text: string) => string) | null = null;

export function connect(question: (text: string) => string): void {
    ask = question;
}

export function request(text: string): string {
    const question = ask;
    if (question === null)
        throw new Error("request: nobody is answering. Only a function run by runIsolated with onRequest can ask its caller.");
    const reply = question(text);
    const body = slice(reply, 1, Infinity);
    if (charAt(reply, 0) === "+") return body;
    throw new Error(body);
}

// An error in onRequest goes back to the request that caused it.
export function answer(onRequest: (text: string) => string, text: string): string {
    try {
        return "+" + onRequest(text);
    } catch (error) {
        if (error instanceof Error) return "!" + (error.message === "" ? error.name : error.message);
        return "!onRequest threw a value that is not an Error.";
    }
}

export function failed(name: string, message: string): never {
    throw new Error(message === "" ? name : message);
}

// The VM's number for a limit: -1 where the caller gave none, which no value the caller gives can mean.
function limit(given: number[], name: string): number {
    if (given.length === 0) return -1;
    const value = given[0];
    if (isInteger(value) && value >= 1 && value <= 2147483647) return value;
    throw new RangeError("runIsolated: " + name + " must be an integer from 1 to 2147483647.");
}

// The VM's numbers for its world services, and the rights to ask for where this isolate holds
// none, so that the VM's refusal names the service.
const services = ["console", "fs", "clock", "args", "spawn"];
const usualRights = [96, 96, 16, 16, 16];

// VM-CAP-003. held[i] is this isolate's rights for services[i]. Any other name is a native
// library's, and a negated length asks for the rights this isolate holds for it. A limit is its one value, or none.
export function manifest(grants: string[], held: number[], heapBytes: number[], units: number[]): number[] {
    const world: number[] = [];
    const native: number[] = [];
    let libraries = 0;
    for (const grant of grants) {
        const service = services.indexOf(grant);
        if (service >= 0) {
            world.push(service + 1, held[service] === 0 ? usualRights[service] : held[service]);
            continue;
        }
        const name = utf8(grant);
        if (name.length === 0) throw new RangeError("runIsolated: a grant's name is empty.");
        libraries++;
        native.push(-name.length, 0, ...name);
    }
    const prefix = libraries === 0 ? [] : [-1, libraries, ...native];
    return [...prefix, world.length / 2, ...world, -1, -1, -1, -1, limit(heapBytes, "heapBytes"), limit(units, "units")];
}

function utf8(text: string): number[] {
    const bytes: number[] = [];
    const count = length(text);
    for (let i = 0; i < count; i++) {
        const code = codePointAt(text, i);
        if (code < 128) bytes.push(code);
        else if (code < 2048) bytes.push(192 + (code >> 6), 128 + (code & 63));
        else if (code < 65536) bytes.push(224 + (code >> 12), 128 + (code >> 6 & 63), 128 + (code & 63));
        else bytes.push(240 + (code >> 18), 128 + (code >> 12 & 63), 128 + (code >> 6 & 63), 128 + (code & 63));
    }
    return bytes;
}
