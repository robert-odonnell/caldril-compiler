import { ByteReader, ByteWriter, decodeUtf8, encodeUtf8, hex } from "./bytes.ts";
import { ChecksumError, TruncatedError, UnknownTagError, Utf8Error, VarintError, WireError } from "./errors.ts";
import { StreamDecoder, encodeFrame, fletcher16 } from "./frames.ts";
import type { FrameEvent } from "./frames.ts";
import { decodeMessage, describe, encodeMessage } from "./messages.ts";
import type { Message } from "./messages.ts";

function hex4(value: number): string {
  return value.toString(16).padStart(4, "0");
}

function explain(error: { readonly name: string; readonly message: string; readonly offset: number }): string {
  let detail = error.message;
  if (error instanceof TruncatedError) {
    detail = `needed ${error.needed}, available ${error.available}`;
  } else if (error instanceof ChecksumError) {
    detail = `stored ${hex4(error.expected)}, computed ${hex4(error.actual)}`;
  } else if (error instanceof UnknownTagError) {
    detail = `tag ${error.tag} is not ${error.where}`;
  } else if (error instanceof VarintError) {
    detail = `${error.message} (${error.length} bytes read)`;
  } else if (error instanceof Utf8Error) {
    detail = `${error.message} (byte ${hex([error.byte])})`;
  }
  return `${error.name} at offset ${error.offset}: ${detail}`;
}

function attempt(label: string, action: () => string): void {
  try {
    console.log(`${label}: ${action()}`);
  } catch (error) {
    if (!(error instanceof WireError)) {
      throw error;
    }
    console.log(`${label}: ${explain(error)}`);
  }
}

function eventLine(event: FrameEvent): string {
  switch (event.kind) {
    case "message":
      return `@${event.offset} ${describe(event.message)}`;
    case "rejected":
      return `@${event.offset} rejected, ${explain(event.error)}`;
    case "skipped":
      return `@${event.offset} skipped ${event.count} byte(s) before the next frame`;
    default: {
      const unreachable: never = event;
      return unreachable;
    }
  }
}

// Feeds the bytes in chunks whose sizes come from nextSize; returns the event lines and the chunk count.
function decodeStream(decoder: StreamDecoder, bytes: ReadonlyArray<number>, nextSize: () => number): [string[], number] {
  const lines: string[] = [];
  let chunks = 0;
  for (let at = 0; at < bytes.length; chunks++) {
    const size = Math.min(nextSize(), bytes.length - at);
    for (const event of decoder.push(bytes.slice(at, at + size))) {
      lines.push(eventLine(event));
    }
    at += size;
  }
  return [lines, chunks];
}

function varints(values: ReadonlyArray<number>, signed: boolean): string {
  const parts: string[] = [];
  let exact = true;
  for (const value of values) {
    const writer = new ByteWriter();
    const bytes = (signed ? writer.zigzag(value) : writer.varint(value)).toBytes();
    const reader = new ByteReader(bytes);
    const back = signed ? reader.zigzag() : reader.varint();
    exact = exact && back === value && reader.remaining === 0;
    parts.push(`${value}=${hex(bytes)}`);
  }
  return `${parts.join(", ")}; read back: ${exact}`;
}

const fixed = new ByteWriter().u8(0xa5).u16(0x1234).u32(0xdeadbeef).toBytes();
const fixedReader = new ByteReader(fixed);
console.log(`u8 u16 u32: ${hex(fixed)} -> ${fixedReader.u8()} ${fixedReader.u16()} ${fixedReader.u32()}`);
console.log(`varint: ${varints([0, 1, 127, 128, 300, 16384, 4294967295], false)}`);
console.log(`zigzag: ${varints([0, -1, -2, 64, 2147483647, -2147483648], true)}`);
const sample = "héllo €5 ☃";
const sampleBytes = new ByteWriter().string(sample).toBytes();
const sampleBack = new ByteReader(sampleBytes).string() === sample;
console.log(`string of ${Array.from(sample).length} code points: ${hex(sampleBytes)}; read back: ${sampleBack}`);
const sums = ["abcde", "abcdef", "abcdefgh"].map((text) => `${text}=${hex4(fletcher16(encodeUtf8(text)))}`);
console.log(`fletcher16: ${sums.join(" ")}`);

