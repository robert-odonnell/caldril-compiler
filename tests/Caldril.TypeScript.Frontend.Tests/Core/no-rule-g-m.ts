//# alone generator contract, a value or a promise of it is awaited
class Part { constructor(readonly name: string) {} }
const later = async (name: string): Promise<Part> => { await Promise.resolve(); return new Part(name); };
let made = 0;
const make = (name: string, wait: boolean): Part | Promise<Part> => { made++; return wait ? later(name) : new Part(name); };
console.log((await Promise.resolve(make("now", false))).name, (await Promise.resolve(make("later", true))).name);
console.log((await make("now", false)).name, (await make("later", true)).name, made);
const given: number | Promise<number> = [4, Promise.resolve(5)][1]!;
console.log(await Promise.resolve(given), Promise.resolve(given) === given);
const fail = (): number | Promise<number> => Promise.reject<number>(new Error("no"));
try { await Promise.resolve(fail()); } catch (error) { console.log(error instanceof Error ? error.message : "?"); }
try { await fail(); } catch (error) { console.log(error instanceof Error ? error.message : "?"); }
let order = "";
const turn = async () => { const value: number | Promise<number> = [1, Promise.resolve(2)][0]!; await value; order += "then its turn"; };
const turned = turn();
order += "plain, ";
await turned;
console.log(order);
//= now later
//= now later 4
//= 5 true
//= no
//= no
//= plain, then its turn

//# generic array method, an importer stamps the librarys private array helpers
import { contains } from "Search/search.ts";
class Box { n = 2; }
const one = new Box();
console.log(contains<number>(1, NaN, NaN), contains<string>("ab", "cd", "a" + "b"));
console.log(contains<Box>(one, new Box(), one), contains<Box>(one, one, new Box()));
//@ Search/search.ts
export function contains<T>(first: T, second: T, key: T): boolean {
  const values: T[] = [first, second];
  return values.slice().includes(key);
}
//= true true
//= true false

//# level 3 generic array method, copies mutation and visits on open elements
function pipeline<T, U>(xs: readonly T[], keep: (x: T) => boolean, map: (x: T) => U): U[] {
  return Array.from(xs).filter(keep).map(map);
}
function visit<T>(xs: readonly T[], first: T, last: T): T[] {
  const copy = [...xs].reverse();
  const removed = copy.splice(1, 1, first);
  copy.fill(last, 0, 1);
  copy.unshift(removed.shift()!);
  const pairs = copy.flatMap(x => [x, x]);
  const chunks: T[][] = [pairs.slice(1, 3), copy.slice(-1)];
  const all: T[] = chunks.flat();
  return all.concat(copy);
}
function ranks<T>(xs: readonly T[], rank: (x: T) => number): void {
  const keep = (x: T) => rank(x) > 0;
  const seen: number[] = [];
  xs.forEach(x => seen.push(rank(x)));
  console.log(xs.some(keep), xs.every(keep), xs.findIndex(keep), seen.join(","));
  console.log(rank(xs.find(keep) ?? xs[0]), rank(xs.findLast(keep) ?? xs[0]), rank(xs.at(-1) ?? xs[0]));
  console.log(xs.find(x => false) === undefined, xs.findLast(x => false) === undefined);
  console.log(xs.reduce((total, x) => total + rank(x), 0), rank(xs.reduce((a, b) => a)));
  console.log(Array.from(xs, rank).join(","));
  console.log(pipeline(visit(xs, xs[0], xs[2]), keep, rank).join(","));
}
class Box { n: number; constructor(n: number) { this.n = n; } }
ranks<number>([0,1,2], n => n);
ranks<string>(["","a","bb"], s => s.length);
ranks<Box>([new Box(0),new Box(1),new Box(2)], b => b.n);
ranks<string | number>(["",1,2], x => typeof x === "number" ? x : x.length);
//= true false 1 0,1,2
//= 1 2 2
//= true true
//= 3 0
//= 0,1,2
//= 1,2,1,2
//= true false 1 0,1,2
//= 1 2 2
//= true true
//= 3 0
//= 0,1,2
//= 1,2,1,2
//= true false 1 0,1,2
//= 1 2 2
//= true true
//= 3 0
//= 0,1,2
//= 1,2,1,2
//= true false 1 0,1,2
//= 1 2 2
//= true true
//= 3 0
//= 0,1,2
//= 1,2,1,2

//# generic array method, flattening uses an array constraint
function rows<T extends readonly number[]>(xs: readonly T[]): number[] {
  return [...xs.flat(), ...xs.flatMap(row => row)];
}
function scores<T extends number>(xs: T[], score: (x: number) => string): string[] {
  return xs.map(score);
}
console.log(rows([[1,2],[],[3]]).join(","));
console.log(scores([7,8], n => "#" + n).join(","));
//= 1,2,3,1,2,3
//= #7,#8

//# level 3 generic array method, heap uses generic array storage
class Heap<T> {
  data: T[] = [];
  rank: (x: T) => number;
  constructor(rank: (x: T) => number) { this.rank = rank; }
  add(x: T): void {
    let i = this.data.push(x) - 1;
    while (i > 0) {
      const parent = Math.floor((i - 1) / 2);
      if (this.rank(this.data[parent]) <= this.rank(x)) break;
      this.data[i] = this.data[parent]; i = parent;
    }
    this.data[i] = x;
  }
  take(): T {
    const top = this.data[0];
    const last = this.data.pop()!;
    if (this.data.length === 0) return top;
    let i = 0;
    while (2 * i + 1 < this.data.length) {
      let j = 2 * i + 1;
      if (j + 1 < this.data.length && this.rank(this.data[j+1]) < this.rank(this.data[j])) j++;
      if (this.rank(last) <= this.rank(this.data[j])) break;
      this.data[i] = this.data[j]; i = j;
    }
    this.data[i] = last;
    return top;
  }
}
function drain<T>(xs: T[], rank: (x: T) => number): void {
  const heap = new Heap<T>(rank);
  for (const x of xs) heap.add(x);
  const out: number[] = [];
  while (heap.data.length > 0) out.push(rank(heap.take()));
  console.log(out.join(","));
}
class Box { n: number; constructor(n: number) { this.n = n; } }
drain<number>([3, 1, 4, 2], x => x);
drain<string>(["aaa", "a", "aaaa", "aa"], x => x.length);
drain<Box>([new Box(3), new Box(1), new Box(4), new Box(2)], x => x.n);
drain<string | number>(["aaa", 1, 4, "aa"], x => typeof x === "number" ? x : x.length);
//= 1,2,3,4
//= 1,2,3,4
//= 1,2,3,4
//= 1,2,3,4

//# generic array method, join at primitive and absent arguments
function show<T extends number | undefined>(x: T[]): string { return x.join('|'); } console.log(show([1, undefined]));
//= 1|

//# generic array method, join checks forwarded primitive instantiations
function speak<T>(xs: T[]): string { return xs.join(":"); }
function forward<U>(a: U, b: U): string { return speak([a,b]); }
console.log(forward(2,3) + " " + forward("a","b") + " " + forward(true,false));
//= 2:3 a:b true:false

//# level 3 generic array method, map converts callback parameters and results in the template
class Source<T> {
  xs: T[];
  constructor(xs: T[]) { this.xs = xs; }
  present(): boolean[] {
    const f = (x: T | undefined): boolean => x !== undefined;
    return this.xs.map(f);
  }
  maybe(): T { return this.xs.map<T | undefined>(x => x)[1] ?? this.xs[0]; }
}
const n = new Source<number>([1,2]);
const s = new Source<string>(["a","bb"]);
console.log("n", n.present().join(","), n.maybe());
console.log("s", s.present().join(","), s.maybe());
//= n true,true 2
//= s true,true bb

//# generic array method, primitive constraints and union elements use their own text
function join<T extends string | number | boolean>(xs: readonly T[]): string {
  return xs.flat().join("/");
}
function sorted<T extends string>(xs: T[]): string { return xs.sort(undefined).join("|"); }
function optional<T extends string>(xs: T[], cmp?: (a: T, b: T) => number): string {
  return xs.sort(cmp).join("|");
}
console.log("sorted", optional<string>(["a","bbb"]), optional<string>(["a","bbb"], (a,b) => b.length-a.length));
const mixed: (string | number | boolean)[] = ["x", 21, false, "😀", true];
console.log(mixed.join(" ")); console.log(join(mixed)); console.log(join<number>([1,2]));
console.log(sorted<string>(["2", "1", "11"]));
//= sorted a|bbb bbb|a
//= x 21 false 😀 true
//= x/21/false/😀/true
//= 1/2
//= 1|11|2

