// A 32-bit FNV-1a hash and a Bloom filter that derives its probes from two hashes of the key.

export function fnv1a(text: string, seed: number): number {
  let hash = (2166136261 ^ seed) >>> 0;
  for (const ch of text) {
    hash = Math.imul(hash ^ (ch.codePointAt(0) ?? 0), 16777619) >>> 0;
  }
  return hash;
}

export class BloomFilter {
  private readonly words: number[] = [];
  readonly bitCount: number;
  readonly probes: number;

  constructor(expectedKeys: number, bitsPerKey: number) {
    this.bitCount = Math.max(32, expectedKeys * bitsPerKey);
    this.probes = Math.max(1, Math.round(bitsPerKey * 0.69)); // bits per key times ln 2
    for (let i = 0; i < Math.ceil(this.bitCount / 32); i++) {
      this.words.push(0);
    }
  }

  // The bit positions a key maps to: h1 + i * h2 for i = 0, 1, ... (double hashing).
  private positions(key: string): number[] {
    const h1 = fnv1a(key, 0);
    const h2 = fnv1a(key, 0x5bd1e995) | 1;
    const found: number[] = [];
    for (let i = 0; i < this.probes; i++) {
      found.push(((h1 + Math.imul(i, h2)) >>> 0) % this.bitCount);
    }
    return found;
  }

  add(key: string): void {
    for (const bit of this.positions(key)) {
      this.words[bit >>> 5] |= 1 << (bit & 31);
    }
  }

  // False means the key was certainly never added; true means it probably was.
  mayContain(key: string): boolean {
    return this.positions(key).every((bit) => (this.words[bit >>> 5] & (1 << (bit & 31))) !== 0);
  }

  get bitsSet(): number {
    let total = 0;
    for (const word of this.words) {
      for (let rest = word >>> 0; rest !== 0; rest = rest >>> 1) {
        total += rest & 1;
      }
    }
    return total;
  }
}