const messages: Message[] = [
  { kind: "hello", version: 3, client: "probe", features: ["zip", "tls"] },
  { kind: "data", stream: 300, seq: 1, body: [0xde, 0xad, 0xbe, 0xef], last: false },
  { kind: "data", stream: 300, seq: 4000000000, body: [], last: true },
  { kind: "ack", stream: 300, seq: 4000000000, windowDelta: -4096 },
  { kind: "error", code: 503, reason: "busy", retryAfter: 120 },
  { kind: "error", code: 400, reason: "" },
];
const frames: number[][] = [];
for (const message of messages) {
  const payload = encodeMessage(message);
  const back = decodeMessage(payload);
  const same = describe(back) === describe(message) && hex(encodeMessage(back)) === hex(payload);
  frames.push(encodeFrame(payload));
  console.log(describe(message));
  console.log(`  frame ${hex(encodeFrame(payload))}; round trip: ${same}`);
}

const clean = frames.flat();
const [whole] = decodeStream(new StreamDecoder(), clean, () => clean.length);
let seed = 20261;
const sizers: ReadonlyArray<[string, () => number]> = [
  ["1", () => 1],
  ["7", () => 7],
  ["1 to 9", () => {
    seed = (seed * 48271) % 2147483647;
    return 1 + (seed % 9);
  }],
];
const agreement = sizers.map(([label, nextSize]) => {
  const [lines, chunks] = decodeStream(new StreamDecoder(), clean, nextSize);
  return `${chunks} chunks of ${label}: ${lines.join("\n") === whole.join("\n")}`;
});
console.log(`${clean.length} bytes, ${whole.length} messages; same events in ${agreement.join(", ")}`);

const flipped = [...frames[1]];
flipped[6] = flipped[6] ^ 0x01;
const damaged = [
  ...frames[0], 0x00, 0x13, 0x37, ...flipped, ...frames[3], ...encodeFrame([9, 1, 2]),
  ...encodeFrame([3, 7, 0]), ...encodeFrame([2, 1, 5]), ...encodeFrame([1, 1, 0]), ...frames[4].slice(0, 6),
];
const decoder = new StreamDecoder();
for (const line of decodeStream(decoder, damaged, () => 16)[0]) {
  console.log(line);
}
console.log(`${decoder.pending} bytes of an unfinished frame are held back`);
console.log(`the rest arrives: ${decodeStream(decoder, frames[4].slice(6), () => 4)[0].join("; ")}`);

attempt("u32 from 2 bytes", () => `${new ByteReader([0x12, 0x34]).u32()}`);
attempt("string of 5 bytes from 2", () => new ByteReader([5, 0x68, 0x69]).string());
attempt("varint 80", () => `${new ByteReader([0x80]).varint()}`);
attempt("varint ff ff ff ff ff 01", () => `${new ByteReader([0xff, 0xff, 0xff, 0xff, 0xff, 0x01]).varint()}`);
attempt("varint ff ff ff ff 7f", () => `${new ByteReader([0xff, 0xff, 0xff, 0xff, 0x7f]).varint()}`);
const badText: ReadonlyArray<ReadonlyArray<number>> = [
  [0x61, 0x80], [0x61, 0xc3, 0x28], [0xe2, 0x98], [0xe0, 0x80, 0x80], [0xed, 0xa0, 0x80], [0xf4, 0x90, 0x80, 0x80], [0xff],
];
for (const bytes of badText) {
  attempt(`utf-8 ${hex(bytes)}`, () => decodeUtf8(bytes, 0));
}