//# generic array method, searches and dedupe use the instantiated elements equality
function dedupe<T>(xs: readonly T[]): T[] {
  const result: T[] = [];
  for (const x of xs) { if (!result.includes(x)) result.push(x); }
  return result;
}
function search<T>(xs: readonly T[], x: T): void {
  console.log(xs.indexOf(x), xs.lastIndexOf(x), xs.includes(x), dedupe(xs).length);
}
search<number>([NaN, -0, 0, NaN], NaN);
search<number>([-0, 0], 0);
search<string>(["aa", "a".repeat(2), "x"], "aa");
class Box { n = 1; }
const box = new Box();
search<Box>([box, new Box(), box], box);
search<boolean | string | number>([1, "1", true, 1, NaN, NaN], 1);
search<number | string>([NaN, "NaN", NaN], NaN);
search<number | undefined>([undefined, 1, undefined], undefined);
const counts = [1, 2, 1];
console.log(counts.lastIndexOf(1, -2), counts.lastIndexOf(1, -4), counts.lastIndexOf(1, undefined));
//= -1 -1 true 2
//= 0 1 true 1
//= 0 1 true 2
//= 0 2 true 2
//= 0 3 true 4
//= -1 -1 true 2
//= 0 2 true 2
//= 0 -1 0

//# level 3 generic array method, stack and sorted list keep their element and callback types
class Stack<T> {
  private values: T[] = [];
  push(x: T): void { this.values.push(x); }
  pop(): T { return this.values.pop()!; }
}
class SortedList<T> {
  values: T[] = [];
  add(x: T, cmp: (a: T, b: T) => number): void {
    this.values.unshift(x);
    this.values.sort(cmp);
  }
  project<U>(f: (x: T) => U): U[] { return this.values.map(f); }
}
class Box { n: number; constructor(n: number) { this.n = n; } }
function exercise<T>(x: T, y: T, rank: (t: T) => number): void {
  const stack = new Stack<T>(); stack.push(y); stack.push(x);
  const list = new SortedList<T>();
  list.add(stack.pop(), (a, b) => rank(a) - rank(b));
  list.add(stack.pop(), (a, b) => rank(a) - rank(b));
  console.log(list.project(rank).join(","));
}
exercise<number>(2, 1, n => n);
exercise<string>("aa", "b", s => s.length);
exercise<Box>(new Box(2), new Box(1), b => b.n);
exercise<string | number>(2, "b", x => typeof x === "number" ? x : x.length);
//= 1,2
//= 1,2
//= 1,2
//= 1,2

//# generic bases lowering, the leaf over a node that was refused now runs
class Node<T> { value: T; constructor(value: T) { this.value = value; } } class Leaf<T> extends Node<T> { constructor(value: T) { super(value); } } console.log(new Leaf<number>(1).value);
//= 1

//# generic carrier, a fixed interface slot uses the receiver witness in a generic result
type Box<T> = { readonly value: T };
function box<T>(value: T): Box<T> { return { value }; }
function open<T, U>(b: Box<T>, f: (v: T) => U): U { return f(b.value); }interface Items<T> { items():Box<(T|undefined)[]>; }
class Stored<T> implements Items<T> {
  item:T;
  constructor(item:T) { this.item=item; }
  items():Box<(T|undefined)[]> { return box<(T|undefined)[]>([this.item]); }
}
const view:Items<string> = new Stored("x");
console.log(view.items().value[0]);
//= x

//# generic carrier, a narrowed type parameter is the value that went in
interface Named { readonly name: string }
class Cat implements Named { constructor(readonly name: string) {} }
function orElse<T>(value: T | undefined, other: T): T { return value !== undefined ? value : other; }
const cat: Named = new Cat("Tom");
const list = [1, 2];
const f = (x: number) => x + 1;
console.log(orElse<number>(3.5, 0), orElse<string>("s", ""), orElse<boolean>(true, false));
console.log(orElse<number | string>(7, "x"), orElse<number | string>("y", 0), orElse<unknown>(4, 0) === 4);
console.log(orElse<Named>(cat, new Cat("Kit")) === cat, orElse<unknown>(cat, 0) === cat);
console.log(orElse<number[]>(list, []) === list, orElse<(x: number) => number>(f, f)(1));
console.log(orElse<string | null>(undefined, "none"));
//= 3.5 s true
//= 7 y true
//= true true
//= true 2
//= none

//# generic carrier, aliased nested tuple forwards its witness without tuple syntax at the call
interface Matching<L,R> { readonly pairs:[L,R][]; }
function make<L,R>(a:L,b:R):Matching<L,R> {
  const pairs:[L,R][] = [];
  pairs.push([a,b]);
  return {pairs};
}
function forward<L,R>(a:L,b:R) { return make(a,b); }
const m = forward("left","right");
console.log(m.pairs.map(([l,r]) => l + ":" + r).join(","));
//= left:right

//# generic carrier, compound survives instantiation
type Box<T> = { readonly value: T };
function box<T>(value: T): Box<T> { return { value }; }
function open<T, U>(b: Box<T>, f: (v: T) => U): U { return f(b.value); }
function make<A,B>(a:A,b:B):Box<Map<A, B>> { return box<Map<A, B>>(new Map<A,B>().set(a,b)); }
open(make<number,number>(1,2), v => { console.log(String(v.get(1))); return 0; });
//= 2

//# generic carrier, compound survives instantiation
type Box<T> = { readonly value: T };
function box<T>(value: T): Box<T> { return { value }; }
function open<T, U>(b: Box<T>, f: (v: T) => U): U { return f(b.value); }
class Holder<A,B> {
  readonly value: Box<Box<[A,B]>>;
  constructor(a:A,b:B) { this.value = box(box<[A,B]>([a,b])); }
}
const v = new Holder<number,number>(1,2).value;
console.log(String(v.value.value[0] + v.value.value[1]));
//= 3

//# generic carrier, constructor checks a box written through its argument
type Box<T> = { readonly value: T };
function box<T>(value: T): Box<T> { return { value }; }
function open<T, U>(b: Box<T>, f: (v: T) => U): U { return f(b.value); }
class Store<A,B> {
  constructor(a:A,b:B,out:{item:Box<[A,B]>}) { out.item={value:[a,b]}; }
}
const out:{item:Box<[number,number]>} = {item:{value:[0,0]}};class Child<A,B> extends Store<A,B> {} new Child(1,2,out);console.log(open(out.item, ([a,b]) => a+b));
//= 3

//# generic carrier, direct field keeps its element carrier at a later literal
type Box<T> = { readonly value: T };
function box<T>(value: T): Box<T> { return { value }; }
function open<T, U>(b: Box<T>, f: (v: T) => U): U { return f(b.value); }
class Pair<A,B> {
  readonly value:[A,B];
  constructor(a:A,b:B) { this.value=[a,b]; }
}
const p = new Pair(1,2);
const b:Box<[number,number]> = {value:p.value};
console.log(open(b, ([a,b]) => a+b));
//= 3

//# generic carrier, direct tuple uses the same array in a specialized slot
function tuple<A, B>(a: A, b: B): [A, B] { return [a, b]; }
function first<T>(xs: [T, T]): T { return xs[0]; }
function change(xs: [number, number]): void { xs[1] = 9; }
const t = tuple(1, 2);
console.log(String(t[0] + t[1]) + " " + String(first(tuple(3, 4))));
change(t);
console.log(t[1]);
//= 3 3
//= 9

//# generic carrier, explicit absence and implicit open absence keep different tuple slots
type Box<T> = { readonly value: T };
function box<T>(value: T): Box<T> { return { value }; }
function open<T, U>(b: Box<T>, f: (v: T) => U): U { return f(b.value); }
function both<A,B>(a:A,b:B): {plain:Box<[A,B]>; absent:Box<[A | undefined,B]>} {
  return {plain:box<[A,B]>([a,b]), absent:box<[A | undefined,B]>([undefined,b])};
}
const r = both(1,2);
console.log(open(r.plain, ([a,b])=>a+b));
console.log(open(r.absent, ([a,b])=>(a ?? 5)+b));
//= 3
//= 7

