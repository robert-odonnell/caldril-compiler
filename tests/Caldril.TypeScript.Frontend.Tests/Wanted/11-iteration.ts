//# A generator function with type parameters
function* chunks<T>(items: readonly T[], size: number): Generator<T[]> {
  for (let i = 0; i < items.length; i += size) yield items.slice(i, i + size);
}
console.log([...chunks([1, 2, 3, 4, 5], 2)].map((chunk) => chunk.join("+")).join(" "));
//= 1+2 3+4 5

//# level 3 next of a generator as a function value
function* ids(): Generator<number> {
  let id = 1;
  while (true) yield id++;
}
const source = ids();
const next = source.next;
next();
console.log(next().value, source.next().value);
//^ Expected a generator

//# Writing to the result of next()
function* prices(): Generator<number> { yield 4; }
const step = prices().next();
if (step.done !== true) {
  step.value = step.value * 10;
  console.log(step.value);
}
//= 40

//# A Generator<number> as a wider generator
function* counts(): Generator<number> { yield 1; yield 2; }
function join(cells: Generator<number | string>): string {
  const parts: string[] = [];
  for (const cell of cells) parts.push(`<${cell}>`);
  return parts.join("");
}
console.log(join(counts()));
//= <1><2>

//# A field that holds a generator or undefined
function* countdown(from: number): Generator<number> { while (from > 0) yield from--; }
class Timer {
  private run: Generator<number> | undefined;
  start(from: number): void { this.run = countdown(from); }
  tick(): string {
    if (this.run === undefined) return "idle";
    const step = this.run.next();
    if (step.done === true) { this.run = undefined; return "over"; }
    return `${step.value}`;
  }
}
const timer = new Timer();
const seen = [timer.tick()];
timer.start(2);
seen.push(timer.tick(), timer.tick(), timer.tick(), timer.tick());
console.log(seen.join(" "));
//= idle 2 1 over idle

//# const { value } = it.next() on generators
function* colors(): Generator<string, void> {
  yield "red";
  yield "blue";
}
const source = colors();
const { value, done } = source.next();
const { value: second } = source.next();
const { value: third } = source.next();
console.log(value, done, second, third);
//= red false blue undefined

//# yield inside a loop over a Map
const ages = new Map([["Ann", 41], ["Bo", 12], ["Cy", 30]]);
function* adults(): Generator<string> {
  for (const [name, age] of ages) {
    if (age >= 18) yield name;
  }
}
console.log([...adults()].join(" "));
//= Ann Cy

//# Yielding functions typed as object & function
type Handler = object & (() => string);
function* twice(handler: Handler): Generator<Handler> {
  yield handler;
  yield handler;
}
for (const handler of twice(() => "saved")) console.log(handler());
//= saved
//= saved

//# yield* over a source with optional async iterator
interface Source {
  [Symbol.iterator](): Generator<number>;
  [Symbol.asyncIterator]?(): AsyncGenerator<number>;
}
class Stored implements Source {
  [Symbol.asyncIterator]?(): AsyncGenerator<number>;
  *[Symbol.iterator](): Generator<number> { yield 1; yield 2; }
}
async function* read(source: Source): AsyncGenerator<number> {
  yield 0;
  yield* source;
}
const seen: number[] = [];
for await (const n of read(new Stored())) seen.push(n);
console.log(seen.join(" "));
//= 0 1 2

//# Yielding an unknown value in an async generator
async function* flatten(values: unknown[]): AsyncGenerator<unknown> {
  for (const value of values) yield value;
}
for await (const value of flatten([1, Promise.resolve("a")])) console.log(typeof value);
//= number
//= string

//# yield* over a sync or async source
async function* lines(source: AsyncIterable<string> | Iterable<string>): AsyncGenerator<string> {
  yield "start";
  yield* source;
}
async function* slow(): AsyncGenerator<string> { yield "c"; }
const seen: string[] = [];
for await (const line of lines(["a", "b"])) seen.push(line);
for await (const line of lines(slow())) seen.push(line);
console.log(seen.join(" "));
//= start a b start c

//# yield in for await over a host's map
/** @library demo.host
 * @version 1
 * @grants model
 * @namespace Demo */
export type Ages = ReadonlyMap<string, number>;
async function* adults(ages: Ages): AsyncGenerator<string> {
  for await (const [name, age] of ages) {
    if (age >= 18) yield name;
  }
}
console.log(typeof adults);
//^ library demo.host is not registered

//# for await with an optional async iterator
interface Source {
  [Symbol.iterator](): Generator<number>;
  [Symbol.asyncIterator]?(): AsyncGenerator<number>;
}
class Stored implements Source {
  [Symbol.asyncIterator]?(): AsyncGenerator<number>; *[Symbol.iterator](): Generator<number> { yield 1; yield 2; } }
class Live extends Stored { async *[Symbol.asyncIterator](): AsyncGenerator<number> { yield 10; } }
async function sum(source: Source): Promise<number> {
  let total = 0;
  for await (const n of source) total += n;
  return total;
}
console.log(await sum(new Stored()), await sum(new Live()));
//= 3 10

//# for await over unknown items
const jobs: unknown[] = [1, Promise.resolve("a"), Promise.resolve(true)];
const kinds: string[] = [];
for await (const result of jobs) kinds.push(typeof result);
console.log(kinds.join(" "));
//= number string boolean

