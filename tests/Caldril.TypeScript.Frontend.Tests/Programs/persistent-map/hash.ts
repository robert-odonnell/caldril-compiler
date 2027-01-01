/** How a map treats its keys: a 32-bit hash and the equality the hash must agree with. */
export interface KeyOps<K> {
  readonly hash: (key: K) => number;
  readonly equals: (a: K, b: K) => boolean;
}

/** FNV-1a over the code points of a text, as an unsigned 32-bit number. */
export function hashString(text: string): number {
  let hash = 0x811c9dc5 | 0;
  for (const letter of text) {
    hash = Math.imul(hash ^ (letter.codePointAt(0) ?? 0), 0x01000193);
  }
  return hash >>> 0;
}

/** The finalizer of MurmurHash3: every bit of the input reaches every bit of the result. */
export function mix32(value: number): number {
  let hash = value | 0;
  hash = Math.imul(hash ^ (hash >>> 16), 0x85ebca6b | 0);
  hash = Math.imul(hash ^ (hash >>> 13), 0xc2b2ae35 | 0);
  return (hash ^ (hash >>> 16)) >>> 0;
}

export function hashNumber(value: number): number {
  if (Number.isInteger(value) && Math.abs(value) < 2147483648) {
    return mix32(value);
  }
  return hashString(String(value));
}

/** The number of one bits in a 32-bit word. */
export function popCount(word: number): number {
  let bits = word >>> 0;
  bits = bits - ((bits >>> 1) & 0x55555555);
  bits = (bits & 0x33333333) + ((bits >>> 2) & 0x33333333);
  bits = (bits + (bits >>> 4)) & 0x0f0f0f0f;
  return Math.imul(bits, 0x01010101) >>> 24;
}

export function hex(word: number): string {
  return (word >>> 0).toString(16).padStart(8, "0");
}

export function stringKeys(): KeyOps<string> {
  return { hash: hashString, equals: (a, b) => a === b };
}

export function numberKeys(): KeyOps<number> {
  return { hash: hashNumber, equals: (a, b) => a === b };
}

/** String keys under a hash that keeps only a few low bits, so that many keys collide. */
export function crowdedKeys(bits: number): KeyOps<string> {
  const mask = (1 << bits) - 1;
  return { hash: (key) => hashString(key) & mask, equals: (a, b) => a === b };
}