//# generic carrier, extending a generic class instantiates its inherited field contract
type Box<T> = { readonly value: T };
function box<T>(value: T): Box<T> { return { value }; }
function open<T, U>(b: Box<T>, f: (v: T) => U): U { return f(b.value); }
class Base<T> {
  readonly field:Box<(T|undefined)[]>;
  constructor(v:T) { this.field=box<(T|undefined)[]>([v]); }
}
class Strings extends Base<string> { constructor() { super("x"); } }
console.log(new Strings().field.value[0]);
//= x

//# generic carrier, fixed inherited structural method checks the original container
type Box<T> = { readonly value: T };
function box<T>(value: T): Box<T> { return { value }; }
function open<T, U>(b: Box<T>, f: (v: T) => U): U { return f(b.value); }
interface Factory { make(v:string):Box<(string|undefined)[]>; }
class Base<T> { make(v:T):Box<(T|undefined)[]> { return box<(T|undefined)[]>([v]); } }
class Strings extends Base<string> {}
function read(f:Factory) { console.log(f.make("x").value[0]); }
read(new Strings());
//= x

//# generic carrier, fixed inherited structural method uses its instantiated virtual slot
interface Reader { read(s:string):string; }
class Base<T> { read(s:T):T { return s; } }
class Strings extends Base<string> {}
class Upper extends Strings { override read(s:string):string { return "upper " + s; } }
function read(r:Reader) { console.log(r.read("x")); }
read(new Strings());
read(new Upper());
//= x
//= upper x

//# generic carrier, nested nullable argument uses the instantiated carrier
type Box<T> = { readonly value: T };
function box<T>(value: T): Box<T> { return { value }; }
function open<T, U>(b: Box<T>, f: (v: T) => U): U { return f(b.value); }
class Cell<T> { value:T; constructor(v:T){this.value=v;} }
function make<T>(v:T): Box<(x:T) => T | undefined> { return box<(x:T) => T | undefined>((x:T) => x); }
const nested = make<string>("x");
console.log(nested === nested);
//= true

//# generic carrier, nested nullable argument uses the instantiated carrier
type Box<T> = { readonly value: T };
function box<T>(value: T): Box<T> { return { value }; }
function open<T, U>(b: Box<T>, f: (v: T) => U): U { return f(b.value); }
class Cell<T> { value:T; constructor(v:T){this.value=v;} }
function make<T>(v:T): Box<Set<T | undefined>> { return box<Set<T | undefined>>(new Set<T | undefined>().add(v)); }
const nested = make<string>("x");
console.log(nested === nested);
//= true

//# level 3 generic carrier, overload renames the implementation tuple binders
type Box<T> = { readonly value: T };
function box<T>(value: T): Box<T> { return { value }; }
function open<T, U>(b: Box<T>, f: (v: T) => U): U { return f(b.value); }
function pair<X,Y>(a:X,b:Y):Box<[X,Y]>;
function pair<A,B>(a:A,b:B):Box<[A,B]> { return box<[A,B]>([a,b]); }
console.log(open(pair(1,2), ([a,b]) => a+b));
//= 3

//# level 3 generic carrier, overload renames the implementation tuple binders
type Box<T> = { readonly value: T };
function box<T>(value: T): Box<T> { return { value }; }
function open<T, U>(b: Box<T>, f: (v: T) => U): U { return f(b.value); }
class Factory {
  pair<X,Y>(a:X,b:Y):Box<[X,Y]>;
  pair<A,B>(a:A,b:B):Box<[A,B]> { return box<[A,B]>([a,b]); }
}
console.log(open(new Factory().pair(1,2), ([a,b]) => a+b));
//= 3

//# generic carrier, stored method uses the witness captured with its receiver
type Box<T> = { readonly value: T };
function box<T>(value: T): Box<T> { return { value }; }
function open<T, U>(b: Box<T>, f: (v: T) => U): U { return f(b.value); }
interface Factory { make<U>(v:string): Box<(string|undefined)[]>; }
class Base<T> { make<U>(v:T): Box<(T|undefined)[]> { return box<(T|undefined)[]>([v]); } }
class Strings extends Base<string> {}
function read(f:Factory) { console.log(f.make<number>("x").value[0]); }
read(new Strings());
//= x

//# generic carrier, tuple built inside generic box opens at its instantiated carrier
type Box<T> = { readonly value: T };
function box<T>(value: T): Box<T> { return { value }; }
function open<T, U>(b: Box<T>, f: (v: T) => U): U { return f(b.value); }
function pairBox<A, B>(a: A, b: B): Box<[A, B]> { return box<[A, B]>([a, b]); }
console.log(open(pairBox(1, 2), ([a, b]) => String(a + b)));
console.log(open(pairBox(1, "two"), ([a, b]) => String(a) + b));
const p: [number, number] = [1, 2];
console.log(open(box(p), ([a, b]) => String(a + b)));
//= 3
//= 1two
//= 3

//# level 3 generic corpus gap, class fields and aliased results select the literal key before erasure
type Events = { count: number; title: string };
type Batch<E, P extends keyof E> = { values: E[P][] };
class Buffer<E, K extends keyof E> {
  values: E[K][] = [];
  add(v: E[K]): void { this.values.push(v); }
}
function asBatch<E, K extends keyof E>(b: Buffer<E,K>): Batch<E,K> {
  return { values: b.values };
}
const counts = new Buffer<Events, "count">();
counts.add(17);
console.log(asBatch(counts).values[0] + 2);
const titles = new Buffer<Events, "title">();
titles.add("abc");
console.log(asBatch(titles).values[0].length);
//= 19
//= 3

//# level 3 generic corpus gap, forwarded and overloaded calls pass the selected member
type Events = { count: number; title: string };
function empty<E,K extends keyof E>(k: K): E[K][] { return []; }
function forward<E,K extends keyof E>(k: K): number { return empty<E,K>(k).length; }
function wrap<E,K extends keyof E>(k: K, v: E[K]): E[K][];
function wrap<T,P extends keyof T>(k: P, v: T[P]): T[P][] { return [v]; }
console.log(forward<Events,"count">("count"), wrap<Events,"title">("title", "caldril")[0].length);
//= 0 7

//# level 3 generic corpus gap, indexed payloads keep their member type at each call
type Events = { count: number; label: string };
function record<E, K extends keyof E>(key: K, value: E[K]): { payloads: E[K][] } {
  const payloads: E[K][] = [value];
  return { payloads };
}
class Bus<E> {
  on<K extends keyof E>(key: K, value: E[K], listener: (x: E[K]) => void): void {
    const log = record<E,K>(key, value);
    listener(log.payloads[0]);
  }
}
const bus = new Bus<Events>();
bus.on("count", 7, n => console.log(n + 2));
bus.on("label", "caldril", s => console.log(s.length));
const r = record<Events, "count">("count", 5);
r.payloads.push(3);
console.log(r.payloads.join(","));
//= 9
//= 7
//= 5,3

//# level 3 generic corpus gap, program template takes and returns an imported instantiation
import { List } from "Lists/list.ts";
function append<T>(xs: List<T>, value: T): List<T> { xs.add(value); return xs; }
console.log(append(new List<number>(), 3).get(0));
console.log(append(new List<string>(), "text").get(0));
//@ Lists/list.ts
export class List<T> {
    private readonly items: T[] = [];
    add(value: T): void { this.items.push(value); }
    get(index: number): T { return this.items[index]; }
}
//= 3
//= text

//# level 3 generic corpus gap, result elements are constructed at the destination type
interface Slot { value: number | null }
const xs = [1, 2];
const slots: Slot[] = xs.map(x => ({ value: null }));
slots[1].value = 7;
function rows(): number[][] { return xs.map(() => []); }
function fill(rs: number[][]): number { rs[0].push(9); return rs[0][0]; }
console.log(slots[1].value, fill(rows()), fill(xs.map(() => [])));
//= 7 9 9

//# level 3 generic corpus gap, selection preserves unions and optional members
type Events = { kind: "count"; item: number } | { kind: "title"; item: string };
type Details = { count: number; title: string; extra?: boolean };
function packet<E,K extends keyof E>(k: K, v: E[K]): E[K][] { return [v]; }
const count = packet<Events, "item">("item", 17);
const label = packet<Details, "count" | "title">("title", "caldril");
const maybe = packet<Details, "extra">("extra", undefined);
console.log(count[0]);
console.log(label[0]);
console.log(maybe[0] === undefined);
//= 17
//= caldril
//= true

