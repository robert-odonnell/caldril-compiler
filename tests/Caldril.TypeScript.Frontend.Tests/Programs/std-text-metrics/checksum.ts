// The UTF-8 bytes of a text: one to four bytes for each character.
export function utf8Bytes(text: string): number[] {
  const bytes: number[] = [];
  for (const ch of text) {
    const code = ch.codePointAt(0) ?? 0;
    if (code < 0x80) {
      bytes.push(code);
    } else if (code < 0x800) {
      bytes.push(0xc0 | (code >> 6), 0x80 | (code & 0x3f));
    } else if (code < 0x10000) {
      bytes.push(0xe0 | (code >> 12), 0x80 | ((code >> 6) & 0x3f), 0x80 | (code & 0x3f));
    } else {
      bytes.push(0xf0 | (code >> 18), 0x80 | ((code >> 12) & 0x3f));
      bytes.push(0x80 | ((code >> 6) & 0x3f), 0x80 | (code & 0x3f));
    }
  }
  return bytes;
}

function hex(value: number, digits: number): string {
  return value.toString(16).padStart(digits, "0");
}

// Adler-32: two running sums modulo 65521, the largest prime below 2^16.
export function adler32(text: string): string {
  let a = 1;
  let b = 0;
  for (const byte of utf8Bytes(text)) {
    a = (a + byte) % 65521;
    b = (b + a) % 65521;
  }
  return hex(b * 65536 + a, 8);
}

// Fletcher-16: the same idea in one byte each, modulo 255.
export function fletcher16(text: string): string {
  let low = 0;
  let high = 0;
  for (const byte of utf8Bytes(text)) {
    low = (low + byte) % 255;
    high = (high + low) % 255;
  }
  return hex(high * 256 + low, 4);
}
