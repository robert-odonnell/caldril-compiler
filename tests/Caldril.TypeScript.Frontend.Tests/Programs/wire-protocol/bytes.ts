import { TruncatedError, Utf8Error, VarintError } from "./errors.ts";

export function hex(bytes: ReadonlyArray<number>): string {
  return bytes.map((byte) => byte.toString(16).padStart(2, "0")).join(" ");
}

export function encodeUtf8(text: string): number[] {
  const out: number[] = [];
  for (const ch of text) {
    const cp = ch.codePointAt(0) ?? 0;
    if (cp < 0x80) {
      out.push(cp);
    } else if (cp < 0x800) {
      out.push(0xc0 | (cp >> 6), 0x80 | (cp & 0x3f));
    } else if (cp < 0x10000) {
      out.push(0xe0 | (cp >> 12), 0x80 | ((cp >> 6) & 0x3f), 0x80 | (cp & 0x3f));
    } else {
      out.push(0xf0 | (cp >> 18), 0x80 | ((cp >> 12) & 0x3f), 0x80 | ((cp >> 6) & 0x3f), 0x80 | (cp & 0x3f));
    }
  }
  return out;
}

// Strict UTF-8: refuses stray and missing continuation bytes, overlong forms, surrogates
// and code points past U+10FFFF. Offsets in errors are base plus the position in bytes.
export function decodeUtf8(bytes: ReadonlyArray<number>, base: number): string {
  let text = "";
  let i = 0;
  while (i < bytes.length) {
    const lead = bytes[i];
    let extra = 0;
    let cp = lead;
    let smallest = 0;
    if (lead >= 0xc2 && lead <= 0xdf) {
      extra = 1;
      cp = lead & 0x1f;
      smallest = 0x80;
    } else if (lead >= 0xe0 && lead <= 0xef) {
      extra = 2;
      cp = lead & 0x0f;
      smallest = 0x800;
    } else if (lead >= 0xf0 && lead <= 0xf4) {
      extra = 3;
      cp = lead & 0x07;
      smallest = 0x10000;
    } else if (lead >= 0x80) {
      throw new Utf8Error(base + i, lead, lead < 0xc0 ? "stray continuation byte" : "invalid lead byte");
    }
    if (i + extra >= bytes.length) {
      throw new Utf8Error(base + i, lead, `sequence of ${extra + 1} bytes is cut short`);
    }
    for (let k = 1; k <= extra; k++) {
      const next = bytes[i + k];
      if ((next & 0xc0) !== 0x80) {
        throw new Utf8Error(base + i + k, next, "expected a continuation byte");
      }
      cp = cp * 64 + (next & 0x3f);
    }
    if (cp < smallest) {
      throw new Utf8Error(base + i, lead, "overlong encoding");
    }
    if ((cp >= 0xd800 && cp <= 0xdfff) || cp > 0x10ffff) {
      throw new Utf8Error(base + i, lead, cp > 0x10ffff ? "code point past U+10FFFF" : "encoded surrogate");
    }
    text += String.fromCodePoint(cp);
    i += extra + 1;
  }
  return text;
}

export class ByteWriter {
  private readonly bytes: number[] = [];

  get length(): number {
    return this.bytes.length;
  }

  u8(value: number): this {
    this.bytes.push(value & 0xff);
    return this;
  }

  u16(value: number): this {
    this.bytes.push((value >>> 8) & 0xff, value & 0xff);
    return this;
  }

  u32(value: number): this {
    return this.u16(value >>> 16).u16(value & 0xffff);
  }

  // Unsigned LEB128: seven bits per byte, low group first, the high bit set on all but the last.
  varint(value: number): this {
    let rest = value >>> 0;
    while (rest >= 0x80) {
      this.bytes.push((rest & 0x7f) | 0x80);
      rest = rest >>> 7;
    }
    this.bytes.push(rest);
    return this;
  }

  // A signed 32-bit integer with its sign folded into the low bit: 0, -1, 1, -2 become 0, 1, 2, 3.
  zigzag(value: number): this {
    return this.varint(((value << 1) ^ (value >> 31)) >>> 0);
  }

  raw(bytes: ReadonlyArray<number>): this {
    for (const byte of bytes) {
      this.bytes.push(byte & 0xff);
    }
    return this;
  }

  string(text: string): this {
    const encoded = encodeUtf8(text);
    return this.varint(encoded.length).raw(encoded);
  }

  toBytes(): number[] {
    return [...this.bytes];
  }
}

export class ByteReader {
  private readonly bytes: ReadonlyArray<number>;
  private position = 0;

  constructor(bytes: ReadonlyArray<number>) {
    this.bytes = bytes;
  }

  get offset(): number {
    return this.position;
  }

  get remaining(): number {
    return this.bytes.length - this.position;
  }

  private need(count: number): void {
    if (this.remaining < count) {
      throw new TruncatedError(this.position, count, this.remaining);
    }
  }

  u8(): number {
    this.need(1);
    const value = this.bytes[this.position];
    this.position += 1;
    return value;
  }

  u16(): number {
    this.need(2);
    const high = this.u8();
    return high * 256 + this.u8();
  }

  u32(): number {
    this.need(4);
    const high = this.u16();
    return high * 65536 + this.u16();
  }

  varint(): number {
    const start = this.position;
    let value = 0;
    let scale = 1;
    for (let length = 1; length <= 5; length++) {
      const byte = this.u8();
      value += (byte & 0x7f) * scale;
      if (byte < 0x80) {
        if (value > 0xffffffff) {
          throw new VarintError(start, length, "exceeds 32 bits");
        }
        return value;
      }
      scale *= 128;
    }
    throw new VarintError(start, 5, "runs past 5 bytes");
  }

  zigzag(): number {
    const folded = this.varint();
    return (folded >>> 1) ^ -(folded & 1);
  }

  take(count: number): number[] {
    this.need(count);
    const taken = this.bytes.slice(this.position, this.position + count);
    this.position += count;
    return taken;
  }

  string(): string {
    const length = this.varint();
    const at = this.position;
    return decodeUtf8(this.take(length), at);
  }
}