//# level 3 generic corpus gap, stored keys use each closed class argument
interface Registration<P> { readonly listener: (p:P)=>void; }
type KeysOf<T> = keyof T;
class Counts<E extends Record<string, unknown>> {
  counts = new Map<KeysOf<E>, number>();
  registrations = new Map<keyof E, Registration<never>[]>();
  add<K extends keyof E>(k: K): number {
    const n = (this.counts.get(k) ?? 0) + 1;
    this.counts.set(k, n);
    this.registrations.set(k, [{listener: () => {}}]);
    return this.registrations.get(k)!.length === 1 ? n : 0;
  }
  on<K extends keyof E>(key:K, value:E[K], listener:(p:E[K])=>void):void {
    this.counts.set(key, 0); listener(value);
  }
}
function make<T extends Record<string, unknown>>() { return new Counts<T>(); }
function fixed<T extends {tick:number}>() { return make<T>(); }
const a = fixed<{tick: number; "room-empty": string}>();
const b = new Counts<{"other: event": boolean}>();
console.log(a.add("tick"), b.add("other: event"), a.add("tick"), a.add("room-empty"));
a.on("tick", 42, n => console.log(n + 1));
//= 1 1 2 1
//= 43

//# generic function value, a block declaration keeps one identity and its enclosing instantiation
function make<T>(prefix:T) {
  const cell = prefix;
  return recur;
  function recur<U>(value:U, n:number):U {
    if (n > 0) return recur(value, n-1);
    console.log(cell === prefix);
    return value;
  }
}
const f = make(1);
const alias = f;
console.log(alias === f);
console.log(f === make(1));
console.log(f("end", 3));
//= true
//= false
//= true
//= end

//# generic function value, a generic map is passed as a callback
type Mapper = <A,B>(xs: A[], f: (x:A) => B) => B[];
function apply(f: Mapper): string { return f([1,2], x => "#" + x).join(","); }
const map = <T,U>(xs:T[], f:(x:T) => U): U[] => xs.map(f);
console.log(apply(map));
//= #1,#2

//# generic function value, a stored function calls another projects constrained one
import { P, Q, readP, readQ } from "Store/store.ts";
const p = <A extends P>(a: A): number => readP(a);
const q = <A extends Q>(a: A): number => readQ(a);
const r = readP;
console.log(p(new P()), q(new Q()), r(new P()));
//@ Store/store.ts
export class P { p = 1; }
export class Q { q = 2; }
export function readP<A extends P>(a: A): number { return a.p; }
export function readQ<A extends Q>(a: A): number { return a.q; }
//= 1 2 1

//# generic function value, a table keeps its generic sorts and their identity
type Compare<T> = (a: T, b: T) => number;
interface Algorithm { sort: <T>(xs: readonly T[], cmp: Compare<T>) => T[]; }
function sorted<T>(xs: readonly T[], cmp: Compare<T>): T[] { return xs.slice().sort(cmp); }
const table: Algorithm[] = [{sort: sorted}, {sort: sorted}];
console.log(table[0].sort === table[1].sort);
console.log(table[0].sort([3, 1, 2], (a,b) => a-b).join(","));
console.log(table[1].sort(["z","a"], (a,b) => a < b ? -1 : 1).join(","));
//= true
//= 1,2,3
//= a,z

//# generic function value, an arrow keeps its cells through variance
function make() {
  let n = 0;
  return <T>(x:T):T => { n++; console.log(n); return x; };
}
const f = make();
const wide: <U>(x:U, extra:number) => void = f;
console.log(f === wide);
wide("hi", 42);
console.log(f(7));
console.log(make() === f);
//= true
//= 1
//= 2
//= 7
//= false

//# generic function value, an arrow keeps outer type arguments and lexical this
class Label {
  name: string = "label";
  make<T>(value: T) {
    return <U>(f: (x:T) => U): U => { console.log(this.name); return f(value); };
  }
}
const render = new Label().make(7);
console.log(render(x => x + 5));
console.log(render(x => "#" + x));
//= label
//= 12
//= label
//= #7

//# generic function value, an importer and its provider use the same declaration
import { identity, isIdentity, call } from "Funcs/funcs.ts";
import * as api from "Funcs/funcs.ts";
class PrivateItem { n:number = 7; }
const stored = identity;
console.log(isIdentity(stored) && stored === api.identity);
const item = new PrivateItem();
console.log(stored(item) === item);
console.log(stored("hello"));
console.log(call(<T>(x:T):T => x));
//@ Funcs/funcs.ts
export function identity<T>(x:T):T { return x; }
export function isIdentity(f:<U>(x:U)=>U):boolean { return f === identity; }
export function call(f:<U>(x:U)=>U):number { return f(19); }
//= true
//= true
//= hello
//= 19

//# generic function value, an instantiated property and a static method keep the signature
interface Cell<F> { run:F; }
class Helpers { static first<T>(x:T):T { return x; } }
const cell:Cell<<A>(x:A)=>A> = {run: Helpers.first};
const f = cell.run;
console.log(typeof f);
console.log(cell.run === f && f === Helpers.first);
console.log(cell.run(33));
console.log(f("node"));
//= function
//= true
//= 33
//= node

//# level 3 Detached generic methods dispatch and can use arguments independently of this
// spec: CMP-HIL-014(1)
class Box<T> {
  item:T;
  constructor(item:T) { this.item = item; }
  apply<U>(f:(v:T)=>U):U { return f(this.item); }
}
class First { pick<T>(a:T,b:T):T { return a; } }
class Last extends First { override pick<T>(a:T,b:T):T { return b; } }
function picked(obj: First): string { const pick = obj.pick; return pick("left","right"); }
const box = new Box(7);
const f = box.apply;
try { console.log(f(x => x + 2)); } catch (e) { console.log(e instanceof TypeError); }
console.log(box.apply(x => x + 2));
console.log(picked(new Last()));
//= true
//= 9
//= right

//# generic function value, namespace calls and stored imports keep their own calling sequences
import * as names from "Names/names.ts";
import * as local from "./local.ts";
const stored:<U extends string>(x:U)=>U = names.echo;
console.log(stored === names.echo);
console.log(local.tag(stored("unit")));
console.log(new local.Failure("bad") instanceof local.Failure);
//@ local.ts
export class Failure extends Error {}
export function tag<T extends string>(x:T, suffix:string = "!"):string { return x + suffix; }
//@ Names/names.ts
export function echo<T extends string>(x:T):T { return x; }
//= true
//= unit!
//= true

//# generic function value, stored functions check and use their declared bounds
interface Named { name:string; }
class Item { name:string = "caldril"; }
function text<T extends Named>(item:T):string { return item.name; }
const table: {read:<U extends Named>(x:U)=>string} = {read:text};
function outer() {
  function local<T extends string>(x:T):T { return x; }
  return local;
}
const id = outer();
const f = <T extends string>(x:T):string => "#" + x;
function choose<T,U extends T>(x:T, y:U):U { return y; }
const pick:<A,B extends A>(x:A, y:B)=>B = choose;
console.log(pick<number, 5>(3, 5));
console.log(table.read(new Item())); console.log(id("label")); console.log(f<"ok">("ok"));
//= 5
//= caldril
//= label
//= #ok

//# level 3 generic function value, stored functions keep their own constraints
class P { p = 1 }
class Q { q = 2 }
class Held<A extends P> { constructor(readonly a: A) {} get(): number { return this.a.p; } }
function inner<A extends P>(a: A): number { return new Held(a).get(); }
const p = <A extends P>(a: A): number => inner(a);
const q = <A extends Q>(a: A): number => [1, 2].map(x => x + a.q)[1];
console.log(p(new P()), q(new Q()));
//= 1 4

//# generic function value, stored functions keep their own constraints
const add = <A extends Set<number>>(s: A): A => { s.add(5); return s; };
const put = <A extends Map<string, number>>(m: A): A => { m.set("", 5); return m; };
console.log(add(new Set<number>()).size, put(new Map<string, number>()).size);
//= 1 1

//# generic function value, type parameters inside object properties are compared by position
interface Box<T> { value:T; }
function get<T>(b:Box<T>):T { return b.value; }
const f:<U>(b:Box<U>)=>U = get;
const b:Box<number> = {value:41};
console.log(f === get);
console.log(f(b));
//= true
//= 41

