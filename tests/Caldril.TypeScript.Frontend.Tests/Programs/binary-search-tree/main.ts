import { BinarySearchTree } from "./tree.ts";

const numbers = new BinarySearchTree<number>((a, b) => a - b);
for (const n of [50, 30, 70, 20, 40, 60, 80, 35, 45, 65]) {
  numbers.insert(n);
}
console.log(`inserted duplicate 40: ${numbers.insert(40)}`);
console.log(`size ${numbers.size}, height ${numbers.height()}`);
console.log(`in order: ${numbers.toArray().join(" ")}`);
console.log(`levels: ${numbers.levels().map((level) => "[" + level.join(",") + "]").join(" ")}`);
console.log(`min ${numbers.min()}, max ${numbers.max()}`);
console.log(`has 65: ${numbers.has(65)}, has 66: ${numbers.has(66)}`);
console.log(`between 33 and 66: ${numbers.range(33, 66).join(" ")}`);

for (const victim of [20, 30, 50, 99]) {
  const removed = numbers.delete(victim);
  console.log(`delete ${victim}: ${removed} -> ${numbers.toArray().join(" ")} (size ${numbers.size})`);
}
console.log(`levels now: ${numbers.levels().map((level) => "[" + level.join(",") + "]").join(" ")}`);

const byLength = (a: string, b: string): number => {
  if (a.length !== b.length) {
    return a.length - b.length;
  }
  return a < b ? -1 : a > b ? 1 : 0;
};
const words = new BinarySearchTree<string>(byLength);
for (const word of "the quick brown fox jumps over the lazy dog".split(" ")) {
  words.insert(word);
}
console.log(`words by length: ${words.toArray().join(", ")}`);
console.log(`shortest "${words.min()}", longest "${words.max()}"`);

const empty = new BinarySearchTree<number>((a, b) => a - b);
console.log(`empty: size ${empty.size}, height ${empty.height()}, min ${empty.min()}`);

let seed = 7;
function nextRandom(): number {
  seed = (seed * 16807) % 2147483647;
  return seed % 1000;
}
const random = new BinarySearchTree<number>((a, b) => a - b);
let attempts = 0;
while (random.size < 200) {
  random.insert(nextRandom());
  attempts++;
}
const sorted = random.toArray();
let ordered = true;
for (let i = 1; i < sorted.length; i++) {
  if (sorted[i - 1] >= sorted[i]) {
    ordered = false;
  }
}
console.log(`random tree: ${random.size} values from ${attempts} draws, height ${random.height()}, ordered ${ordered}`);
console.log(`first five ${sorted.slice(0, 5).join(" ")}, last five ${sorted.slice(-5).join(" ")}`);
