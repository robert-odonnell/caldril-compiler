import { BitReader, BitWriter } from "./bits.ts";
import { HashChainMatcher, tokenize } from "./matcher.ts";
import {
  BadHeaderError, BadMatchError, ChecksumError, LENGTH_BITS, MIN_MATCH, OFFSET_BITS, TruncatedError, hex32,
} from "./tokens.ts";
import type { Token } from "./tokens.ts";

/** "LZ" in ASCII. */
const MAGIC = 0x4c5a;
const VERSION = 1;
/** Magic (2 bytes), version (1), length of the original (4), its Adler-32 (4). */
export const HEADER_BYTES = 11;

export function adler32(bytes: readonly number[]): number {
  let a = 1;
  let b = 0;
  for (const byte of bytes) {
    a = (a + byte) % 65521;
    b = (b + a) % 65521;
  }
  return ((b << 16) | a) >>> 0;
}

/** Writes the header and then each token: 0 and the byte, or 1, the distance minus one and the length minus MIN_MATCH. */
export function pack(tokens: readonly Token[], length: number, checksum: number): number[] {
  const out = new BitWriter();
  out.write(MAGIC, 16);
  out.write(VERSION, 8);
  out.write(length, 32);
  out.write(checksum, 32);
  for (const token of tokens) {
    switch (token.kind) {
      case "literal":
        out.write(0, 1);
        out.write(token.byte, 8);
        break;
      case "match":
        out.write(1, 1);
        out.write(token.distance - 1, OFFSET_BITS);
        out.write(token.length - MIN_MATCH, LENGTH_BITS);
        break;
      default: {
        const unreachable: never = token;
        return unreachable;
      }
    }
  }
  return out.finish();
}

export function compress(data: readonly number[], lazy: boolean): number[] {
  return pack(tokenize(data, new HashChainMatcher(data), lazy), data.length, adler32(data));
}

/** Restores the original bytes, or throws a CorruptError that says what is wrong with the container. */
export function decompress(container: readonly number[]): number[] {
  if (container.length < HEADER_BYTES) {
    throw new TruncatedError(`a container has a header of ${HEADER_BYTES} bytes, and only ${container.length} are here`);
  }
  const input = new BitReader(container);
  const magic = input.read(16);
  if (magic !== MAGIC) throw new BadHeaderError(`magic number ${hex32(magic).slice(4)} is not ${hex32(MAGIC).slice(4)}`);
  const version = input.read(8);
  if (version !== VERSION) throw new BadHeaderError(`version ${version} is not supported`);
  const length = input.read(32);
  const checksum = input.read(32);
  const output: number[] = [];
  while (output.length < length) {
    if (input.read(1) === 0) {
      output.push(input.read(8));
      continue;
    }
    const distance = input.read(OFFSET_BITS) + 1;
    const count = input.read(LENGTH_BITS) + MIN_MATCH;
    const at = output.length;
    if (distance > at) throw new BadMatchError(at, distance, `reaches back ${distance} bytes, before the start`);
    if (at + count > length) throw new BadMatchError(at, distance, `copies ${count} bytes, past the declared length ${length}`);
    // Byte by byte: a match may overlap the bytes it produces, which is how a run is encoded.
    for (let i = 0; i < count; i++) output.push(output[output.length - distance]);
  }
  const actual = adler32(output);
  if (actual !== checksum) throw new ChecksumError(checksum, actual);
  return output;
}
