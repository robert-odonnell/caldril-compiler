import { AddAction, AssignAction, LazySegmentTree, SpanMonoid, spanOf } from "./lazy-tree.ts";
import type { Action, Span } from "./lazy-tree.ts";
import {
  ConcatMonoid, foldRange, GcdMonoid, lawFailures, MaxMonoid, MinCountMonoid, MinMonoid, PairMonoid, QueryRangeError, SumMonoid, XorMonoid,
} from "./monoid.ts";
import type { Group, Idempotent, MinCount, Monoid } from "./monoid.ts";
import { SegmentTree } from "./segment-tree.ts";
import { Fenwick, SparseTable } from "./tables.ts";

const sum = new SumMonoid();
const xor = new XorMonoid();
const min = new MinMonoid();
const max = new MaxMonoid();
const divisor = new GcdMonoid();
const concat = new ConcatMonoid();
const minCount = new MinCountMonoid();
const sumMax = new PairMonoid(sum, max);
const span = new SpanMonoid();

const sameNumber = (a: number, b: number): boolean => a === b;
const sameText = (a: string, b: string): boolean => a === b;
const samePair = (a: [number, number], b: [number, number]): boolean => a[0] === b[0] && a[1] === b[1];
const showPair = (pair: [number, number]): string => `[${pair[0]}, ${pair[1]}]`;

console.log("-- monoid laws over samples");
function laws<T>(name: string, monoid: Monoid<T>, samples: ReadonlyArray<T>, same: (a: T, b: T) => boolean): string {
  const failures = lawFailures(monoid, samples, same);
  return failures === 0 ? `${name} ok` : `${name} fails ${failures} times`;
}
const SAMPLES = [0, 1, 6, 9, 12, 20, 35];
const PAIRS: MinCount[] = [[4, 1], [4, 3], [7, 2], [1, 1], [9, 5]];
const numeric: [string, Monoid<number>][] = [["sum", sum], ["xor", xor], ["min", min], ["max", max], ["gcd", divisor]];
const minus: Monoid<number> = { identity: 0, combine: (a, b) => a - b };
const distance: Monoid<number> = { identity: 0, combine: (a, b) => Math.abs(a - b) };
console.log(numeric.map(([name, monoid]) => laws(name, monoid, SAMPLES, sameNumber)).join(", "));
console.log(
  [laws("concat", concat, ["", "a", "bc", "abc"], sameText), laws("min-count", minCount, PAIRS, samePair), laws("sum-max", sumMax, PAIRS, samePair)].join(", "),
);
console.log(`not monoids: ${laws("minus", minus, SAMPLES, sameNumber)}, ${laws("distance", distance, SAMPLES, sameNumber)}`);

console.log("-- segment trees over fixed data");
const DATA = [5, 3, 8, 6, 2, 7, 4, 1, 9, 6];
const sums = new SegmentTree(sum, DATA);
const minima = new SegmentTree(min, DATA);
const both = new SegmentTree(sumMax, DATA.map((value): [number, number] => [value, value]));
console.log(`sum 2..6 = ${sums.query(2, 6)}, sum of all = ${sums.total}, min 0..4 = ${minima.query(0, 4)}, [sum, max] 3..8 = ${showPair(both.query(3, 8))}`);
const within = (budget: number): ((total: number) => boolean) => (total) => total <= budget;
console.log(`runs with sum <= 20: from 0 until ${sums.extend(0, within(20))}, from 3 until ${sums.extend(3, within(20))}; <= 1000: until ${sums.extend(0, within(1000))}`);
console.log(`values stay >= 4 from 2 until ${minima.extend(2, (least) => least >= 4)}, from 8 until ${minima.extend(8, (least) => least >= 4)}`);
sums.set(4, 20);
sums.update(0, (old) => old * 2);
console.log(`after 2 becomes 20 and 5 doubles: sum 2..6 = ${sums.query(2, 6)}, sum of all = ${sums.total}, values ${sums.toArray().join(" ")}`);
const divisors = new SegmentTree(divisor, [12, 18, 24, 36, 60, 42]);
const before = `gcd 0..3 = ${divisors.query(0, 3)}, gcd 2..5 = ${divisors.query(2, 5)}, gcd of all = ${divisors.total}`;
divisors.set(1, 35);
console.log(`${before}; with 35 for 18: gcd of all = ${divisors.total}, gcd 2..6 = ${divisors.query(2, 6)}`);
const words = new SegmentTree(concat, ["seg", "ment", " ", "tree", "s"]);
const phrase = `"${words.query(0, 4)}", "${words.query(1, 5)}", "${words.query(2, 2)}"`;
words.set(2, "-");
console.log(`concat 0..4, 1..5, 2..2: ${phrase}; after a change "${words.total}"`);
const digits = [3, 1, 4, 1, 5, 9, 2, 6, 5, 3, 5];
const lowest = new SegmentTree(minCount, digits.map((digit): MinCount => [digit, 1]));
const counted = [lowest.query(0, 11), lowest.query(4, 11), lowest.query(8, 11)].map(showPair).join(" ");
lowest.set(6, [1, 1]);
console.log(`[min, count] over 0..11, 4..11, 8..11: ${counted}; with a third 1: ${showPair(lowest.total)}`);