//# generics completeness, open value compared with absence keeps zero and false present
function absent(): undefined { console.log("test"); return undefined; }
function check<T>(x: T): void { console.log(x !== undefined, absent() === x); }
check(0);
check(false);
check<string | undefined>(undefined);
check<string | undefined>("");
//= test
//= true false
//= test
//= true false
//= test
//= false true
//= test
//= true false

//# generics lowering, a generic class derives from a closed base and dispatches through it
class Shape {
  kind: string;
  constructor(kind: string) { this.kind = kind; }
  area(): number { return 0; }
  name(): string { return "shape " + this.kind; }
}
class Tagged<T> extends Shape {
  tag: T;
  size: number;
  constructor(tag: T, size: number) { super("tagged"); this.tag = tag; this.size = size; }
  override area(): number { return this.size * this.size; }
  label(): T { return this.tag; }
}
class Plain extends Shape {
  constructor() { super("plain"); }
  override area(): number { return 1; }
}
function total(a: Shape, b: Shape): number { return a.area() + b.area(); }
const t = new Tagged<string>("red", 3);
console.log(total(t, new Plain()));
console.log(t.name());
console.log(t.label());
console.log(t.area());
const u: Shape = new Tagged<number>(7, 2);
console.log(u.area());
console.log(u.name());
console.log(u instanceof Shape);
function areaOf<T extends Shape>(shape: T): number { return shape.area(); }
function plusOne<T extends number>(x: T): number { return x + 1; }
console.log(areaOf(t));
console.log(plusOne(41));
function isShape<T>(x: T): boolean { return x instanceof Shape; }
console.log(isShape(1.5));
console.log(isShape(u));
console.log(isShape("s"));
console.log(isShape(t));
console.log(t instanceof Tagged);
//= 10
//= shape tagged
//= red
//= 9
//= 4
//= shape tagged
//= true
//= 9
//= 42
//= false
//= true
//= false
//= true
//= true

//# generics lowering, a generic class holds numbers strings and boxes
class Box<T> {
  value: T;
  count: number;
  constructor(value: T) { this.value = value; this.count = 0; }
  get(): T { this.count = this.count + 1; return this.value; }
  set(value: T): void { this.value = value; }
}
const n = new Box<number>(2.5);
console.log(n.get());
n.set(n.get() * 4);
console.log(n.get());
console.log(n.count);
const s = new Box("a");
s.set(s.get() + "b");
console.log(s.get());
const b = new Box<Box<number>>(n);
console.log(b.get().get());
console.log(b.value.count);
n.value = 1e21;
console.log(b.get().value);
n.count += 10;
console.log(n.count);
//= 2.5
//= 10
//= 3
//= ab
//= 10
//= 4
//= 1e+21
//= 14

//# generics lowering, a promise of an object over a type parameter crosses projects
import { get, read } from "Loads/loads.ts";
const p = get(4);
const [a, b] = await Promise.all([get(5), get("abc")]);
console.log((await p).v + 1, a.v, b.v.length, await get(6).then(o => o.v), await read(p));
//@ Loads/loads.ts
export async function get<T>(v: T) { return { v, n: 1 }; }
export async function read<T>(p: Promise<{ v: T; n: number }>) { return (await p).v; }
//= 5 5 3 6 4

//# alone generics lowering, a promise of an object over a type parameter is held at its arguments
class Box<T> { p: Promise<{ v: T }>; constructor(v: T) { this.p = Promise.resolve({ v }); } } const b = new Box(4); await b.p.then(o => console.log(o.v + 1));
//= 5

//# generics lowering, a promise of an object over a type parameter is held at its arguments
async function get<T>(v: T) { return { v }; } const [a, b] = await Promise.all([get(4), get("xyz")]); console.log(a.v + 1, b.v.length);
//= 5 3

//# generics lowering, a value of a constrained type parameter is used at its constraint
class Shape {
  kind: string;
  constructor(kind: string) { this.kind = kind; }
  area(): number { return 1; }
}
class Square extends Shape {
  side: number;
  constructor(side: number) { super("square"); this.side = side; }
  override area(): number { return this.side * this.side; }
}
function describe<T extends Shape>(shape: T): string { shape.kind = shape.kind + "!"; return shape.kind + " " + shape.area(); }
console.log(describe(new Square(3)));
console.log(describe(new Shape("blob")));
function scale<T extends number>(x: T, by: T): number { return -x * by + (x < by ? 1 : 0); }
console.log(scale(2, 3));
function bigger<T extends number, U extends T>(a: T, b: U): boolean { return a > b; }
console.log(bigger<number, number>(5, 4));
function eq<T extends number>(a: T, b: number): boolean { return a === b && b === a; }
console.log(eq(1, 1));
class Box<T> { value: T; constructor(value: T) { this.value = value; } get(): T { return this.value; } }
function firstOf<T extends Box<number>>(b: T): number { return b.get() + b.value; }
console.log(firstOf(new Box(20)));
function show<T extends number>(x: T): void { console.log(x); }
show(0.5);
//= square! 9
//= blob! 1
//= -5
//= true
//= true
//= 40
//= 0.5

//# level 3 generics lowering, an inferred object over a type parameter crosses projects
import { get, Stack, made } from "Store/store.ts";
const s = new Stack<string>();
s.push("abc");
console.log(get(4).v + 1, s.peek().item.length, made.v + 1);
//@ Store/store.ts
export function get<T>(v: T) { return { v, n: 1 }; }
export class Stack<T> { private items: T[] = []; push(x: T): void { this.items.push(x); } peek() { return { item: this.items[0] }; } }
export const made = get(8);
//= 5 3 9

//# level 3 generics lowering, an inferred object over a type parameter is read at its arguments
class Stack<T> {
    private items: T[] = [];
    push(x: T) { this.items.push(x); }
    peek() { return { item: this.items[this.items.length - 1], size: this.items.length }; }
    pair<U>(u: U) { return { item: this.items[0], u }; }
}
const s = new Stack<number>();
s.push(3);
const p = s.pair("x");
console.log(s.peek().item + s.peek().size, p.item + 1, p.u.length);
//= 4 4 1

//# level 3 generics lowering, an inferred object over a type parameter is read at its arguments
function count<T>(xs: T[]) {
    const m = new Map<T, number>();
    for (const x of xs) m.set(x, (m.get(x) ?? 0) + 1);
    return [...m].map(([k, n]) => ({ k, n }));
}
function deep<T>(a: T) { return { inner: { a }, list: [a, a] }; }
console.log(count(["a", "b", "a"]).map(e => e.k + e.n).join(), deep(1).inner.a + deep(2).list[1], { ...deep(1).inner, z: 1 }.a);
//= a2,b1 3 1

//# generics lowering, closures in a generic classes methods capture this and cells
class Holder<T> {
  value: T;
  log: string = "";
  constructor(value: T) { this.value = value; }
  reader(): () => T { return () => this.value; }
  setter(): (v: T) => void { return (v: T) => { this.value = v; }; }
  around<U>(f: (x: T) => U): () => () => U {
    let calls = 0;
    return () => () => { calls += 1; this.log = this.log + "c" + calls; return f(this.value); };
  }
}
const h = new Holder<number>(1);
const r = h.reader();
h.setter()(42);
console.log(r());
const twice = h.around((x: number) => x * 2);
const inner = twice();
console.log(inner());
h.value = 5;
console.log(inner());
console.log(h.log);
const hs = new Holder("s");
console.log(hs.around((x: string) => x === "")()());
//= 42
//= 84
//= 10
//= c1c2
//= false

//# generics lowering, closures inside generic functions capture values and cells
function constant<T>(value: T): () => T { return () => value; }
function twice<T>(f: (x: T) => T): (x: T) => T { return (x: T) => f(f(x)); }
function alternate<T>(first: T, second: T): () => T {
  let current = first;
  return () => { const old = current; current = second; second = old; return old; };
}
const c = constant<number>(2.5);
console.log(c());
const s = constant("s");
console.log(s());
const add = twice<number>((x: number) => x + 3);
console.log(add(1));
const shout = twice<string>((x: string) => x + "!");
console.log(shout("hi"));
const flip = alternate<string>("a", "b");
console.log(flip());
console.log(flip());
console.log(flip());
const nums = alternate<number>(0.5, -1);
console.log(nums());
console.log(nums());
//= 2.5
//= s
//= 7
//= hi!!
//= a
//= b
//= a
//= 0.5
//= -1

