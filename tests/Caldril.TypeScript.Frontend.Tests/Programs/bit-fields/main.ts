import { BitSet, isPowerOfTwo, nextPowerOfTwo, popCount, reverseBits, rotateLeft, trailingZeros } from "./bitset.ts";
import { adler32, binary, crc32, fnv1a, hex, utf8 } from "./checksum.ts";

console.log("-- words");
for (const value of [0, 1, 0x80000000, 0xffffffff, 0x12345678, 0xdeadbeef]) {
  console.log(
    hex(value, 8) +
      " pop " +
      String(popCount(value)).padStart(2) +
      " ctz " +
      String(trailingZeros(value)).padStart(2) +
      " clz " +
      String(Math.clz32(value)).padStart(2) +
      " rev " +
      hex(reverseBits(value), 8) +
      " rol8 " +
      hex(rotateLeft(value, 8), 8),
  );
}
console.log("powers of two: " + [0, 1, 6, 64, 1023, 1024, 0x40000000].map((n) => String(isPowerOfTwo(n))).join(" "));
console.log("rounded up: " + [0, 1, 3, 17, 64, 1000, 65537].map((n) => String(nextPowerOfTwo(n))).join(" "));

console.log("-- signed and unsigned views");
const top = 1 << 31;
console.log("1 << 31 = " + String(top) + ", >>> 0 = " + String(top >>> 0) + ", >> 31 = " + String(top >> 31) + ", >>> 31 = " + String(top >>> 31));
console.log("~0 = " + String(~0) + ", ~0 >>> 0 = " + String(~0 >>> 0) + ", -1 >>> 28 = " + String(-1 >>> 28) + ", -16 >> 2 = " + String(-16 >> 2));
console.log("5 & 3 = " + String(5 & 3) + ", 5 | 3 = " + String(5 | 3) + ", 5 ^ 3 = " + String(5 ^ 3) + ", 1 << 35 = " + String(1 << 35));
console.log("0xff00ff00 | 0 = " + String(0xff00ff00 | 0) + ", 4294967296 | 0 = " + String(4294967296 | 0) + ", 2.9 | 0 = " + String(2.9 | 0));

console.log("-- packed colours and flags");
function packRgba(r: number, g: number, b: number, a: number): number {
  return ((r << 24) | (g << 16) | (b << 8) | a) >>> 0;
}
const teal = packRgba(0, 128, 128, 255);
console.log("teal = 0x" + hex(teal, 8) + " = " + String(teal));
console.log("channels: " + [teal >>> 24, (teal >>> 16) & 0xff, (teal >>> 8) & 0xff, teal & 0xff].join(", "));
const halfAlpha = ((teal & 0xffffff00) | 0x80) >>> 0;
console.log("half alpha = 0x" + hex(halfAlpha, 8));

const READ = 1;
const WRITE = 2;
const EXECUTE = 4;
const SHARE = 8;
let permissions = READ | WRITE;
permissions |= SHARE;
permissions &= ~WRITE;
permissions ^= EXECUTE;
console.log(
  "permissions " + binary(permissions, 4) + ": read " + String((permissions & READ) !== 0) +
    ", write " + String((permissions & WRITE) !== 0) + ", execute " + String((permissions & EXECUTE) !== 0),
);

console.log("-- bit sets");
const evens = new BitSet(70);
const primes = BitSet.of(70, 2, 3, 5, 7, 11, 13, 17, 19, 23, 29, 31, 37, 41, 43, 47, 53, 59, 61, 67);
for (let n = 0; n < 70; n += 2) {
  evens.add(n);
}
console.log("evens: " + String(evens.count()) + " members, hex " + evens.toHex());
console.log("primes: " + String(primes.count()) + " members, hex " + primes.toHex());
console.log("even primes: " + evens.intersection(primes).members().join(" "));
console.log("odd primes below 40: " + primes.difference(evens).members().filter((n) => n < 40).join(" "));
console.log("neither, from 60: " + [60, 61, 62, 63, 64, 65, 66, 67, 68, 69].filter((n) => !evens.union(primes).has(n)).join(" "));
console.log("in exactly one: " + String(evens.symmetricDifference(primes).count()));
console.log("{2} subset of primes: " + String(BitSet.of(70, 2).isSubsetOf(primes)) + ", evens subset of primes: " + String(evens.isSubsetOf(primes)));
console.log("next prime from 32: " + String(primes.next(32)) + ", from 62: " + String(primes.next(62)) + ", from 68: " + String(primes.next(68)));
primes.toggle(67).toggle(68).remove(2);
console.log("after edits: has 2 " + String(primes.has(2)) + ", has 68 " + String(primes.has(68)) + ", count " + String(primes.count()));
for (const bad of [70, -1, 2.5]) {
  try {
    primes.add(bad);
  } catch (error) {
    console.log("rejected: " + (error instanceof RangeError ? error.message : "?"));
  }
}

console.log("-- sieve in a bit set");
const limit = 200;
const composite = new BitSet(limit);
for (let p = 2; p * p < limit; p++) {
  if (!composite.has(p)) {
    for (let multiple = p * p; multiple < limit; multiple += p) {
      composite.add(multiple);
    }
  }
}
let largest = limit - 1;
while (composite.has(largest)) {
  largest--;
}
console.log("primes below 200: " + String(limit - 2 - composite.count()) + ", largest " + String(largest));

console.log("-- checksums");
for (const text of ["", "a", "abc", "The quick brown fox jumps over the lazy dog", "naïve café ☕"]) {
  console.log(
    "crc32 " + hex(crc32(text), 8) + " fnv1a " + hex(fnv1a(text), 8) + " adler32 " + hex(adler32(text), 8) +
      " bytes " + String(utf8(text).length).padStart(2) + " '" + text + "'",
  );
}
console.log("utf-8 of 'é☕': " + utf8("é☕").map((byte) => binary(byte, 8)).join(" "));