console.log("-- lazy propagation over the same data");
function describe<U>(tree: LazySegmentTree<Span, U>, from: number, to: number): string {
  const found = tree.query(from, to);
  return `${from}..${to} sum ${found.sum} min ${found.min}`;
}
const raised = new LazySegmentTree(span, new AddAction(), DATA.map(spanOf));
raised.update(2, 7, 10);
console.log(`add 10 to 2..7: ${describe(raised, 0, 10)}; ${describe(raised, 2, 7)}; ${describe(raised, 0, 4)}`);
raised.update(0, 10, -3);
raised.update(7, 8, 5);
console.log(`add -3 to all, 5 to 7..8: ${describe(raised, 0, 10)}; ${describe(raised, 0, 2)}; ${describe(raised, 7, 8)}; ${raised.pushes} pushes`);
const painted = new LazySegmentTree(span, new AssignAction(), DATA.map(spanOf));
painted.update(3, 8, 0);
const first = describe(painted, 0, 10);
painted.update(5, 10, 7);
console.log(`assign 0 to 3..8: ${first}; then 7 to 5..10: ${describe(painted, 0, 10)}; ${describe(painted, 5, 10)}`);

console.log("-- Fenwick trees and sparse tables over the same data");
const running = new Fenwick(sum, DATA);
const parity = new Fenwick(xor, DATA);
const early = `first 4 sum to ${running.prefix(4)}, 2..6 to ${running.range(2, 6)}`;
running.add(4, 5);
running.set(0, 0);
console.log(`${early}; after +5 at 4 and 0 at 0: 2..6 = ${running.range(2, 6)}, first 3 = ${running.prefix(3)}, all = ${running.prefix(10)}`);
console.log(`xor of all = ${parity.prefix(10)}, xor 2..5 = ${parity.range(2, 5)}, xor 3..3 = ${parity.range(3, 3)}`);
const smallest = new SparseTable(min, DATA);
const largest = new SparseTable(max, DATA);
console.log(`sparse table of ${smallest.cells} cells: min 0..10 = ${smallest.query(0, 10)}, min 0..7 = ${smallest.query(0, 7)}, min 2..4 = ${smallest.query(2, 4)}`);
console.log(`max 1..4 = ${largest.query(1, 4)}, max 5..10 = ${largest.query(5, 10)}, max 7..8 = ${largest.query(7, 8)}`);

console.log("-- generated data: every answer against a plain scan");
type Next = (limit: number) => number;

/** A xorshift generator on 32-bit words. */
function generator(seed: number): Next {
  let state = seed >>> 0;
  return (limit) => {
    state ^= state << 13;
    state ^= state >>> 17;
    state ^= state << 5;
    state >>>= 0;
    return state % limit;
  };
}

function generate<T>(next: Next, size: number, make: (n: number) => T): T[] {
  const values: T[] = [];
  for (let i = 0; i < size; i++) values.push(make(next(1000)));
  return values;
}

/** Two positions in order, for a half-open range inside 0..size. */
function someRange(next: Next, size: number): [number, number] {
  const a = next(size + 1);
  const b = next(size + 1);
  return a <= b ? [a, b] : [b, a];
}

function checkSegmentTree<T>(name: string, monoid: Monoid<T>, same: (a: T, b: T) => boolean, make: (n: number) => T, size: number): void {
  const next = generator(size * 7919);
  const values = generate(next, size, make);
  const tree = new SegmentTree(monoid, values);
  let updates = 0;
  let queries = 0;
  let wrong = 0;
  for (let round = 0; round < 180; round++) {
    if (next(3) === 0) {
      const at = next(size);
      values[at] = make(next(1000));
      tree.set(at, values[at]);
      updates++;
    } else {
      const [from, to] = someRange(next, size);
      if (!same(tree.query(from, to), foldRange(monoid, values, from, to))) wrong++;
      queries++;
    }
  }
  if (!same(tree.total, foldRange(monoid, values, 0, size))) wrong++;
  console.log(`segment tree, ${name.padEnd(9)} n=${size}: ${updates} updates, ${queries} queries, ${wrong} wrong`);
}
const letters = "abcdefghijklmnopqrstuvwxyz";
checkSegmentTree("sum", sum, sameNumber, (n) => n - 500, 37);
checkSegmentTree("xor", xor, sameNumber, (n) => n, 64);
checkSegmentTree("min", min, sameNumber, (n) => n - 500, 50);
checkSegmentTree("max", max, sameNumber, (n) => n - 500, 33);
checkSegmentTree("gcd", divisor, sameNumber, (n) => (n + 1) * 12, 41);
checkSegmentTree("concat", concat, sameText, (n) => letters[n % 26] + letters[n % 7], 29);
checkSegmentTree("min-count", minCount, samePair, (n): MinCount => [n % 9, 1], 58);
checkSegmentTree("sum-max", sumMax, samePair, (n): [number, number] => [n - 500, n - 500], 63);

