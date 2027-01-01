// A fixed-size set of small integers packed into 32-bit words.
export class BitSet {
  readonly capacity: number;
  private readonly words: number[];

  constructor(capacity: number) {
    this.capacity = capacity;
    this.words = new Array<number>((capacity + 31) >>> 5).fill(0);
  }

  static of(capacity: number, ...members: number[]): BitSet {
    const set = new BitSet(capacity);
    for (const member of members) {
      set.add(member);
    }
    return set;
  }

  private check(index: number): void {
    if (!Number.isInteger(index) || index < 0 || index >= this.capacity) {
      throw new RangeError("bit " + String(index) + " is outside 0.." + String(this.capacity - 1));
    }
  }

  add(index: number): this {
    this.check(index);
    this.words[index >>> 5] |= 1 << (index & 31);
    return this;
  }

  remove(index: number): this {
    this.check(index);
    this.words[index >>> 5] &= ~(1 << (index & 31));
    return this;
  }

  toggle(index: number): this {
    this.check(index);
    this.words[index >>> 5] ^= 1 << (index & 31);
    return this;
  }

  has(index: number): boolean {
    this.check(index);
    return (this.words[index >>> 5] & (1 << (index & 31))) !== 0;
  }

  count(): number {
    let total = 0;
    for (const word of this.words) {
      total += popCount(word);
    }
    return total;
  }

  private combine(other: BitSet, apply: (a: number, b: number) => number): BitSet {
    if (other.capacity !== this.capacity) {
      throw new RangeError("sets of capacity " + String(this.capacity) + " and " + String(other.capacity));
    }
    const result = new BitSet(this.capacity);
    for (let i = 0; i < this.words.length; i++) {
      result.words[i] = apply(this.words[i], other.words[i]);
    }
    return result;
  }

  union(other: BitSet): BitSet {
    return this.combine(other, (a, b) => a | b);
  }

  intersection(other: BitSet): BitSet {
    return this.combine(other, (a, b) => a & b);
  }

  difference(other: BitSet): BitSet {
    return this.combine(other, (a, b) => a & ~b);
  }

  symmetricDifference(other: BitSet): BitSet {
    return this.combine(other, (a, b) => a ^ b);
  }

  isSubsetOf(other: BitSet): boolean {
    return this.difference(other).count() === 0;
  }

  members(): number[] {
    const out: number[] = [];
    this.words.forEach((word, wordIndex) => {
      let rest = word;
      while (rest !== 0) {
        const lowest = rest & -rest;
        out.push(wordIndex * 32 + trailingZeros(lowest));
        rest ^= lowest;
      }
    });
    return out;
  }

  // The first member at or after `from`, or -1.
  next(from: number): number {
    for (let index = Math.max(0, from); index < this.capacity; index++) {
      if (this.has(index)) {
        return index;
      }
    }
    return -1;
  }

  toHex(): string {
    return this.words
      .map((word) => (word >>> 0).toString(16).padStart(8, "0"))
      .reverse()
      .join("_");
  }
}

export function popCount(value: number): number {
  let v = value >>> 0;
  v = v - ((v >>> 1) & 0x55555555);
  v = (v & 0x33333333) + ((v >>> 2) & 0x33333333);
  v = (v + (v >>> 4)) & 0x0f0f0f0f;
  return Math.imul(v, 0x01010101) >>> 24;
}

export function trailingZeros(value: number): number {
  if (value === 0) {
    return 32;
  }
  return 31 - Math.clz32(value & -value);
}

export function reverseBits(value: number): number {
  let v = value >>> 0;
  v = ((v >>> 1) & 0x55555555) | ((v & 0x55555555) << 1);
  v = ((v >>> 2) & 0x33333333) | ((v & 0x33333333) << 2);
  v = ((v >>> 4) & 0x0f0f0f0f) | ((v & 0x0f0f0f0f) << 4);
  v = ((v >>> 8) & 0x00ff00ff) | ((v & 0x00ff00ff) << 8);
  return ((v >>> 16) | (v << 16)) >>> 0;
}

export function rotateLeft(value: number, count: number): number {
  const shift = count & 31;
  return ((value << shift) | (value >>> ((32 - shift) & 31))) >>> 0;
}

export function isPowerOfTwo(value: number): boolean {
  return value > 0 && (value & (value - 1)) === 0;
}

export function nextPowerOfTwo(value: number): number {
  if (value <= 1) {
    return 1;
  }
  return (1 << (32 - Math.clz32(value - 1))) >>> 0;
}
