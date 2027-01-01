const text = `It was the best of times, it was the worst of times, it was the age of wisdom,
it was the age of foolishness, it was the epoch of belief, it was the epoch of incredulity,
it was the season of Light, it was the season of Darkness, it was the spring of hope,
it was the winter of despair, we had everything before us, we had nothing before us,
we were all going direct to Heaven, we were all going direct the other way - in short,
the period was so far like the present period, that some of its noisiest authorities
insisted on its being received, for good or for evil, in the superlative degree of
comparison only.`;

const STOP_WORDS = new Set(["the", "of", "it", "was", "a", "to", "in", "we", "or", "for", "on", "its", "that", "so", "all"]);

function isWordChar(ch: string): boolean {
  return (ch >= "a" && ch <= "z") || ch === "'";
}

function splitWords(input: string): string[] {
  const words: string[] = [];
  let current = "";
  for (const ch of input.toLowerCase()) {
    if (isWordChar(ch)) {
      current += ch;
    } else if (current.length > 0) {
      words.push(current);
      current = "";
    }
  }
  if (current.length > 0) {
    words.push(current);
  }
  return words;
}

interface WordCount {
  word: string;
  count: number;
}

function countWords(words: string[]): Map<string, number> {
  const counts = new Map<string, number>();
  for (const word of words) {
    counts.set(word, (counts.get(word) ?? 0) + 1);
  }
  return counts;
}

function topWords(counts: Map<string, number>, limit: number): WordCount[] {
  const entries: WordCount[] = [];
  for (const [word, count] of counts) {
    if (!STOP_WORDS.has(word)) {
      entries.push({ word, count });
    }
  }
  entries.sort((a, b) => {
    if (a.count !== b.count) {
      return b.count - a.count;
    }
    return a.word < b.word ? -1 : a.word > b.word ? 1 : 0;
  });
  return entries.slice(0, limit);
}

const words = splitWords(text);
const counts = countWords(words);
const lines = text.split("\n");

console.log(`lines: ${lines.length}`);
console.log(`words: ${words.length}`);
console.log(`distinct words: ${counts.size}`);
console.log(`characters: ${text.length}`);

let longest = "";
let totalLength = 0;
for (const word of words) {
  totalLength += word.length;
  if (word.length > longest.length) {
    longest = word;
  }
}
console.log(`longest word: ${longest} (${longest.length})`);
console.log(`average word length: ${Math.round((totalLength / words.length) * 100) / 100}`);

console.log("");
console.log("top words (without stop words):");
for (const { word, count } of topWords(counts, 8)) {
  console.log(`  ${word.padEnd(12)} ${String(count).padStart(2)} ${"*".repeat(count)}`);
}

const byLength = new Map<number, string[]>();
for (const word of counts.keys()) {
  const group = byLength.get(word.length);
  if (group === undefined) {
    byLength.set(word.length, [word]);
  } else {
    group.push(word);
  }
}
const lengths = [...byLength.keys()].sort((a, b) => a - b);
console.log("");
console.log("distinct words by length:");
for (const length of lengths) {
  const group = byLength.get(length) ?? [];
  console.log(`  ${length}: ${group.length}`);
}

const firstLetters = new Map<string, number>();
for (const word of words) {
  const letter = word.charAt(0);
  firstLetters.set(letter, (firstLetters.get(letter) ?? 0) + 1);
}
const common = [...firstLetters.keys()].filter((letter) => (firstLetters.get(letter) ?? 0) >= 5).sort();
console.log("");
console.log(`letters starting five or more words: ${common.join(" ")}`);
