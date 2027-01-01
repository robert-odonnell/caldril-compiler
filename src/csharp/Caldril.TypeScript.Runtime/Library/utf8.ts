// spec: CMP-SOURCE-005(7). Text to and from UTF-8, as "caldril:utf8".
import { TypeError } from "./errors.ts";
import { malformedAt } from "./string.ts";

/** @intrinsic string_to_bytes_utf8 */
declare function toBytes(s: string): Uint8Array;
/** @intrinsic string_from_bytes_utf8 */
declare function fromBytes(b: Uint8Array): string;

export function encode(text: string): Uint8Array {
    return toBytes(text);
}

// The text of the bytes. Throws a TypeError for bytes that are not UTF-8.
export function decode(bytes: Uint8Array): string {
    const bad = malformedAt(bytes);
    if (bad >= 0) throw new TypeError(`The bytes are not UTF-8: the byte at ${bad} is not part of a character`);
    return fromBytes(bytes);
}