//# generics lowering, equality on a type parameters values is the arguments own
function same<T>(a: T, b: T): boolean { return a === b; }
class Point { x: number; constructor(x: number) { this.x = x; } }
console.log(same(0.3, 0.1 + 0.2));
console.log(same(0 / 0, 0 / 0));
console.log(same(-0, 0));
console.log(same("ab", "a" + "b"));
const pt = new Point(1);
console.log(same(pt, pt));
console.log(same(pt, new Point(1)));
function countdown<T>(n: number, value: T): T { return n === 0 ? value : countdown(n - 1, value); }
console.log(countdown(100, "done"));
//= false
//= false
//= true
//= true
//= true
//= false
//= done

//# generics lowering, generic cells are shared per iteration and survive collections
function collect<T>(a: T, b: T, c: T): () => T {
  let picked: () => T = () => a;
  for (let i = 0; i < 3; i++) {
    let value = i === 0 ? a : i === 1 ? b : c;
    if (i === 1) { picked = () => value; }
    value = c;
  }
  return picked;
}
console.log(collect("x", "y", "z")());
function counters<T>(start: T, step: (x: T) => T): () => T {
  let current = start;
  const next = (): T => { current = step(current); return current; };
  return next;
}
const tick = counters(1, (x: number) => x * 2);
console.log(tick());
console.log(tick());
console.log(tick());
const word = counters("a", (x: string) => x + "b");
word();
console.log(word());
function loops<T>(x: T): T {
  let fs: () => T = () => x;
  for (let i = 0; i < 2; i++) {
    const keep = fs;
    fs = () => keep();
  }
  return fs();
}
console.log(loops(true));
for (let i = 0; i < 2000; i++) { counters(i, (x: number) => x + 1)(); }
console.log("gc ok");
//= z
//= 2
//= 4
//= 8
//= abb
//= true
//= gc ok

//# generics lowering, identity keeps numbers strings instances and function values
function identity<T>(value: T): T { return value; }
class Point { x: number; constructor(x: number) { this.x = x; } }
console.log(identity(1.5));
console.log(identity("text"));
const p = new Point(3);
console.log(identity(p).x);
console.log(identity(p) === p);
console.log(identity<number>(0.1 + 0.2));
const inc = (x: number): number => x + 1;
console.log(identity<(x: number) => number>(inc)(41));
console.log(identity<boolean>(true));
console.log(identity(identity(7)));
//= 1.5
//= text
//= 3
//= true
//= 0.30000000000000004
//= 42
//= true
//= 7

//# generics lowering, inherited generic methods and super calls use the template
class Shape { size: number = 1; grow(): void { this.size += 1; } }
class A { tag: string = "a"; pick<T>(a: T, b: T): T { return this.tag === "a" ? a : b; } }
class B extends A { }
console.log(new B().pick(1, 2));
console.log(new B().pick<string>("x", "y"));
function bump<T extends Shape>(s: T): number { s.size += 2; s.size++; s.grow(); return s.size; }
console.log(bump(new Shape()));
class C extends A { both(): string { return this.pick("p", "q") + super.pick<string>("r", "s"); } }
console.log(new C().both());
//= 1
//= x
//= 5
//= pr

//# generics lowering, methods with type parameters of their own run on generic and closed classes
class Box<T> {
  value: T;
  constructor(value: T) { this.value = value; }
  get(): T { return this.value; }
  map<U>(f: (x: T) => U): Box<U> { return new Box<U>(f(this.value)); }
  later<U>(f: (x: T) => U): () => U { return () => f(this.get()); }
}
function unwrap<T>(box: Box<T>): T { return box.get(); }
const b = new Box<number>(4);
const s = b.map<string>((x: number) => "n=" + x);
console.log(unwrap<string>(s));
console.log(unwrap(b.map((x: number) => x / 2)));
const l = s.later<string>((x: string) => x + "!");
b.value = 5;
console.log(l());
console.log(b.later((x: number) => x > 4)());
const nested = b.map((x: number) => new Box<number>(x * 10));
console.log(unwrap(unwrap(nested)));
class Picker {
  first: boolean;
  constructor(first: boolean) { this.first = first; }
  pick<T>(a: T, b: T): T { return this.first ? a : b; }
}
const picker = new Picker(true);
console.log(picker.pick<number>(1, 2));
console.log(picker.pick("x", "y"));
console.log(new Picker(false).pick(b, new Box<number>(7)).get());
//= n=4
//= 2
//= n=4!
//= true
//= 50
//= 1
//= x
//= 7

//# generics lowering, permuted arguments and closed code over constructed types
class Pair<A, B> {
  first: A;
  second: B;
  constructor(first: A, second: B) { this.first = first; this.second = second; }
  swap(): Pair<B, A> { return new Pair(this.second, this.first); }
  same(other: Pair<A, B>): boolean { return this.first === other.first && this.second === other.second; }
  withFirst<C>(c: C): Pair<C, B> { return new Pair(c, this.second); }
}
const p = new Pair(1, "one");
const q = p.swap();
console.log(q.first + "/" + q.second);
console.log(q.swap().same(p));
console.log(p.same(new Pair(1, "two")));
console.log(p.withFirst(true).swap().second);
const b = new Pair(new Pair(1, 2), 3);
const read = (): number => b.first.second + b.second;
console.log(read());
b.first.second = 10;
console.log(read());
let last: Pair<number, string> = p;
const remember = (x: Pair<number, string>): void => { last = x; };
remember(new Pair(7, "seven"));
console.log(last.second);
function steps<T>(x: T, y: T): boolean {
  let fs: () => T = () => x;
  for (let i = 0, v = x; i < 3; i++) {
    const keep = (): T => v;
    if (i === 1) { fs = keep; }
    v = y;
  }
  return fs() === x;
}
console.log(steps(1, 2));
console.log(steps("a", "a"));
class Util {
  tag: string = "u";
  wrap<T>(x: T): Pair<string, T> { return new Pair(this.tag, x); }
  twice(): string { return this.wrap(this.wrap(2)).second.first; }
}
console.log(new Util().twice());
function outer<T>(x: T): () => () => Pair<T, T> { return () => () => new Pair(x, x); }
console.log(outer(5)()().second);
function apply<T>(f: (x: T) => T, x: T): T { return f(x); }
function viaClosure<T>(x: T): T { const g = (y: T): T => apply((z: T) => z, y); return g(x); }
console.log(viaClosure("closure"));
//= one/1
//= true
//= false
//= true
//= 5
//= 13
//= seven
//= false
//= true
//= u
//= 5
//= closure

//# generics lowering, type arguments come from the checker
class Box<T> {
  value: T;
  constructor(value: T) { this.value = value; }
  get(): T { return this.value; }
}
function map<T, U>(b: Box<T>, f: (x: T) => U): Box<U> { return new Box(f(b.get())); }
function swap<A, B>(a: A, b: B, f: (b: B, a: A) => string): string { return f(b, a); }
const b = map(new Box(3), (x: number) => "v" + x);
console.log(b.get());
console.log(map(b, (s: string) => s + s).value);
console.log(swap(1, "one", (s: string, n: number) => s + "=" + n));
function pair<T = number>(x: T): Box<T> { return new Box(x); }
console.log(pair(9).get());
console.log(new Box(new Box(1)) === new Box(new Box(1)));
const same = new Box(1);
console.log(same === same);
function isBox<T>(x: Box<T>): boolean { return x instanceof Box; }
console.log(isBox(same));
class Fn<T> {
  f: (x: T) => T;
  constructor(f: (x: T) => T) { this.f = f; }
  apply(x: T): T { return this.f(x); }
}
const fn = new Fn((x: number) => x + 1);
console.log(fn.f(1));
console.log(fn.apply(2));
class Counter<T> {
  items: T;
  total: number = 0;
  step: () => number = () => this.total + 1;
  constructor(items: T) { this.items = items; }
  bump(): number { this.total = this.step(); return this.total; }
}
const c = new Counter("x");
c.bump();
console.log(c.bump());
//= v3
//= v3v3
//= one=1
//= 9
//= false
//= true
//= true
//= 2
//= 3
//= 2

//# grammar gaps, a typed arrow function in a true branch keeps its return type
function pick(flag: boolean): (n: number) => string {
  const fallback = (n: number) => "none";
  return flag ? (n: number): string => "n=" + n : fallback;
}
console.log(pick(true)(2));
console.log(pick(false)(2));
//= n=2
//= none

