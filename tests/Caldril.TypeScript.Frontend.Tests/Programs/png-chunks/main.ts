// Writes and reads a small chunked binary file, with a CRC-32 over each chunk, as image formats do.
class ByteWriter {
  private buffer = new Uint8Array(16);
  private length = 0;

  private reserve(extra: number): void {
    if (this.length + extra <= this.buffer.length) return;
    let size = this.buffer.length;
    while (size < this.length + extra) size *= 2;
    const grown = new Uint8Array(size);
    grown.set(this.buffer.subarray(0, this.length));
    this.buffer = grown;
  }

  bytes(data: Uint8Array): this {
    this.reserve(data.length);
    this.buffer.set(data, this.length);
    this.length += data.length;
    return this;
  }

  u32(value: number): this {
    this.reserve(4);
    new DataView(this.buffer.buffer).setUint32(this.length, value);
    this.length += 4;
    return this;
  }

  finish(): Uint8Array {
    return this.buffer.slice(0, this.length);
  }
}

const crcTable = Uint32Array.from({ length: 256 }, (_, n) => {
  let c = n;
  for (let k = 0; k < 8; k++) c = (c & 1) !== 0 ? 0xedb88320 ^ (c >>> 1) : c >>> 1;
  return c >>> 0;
});

function crc32(...parts: Uint8Array[]): number {
  let crc = 0xffffffff;
  for (const part of parts) {
    for (const byte of part) crc = crcTable[(crc ^ byte) & 0xff]! ^ (crc >>> 8);
  }
  return (crc ^ 0xffffffff) >>> 0;
}

const ascii = (text: string) => Uint8Array.from([...text].map(c => c.codePointAt(0)!));

interface Chunk {
  readonly kind: string;
  readonly data: Uint8Array;
}

function encode(chunks: readonly Chunk[]): Uint8Array {
  const out = new ByteWriter();
  for (const { kind, data } of chunks) {
    const tag = ascii(kind);
    out.u32(data.length).bytes(tag).bytes(data).u32(crc32(tag, data));
  }
  return out.finish();
}

function* decode(file: Uint8Array): Generator<Chunk, number> {
  const view = new DataView(file.buffer, file.byteOffset, file.byteLength);
  let offset = 0;
  let count = 0;
  while (offset < file.length) {
    const length = view.getUint32(offset);
    const tag = file.subarray(offset + 4, offset + 8);
    const data = file.subarray(offset + 8, offset + 8 + length);
    const kind = String.fromCodePoint(...tag);
    if (view.getUint32(offset + 8 + length) !== crc32(tag, data)) {
      throw new Error(`chunk ${kind} at ${offset} is damaged`);
    }
    yield { kind, data };
    offset += 12 + length;
    count++;
  }
  return count;
}

const file = encode([
  { kind: "HEAD", data: Uint8Array.of(1, 2, 3) },
  { kind: "TEXT", data: ascii("123456789") },
  { kind: "TAIL", data: new Uint8Array(0) },
]);
console.log(file.length);
console.log(crc32(ascii("123456789")).toString(16));
for (const { kind, data } of decode(file)) console.log(kind, data.length, data.join(" "));
file[25] = file[25]! ^ 0x01;
try {
  for (const chunk of decode(file)) console.log("read", chunk.kind);
} catch (error) {
  console.log(error instanceof Error ? error.message : "unknown");
}