//# An iterator whose return needs its argument
class Steps {
  private n = 0;
  next(): IteratorResult<number, string> { return this.n < 3 ? { done: false, value: ++this.n } : { done: true, value: "end" }; }
  return(value: string): IteratorResult<number, string> { this.n = 3; return { done: true, value: `closed ${value}` }; }
  throw(error: Error): IteratorResult<number, string> { return { done: true, value: error.message }; }
  [Symbol.iterator](): this { return this; }
}
function* outer(): Generator<number, string> { return yield* new Steps(); }
const run = outer();
console.log(run.next().value, run.return("early").value);
//! Closing an iterator whose return method requires a value is not in Caldril at level 4. An early exit calls return() without an argument. Accept undefined, make the parameter optional or leave it out.

//# An iterator's return called with ?.
function first(items: Iterable<string>): string {
  const cursor: Iterator<string> = items[Symbol.iterator]();
  const step = cursor.next();
  cursor.return?.(undefined);
  return step.done === true ? "none" : step.value;
}
const state = { closed: false };
function* words(): Generator<string> { try { yield "a"; yield "b"; } finally { state.closed = true; } }
console.log(first(words()), state.closed, first([]));
//= a true none

//# Iterating items that are numbers or Maps
class Tree {
  *[Symbol.iterator](): Generator<number | Map<string, number>> {
    yield 1;
    yield new Map([["a", 2], ["b", 3]]);
  }
}
let total = 0;
for (const node of new Tree()) total += typeof node === "number" ? node : node.size * 10;
console.log(total);
//= 21

//# An array of several classes as an Iterable
interface Shape { area(): number }
class Square { constructor(private side: number) {} area(): number { return this.side ** 2; } }
class Bar { constructor(private length: number) {} area(): number { return this.length; } }
function total(shapes: Iterable<Shape>): number {
  let sum = 0;
  for (const shape of shapes) sum += shape.area();
  return sum;
}
const shapes: (Square | Bar)[] = [new Square(3), new Bar(2)];
console.log(total(shapes));
//= 11

//# A library's generic function over Iterable<T>
import { last, count } from "Lib/lib.ts";
console.log(last([1, 2, 3]), last(new Set(["a", "b"])), count(new Map([[1, 2]])));
//@ Lib/lib.ts
export function last<T>(items: Iterable<T>): T | undefined {
  let found: T | undefined;
  for (const item of items) found = item;
  return found;
}
export function count<T>(items: Iterable<T>): number {
  let n = 0;
  for (const _ of items) n++;
  return n;
}
//= 3 b 1

//# A loop over Iterable<string> or Iterable<number>
function join(cells: Iterable<string> | Iterable<number>): string {
  const parts: string[] = [];
  for (const cell of cells) parts.push(`<${cell}>`);
  return parts.join("");
}
console.log(join(["a", "b"]), join(new Set([1, 2])));
//= <a><b> <1><2>

//# for...of over items ?? []
function count(items?: Iterable<string>): number {
  let total = 0;
  for (const item of items ?? []) total += item.length;
  return total;
}
console.log(count(new Set(["ab", "c"])), count());
//= 3 0

//# A validator that returns the list it checked
function nonNegative<T extends Iterable<number>>(items: T): T {
  for (const item of items) if (item < 0) throw new RangeError("negative");
  return items;
}
console.log(nonNegative([1, 2]).length, nonNegative(new Set([3])).has(3));
//= 2 true

//# A parameter of type string[] or Set<string>
function has(names: string[] | Set<string>, name: string): boolean {
  return Array.isArray(names) ? names.includes(name) : names.has(name);
}
console.log(has(["a", "b"], "b"), has(new Set(["a"]), "b"));
//= true false

//# yield* over the bytes of a message
function* packet(body: Uint8Array): Generator<number> {
  yield 2;
  yield body.length;
  yield* body;
  yield 3;
}
console.log([...packet(new Uint8Array([7, 8]))].join(" "));
//= 2 2 7 8 3

//# A parser that keeps its token iterator
class Parser {
  private tokens: ArrayIterator<string> | undefined;
  start(text: string): void { this.tokens = text.split(" ").values(); }
  next(): string { return this.tokens?.next().value ?? "end"; }
}
const parser = new Parser();
const seen = [parser.next()];
parser.start("a +");
seen.push(parser.next(), parser.next(), parser.next());
console.log(seen.join(" "));
//= end a + end

//# values() of an array as an Iterator<T>
function pair(tokens: Iterator<string>): string {
  const left = tokens.next();
  const right = tokens.next();
  return left.done === true || right.done === true ? "incomplete" : `${left.value}=${right.value}`;
}
console.log(pair(["a", "1"].values()), pair(new Set(["b"]).values()));
//= a=1 incomplete

//# Keeping the iterator of a host's map
/** @library demo.host
 * @version 1
 * @grants model
 * @namespace Demo */
export type Ages = ReadonlyMap<string, number>;
function first(ages: Ages): string {
  const names = ages.keys();
  const step = names.next();
  return step.done === true ? "none" : step.value;
}
console.log(typeof first);
//^ library demo.host is not registered

//# level 3 The result of next() as IteratorResult<T>
class Lines {
  private cursor: ArrayIterator<string>;
  count = 0;
  constructor(text: string) { this.cursor = text.split("\n").values(); }
  next(): IteratorResult<string> { this.count++; return this.cursor.next(); }
}
const lines = new Lines("a\nb");
const step = lines.next();
console.log(step.done === true ? "end" : step.value, lines.count);
//= a 1

//# Symbol.iterator of an array read, not called
const names = ["a", "b"];
const start = names[Symbol.iterator];
console.log(typeof start, [...names].length);
//= function 2
