import { fromRoman, toRoman } from "./roman.ts";
import { ordinal, toWords } from "./words.ts";
import { bytes, fromBase, groupThousands, toBase } from "./bases.ts";

for (const n of [1, 4, 9, 14, 40, 90, 400, 1994, 2024, 3999]) {
  const roman = toRoman(n);
  console.log(`${String(n).padStart(4)} = ${roman.padEnd(12)} back to ${fromRoman(roman)}`);
}
for (const bad of ["IIII", "MCMXCIVX", "ABC"]) {
  try {
    console.log(fromRoman(bad));
  } catch (e) {
    console.log(`rejected: ${(e as Error).message}`);
  }
}
try {
  toRoman(4000);
} catch (e) {
  if (e instanceof RangeError) {
    console.log(`rejected: ${e.message}`);
  }
}

for (const n of [0, 7, 13, 21, 100, 101, 342, 1000, 1001, 90210, 1000000, 7654321, -45]) {
  console.log(`${n}: ${toWords(n)}`);
}
console.log([1, 2, 3, 4, 11, 12, 13, 21, 22, 23, 101, 111, 112].map(ordinal).join(" "));

for (const [value, base] of [[255, 16], [255, 2], [-42, 7], [1e6, 36], [0, 5]]) {
  const text = toBase(value, base);
  console.log(`${value} in base ${base} = ${text} (back: ${fromBase(text.replace("-", ""), base) * (value < 0 ? -1 : 1)})`);
}
try {
  fromBase("12z", 16);
} catch (e) {
  if (e instanceof Error) {
    console.log(`rejected: ${e.message}`);
  }
}
for (const value of [0, 999, 1000, 1234567, -9876543.21, 12345.678]) {
  console.log(`${value} -> ${groupThousands(value)} / ${groupThousands(value, " ")}`);
}
console.log([0, 1023, 1024, 1536, 1048576, 123456789, 5e12].map(bytes).join(", "));
