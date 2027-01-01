import { HEADER_BYTES, adler32, compress, decompress, pack } from "./container.ts";
import { BruteForceMatcher, HashChainMatcher, tokenize } from "./matcher.ts";
import { CorruptError, WINDOW_SIZE, describe, hex32, summarize } from "./tokens.ts";
import type { Token, TokenStats } from "./tokens.ts";

function toBytes(text: string): number[] {
  return Array.from(text, (ch) => ch.codePointAt(0) ?? 0);
}

/** Bytes from the minimal-standard generator: no structure for the compressor to find. */
function noise(count: number, seed: number): number[] {
  const bytes: number[] = [];
  let state = seed;
  for (let i = 0; i < count; i++) {
    state = (state * 48271) % 2147483647;
    bytes.push(state % 256);
  }
  return bytes;
}

function sameBytes(a: readonly number[], b: readonly number[]): boolean {
  return a.length === b.length && a.every((byte, index) => byte === b[index]);
}

function percent(part: number, whole: number): string {
  return whole === 0 ? "n/a" : `${((100 * part) / whole).toFixed(1)}%`;
}

function longestMatch(stats: TokenStats): string {
  const longest = stats.longest;
  return longest === undefined ? "no match" : `longest match ${longest.length} at distance ${longest.distance}`;
}

const PROSE =
  "The tide comes in and the tide goes out, and the harbour keeps its own slow time. " +
  "The boats rise with the tide and settle with the tide; the gulls wait on the wall for the boats, " +
  "and the boats wait in the harbour for the tide. When the tide goes out the mud shines, " +
  "and when the tide comes in the mud is gone, and nobody on the wall can say where the harbour keeps it.";

const samples: readonly (readonly [string, readonly number[]])[] = [
  ["empty", []],
  ["one character", toBytes("A")],
  ["repetitive", toBytes("abracadabra ".repeat(12))],
  ["run of one byte", toBytes("=".repeat(150))],
  ["prose", toBytes(PROSE)],
  ["generator bytes", noise(170, 20261128)],
];

const knownAnswer = hex32(adler32(toBytes("Wikipedia")));
console.log(`adler32("Wikipedia") = ${knownAnswer}; header ${HEADER_BYTES} bytes; literal 9 bits, match 15 bits`);
const example = toBytes("abracadabra abracadabra, abracadabra!");
console.log(`tokens of a small text: ${describe(tokenize(example, new HashChainMatcher(example), false))}`);

console.log("-- round trips, greedy matching");
for (const [name, data] of samples) {
  const chains = new HashChainMatcher(data);
  const brute = new BruteForceMatcher(data);
  const tokens = tokenize(data, chains, false);
  const agree = describe(tokens) === describe(tokenize(data, brute, false));
  const container = pack(tokens, data.length, adler32(data));
  const stats = summarize(tokens);
  const sizes = `${data.length} -> ${container.length} bytes (${percent(container.length, data.length)})`;
  console.log(`${name.padEnd(16)}${sizes.padEnd(26)} literals ${stats.literals}, matches ${stats.matches}, ${longestMatch(stats)}`);
  const restored = sameBytes(decompress(container), data);
  const costs = `byte comparisons: ${chains.comparisons} by hash chains, ${brute.comparisons} by brute force`;
  console.log(`    restored: ${restored}; brute force agrees: ${agree}; ${costs}`);
}

// A repeat is found only while its first occurrence is still inside the window.
const phrase = toBytes("sliding window");
const reach: string[] = [];
for (const gap of [200, WINDOW_SIZE - phrase.length, WINDOW_SIZE - phrase.length + 1, 300]) {
  const data = [...phrase, ...noise(gap, 7), ...phrase];
  reach.push(`${phrase.length + gap} back: ${longestMatch(summarize(tokenize(data, new HashChainMatcher(data), false)))}`);
}
console.log(`-- a ${phrase.length}-byte phrase repeated, window ${WINDOW_SIZE}`);
console.log(reach.slice(0, 2).join("; "));
console.log(reach.slice(2).join("; "));

console.log("-- lazy against greedy: bytes, literals+matches, matches of length 3, 4-7, 8-15, 16-31, 32-66");
const overlap = toBytes("abc bcdef abcdef");
const parses = [false, true].map((lazy) => describe(tokenize(overlap, new HashChainMatcher(overlap), lazy)));
console.log(`greedy ${parses[0]}   lazy ${parses[1]}`);
for (const [name, data] of samples.slice(2)) {
  const columns: string[] = [];
  for (const lazy of [false, true]) {
    const stats = summarize(tokenize(data, new HashChainMatcher(data), lazy));
    const container = compress(data, lazy);
    if (!sameBytes(decompress(container), data)) throw new Error(`${name} does not survive a round trip`);
    const classes = Array.from(stats.histogram.values()).join(" ");
    const size = String(container.length).padStart(3);
    columns.push(`${lazy ? "lazy" : "greedy"} ${size}, ${stats.literals}+${stats.matches}, ${classes}`.padEnd(34));
  }
  console.log(`${name.padEnd(16)}${columns.join("").trimEnd()}`);
}

/** A copy of the container with one byte replaced. */
function patched(container: readonly number[], index: number, change: (byte: number) => number): number[] {
  return container.map((byte, at) => (at === index ? change(byte) : byte));
}

const good = compress(toBytes(PROSE), true);
const single = compress(toBytes("A"), false);
const backwards: Token[] = [{ kind: "literal", byte: 120 }, { kind: "match", distance: 4, length: 3 }];
const overrun: Token[] = [{ kind: "literal", byte: 120 }, { kind: "match", distance: 1, length: 10 }];
const corrupt: readonly (readonly [string, readonly number[]])[] = [
  ["wrong magic number", patched(good, 0, () => 0x50)],
  ["unknown version", patched(good, 2, (byte) => byte + 6)],
  ["header cut short", good.slice(0, 7)],
  ["stream cut short", good.slice(0, good.length - 40)],
  ["one literal bit flipped", patched(single, HEADER_BYTES, (byte) => byte ^ 0x10)],
  ["stored checksum changed", patched(good, 8, (byte) => byte ^ 0xff)],
  ["match before the start", pack(backwards, 4, 0)],
  ["match past the end", pack(overrun, 5, 0)],
];

console.log("-- corrupt containers");
let rejected = 0;
for (const [label, container] of corrupt) {
  try {
    const restored = decompress(container);
    console.log(`${label.padEnd(24)}accepted: ${restored.length} bytes`);
  } catch (error) {
    if (!(error instanceof CorruptError)) throw error;
    rejected += 1;
    console.log(`${label.padEnd(24)}${error.name}: ${error.message}`);
  }
}
const intact = decompress(good).length;
console.log(`${rejected} of ${corrupt.length} rejected; the untouched container still restores ${intact} bytes`);
