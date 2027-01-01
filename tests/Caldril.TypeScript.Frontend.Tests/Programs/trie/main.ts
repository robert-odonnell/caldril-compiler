import { Trie } from "./trie.ts";

const dictionary = new Trie();
const words = [
  "car", "card", "care", "careful", "carefully", "cart", "carton", "cat", "catalog",
  "dog", "dodge", "door", "dorm", "zebra", "café", "naïve",
];
for (const word of words) {
  dictionary.insert(word);
}
console.log(`inserted "car" again: ${dictionary.insert("car")}`);
console.log(`size: ${dictionary.size}`);

for (const query of ["car", "ca", "careless", "café", "zebra", "z"]) {
  console.log(`has "${query}": ${dictionary.has(query)}`);
}

for (const prefix of ["car", "care", "do", "ca", "x", ""]) {
  const completions = dictionary.complete(prefix, 5);
  console.log(`"${prefix}" (${dictionary.countWithPrefix(prefix)}): ${completions.join(", ")}`);
}

console.log(`remove "care": ${dictionary.remove("care")}`);
console.log(`remove "care" again: ${dictionary.remove("care")}`);
console.log(`remove "zebra": ${dictionary.remove("zebra")}`);
console.log(`after removals: size ${dictionary.size}, "care*": ${dictionary.complete("care").join(", ")}`);
console.log(`has "careful": ${dictionary.has("careful")}, has "zebra": ${dictionary.has("zebra")}`);

const family = new Trie();
for (const word of ["interstellar", "internet", "interval", "internal"]) {
  family.insert(word);
}
console.log(`common prefix: "${family.longestCommonPrefix()}"`);
family.insert("in");
console.log(`common prefix with "in": "${family.longestCommonPrefix()}"`);
