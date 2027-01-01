import {
  bubbleSort, insertionSort, selectionSort, mergeSort, quickSort, heapSort, isSorted, binarySearch, Counter,
  type Compare,
} from "./algorithms.ts";

class Random {
  constructor(private seed: number) {}
  next(): number {
    this.seed = (this.seed * 48271) % 2147483647;
    return this.seed;
  }
  below(limit: number): number {
    return this.next() % limit;
  }
}

const random = new Random(2024);
const data: number[] = [];
for (let i = 0; i < 300; i++) {
  data.push(random.below(1000));
}
const ascending: Compare<number> = (a, b) => a - b;
const reference = data.slice().sort(ascending);

const algorithms: { name: string; sort: <T>(input: readonly T[], compare: Compare<T>) => T[] }[] = [
  { name: "bubble", sort: bubbleSort },
  { name: "insertion", sort: insertionSort },
  { name: "selection", sort: selectionSort },
  { name: "merge", sort: mergeSort },
  { name: "quick", sort: quickSort },
  { name: "heap", sort: heapSort },
];

console.log(`input: ${data.length} values, first ten ${data.slice(0, 10).join(" ")}`);
for (const { name, sort } of algorithms) {
  const counter = new Counter();
  const sorted = sort(data, counter.wrap(ascending));
  const matches = sorted.every((value, i) => value === reference[i]);
  console.log(`${name.padEnd(10)} sorted=${isSorted(sorted, ascending)} matches=${matches} comparisons=${counter.comparisons}`);
}
console.log(`input unchanged: ${data[0]} ${data[1]} ${data[2]}`);

interface Card {
  suit: string;
  rank: number;
}
const suits = ["spades", "hearts", "clubs", "diamonds"];
const hand: Card[] = [];
for (let i = 0; i < 12; i++) {
  hand.push({ suit: suits[random.below(4)], rank: 1 + random.below(5) });
}
const byRank: Compare<Card> = (a, b) => a.rank - b.rank;
const show = (cards: Card[]): string => cards.map((c) => `${c.rank}${c.suit[0]}`).join(" ");
console.log(`hand:      ${show(hand)}`);
console.log(`merge:     ${show(mergeSort(hand, byRank))}`);
console.log(`insertion: ${show(insertionSort(hand, byRank))}`);
console.log(`built-in:  ${show(hand.slice().sort(byRank))}`);

const words = ["pear", "Apple", "fig", "banana", "cherry", "apple", "date"];
const caseless: Compare<string> = (a, b) => {
  const x = a.toLowerCase();
  const y = b.toLowerCase();
  return x < y ? -1 : x > y ? 1 : 0;
};
console.log(`words: ${quickSort(words, caseless).join(", ")}`);
console.log(`by length then text: ${heapSort(words, (a, b) => (a.length !== b.length ? a.length - b.length : caseless(a, b))).join(", ")}`);

const sortedWords = mergeSort(words, caseless);
for (const target of ["date", "fig", "grape", "aardvark"]) {
  const index = binarySearch(sortedWords, target, caseless);
  console.log(`search ${target}: ${index >= 0 ? "found at " + index : "insert at " + (-index - 1)}`);
}
console.log(`descending top five: ${quickSort(data, (a, b) => b - a).slice(0, 5).join(" ")}`);
console.log(`empty: [${mergeSort<number>([], ascending).join(",")}] single: [${quickSort([42], ascending).join(",")}]`);