//# grammar gaps, identifiers may use characters beyond the basic multilingual plane
const 𝑚 = 4;
const 𝑀 = 5;
const 𡚭𓀺ⱱ𝓮 = "ok";
class K {
  𝓋: number = 4;
  𝓥(): number { return this.𝓋 * 2; }
}
console.log(𝑀 + 𝑚);
console.log(𡚭𓀺ⱱ𝓮);
console.log(new K().𝓥());
//= 9
//= ok
//= 8

//# grammar gaps, line and paragraph separators in text are characters
console.log("a b".length);
console.log(`c d`.length);
//= 3
//= 3

//# grammar gaps, next line is not white space
console.log("ab");
//= ab

//# grammar gaps, well formed escapes are read
const \u0061b = "x\0y".length;
console.log(ab);
console.log(`\u{43}\x44\u0045`);
//= 3
//= CDE

//# level 3 inference difference, a library publishes type scripts inferred type
import { find } from "Store/store.ts";
const a: string | null = find("a");
console.log(a ?? "none");
console.log(find("b") ?? "none");
//@ Store/store.ts
const names: Record<string, string | null> = { a: "ann", b: null };
export function find(key: string) { return names[key]; }
//= ann
//= none

//# inference difference, negative zero has type scripts text
const s = `${-0}` as const; console.log(s);
//= 0

//# inference difference, negative zero has type scripts text
enum E { A = -0, B = 2 } console.log(`${E.A} ${E.B}`);
//= 0 2

//# internal error regression, a library exports a generic class that inherits a generic method
import { B, view } from "L/l.ts"; const i = view(new B<number>()); console.log(i.m(1), i.n(), i.p);
//@ L/l.ts
export interface I { m<T>(x: T): T; n(): number; readonly p: number }
export class A implements I { p: number = 4; m<T>(x: T): T { return x; } n(): number { return 1; } }
export class B<K> extends A { k: K | undefined; constructor() { super(); this.p = 7; } override n(): number { return 2; } }
export function view(a: A): I { return a; }
//= 1 2 7

//# internal error regression, another projects class works
import { A } from "L/a.ts"; const g = new A()[Symbol.dispose]; g(); { using a = new A(); }
//@ L/a.ts
export class A { [Symbol.dispose](): void { console.log("d"); } }
//= d
//= d

//# internal error regression, ordinary code works
function f(n: Iterable<[string, never]>, v: Iterable<[string, void]>, u: Iterable<[string, null]>): void { console.log(Object.keys(Object.fromEntries(n)).length, new Map(v).size, Object.fromEntries(u)["a"] === null); } f([], [["a", undefined]], [["a", null]]);
//= 0 1 true

//# level 3 internal error regression, ordinary code works
const xs: [number, { b: number }][] = [[1, { b: 2 }], [3, { b: 4 }]]; const fs: (() => number)[] = []; for (const [a, { b }] of xs) { fs.push(() => a + b); } console.log(fs[0]!(), fs[1]!());
//= 3 7

//# intersection conversion, narrowed member enters intersection and keeps writable fields
type Term = { readonly kind: "binary"; value: number } | { readonly kind: "other" };
type Binary = Term & { kind: "binary" };
function increment(term: Binary): void { term.value++; }
function visit(term: Term): void {
  if (term.kind === "binary") {
    increment(term);
    console.log(`${term.kind} ${term.value}`);
  }
}
visit({kind: "binary", value: 4});
//= binary 5

//# level 3 library capability, a member is read by a key where the key names it
class Failure extends Error { code = 4; }
interface Step { then: number }
const failure = new Failure("m"), step: Step = { then: 2 }, sizes: Record<string, number> = { size: 1 };
console.log(failure["message"], failure["code"], step["then"], sizes["size"]);
console.log(globalThis["Math"]["max"](1, 2), JSON["stringify"](1));
//= m 4 2 1
//= 2 1

//# mapped fields and arguments, calling a union uses each closures own result convention
type F = ((x: number) => string) | ((x: number) => number | undefined);
let calls = 0;
function choose(f: F): F { calls++; return f; }
const text = (x: number): string => "n" + x;
const number = (x: number): number | undefined => x === 3 ? undefined : x * 2;
const fs: F[] = [text, number, number];
for (const f of fs) console.log(choose(f)(calls) ?? "missing");
console.log(calls);
//= n1
//= 4
//= missing
//= 3

//# mapped fields and arguments, constructed class supplies its declared self constraint
interface Copy<T> { copy(): T }
class Cell<X> implements Copy<Cell<X>> {
    value: X;
    constructor(value: X) { this.value = value; }
    copy(): Cell<X> { return new Cell(this.value); }
}
function twice<T extends Copy<T>>(x: T): T { return x.copy().copy(); }
function relay<U extends Copy<U>>(x: U): U { return twice(x); }
console.log(twice(new Cell(3)).value); console.log(relay(new Cell("one")).value);
//= 3
//= one

//# mapped fields and arguments, imported class read through a shape retains its declared type
import { Square, sizeOf, sameSize, type Size } from "Shapes/shapes.ts";
interface Result { size: Size }
const size = sizeOf(new Square(3));
const result: Result = { size };
console.log(result.size.width, sameSize(result.size, size));
//@ Shapes/shapes.ts
export class Size { constructor(readonly width: number, readonly height: number) {} }
export class Square { constructor(readonly side: number) {} }
export function sizeOf(square: Square): Size { return new Size(square.side, square.side); }
export function sameSize(a: Size, b: Size): boolean { return a.width === b.width && a.height === b.height; }
//= 3 true

//# level 3 mapped fields and arguments, imported references survive shape slots
import { List } from "Lists/list.ts";
interface Tokens { words: List<string> }
const words = new List<string>();
const tokens: Tokens = { words };
tokens.words.add("one");
console.log(tokens.words === words, words.get(0));
tokens.words = new List<string>();
console.log(tokens.words === words, tokens.words.length());
//@ Lists/list.ts
export class List<T> {
    private readonly items: T[] = [];
    add(value: T): void { this.items.push(value); }
    get(index: number): T { return this.items[index]; }
    length(): number { return this.items.length; }
}
//= true one
//= false 0

//# level 3 mapped fields and arguments, mapped fields choose the member at each instantiation
type Columns<E> = { [P in keyof E]: E[P][] };
class Table<E extends Record<string, unknown>> {
    fields: Columns<E>;
    constructor(fields: Columns<E>) { this.fields = fields; }
    get<K extends keyof E>(key: K): E[K][] { return this.fields[key]; }
    replace<K extends keyof E>(key: K, values: E[K][]): void { this.fields[key] = values; }
}
type Row = { n: number; text: string };
const numbers = [2];
const a = new Table<Row>({ n: numbers, text: ["one"] });
const b = new Table<{ flags: boolean }>({ flags: [false] });
const subset = new Table<{ n: number }>(a.fields);
const c = new Table<{ n: string }>({ n: ["nine"] });
subset.get("n").push(3);
a.replace("text", ["two"]);
console.log(numbers.join(",") + " " + a.fields.text[0]);
console.log(b.get("flags")[0], c.get("n")[0], a.get("text")[0]);
//= 2,3 two
//= false nine two

//# mapped fields and arguments, omitted and explicit void slots hold the same unit
function f<T>(x: T): number { return 1; }
const use: (x: void) => number = (x: void) => f<void>(x);
console.log(f<void>(undefined), use());
function act(): void { console.log("act"); }
interface Cell<T> { value: T }
const cell: Cell<void> = { value: act() };
const array: void[] = [act(), undefined];
const map = new Map<string, void>();
map.set("key", act());
console.log(typeof cell.value); console.log(array.length, map.has("key"));
const units = [1, 2].map(x => console.log(x));
console.log(units.length, typeof units[0]);
//= 1 1
//= act
//= act
//= act
//= undefined
//= 2 true
//= 1
//= 2
//= 2 undefined

//# mapped fields and arguments, optional call recovers the present type parameters constraint
interface Described { describe(prefix: string): string }
class Entry implements Described { describe(prefix: string): string { return prefix + "entry"; } }
let calls = 0;
function prefix(): string { calls++; return ":"; }
function text<T extends Described>(value: T | undefined): string {
    return value?.describe(prefix()) ?? "missing";
}
console.log(text(new Entry())); console.log(text<Entry>(undefined)); console.log(calls);
//= :entry
//= missing
//= 1