function checkExtend(size: number): void {
  const next = generator(size * 7919);
  const values = generate(next, size, (n) => n % 30);
  const tree = new SegmentTree(sum, values);
  let wrong = 0;
  for (let round = 0; round < 200; round++) {
    const from = next(size + 1);
    const budget = next(400);
    let reach = from;
    let spent = 0;
    while (reach < size && spent + values[reach] <= budget) spent += values[reach++];
    if (tree.extend(from, (total) => total <= budget) !== reach) wrong++;
  }
  console.log(`segment tree, longest run within a budget, n=${size}: 200 searches, ${wrong} wrong`);
}
checkExtend(53);

function checkLazy<U>(name: string, action: Action<Span, U>, toUpdate: (n: number) => U, model: (old: number, update: U) => number, size: number): void {
  const next = generator(size * 7919);
  const plain = generate(next, size, (n) => n - 500);
  const tree = new LazySegmentTree(span, action, plain.map(spanOf));
  let updates = 0;
  let queries = 0;
  let wrong = 0;
  for (let round = 0; round < 210; round++) {
    const [from, to] = someRange(next, size);
    if (next(2) === 0) {
      const change = toUpdate(next(101) - 50);
      for (let i = from; i < to; i++) plain[i] = model(plain[i], change);
      tree.update(from, to, change);
      updates++;
    } else {
      const expected = foldRange(span, plain.map(spanOf), from, to);
      const found = tree.query(from, to);
      if (found.sum !== expected.sum || found.min !== expected.min || found.size !== to - from) wrong++;
      queries++;
    }
  }
  console.log(`lazy tree, ${name.padEnd(12)} n=${size}: ${updates} range updates, ${queries} queries, ${wrong} wrong, ${tree.pushes} pushes`);
}
checkLazy("range add", new AddAction(), (n) => n, (old, amount) => old + amount, 61);
checkLazy("range assign", new AssignAction(), (n) => n, (old, value) => value ?? old, 48);

function checkFenwick(name: string, group: Group<number>, size: number): void {
  const next = generator(size * 7919);
  const values = generate(next, size, (n) => n);
  const tree = new Fenwick(group, values);
  let wrong = 0;
  for (let round = 0; round < 210; round++) {
    if (round % 3 === 0) {
      const at = next(size);
      values[at] = next(1000);
      tree.set(at, values[at]);
    }
    const [from, to] = someRange(next, size);
    if (tree.range(from, to) !== foldRange(group, values, from, to)) wrong++;
  }
  console.log(`Fenwick tree, ${name} n=${size}: 70 updates, 210 queries, ${wrong} wrong`);
}
checkFenwick("sum", sum, 45);
checkFenwick("xor", xor, 64);

function checkSparse(name: string, monoid: Idempotent<number>, size: number): void {
  const next = generator(size * 7919);
  const values = generate(next, size, (n) => (n + 1) * 6);
  const table = new SparseTable(monoid, values);
  let wrong = 0;
  for (let round = 0; round < 210; round++) {
    const [from, to] = someRange(next, size);
    if (table.query(from, to) !== foldRange(monoid, values, from, to)) wrong++;
  }
  console.log(`sparse table, ${name} n=${size}: ${table.cells} cells, 210 queries, ${wrong} wrong`);
}
checkSparse("min", min, 35);
checkSparse("max", max, 66);
checkSparse("gcd", divisor, 57);

console.log("-- ranges that do not fit, and empty structures");
function refuse(title: string, action: () => string): void {
  try {
    console.log(`${title}: ${action()}`);
  } catch (error) {
    if (!(error instanceof QueryRangeError)) throw error;
    console.log(`${title}: ${error.name}, ${error.message} (from ${error.from}, to ${error.to}, length ${error.length})`);
  }
}
refuse("segment tree query 6..2", () => String(sums.query(6, 2)));
refuse("segment tree set at 10", () => {
  sums.set(10, 1);
  return "stored";
});
refuse("lazy tree update 8..12", () => {
  raised.update(8, 12, 1);
  return "updated";
});
refuse("Fenwick prefix of 11", () => String(running.prefix(11)));
refuse("sparse table query 2.5..4", () => String(smallest.query(2.5, 4)));
const nothing = new SegmentTree(sum, []);
const noRows = new SparseTable(divisor, []);
refuse("empty structures", () => `sum ${nothing.total}, sum 0..0 = ${nothing.query(0, 0)}, gcd 0..0 = ${noRows.query(0, 0)}, run until ${nothing.extend(0, () => true)}`);
refuse("empty query 0..1", () => String(nothing.query(0, 1)));