//# mapped fields and arguments, spread shares the nested record with its readonly view
type Key = "x" | "y";
interface Report { readonly counts: Readonly<Record<Key, number>> }
const counts: Record<Key, number> = { x: 1, y: 2 };
const initial = { counts };
const report: Report = { ...initial };
counts.y = 17;
console.log(report.counts === counts, report.counts.y);
//= true 17

//# mapped fields and arguments, template and string convert each constrained arm once
let calls = 0;
function next<T extends string | number>(x: T): T { calls++; return x; }
function show<T extends string | number>(x: T): string {
    return `[${next(x)}] ` + String(next(x));
}
console.log(show(12.75)); console.log(show("007")); console.log(calls);
//= [12.75] 12.75
//= [007] 007
//= 4

//# mapped fields and arguments, void argument occupies a field and passes through a callback
class Signal<T> {
    value: T;
    constructor(value: T) { this.value = value; }
    send(f: (v: T) => void): void { f(this.value); }
}
function act(): void { console.log("act"); }
const signal = new Signal<void>(act());
signal.send(v => console.log(typeof v));
signal.send(() => console.log("done"));
const saved = signal.value;
function read(): void { console.log(typeof saved); }
class Stored { value: void = saved; static last: void = saved; }
function inspect(): void {
    let empty: void;
    const unit = read();
    console.log([typeof unit, typeof empty, typeof new Stored().value, typeof Stored.last].join(" "));
}
inspect();
//= act
//= undefined
//= done
//= undefined
//= undefined undefined undefined undefined

//# mapped fields and arguments, void returning callback keeps its identity and discards the result
function call<T>(body: () => T, original: () => T): T {
    console.log(body === original);
    return body();
}
let times = 0;
const effect: () => void = () => { times++; };
call<void>(effect, effect);
console.log(call<number>(() => 5, () => 6));
console.log(times);
//= true
//= false
//= 5
//= 1

//# math regression, local and parameter math values keep their members and constants
class OwnMath {
    PI: number = 7;
    max(value: number): number { return value + 10; }
    hypot(value: number): number { return value + 20; }
    abs(value: number): number { return value + 30; }
}
function call(Math: OwnMath): number { return Math.max(2) + Math.PI; }
function destructured({ Math }: { Math: OwnMath }): number { return Math.hypot(3); }
function main(): number {
    const Math = new OwnMath();
    if (Math.max(1) !== 11 || Math.PI !== 7 || call(Math) !== 19) return 1;
    if (destructured({Math}) !== 23) return 2;
    const callback: (Math: OwnMath) => number = Math => Math.max(4);
    if (callback(Math) !== 14) return 3;
    if (Math.abs(-3) !== 27) return 4;
    return 0;
}
const result = main();
if (result !== 0) throw new Error(`unexpected result ${result}`);

//# math regression, math arguments and spread snapshots evaluate before the helper
const trace: number[] = []; function record(n: number): number { trace.push(n); return n; }
console.log(Math.max(record(1), ...[record(2), record(3)]), trace.join(","));
//= 3 1,2,3

//# math regression, math matches recorded results and rounds halves up
function negativeZero(value: number): boolean { return value === 0 && 1 / value < 0; }
function main(): number {
    if (Math.sin(-6.8141435999999995) !== -0.5063599307774066) return 1;
    if (Math.acos(0.5238347059999999) !== 1.0194497951222008) return 2;
    if (Math.atan(0.370881272) !== 0.3551548502003321) return 3;
    if (Math.log10(Math.PI) !== 0.4971498726941338 || Math.cbrt(0.5) !== 0.7937005259840998) return 4;
    if (1.1 ** 2.2 !== 1.2332863005546628 || Math.pow(Math.PI, 0.1) !== 1.1212823532318632) return 5;
    const notNumber = 1 ** (1 / 0);
    if (notNumber === notNumber) return 6;
    if (Math.hypot(1.1, 2.2, 3.3) !== 4.115823125451335 || Math.hypot(3e-200, 4e-200, 1e-199) !== 1.1180339887498948e-199) return 7;
    if (Math.round(2.5) !== 3 || Math.round(-2.5) !== -2 || Math.round(1.5) !== 2) return 8;
    if (!negativeZero(Math.round(-0.5)) || !negativeZero(Math.round(-0.49999999999999994))) return 9;
    if (Math.round(0.49999999999999994) !== 0 || negativeZero(Math.round(0.49999999999999994))) return 10;
    if (Math.round(4503599627370495.5) !== 4503599627370496 || Math.round(-4503599627370495.5) !== -4503599627370495) return 11;
    const roundedNan = Math.round(0 / 0);
    if (roundedNan === roundedNan || Math.round(1 / 0) !== 1 / 0) return 12;
    if (Math.sign(-3) !== -1 || Math.sign(0.25) !== 1 || !negativeZero(Math.sign(-0)) || negativeZero(Math.sign(0))) return 13;
    const signNan = Math.sign(0 / 0);
    if (signNan === signNan) return 14;
    if (Math.LOG10E !== 0.4342944819032518 || Math.LOG2E !== 1.4426950408889634 || Math.SQRT1_2 !== 0.7071067811865476) return 15;
    if (Math.trunc(-2.7) !== -2 || Math.floor(-2.5) !== -3 || Math.sqrt(2) !== 1.4142135623730951) return 16;
    if (Math.expm1(-0.5) !== -0.3934693402873666 || Math.log1p(2) !== 1.0986122886681096 || Math.log2(8) !== 3) return 17;
    if (Math.sinh(2) !== 3.626860407847019 || Math.cosh(Math.E) !== 7.610125138662288 || Math.tanh(0.5) !== 0.46211715726000974) return 18;
    if (Math.asinh(1) !== 0.881373587019543 || Math.acosh(Math.PI) !== 1.811526272460853 || Math.atanh(0.5) !== 0.5493061443340548) return 19;
    return 0;
}
const result = main();
if (result !== 0) throw new Error(`unexpected result ${result}`);

//# math regression, module math declarations are not rewritten by name
export {};
class Math { static max(value: number): number { return value + 100; } }
function main(): number { return Math.max(2) === 102 ? 0 : 1; }
const result = main();
if (result !== 0) throw new Error(`unexpected result ${result}`);

//# math regression, number is integer accepts only finite whole numbers
class Reads { count: number = 0; }
const reads = new Reads();
function counted(value: number): number { reads.count++; return value; }
function main(): number {
    const infinity = 1.0 / 0.0;
    const teeth: number = 42;
    if (!Number.isInteger(teeth) || !Number.isInteger(-0.0) || !Number.isInteger(1e300)) return 1;
    if (Number.isInteger(2.5) || Number.isInteger(infinity) || Number.isInteger(-infinity)) return 2;
    if (Number.isInteger(infinity - infinity)) return 3;
    if (!Number.isInteger(counted(7)) || reads.count !== 1) return 4;
    return 0;
}
const result = main();
if (result !== 0) throw new Error(`unexpected result ${result}`);

//# math regression, unary transcendentals and ceiling preserve special values
function main(): number {
    const infinity = 1.0 / 0.0;
    if (1.0 / Math.tan(-0.0) !== -infinity || 1.0 / Math.asin(-0.0) !== -infinity) return 1;
    if (Math.asin(1) < 1.5707963267948965 || Math.asin(1) > 1.5707963267948968) return 2;
    if (Math.tan(0.5) < 0.5463024898437904 || Math.tan(0.5) > 0.5463024898437906) return 3;
    const outside = Math.asin(2);
    const infinite = Math.tan(infinity);
    if (outside === outside || infinite === infinite) return 4;
    if (Math.ceil(1.1) !== 2 || 1.0 / Math.ceil(-0.25) !== -infinity) return 5;
    return 0;
}
const result = main();
if (result !== 0) throw new Error(`unexpected result ${result}`);

//# mixed interface regression, ordinary interface dispatches readonly property and method without hooks
interface Named { readonly name: string; build(): number; }
class First implements Named {
  readonly name: string = "first";
  build(): number { return 11; }
}
class Second implements Named {
  readonly name: string = "second";
  build(): number { return 22; }
}
function read(item: Named): string { return item.name; }
function build(item: Named): number { return item.build(); }
function main(): number {
  const first: Named = new First();
  const second: Named = new Second();
  if (read(first) !== "first" || read(second) !== "second") return 1;
  if (build(first) !== 11 || build(second) !== 22) return 2;
  if (first.name !== "first" || second.name !== "second") return 3;
  return 0;
}
const result = main();
if (result !== 0) throw new Error(`unexpected result ${result}`);
