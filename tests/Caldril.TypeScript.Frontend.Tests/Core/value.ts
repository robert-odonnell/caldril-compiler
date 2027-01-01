//# level 4 A call that returns nothing has the runtime type undefined
function f(): void {}
console.log(typeof f());
//= undefined

//# level 3 absence gate, a required element that is not there traps
console.log("before");
const a: string[] = []; console.log(a.shift()!);
console.log("after");
//^ trap TypeMismatch: main.ts:2:37: expected a value of type string

//# level 3 absence gate, a required element that is not there traps
console.log("before");
const a: (string | undefined)[] = ["a", undefined]; console.log(a.pop()!);
console.log("after");
//^ trap TypeMismatch: main.ts:2:65: expected a value of type string

//# absence gate, an accepted operation answers as java script does
function kind(x: number | string | null): string { return typeof x; }
function tests(x: { a: number } | string | null): string {
  return [typeof x === "object", typeof x !== "object", typeof x === "undefined", "undefined" !== typeof x, typeof x === "string"].join();
}
function pick(x: { a: number } | string | null): string {
  if (typeof x === "object") return x === null ? "null" : `a${x.a}`;
  return x.toUpperCase();
}
function choose(x: number | null): string {
  switch (typeof x) { case "object": return "absent"; case "number": return "n" + x; default: return "?"; }
}
function bound<T extends string | null>(x: T): boolean { return typeof x === "object"; }
let calls = 0;
function next(): number | null { calls++; return null; }
console.log(kind(null), kind(1), kind("s"), typeof null);
console.log(tests(null), tests({ a: 1 }), tests("s"));
console.log(pick(null), pick({ a: 2 }), pick("s"), choose(null), choose(3), bound(null), bound("s"));
console.log(typeof next() === "object", typeof next() === "undefined", typeof next(), calls);
//= object number string object
//= true,false,false,true,false true,false,false,true,false false,true,false,true,true
//= null a2 S absent n3 true false
//= true false object 3

//# level 2 Refused for implicitly converting an object to text or a number — absence gate, an accepted operation answers as java script does
class P { toString(): string { return "p"; } }
const text = String;
function texts(x: number | null): string { let s = "a"; s += x; return `${x} ${String(x)} ${text(x)} ${"b" + x} ${x + "c"} ${s}`; }
function object(x: P | string | null): string { return `${x} ${String(x)}`; }
function bound<T extends string | null>(x: T): string { return `${x}`; }
function both(x: number | null | undefined): string { return `${x}`; }
console.log(texts(null)); console.log(texts(2));
console.log(object(null), object(new P()), bound(null), bound("t"), both(undefined), null, `${null}`);
const xs: (number | null)[] = [1, null];
const ps: (P | null)[] = [null, new P()];
const pair: [number, number | null] = [1, null];
console.log(xs.map(String).join(), ps.map(String).join(), xs[1], ...pair);
//! Implicitly converting an object to text or a number is not in Caldril at level 2. Read a field or call a conversion method explicitly.

//# level 3 alone absence gate, null and undefined are told apart
class P { constructor(readonly x: string | null = "d", readonly y: number | null | undefined = 2) { } }
const f = (x: string | null = "d", ...rest: number[]) => `${x} ${rest.length}`;
function* g(x: string | null = "d") { yield x; }
async function h({ x = "d" }: { x?: string | null } = {}): Promise<string | null> { return x; }
function t<T>(x: T | null, y: T | null = x): T | null { return y; }
const p = new P(null, null), q = new P(undefined), [m = 5, [n = 6] = [7]]: [(number | null)?, (number | null)[]?] = [null];
console.log(p.x, p.y === null, q.x, q.y ?? 0, f(null, 1), f(), [...g(null)][0], [...g()][0], t(1, null), t(1), m, n);
await h({ x: null }).then(x => { console.log(x); return h(); }).then(x => { console.log(x); });
//= null true d 2 null 1 d 0 null d null 1 null 7
//= null
//= d

//# absence gate, null and undefined are told apart
class P { toString(): string { return "p"; } }
class Q<T> { constructor(readonly v: T) {} toString(): string { return "q"; } }
const xs: (number | null | undefined)[] = [1, null, undefined];
const ps: (P | null | undefined)[] = [null, new P(), undefined], qs: (Q<number> | null | undefined)[] = [undefined, null, new Q(1)];
const pair: [number | null | undefined, string | null | undefined] = [null, undefined];
const d: Record<string, number | null | undefined> = { a: null };
console.log(...xs, "|", ...pair, null, undefined, d.a, d.b, void 0);
console.log(null, ...pair); console.error("x", ...new Set<number | null | undefined>([undefined, null]));
console.log(xs.map(String).join(), ps.map(String).join(), qs.map(String).join(), xs.join());
console.log(xs.map(x => `${x}`).join(), `${null} ${undefined}`, "" + null + undefined);
//= 1 null undefined | null undefined null undefined null undefined undefined
//= null null undefined
//= 1,null,undefined null,p,undefined undefined,null,q 1,,
//= 1,null,undefined null undefined nullundefined

//# level 4 Checking the outer JSON value does not type its any members
// spec: CMP-HIL-006(1,3)
const j = JSON.parse('{"a":null,"s":"x","o":{"k":1}}');
if (j !== null && typeof j === "object" && !Array.isArray(j)) {
    console.log(typeof j["a"] === "string", typeof j["s"] === "string", typeof j.a !== "number", typeof j["z"] === "boolean");
    const a = typeof j["a"], s = typeof j["s"];
    console.log(a === "string", a !== "number");
    switch (s) { case "string": console.log("text"); break; default: console.log("other"); }
    console.log(["string", "number"].includes(typeof j["a"]), ["string", "number"].includes(s));
    if (typeof j["o"] === "object" && j["o"] !== null) console.log("object");
    if (typeof j["a"] === "object" && j["a"] !== null) console.log("never");
    if (j["s"] != null) console.log(typeof j["s"]);
}
//! Using a value of type `any` without narrowing it is not in Caldril at level 4. Give the value a concrete type or narrow it from unknown before use.
//! Using a value of type `any` without narrowing it is not in Caldril at level 4. Give the value a concrete type or narrow it from unknown before use.
//! Using a value of type `any` without narrowing it is not in Caldril at level 4. Give the value a concrete type or narrow it from unknown before use.
//! Using a value of type `any` without narrowing it is not in Caldril at level 4. Give the value a concrete type or narrow it from unknown before use.
//! Using a value of type `any` without narrowing it is not in Caldril at level 4. Give the value a concrete type or narrow it from unknown before use.
//! Using a value of type `any` without narrowing it is not in Caldril at level 4. Give the value a concrete type or narrow it from unknown before use.
//! Using a value of type `any` without narrowing it is not in Caldril at level 4. Give the value a concrete type or narrow it from unknown before use.
//! Using a value of type `any` without narrowing it is not in Caldril at level 4. Give the value a concrete type or narrow it from unknown before use.
//! Using a value of type `any` without narrowing it is not in Caldril at level 4. Give the value a concrete type or narrow it from unknown before use.
//! Using a value of type `any` without narrowing it is not in Caldril at level 4. Give the value a concrete type or narrow it from unknown before use.
//! Using a value of type `any` without narrowing it is not in Caldril at level 4. Give the value a concrete type or narrow it from unknown before use.
//! Using a value of type `any` without narrowing it is not in Caldril at level 4. Give the value a concrete type or narrow it from unknown before use.
//! Using a value of type `any` without narrowing it is not in Caldril at level 4. Give the value a concrete type or narrow it from unknown before use.

//# level 4 Test field types after narrowing a value from the JSON union
// spec: CMP-HIL-006(1,3)
const j: JsonValue = { a: null, s: "x", o: { k: 1 } };
if (j !== null && typeof j === "object" && !Array.isArray(j)) {
    console.log(typeof j["a"] === "string", typeof j["s"] === "string", typeof j.a !== "number", typeof j["z"] === "boolean");
    const a = typeof j["a"], s = typeof j["s"];
    console.log(a === "string", a !== "number");
    switch (s) { case "string": console.log("text"); break; default: console.log("other"); }
    console.log(["string", "number"].includes(typeof j["a"]), ["string", "number"].includes(s));
    if (typeof j["o"] === "object" && j["o"] !== null) console.log("object");
    if (typeof j["a"] === "object" && j["a"] !== null) console.log("never");
    if (j["s"] != null) console.log(typeof j["s"]);
}
//= false true true false
//= false true
//= text
//= false true
//= object
//= string

//# level 3 absent value, a value that is passed on stays the absent value it is
const nulls = new Set<unknown>([null]);
const missing = new Set<unknown>([undefined]);
function which(x: unknown): string { return nulls.has(x) ? "null" : missing.has(x) ? "undefined" : "value"; }
class Box { value: string | null | undefined = null; }
const box = new Box();
const items: (number | null | undefined)[] = [null, undefined, 1];
let held: string | null | undefined = undefined;
const read = () => held;
const before = which(read());
held = null;
console.log(which(box.value), which(items[0]), which(items[1]), which(items[2]), before, which(read()));
const copy = { ...box, other: 1 };
const [first, second] = items;
console.log(which(copy.value), which(first), which(second), which([...items].at(0)), which(items.map(x => x)[1]), which(items.find(x => x == null)));
//= null null undefined value undefined null
//= null null undefined null undefined null

//# alone absent value, a value that is passed on stays the absent value it is
const nulls = new Set<unknown>([null]);
const missing = new Set<unknown>([undefined]);
function which(x: unknown): string { return nulls.has(x) ? "null" : missing.has(x) ? "undefined" : "value"; }
type Held = number | null | undefined;
async function made(x: Held): Promise<Held> { return x; }
async function* each(xs: (Held | Promise<Held>)[]): AsyncGenerator<Held> { for (const x of xs) yield x; }
async function all(): Promise<void> {
    const seen: string[] = [];
    for await (const x of each([null, undefined, made(null), made(undefined), 1])) seen.push(which(x));
    console.log(seen.join(" "));
}
await all().then(() => { });
//= null undefined null undefined value

//# absent value, each producer gives its own absent value
const nulls = new Set<unknown>([null]);
const missing = new Set<unknown>([undefined]);
function which(x: unknown): string { return nulls.has(x) ? "null" : missing.has(x) ? "undefined" : "value"; }
const items: (number | null)[] = [null];
const map = new Map<string, number | null>([["a", null]]);
function f(x?: number | null): string { return which(x); }
function g(): number | undefined { return; }
const o: { a?: { b: number | null } | null } = { a: null };
console.log(which(items.at(0)), which(items.at(1)), which(items.find(x => x === 1)), which(items.pop()), which(items.pop()), which(map.get("a")), which(map.get("b")));
console.log(f(), f(null), f(undefined), which(g()), which(o.a?.b), which(o.a), which("a".codePointAt(4)));
//= null undefined undefined null undefined null undefined
//= undefined null undefined undefined undefined null undefined

//# level 3 absent value, each producer gives its own absent value
const nulls = new Set<unknown>([null]);
const missing = new Set<unknown>([undefined]);
function which(x: unknown): string { return nulls.has(x) ? "null" : missing.has(x) ? "undefined" : "value"; }
console.log(which(new Array<string | null>(1).fill(null)[0]), which(new Array<string | undefined>(1)[0]), which(new Array<string | null | undefined>(1)[0]));
//= null undefined undefined

//# absent value, two absent values are not equal
const nulls = new Set<unknown>([null]);
const missing = new Set<unknown>([undefined]);
function which(x: unknown): string { return nulls.has(x) ? "null" : missing.has(x) ? "undefined" : "value"; }
function same(a: number | null | undefined, b: number | null | undefined): boolean { return a === b; }
function equal<T>(a: T, b: T): boolean { return a === b; }
console.log(same(null, undefined), same(null, null), same(undefined, undefined), same(null, 0));
console.log(equal<unknown>(null, undefined), equal<unknown>(null, null), equal<string | null | undefined>(undefined, null));
console.log(new Set<unknown>([null, undefined, null]).size);
//= false true true false
//= false true false
//= 2

//# computed text, texts both compute alike compile
const c: Uppercase<"stra\u00DFe \u00E9"> = "STRASSE \u00C9";
enum Label { Zero = `${0}`, Minus = `${-1}`, NegativeZero = `${-0}`, Joined = 'n' + -0 }
const zero = 0;
console.log(c === "stra\u00DFe \u00E9".toUpperCase(), Label.Zero, Label.Minus, `${zero}`, 1 / -0, Label.NegativeZero, Label.Joined, `${-0}`);
//= true 0 -1 0 -Infinity 0 n0 0

//# map and set, closed records dispatch through their fixed keys
type Category = "hot" | "ice-cold";
const counts: Record<Category, number> = { hot: 2, "ice-cold": 3 };
function increment(key: Category): number { return ++counts[key]; }
console.log(increment("hot"), increment("ice-cold"), counts.hot, counts["ice-cold"]);
type Code = 1 | "01";
const labels: Record<Code, string> = {1: "one", "01": "padded"};
function label(key: Code): string { return labels[key]; }
console.log(label(1) + " " + label("01"));
enum NumericCode { Low = -3, High = 7 }
let calls = 0;
function key(): NumericCode { calls++; return NumericCode.High; }
let order = "";
function item(label: string, value: number): number { order += label; return value; }
const table: Record<NumericCode, number> = {
  [NumericCode.High]: item("h", 10), [NumericCode.Low]: item("l", 2)
};
function update(entries: Record<NumericCode, number>): number { return entries[key()] += 5; }
const answer = update(table);
console.log(order + " " + answer + " " + table[NumericCode.High] + " " + table[NumericCode.Low] + " " + calls);
//= 3 4 3 4
//= one padded
//= hl 15 15 2 1

//# level 3 map and set, collections are built from pairs arrays strings and other collections and spread
const pairs = new Map<string, number>([["one", 1], ["two", 2], ["one", 11]]);
console.log(pairs.size + " " + pairs.get("one"));
const copy = new Map<string, number>(pairs);
copy.set("three", 3);
const fromEntries = new Map(pairs.entries());
console.log(copy.size + " " + pairs.size + " " + fromEntries.size + " " + (copy !== pairs));
const empty = new Map<string, number>(null);
const alsoEmpty = new Set<number>(undefined);
console.log(empty.size + alsoEmpty.size);
const fromArray = new Set<number>([3, 1, 3, 2, 1]);
const numbers = [4, 5, 4];
const fromValue = new Set<number>(numbers);
const fromString = new Set<string>("banana");
const fromSet = new Set<number>(fromArray);
fromSet.add(9);
const fromKeys = new Set<string>(pairs.keys());
const fromValues = new Set<number>(pairs.values());
console.log([...fromArray].join(",") + " " + [...fromValue].join(",") + " " + [...fromString].join("") + " " +
  [...fromSet].join(",") + " " + fromArray.size + " " + [...fromKeys].join(",") + " " + [...fromValues].join(","));
const spread = [0, ...fromArray, ...pairs.values(), ...fromArray.keys(), 10];
console.log(spread.join(","));
for (const k of pairs.keys()) console.log("key " + k);
for (const v of pairs.values()) console.log("value " + v);
for (const [k, v] of pairs.entries()) console.log(k + "=" + v);
for (const [, v] of pairs) console.log("only " + v);
for (const [k] of pairs) console.log("just " + k);
const nested = new Map<string, number[]>([["a", [1, 2]], ["b", [3]]]);
for (const [name, [first]] of nested) console.log(name + first);
const closures: (() => string)[] = [];
for (const [k, v] of pairs) closures.push(() => k + v);
console.log(closures[0]() + closures[1]());
let [x, y] = [...fromArray];
console.log(x + y);
//= 2 11
//= 3 2 2 true
//= 0
//= 3,1,2 4,5 ban 3,1,2,9 3 one,two 11,2
//= 0,3,1,2,11,2,3,1,2,10
//= key one
//= key two
//= value 11
//= value 2
//= one=11
//= two=2
//= only 11
//= only 2
//= just one
//= just two
//= a1
//= b3
//= one11two2
//= 4

//# level 3 map and set, collections are fields values of unions and take callbacks
class Shape { area(): number { return 0; } }
class Circle extends Shape { r: number; constructor(r: number) { super(); this.r = r; } override area(): number { return 3 * this.r * this.r; } }
const shapes = new Map<string, Shape>();
shapes.set("c", new Circle(2)).set("s", new Shape());
let total = 0;
shapes.forEach((shape) => { total += shape.area(); });
shapes.forEach((shape, name, all) => console.log(name + " " + shape.area() + " " + all.size));
const set = new Set<string>(["x", "y"]);
set.forEach((value, again, whole) => console.log(value + again + whole.size));
console.log(total);
class Counter {
  counts = new Map<string, number>();
  add(word: string): void { this.counts.set(word, (this.counts.get(word) ?? 0) + 1); }
}
const counter = new Counter();
for (const w of "the cat and the hat and the bat".split(" ")) counter.add(w);
for (const [w, n] of counter.counts) console.log(w + " " + n);
interface Graph { edges: Map<string, string[]>; }
const graph: Graph = { edges: new Map<string, string[]>() };
graph.edges.set("a", ["b", "c"]).set("b", ["c"]);
for (const [from, to] of graph.edges) console.log(from + "->" + to.join(""));
const tree = new Map<string, Map<string, number>>();
tree.set("x", new Map<string, number>([["y", 2]]));
console.log(tree.get("x")!.get("y") + " " + (tree.get("z") === undefined));
let maybe: Map<string, number> | undefined;
console.log(maybe?.get("q"));
maybe = new Map<string, number>([["q", 4]]);
if (maybe) console.log(maybe.size + " " + maybe.get("q"));
const a = new Set<number>(), b = new Set<number>();
console.log((a === b) + " " + (a === a));
//= c 12 2
//= s 0 2
//= xx2
//= yy2
//= 12
//= the 3
//= cat 1
//= and 2
//= hat 1
//= bat 1
//= a->bc
//= b->c
//= 2 true
//= undefined
//= 1 4
//= false true

//# level 3 map and set, dictionary entries retain string keys and values
const counts: Record<string, number> = { b: 2, a: 1 };
const tables = new Map<string, Record<string, number>>();
tables.set("counts", counts);
console.log(tables.get("counts")!.a);
for (const [key, value] of Object.entries(counts)) console.log(key + " " + value);
//= 1
//= b 2
//= a 1

//# level 3 map and set, entries are fresh fixed tuples in insertion order
function pair(s: string, n: number): [string, number] { return [s, n]; }
class Row { cells: [string, number] = pair("initial", 0); }
function show(p: [string, number]): void { const [k, v] = p; console.log(k + "=" + (v + 1)); }
const m = new Map<string, number>([["a", 1], ["b", 2]]);
const copy: [string, number][] = [...m.entries()];
copy[0][1] = 10;
const row = new Row();
row.cells = copy[0];
show(row.cells);
for (const [key, value] of [...m]) console.log(key + value);
for (const entry of m) show(entry);
console.log([...m.entries()][1][0] + " " + Array.from(m)[0][1] + " " + m.get("a"));
//= a=11
//= a1
//= b2
//= a=2
//= b=3
//= b 1 1

//# map and set, exported key parameters require equality across projects
import { contains } from "Keys/keys.ts";
console.log(contains("topic"));
//@ Keys/keys.ts
function present<T>(key: T): boolean { return new Set<T>([key]).has(key); }
export function contains<K extends string>(key: K): boolean { return present(key); }
//= true

//# map and set, from entries replaces values at their first insertion position
const pairs: [string, number][] = [["b", 1], ["a", 2], ["b", 3]];
const dict = Object.fromEntries(pairs.map(([key, n]) => [key, n * 2]));
for (const [key, value] of Object.entries(dict)) console.log(key + " " + value);
const literal = Object.fromEntries([["first", 42]]);
console.log(literal.first);
//= b 6
//= a 4
//= 42

//# map and set, generic cache refreshes and evicts the oldest entry
class Entry<V> { value: V; constructor(value: V) { this.value = value; } }
class Cache<K, V> {
  items = new Map<K, Entry<V>>();
  put(k: K, v: V): void {
    this.items.delete(k);
    this.items.set(k, new Entry(v));
    if (this.items.size > 2) {
      for (const key of this.items.keys()) { this.items.delete(key); break; }
    }
  }
  get(k: K): V | undefined {
    const entry = this.items.get(k);
    if (entry === undefined) return undefined;
    this.items.delete(k);
    this.items.set(k, entry);
    return entry.value;
  }
}
const c = new Cache<string, number>();
c.put("a", 1); c.put("b", 2); console.log(c.get("a"));
c.put("c", 3); console.log(c.get("b"), c.get("c"));
//= 1
//= undefined 3

//# level 3 map and set, generic entry positions keep their types and references
class Box<T> { value: T; constructor(v: T) { this.value = v; } }
function visit<K, V>(m: Map<K, V>, f: (k: K, v: V) => void): void {
  const pairs = [...m];
  for (const [k, v] of pairs) f(k, v);
}
function entries<K,V>(m: Map<K,V>): [K,V][] { return [...m]; }
function pair<K,V>(k: K, v: V): [K,V] { return [k, v]; }
function groups<T>(m: Map<string, T[]>): T {
  const [key, row] = [...m][0];
  console.log(key + " " + row.length);
  return row[0];
}
const grouped = new Map<string, number[]>([["g", [9, 7]]]);
console.log(groups(grouped));
const numbers = entries(new Map<number, number>([[4, 3]]));
const tuple = pair(2, 3);
console.log(numbers[0][0], numbers[0][1], tuple[0] + tuple[1]);
const b = new Box(7);
const m = new Map<string, Box<number>>([["a", b]]);
const [key, value] = Array.from(m)[0];
console.log(key + value.value);
visit(m, (k, v) => console.log(k + " " + (v === b)));
const refs = new Set<Box<number>>([b, new Box(7), b]);
console.log(refs.size, refs.has(b));
const n = new Map<null, string>([[null, "null key"]]);
console.log([...n][0][1]);
//= g 2
//= 9
//= 4 3 5
//= a7
//= a true
//= 2 true
//= null key

//# map and set, generic fields preserve nullable type arguments
class Store<T> {
  map = new Map<T, T>();
  set = new Set<T>();
  put(k: T, v: T): void { this.map.set(k, v); this.set.add(k); }
}
const a = new Store<string>();
const b = new Store<string | null>();
a.put("key", "present");
b.put(null, "null key");
b.put("key", null);
console.log(a.map.get("key"));
console.log(b.map.get(null));
console.log(b.set.has(null), b.map.get("key") == null);
//= present
//= null key
//= true true

//# level 3 map and set, generic groups and counts use the instantiated key equality
function groupBy<T, K>(xs: T[], key: (x: T) => K): Map<K, T[]> {
  const m = new Map<K, T[]>();
  for (const x of xs) {
    const k = key(x);
    const group = m.get(k);
    if (group === undefined) m.set(k, [x]);
    else group.push(x);
  }
  return m;
}
function countBy<K>(keys: K[]): Map<K, number> {
  const counts = new Map<K, number>();
  for (const k of keys) counts.set(k, (counts.get(k) ?? 0) + 1);
  return counts;
}
function unique<K>(xs: K[]): Set<K> { return new Set<K>(xs); }
const words = groupBy(["a", "bb", "c"], w => w.length);
console.log(words.get(1)!.join(",") + " " + words.get(2)!.join(","));
const n = countBy([NaN, 0 / 0, -0, 0]);
console.log(n.size, n.get(NaN), n.get(0));
interface Label { text: string; }
const x: Label = { text: "key" }, y: Label = { text: "key" };
console.log(unique([x, y, x]).size);
//= a,c bb
//= 2 2 2
//= 2

//# map and set, iteration reads the collection as it goes
const m = new Map<number, string>([[1, "a"], [2, "b"], [3, "c"]]);
for (const [k, v] of m) {
  console.log(k + v);
  if (k === 1) { m.delete(2); m.set(4, "d"); }
  if (k === 3) { m.delete(1); m.set(1, "again"); }
  m.set(k, v + "!");
}
console.log([...m.values()].join(" "));
const s = new Set<string>(["x", "y", "z"]);
for (const e of s) {
  console.log("visit " + e);
  if (e === "x") { s.clear(); s.add("q"); }
}
console.log(s.size);
const grow = new Set<number>([0]);
let visits = 0;
for (const n of grow) { visits++; if (n < 40) grow.add(n + 1); }
console.log(visits + " " + grow.size);
const churn = new Map<number, number>();
for (let i = 0; i < 12; i++) churn.set(i, i * i);
let total = 0;
for (const [k, v] of churn) {
  total += v;
  if (k % 2 === 0) churn.delete(k + 1);
  for (let j = 0; j < 6; j++) { churn.set(1000 + j, 0); churn.delete(1000 + j); }
}
console.log(total + " " + churn.size);
const each = new Map<string, number>([["a", 1], ["b", 2]]);
each.forEach((v, k) => { console.log(k + v); if (k === "a") { each.set("c", 3); each.delete("b"); } });
const done = new Set<number>([1, 2]);
for (const x of done) { if (x === 2) break; console.log("first " + x); }
const it = new Set<number>([5, 6, 7]);
for (const x of it.values()) { if (x === 6) continue; console.log("value " + x); }
//= 1a
//= 3c
//= 4d
//= 1again
//= c! d again!
//= visit x
//= visit q
//= 1
//= 41 41
//= 220 6
//= a1
//= c3
//= first 1
//= value 5
//= value 7

//# level 3 map and set, linked class keys and record values keep their types
import {Point, type Size, Square, sizeOf} from "Shapes/shapes.ts";
const point = new Point(1, 2);
const m = new Map<Point, Size>();
m.set(point, sizeOf(new Square(3)));
const [k, value] = [...m][0];
console.log(k === point, m.has(point), value.width, m.get(k)!.height);
//@ Shapes/shapes.ts
export class Point { constructor(readonly x: number, readonly y: number) {} }
export interface Size { readonly width: number; readonly height: number }
export class Square { constructor(readonly side: number) {} }
export function sizeOf(square: Square): Size { return { width: square.side, height: square.side }; }
//= true true 3 3

//# map and set, maps and sets keep insertion order and replace values in place
const m = new Map<string, number>();
console.log(m.size);
m.set("b", 2).set("a", 1).set("c", 3);
m.set("b", 20);
console.log(m.size + " " + m.get("b") + " " + m.get("z") + " " + m.has("a") + " " + m.has("z"));
console.log([...m.keys()].join(",") + " " + [...m.values()].join(","));
console.log(m.delete("b") + " " + m.delete("b") + " " + m.size);
m.set("b", 200);
console.log([...m.keys()].join(","));
const same = m.set("d", 4);
console.log(same === m);
m.clear();
console.log(m.size + " " + m.has("a") + " " + [...m.keys()].length);
m.set("x", 9);
console.log(m.get("x"));
const s = new Set<string>();
console.log((s.add("p") === s) + " " + s.add("p").size + " " + s.has("p") + " " + s.delete("q"));
//= 0
//= 3 20 undefined true false
//= b,a,c 20,1,3
//= true false 2
//= a,c,b
//= true
//= 0 false 0
//= 9
//= true 1 true false

//# level 3 map and set, stored entries survive changes to the map
const m = new Map<string, number>([["a", 1], ["b", 2]]);
const snapshot = [...m.entries()];
m.clear();
m.set("c", 3);
console.log(snapshot.length, snapshot[0][1], snapshot[1][0]);
//= 2 1 b

//# level 3 map and set, task values keep their identity across entries
async function run(): Promise<void> {
  const p = Promise.resolve(4);
  const m = new Map<string, Promise<number>>();
  m.set("key", p);
  const [key, value] = [...m][0];
  console.log(value === p, await value, await m.get(key)!);
}
await run();
//= true 4 4

//# level 3 map and set, topic bus shares its signals across lookups
class Signal<T> {
  listeners: ((v: T) => void)[] = [];
  emit(v: T): void { for (const listener of this.listeners) listener(v); }
}
class Bus {
  topics = new Map<string, Signal<string>>();
  on(topic: string, cb: (s: string) => void): void {
    const signal = this.topics.get(topic) ?? new Signal<string>();
    signal.listeners.push(cb);
    this.topics.set(topic, signal);
  }
}
const b = new Bus();
b.on("news", s => console.log("first " + s));
b.on("news", s => console.log("second " + s));
b.topics.get("news")!.emit("today");
//= first today
//= second today

//# level 2 Refused for implicitly converting an object to text or a number — object text, a generic classes to string is called at its instantiation
interface Showable {
  toString(): string;
}
class Stack<T> {
  private items: T[] = [];
  push(item: T): void {
    this.items.push(item);
  }
  toString(): string {
    return `Stack(${this.items.length})`;
  }
}
class Tag implements Showable {
  constructor(readonly t: string) {}
  toString(): string {
    return `#${this.t}`;
  }
}
function show<T extends Showable>(value: T): string {
  return `[${value}]`;
}
function forward<U extends Showable>(value: U): string { return show(value); }
const s = new Stack<number>();
s.push(1);
s.push(2);
console.log(`${s} ${String(new Stack<string>())}`);
console.log(forward(new Tag("ts")));
class Base { toString<T extends number>(): string { return "base"; } }
class Derived extends Base { override toString<T extends number>(): string { return "derived"; } }
function text(b: Base): string { return String(b); }
class DefaultText { toString<T = number>(): string { return "default"; } }
class P { toString<T>(): string { return "p"; } }
console.log(text(new Derived()) + " " + String(new DefaultText()) + " " + String(new P()));
//! Implicitly converting an object to text or a number is not in Caldril at level 2. Read a field or call a conversion method explicitly.

//# object text, a template calls the declared to string and an override is called
class Shape {
  constructor(readonly name: string) {}
  toString(): string {
    return `shape ${this.name}`;
  }
}
class Circle extends Shape {
  constructor(readonly r: number) {
    super("circle");
  }
  override toString(): string {
    return `circle r=${this.r} (${super.toString()})`;
  }
}
class Dot extends Circle {
  constructor() {
    super(0);
  }
}
const shapes: Shape[] = [new Shape("blob"), new Circle(2), new Dot()];
for (const s of shapes) console.log(`[${s}] ${String(s)}`);
const c = new Circle(1.5);
console.log(`${c}`.length + " " + (String(c) === `${c}`));
//= [shape blob] shape blob
//= [circle r=2 (shape circle)] circle r=2 (shape circle)
//= [circle r=0 (shape circle)] circle r=0 (shape circle)
//= 27 true

//# level 2 Refused for implicitly converting an object to text or a number — object text, a views to string is called through the view
interface Named {
  toString(): string;
}
type Labelled = { label: string; toString: () => string };
class Planet implements Named {
  constructor(private readonly title: string) {}
  toString(): string {
    return `planet ${this.title}`;
  }
}
const named: Named[] = [new Planet("mars"), new Planet("venus")];
for (const n of named) console.log(`<${n}>`);
const l: Labelled = { label: "x", toString: () => "labelled" };
console.log(`${l} ${String(l)}`);
//! Implicitly converting an object to text or a number is not in Caldril at level 2. Read a field or call a conversion method explicitly.
//! Implicitly converting an object to text or a number is not in Caldril at level 2. Read a field or call a conversion method explicitly.

//# level 2 Refused for implicitly converting an object to text or a number — object text, an errors text is its name and message
class ParseError extends Error {
  constructor(readonly line: number, message: string) {
    super(message);
    this.name = "ParseError";
  }
  override toString(): string {
    return `${super.toString()} at line ${this.line}`;
  }
}
class Quiet extends Error {}
console.log(`${new Error("x")}|${new Error()}|${new TypeError("t")}|${new RangeError("r")}`);
console.log(String(new Quiet("q")) + " " + new Quiet("q").toString());
try {
  throw new ParseError(3, "unexpected token");
} catch (e) {
  if (e instanceof Error) console.log(`caught ${e} ${e.toString()}`);
}
const unnamed = new Error("only the message");
unnamed.name = "";
console.log(`${unnamed}`);
//! Implicitly converting an object to text or a number is not in Caldril at level 2. Read a field or call a conversion method explicitly.
//! Implicitly converting an object to text or a number is not in Caldril at level 2. Read a field or call a conversion method explicitly.
//! Implicitly converting an object to text or a number is not in Caldril at level 2. Read a field or call a conversion method explicitly.
//! Implicitly converting an object to text or a number is not in Caldril at level 2. Read a field or call a conversion method explicitly.
//! Implicitly converting an object to text or a number is not in Caldril at level 2. Read a field or call a conversion method explicitly.
//! Implicitly converting an object to text or a number is not in Caldril at level 2. Read a field or call a conversion method explicitly.

//# level 2 Refused for assuming an undeclared optional member has the requested type — object text, an errors to string dispatches through views and unions
interface Describable {
  toString(): string;
}
class Oops extends Error {
  constructor(readonly code: number) {
    super("oops");
  }
}
class Loud extends Error {
  override toString(): string {
    return `LOUD ${this.message}`;
  }
}
const ds: Describable[] = [new Error("base"), new Oops(1), new Loud("x")];
for (const d of ds) console.log(`${d}`);
function show(x: Error | string | number): string {
  return `<${x}>`;
}
console.log(show(new RangeError("r")) + show("s") + show(3));
const err: Error = new Loud("y");
console.log(err.toString());
console.log(`${new Oops(2).toString()}`);
//! Assuming an undeclared optional member has the requested type is not in Caldril at level 2. The source type is 'Error' and the destination is 'Describable'. Declare the optional member in the source type.
//! Keeping a narrowed object type while another reference can change it is not in Caldril at level 2. The source type is 'Oops' and the destination is 'Describable' at 'toString'. Use a readonly view with stable member types.
//! Implicitly converting an object to text or a number is not in Caldril at level 2. Read a field or call a conversion method explicitly.
//! Implicitly converting an object to text or a number is not in Caldril at level 2. Read a field or call a conversion method explicitly.

//# object text, an implicit call supplies defaults and an empty rest array
class Label {
  toString(prefix = "label", ...items: number[]): string { return prefix + items.length; }
}
console.log(`${new Label()} ${String(new Label())}`);
//= label0 label0

//# level 2 Refused for implicitly converting an object to text or a number — object text, another projects text method uses its exported slot
import { label } from "Labels/labels.ts";
console.log(`${label()} ${String(label())}`);
//@ Labels/labels.ts
export class Label { toString(): string { return "base"; } }
class Special extends Label { override toString(): string { return "special"; } }
export function label(): Label { return new Special(); }
//! Implicitly converting an object to text or a number is not in Caldril at level 2. Read a field or call a conversion method explicitly.

//# level 2 Refused for implicitly converting an object to text or a number — object text, callable properties and union views use their declared members
class Field {
  toString = (): string => "field";
}
class Getter {
  get toString(): () => string { return () => "getter"; }
}
interface Left { left: number; toString(): string; }
interface Right { right: number; toString(): string; }
class L implements Left {
  left = 1;
  toString(): string { return "left"; }
}
class R implements Right {
  right = 2;
  toString(): string { return "right"; }
}
function show(x: Left | Right | number): string { return String(x); }
const left: Left = new L();
const right: Right = new R();
console.log(`${new Field()} ${new Getter()} ${show(left)} ${show(right)} ${show(3)}`);
//! Implicitly converting an object to text or a number is not in Caldril at level 2. Read a field or call a conversion method explicitly.
//! Implicitly converting an object to text or a number is not in Caldril at level 2. Read a field or call a conversion method explicitly.

//# object text, each substitution is evaluated once left to right
const log: string[] = [];
let made = 0;
class Tick {
  constructor(readonly n: number) {}
  toString(): string {
    log.push(`text ${this.n}`);
    return `t${this.n}`;
  }
}
function next(): Tick {
  made++;
  log.push(`made ${made}`);
  return new Tick(made);
}
const line = `${next()}-${next()}-${next()}`;
console.log(line);
console.log(log.join(", "));
//= t1-t2-t3
//= made 1, text 1, made 2, text 2, made 3, text 3

//# object text, join calls each method after evaluating the separator
let calls = "";
class A { toString(): string { calls += "a"; return "A"; } }
class B extends A { override toString(): string { calls += "b"; return "B"; } }
interface Textual { toString(): string; }
function show<T extends Textual>(xs: T[]): string { return xs.join("|"); }
function separator(): string { calls += "s"; return "-"; }
const xs: A[] = [new B(), new A()];
console.log(xs.join(separator()) + " " + calls);
console.log(show(xs) + " " + calls);
const labels: { toString: () => string }[] = [{toString: () => "label"}];
console.log(labels.join());
//= B-A sba
//= B|A sbaba
//= label

//# object text, join dispatches at a union constraint
interface Label { toString(): string; }
class Mark { toString(): string { return "mark"; } }
function show<T extends number | Label>(xs: T[]): string { return xs.join("|"); }
console.log(show([123]) + " " + show([new Mark()]));
//= 123 mark

//# level 3 object text, join reads each element when it reaches its index
interface Label { toString: () => string; }
const xs: Label[] = [
    {toString: () => { xs[1] = {toString: () => "new"}; xs.push(xs[0]); return "first"; }},
    {toString: () => "old"}
];
console.log(xs.join("|") + " " + xs.length);
//= first|new 3

//# join keeps the separator after a conversion removes the next item.
interface Label { toString: () => string; }
const xs: Label[] = [
    {toString: () => { xs.pop(); return "first"; }},
    {toString: () => "second"}
];
console.log(xs.join("|"));
//= first|

//# level 2 Refused for implicitly converting an object to text or a number — object text, the absent value and unions are written member by member
class Money {
  constructor(readonly cents: number) {}
  toString(): string {
    return `$${(this.cents / 100).toFixed(2)}`;
  }
}
class Note {
  toString(): string {
    return "a note";
  }
}
let calls = 0;
class Counted {
  toString(): string {
    calls++;
    return "counted";
  }
}
let maybe: Money | undefined = undefined;
console.log(`${maybe} ${String(maybe)}`);
maybe = new Money(1999);
console.log(`${maybe} ${String(maybe)}`);
const mixed: (number | string | Money | Note)[] = [3, "three", new Money(300), new Note()];
console.log(mixed.map((m) => `${m}`).join(" / "));
let none: Counted | undefined;
console.log(`${none} ${none} ${calls}`);
//! Implicitly converting an object to text or a number is not in Caldril at level 2. Read a field or call a conversion method explicitly.
//! Implicitly converting an object to text or a number is not in Caldril at level 2. Read a field or call a conversion method explicitly.

//# runtime library, a callback may take fewer parameters or a base class of the element
class Shape {
  name: string;
  constructor(name: string) { this.name = name; }
  area(): number { return 0; }
}
class Square extends Shape {
  side: number;
  constructor(side: number) { super("square"); this.side = side; }
  override area(): number { return this.side * this.side; }
}
const squares = [new Square(3), new Square(1), new Square(2)];
squares.forEach((s: Shape) => console.log(s.name));
console.log(squares.map((s: Shape, i) => s.area() + i).join(","));
console.log(squares.filter((s: Shape) => s.area() > 1).length);
squares.sort((a: Shape, b: Shape) => a.area() - b.area());
console.log(squares.map(s => s.side).join(","));
console.log(squares.reduce((total: number, s: Shape) => total + s.area(), 0));
console.log([1, 2, 3].map(() => 0).join(","));
function double(n: number): number { return n * 2; }
console.log([1, 2, 3].map(double).join(","));
const offset = 10;
const shift = (n: number): number => n + offset;
console.log([1, 2].map(shift).join(","));
//= square
//= square
//= square
//= 9,2,6
//= 2
//= 1,2,3
//= 14
//= 0,0,0
//= 2,4,6
//= 11,12

//# runtime library, a fixed property can call a generic algorithm
function sorted<T>(xs: readonly T[], compare: (a: T, b: T) => number): T[] {
    return xs.slice().sort(compare);
}
interface Algorithm { sort: (xs: readonly number[]) => number[]; }
const algorithm: Algorithm = {sort: xs => sorted(xs, (a, b) => a - b)};
const {sort} = algorithm;
console.log(sort([3, 1, 2]).join());
//= 1,2,3

//# level 3 runtime library, a read outside traps and bad input fails
console.log("before");
const [x, y] = [1, 2].slice(1); console.log(x + y);
console.log("after");
//^ trap InvalidArray: main.ts:2:11: InRange

//# runtime library, a read outside traps and bad input fails
console.log("before");
const a: number[] = []; console.log(a.reduce((x, y) => x + y));
console.log("after");
//^ trap Caldril.TypeScript.Runtime.Error: Reduce of empty array with no initial value

//# level 3 runtime library, a readonly array is read through the same array
const xs = [3, 1, 2];
const view: readonly number[] = xs;
xs.push(4);
console.log(view.length + " " + view[3] + " " + view.map(x => x * 2).join(",") + " " + view.indexOf(1));
console.log(view.slice().sort((a, b) => a - b).join(",") + " " + view.join(","));
//= 4 4 6,2,4,8 1
//= 1,2,3,4 3,1,2,4

//# runtime library, a visiting method fixes the length when it starts
const xs = [1, 2, 3];
xs.forEach((x, i, a) => { if (i === 0) { a.push(4); } console.log(x); });
console.log(xs.length);
const ys = [1, 2, 3, 4];
let visited = 0;
ys.forEach(y => { visited++; if (ys.length > 2) { ys.pop(); } });
console.log(visited + " " + ys.length);
const zs = [1, 2, 3, 4];
console.log(zs.filter(z => { if (zs.length > 2) { zs.pop(); } return true; }).join(","));
const total = [1, 2, 3].reduce((sum, x, i, a) => { if (i === 1) { a.push(100); } return sum + x; }, 0);
console.log(total);
//= 1
//= 2
//= 3
//= 4
//= 2 2
//= 1,2
//= 6

//# runtime library, a word or a position is never negative zero
const [z, h] = [-0, -0.5]; console.log(1 / (new Int8Array([7]).lastIndexOf(7, h)), 1 / (new Float64Array([7]).lastIndexOf(7, z)), 1 / (Math.clz32(z) - 32));
//= Infinity Infinity Infinity

//# runtime library, a word or a position is never negative zero
const [z, h] = [-0, -0.5]; console.log(1 / ([7].indexOf(7, z)), 1 / ([7].indexOf(7, h)), 1 / (new Int8Array([7]).indexOf(7, z)));
//= Infinity Infinity Infinity

//# runtime library, all integer radices match recorded output at binary64 boundaries
for (let radix = 2; radix <= 36; radix++) {
    for (const n of [36, -9007199254740991, 9007199254740992, 1e24, Number.MAX_VALUE])
        console.log(n.toString(radix));
}
//= 100100
//= -11111111111111111111111111111111111111111111111111111
//= 100000000000000000000000000000000000000000000000000000
//= 11010011110000100001101111001110110011001110110110100000000000000000000000000000
//= 1111111111111111111111111111111111111111111111111111100000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000
//= 1100
//= -1121202011211211122211100012101111
//= 1121202011211211122211100012101112
//= 110112111011220022020121201011001100000000000000000
//= 10020200012020012100112000100111212000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000
//= 210
//= -133333333333333333333333333
//= 200000000000000000000000000
//= 3103300201233032303032312200000000000000
//= 33333333333333333333333333200000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000
//= 121
//= -33421042423033203202431
//= 33421042423033203202432
//= 13243332331000000000000000000000000
//= 1002300023323324340033120000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000
//= 100
//= -224404414114114022451
//= 224404414114114022452
//= 4305014311044014251220000000000
//= 1140122045135241430400000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000
//= 51
//= -5350140446150306053
//= 5350140446150306054
//= 21134501161546523613000000000
//= 42326224003605451334000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000
//= 44
//= -377777777777777777
//= 400000000000000000
//= 323604157166316664000000000
//= 177777777777777777400000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000
//= 40
//= -47664754584305344
//= 47664754584305345
//= 13474156266551130400000000
//= 106605205315010458000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000
//= 36
//= -9007199254740991
//= 9007199254740992
//= 1e+24
//= 1.7976931348623157e+308
//= 33
//= -2179a75830112627
//= 2179a75830112628
//= 1131488764073a1990000000
//= 100769640898419790000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000
//= 30
//= -702273685b77a27
//= 702273685b77a28
//= 198a1053628746a80000000
//= 4a617b880b332894000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000
//= 2a
//= -2397b7325802695
//= 2397b7325802696
//= 408054bb42cb7580000000
//= 65304160030876b0000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000
//= 28
//= -b4c34aaccadc63
//= b4c34aaccadc64
//= bd482934252ac40000000
//= c529b39612722a000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000
//= 26
//= -4964cdca1dc7b1
//= 4964cdca1dc7b2
//= 30198d3d93d3dc3000000
//= 14abd71665c0b8b00000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000
//= 24
//= -1fffffffffffff
//= 20000000000000
//= d3c21bcecceda0000000
//= fffffffffffff800000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000
//= 22
//= -f7ded8c9e1f8e
//= f7ded8c9e1f8f
//= 431e464cb48e0b000000
//= 46ad1b47adac12000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000
//= 20
//= -7e2c925c889fd
//= 7e2c925c889fe
//= 17789g8f3bef16000000
//= 52h011d73a643a0000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000
//= 1h
//= -416210bi7ca49
//= 416210bi7ca4a
//= 9b8h4icg1f4a5000000
//= 13b2ec94ic5g23000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000
//= 1g
//= -23jc3e8722c9b
//= 23jc3e8722c9c
//= 3g5hbb5000000000000
//= g5bed2f2ejg9c00000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000
//= 1f
//= -14f01e5ec7fda
//= 14f01e5ec7fdb
//= 1c60a06651ibb000000
//= 1acha263k6cjc00000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000
//= 1e
//= -f92hf53a8cc7
//= f92hf53a8cc8
//= f21ee2lc7gfe000000
//= 6k3ij4f45bi5i0000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000
//= 1d
//= -9a9i7gmkbfj5
//= 9a9i7gmkbfj6
//= 721a3jaf4kkl200000
//= 34a4c4a8903k10000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000
//= 1c
//= -5m1bec25hbd7
//= 5m1bec25hbd8
//= 3aci4bj321ji000000
//= 2madbj472f1000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000
//= 1b
//= -3jb4ed3h3aeg
//= 3jb4ed3h3aeh
//= 1hnidg000000000000
//= 52f0dhiej0hh00000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000
//= 1a
//= -2bko8jf78bb5
//= 2bko8jf78bb6
//= mo5cbfonf01e00000
//= g18aa975onig00000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000
//= 19
//= -1gk4mmhm95ad
//= 1gk4mmhm95ae
//= ced4o86gj40k00000
//= 36i5659e09ca000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000
//= 18
//= -12bd1h7b56h3
//= 12bd1h7b56h4
//= 704k5d98lgi800000
//= 10ia4ikf3jr2o000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000
//= 17
//= -lbpf6d7shia
//= lbpf6d7shib
//= 3spjqf9jjei500000
//= e4kg2kgf2kig0000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000
//= 16
//= -f7iboftrod1
//= f7iboftrod2
//= 29kmgckp8lna00000
//= a9e17ir6ifp600000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000
//= 15
//= -aukoap6ali7
//= aukoap6ali8
//= 1bj34ps4ioh400000
//= apcg9guhmkk9000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000
//= 14
//= -7vvvvvvvvvv
//= 80000000000
//= qf11njmctmg00000
//= fvvvvvvvvvu00000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000
//= 13
//= -5t2d3e17rj7
//= 5t2d3e17rj8
//= gmig371eus100000
//= wnw5kdhg10h000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000
//= 12
//= -4cbreicjccv
//= 4cbreicjccw
//= amglkfk5sa000000
//= 2mx7ifckfa3q0000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000
//= 11
//= -399uaj5f5vv
//= 399uaj5f5vw
//= 6vk1872w0ql00000
//= 9n8uysujhvt000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000
//= 10
//= -2gosa7pa2gv
//= 2gosa7pa2gw
//= 4iuaj6s1qvc00000
//= 1a1e4vngaiqo0000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000

//# runtime library, an array of a union holds either member
const a = [1, "x", 2];
console.log(a.length);
for (const v of a) { if (typeof v === "string") { console.log("text " + v); } else { console.log(v + 1); } }
//= 3
//= 2
//= text x
//= 3

//# level 3 runtime library, array code composes with closures and calls
let [q1, q2] = [1, 2];
const r = () => q1 + q2;
q1 = 5;
console.log(r());
const arr = [10, 20];
function g(a: number[]): number[] { console.log("g"); return a; }
function i(): number { console.log("i"); return 1; }
g(arr)[i()] += 5;
g(arr)[0]++;
console.log(arr.join(","));
const nested = [[3, 1], [2]].map(row => row.slice().sort((a, b) => a - b).map(v => v * 10));
console.log(nested.map(row => row.join("+")).join(" "));
const counters = [1, 2, 3].map(start => { let n = start; return () => { n += 1; return n; }; });
console.log(counters.map(c => c() + c()).join(","));
const fs: ((n: number) => number)[] = [x => x + 1, x => x * 2];
console.log(fs.reduce((acc, f) => f(acc), 5));
const words = "the quick brown fox".split(" ");
console.log(words.map(w => w.charAt(0).toUpperCase() + w.slice(1)).join(" "));
console.log(words.filter(w => w.length > 3).map(w => w.length).reduce((a, b) => a + b, 0));
//= 7
//= g
//= i
//= g
//= 11,25
//= 10+30 20
//= 5,7,9
//= 12
//= The Quick Brown Fox
//= 10

//# level 3 runtime library, array destructuring has a static shape
let ys2: number[] = [];
const xs = [10, 20, 30, 40];
const [a, b, ...rest] = xs;
console.log(a + b + " " + rest.join(","));
const [, second, , fourth] = xs;
console.log(second + fourth);
const [p = 1, q = 2, r = 3, s = 4, t = 5] = xs;
console.log(`${p} ${q} ${r} ${s} ${t}`);
const [n, w] = [1, "one"];
console.log(w + n);
const [[g, h], [i]] = [[1, 2], [3]];
let u = 0;
let v = 0;
let z = 0;
[u, [v, z]] = [1, [u, 2]];
console.log(`${u} ${v} ${z}`);
[u = 5, , ...ys2] = [7, 8, 9];
console.log(u + " " + ys2.join(","));
console.log(g + h + i);
const pairs = [[1, 2], [3, 4]];
for (const [x, y] of pairs) console.log(x * y);
const [first, ...more] = [7, 8, 9].slice(0, 1);
console.log(first + " " + more.length);
let m = 1;
let k = 2;
[m, k] = [k, m];
console.log(`${m} ${k}`);
[m, k] = xs;
console.log(m + k);
const ys = [1, 2, 3];
[ys[0], ys[2]] = [ys[2], ys[0]];
console.log(ys.join(","));
let head = 0;
let tail: number[] = [];
[head, ...tail] = xs;
console.log(head + " " + tail.join(","));
const captured = [5, 6];
const [c1, c2] = captured;
const read = () => c1 + c2;
console.log(read());
//= 30 30,40
//= 60
//= 10 20 30 40 5
//= one1
//= 1 0 2
//= 7 9
//= 6
//= 2
//= 12
//= 7 0
//= 2 1
//= 30
//= 3,2,1
//= 10 20,30,40
//= 11

//# runtime library, array edits and search retain identity and order
const xs = [1, 2, 3];
const alias = xs;
console.log(xs.reverse() === alias);
console.log(xs.shift());
console.log(xs.unshift(...xs));
console.log(xs.splice(-3, 1, 7, 8).join());
console.log(alias.join());
console.log(xs.splice(1, 3).join());
console.log(xs.fill(9, -1) === alias);
console.log(xs.join());
console.log(xs.find(x => x > 1) ?? -1);
console.log(xs.findLast(x => x > 1) ?? -1);
console.log(xs.find(x => x < 0) === undefined);
console.log([[1, 2], [3]].flat().join());
console.log(xs.flatMap(x => [x, -x]).join());
//= true
//= 3
//= 4
//= 1
//= 2,7,8,2,1
//= 7,8,2
//= true
//= 2,9
//= 2
//= 9
//= true
//= 1,2,3
//= 2,-2,9,-9

//# level 3 runtime library, array literals are indexed measured and written
const xs = [1.5, 2, 3];
const words: string[] = ["a", "b"];
const flags = [true, false];
const grid: number[][] = [[1, 2], [3, 4, 5], []];
xs[1] = 20;
xs[2] += 0.5;
xs[0]++;
words[0] = words[1] + "!";
grid[1][0] *= 10;
console.log(xs[0] + xs[1] + xs[2]);
console.log(xs.length + words.length + flags.length);
console.log(words[0] + words[1]);
console.log(flags[0] && !flags[1]);
console.log(grid.length + grid[1].length + grid[2].length);
console.log(grid[1][0] + grid[0][1]);
const same = xs;
same[0] = -1;
console.log(xs[0]);
console.log(xs === same && xs !== xs.slice());
const empty: number[] = [];
console.log(empty.length);
//= 26
//= 7
//= b!b
//= true
//= 6
//= 32
//= -1
//= true
//= 0

//# level 3 runtime library, arrays are fields parameters and results
class Stack {
  items: number[] = [];
  push(value: number): void { this.items.push(value); }
  pop(): number { return this.items.pop()!; }
  size(): number { return this.items.length; }
}
const stack = new Stack();
stack.push(1);
stack.push(2);
stack.push(3);
console.log(stack.pop() + stack.pop());
console.log(stack.size());
function range(n: number): number[] {
  const out: number[] = [];
  for (let i = 0; i < n; i++) out.push(i);
  return out;
}
function sum(values: number[]): number {
  let total = 0;
  for (const v of values) total += v;
  return total;
}
console.log(sum(range(5)));
const apply = (values: number[], f: (n: number) => number): number[] => values.map(f);
console.log(apply([1, 2], n => n * n).join(","));
const matrix: string[][] = [];
for (let r = 0; r < 2; r++) {
  const row: string[] = [];
  for (let c = 0; c < 3; c++) row.push(`${r}${c}`);
  matrix.push(row);
}
console.log(matrix.map(row => row.join(" ")).join(" / "));
//= 5
//= 1
//= 10
//= 1,4
//= 00 01 02 / 10 11 12

//# level 3 runtime library, arrays of a class hold its derived instances
class Animal {
  name: string;
  constructor(name: string) { this.name = name; }
  speak(): string { return "..."; }
}
class Dog extends Animal {
  constructor() { super("dog"); }
  override speak(): string { return "woof"; }
}
class Cat extends Animal {
  constructor() { super("cat"); }
  override speak(): string { return "meow"; }
}
const animals: Animal[] = [new Dog(), new Cat()];
animals.push(new Dog(), new Animal("fish"));
console.log(animals.map(a => a.name + ":" + a.speak()).join(" "));
const dog = new Dog();
animals[3] = dog;
console.log(animals.indexOf(dog) + " " + animals.includes(dog));
function names(list: Animal[]): string { return list.map(a => a.name).join(","); }
console.log(names([new Cat(), dog]));
//= dog:woof cat:meow dog:woof fish:...
//= 3 true
//= cat,dog

//# level 3 runtime library, asserting a missing dictionary entry traps
const d: Record<string, string> = {}; console.log(d['missing']!);
//^ trap TypeMismatch: main.ts:1:51: KeyPresent

//# level 3 runtime library, assigning length truncates the array in place
const xs = [1, 2, 3, 4, 5];
const alias = xs;
xs.length = 3;
console.log(xs.length + " " + alias.join(","));
xs.length -= 1;
console.log(xs.join(","));
xs.length--;
console.log(xs.join(",") + " " + xs.length);
xs.length = 1;
xs.length = 1;
console.log(xs.join(","));
xs.length = -0;
console.log(xs.length);
xs.push(7, 8);
console.log(xs.join(","));
class Stack { items: string[] = ["a", "b", "c"]; clear(): void { this.items.length = 0; } }
const st = new Stack();
st.clear();
console.log(st.items.length);
try { xs.length = -1; } catch (e) { if (e instanceof Error) console.log(e.message); }
try { xs.length = 1.5; } catch (e) { if (e instanceof Error) console.log(e.message); }
console.log(xs.length);
//= 3 1,2,3
//= 1,2
//= 1 1
//= 1
//= 0
//= 7,8
//= 0
//= Invalid array length
//= Invalid array length
//= 2

//# runtime library, at and code point at give undefined outside
class Sq { side: number; constructor(side: number) { this.side = side; } }
const s = "aé";
const xs = [10, 20, 30];
const shapes = [new Sq(2), new Sq(3)];
console.log((s.at(1) ?? "none") + " " + (s.at(-1) ?? "none") + " " + (s.at(2) ?? "none") + " " + (s.at(-3) === undefined));
console.log((s.codePointAt(1) ?? -1) + " " + (s.codePointAt(2) === undefined) + " " + (s.codePointAt(-1) ?? -1));
console.log((xs.at(0) ?? -1) + " " + (xs.at(-1) ?? -1) + " " + (xs.at(1.7) ?? -1) + " " + (xs.at(3) ?? -1) + " " + (xs.at(-4) === undefined));
const first = shapes.at(0);
if (first !== undefined) console.log(first.side);
const last = shapes.at(-1);
console.log((last === undefined ? 0 : last.side) + " " + (shapes.at(2) === undefined));
const view: readonly number[] = xs;
console.log((view.at(-2) ?? -1) + " " + (["x", "y"].at(-2) ?? "none") + " " + ([true].at(0) ?? false));
//= é é none true
//= 233 true -1
//= 10 30 20 -1 true
//= 2
//= 3 true
//= 20 x true

//# runtime library, callbacks see the element its index and the array
const xs = [3, 1, 4, 1, 5];
xs.forEach((x, i) => console.log(`${i}:${x}`));
console.log(xs.map(x => x * 2).join(","));
console.log(xs.map((x, i, all) => x + i * all.length).join(","));
console.log(xs.map(x => `<${x}>`).join(""));
console.log(xs.map(x => x > 2).join(","));
console.log(xs.filter(x => x !== 1).join(","));
console.log(xs.filter((x, i) => i % 2 === 0).join(","));
console.log(xs.some(x => x > 4) + " " + xs.some(x => x > 5));
console.log(xs.every(x => x > 0) + " " + xs.every(x => x > 1));
console.log(xs.findIndex(x => x === 1) + " " + xs.findIndex(x => x === 9));
console.log(xs.reduce((sum, x) => sum + x));
console.log(xs.reduce((sum, x) => sum + x, 100));
console.log(xs.reduce((text, x, i) => text + i + "=" + x + ";", ""));
console.log(xs.reduce((best, x) => (x > best ? x : best)));
console.log(["ab", "c", "def"].map(w => w.length).reduce((a, b) => a * b, 1));
const empty: number[] = [];
console.log(empty.map(x => x).length + " " + empty.some(x => x > 0) + " " + empty.every(x => x > 0) + " " + empty.reduce((a, b) => a + b, 7));
let calls = 0;
const counted = [1, 2, 3].some(x => { calls++; return x === 2; });
console.log(counted + " " + calls);
//= 0:3
//= 1:1
//= 2:4
//= 3:1
//= 4:5
//= 6,2,8,2,10
//= 3,6,14,16,25
//= <3><1><4><1><5>
//= true,false,true,false,true
//= 3,4,5
//= 3,4,5
//= true false
//= true false
//= 1 -1
//= 14
//= 114
//= 0=3;1=1;2=4;3=1;4=5;
//= 5
//= 6
//= 0 false true 7
//= true 2

//# level 3 runtime library, construct and copy arrays
const nums = Array.of(4, 2, 1);
const copy = Array.from(nums);
nums[0] = 0;
console.log(copy.includes(4));
console.log(copy.indexOf(2));
console.log(copy.findIndex(x => x === 1));
console.log(Array.from("a😀b").join("|"));
const set = new Set<number>([1, 1, 3]);
console.log(Array.from(set).join());
const map = new Map<string, number>([["first", 7], ["second", 9]]);
console.log(Array.from(map.values()).join());
console.log(Array.from({length: 4}, (_, i) => i * 2).join());
console.log(Array.from(copy, (x, i) => x + i).join());
console.log(Array.isArray(nums));
console.log(Array.isArray("x"));
console.log(new Array<number>(2).fill(7).join());
//= true
//= 1
//= 2
//= a|😀|b
//= 1,3
//= 7,9
//= 0,2,4,6
//= 4,3,3
//= true
//= false
//= 7,7

//# runtime library, convert and replace
console.log(Number(" +12.25e1 "));
console.log(Number("-Infinity"));
console.log(Number.isNaN(Number("12.3xyz")));
console.log(Number.isNaN(Number("1e+")));
console.log(Number(true) + Number(false));
console.log(Number.parseFloat("3.5tail") + Number.parseInt("ff", 16));
console.log(Number.isFinite(Infinity));
console.log(Number.isInteger(3.5));
console.log("mississippi".replace("ss", "!"));
console.log("aaa".replaceAll("aa", "b"));
console.log("abc".replaceAll("", "-"));
console.log("".replace("", "hi"));
console.log("abc".split("|").join("|"));
console.log(" a ".trimStart().trimEnd().repeat(2).padStart(4, ".").padEnd(5, "!"));
//= 122.5
//= -Infinity
//= true
//= true
//= 1
//= 258.5
//= false
//= false
//= mi!issippi
//= ba
//= -a-b-c-
//= hi
//= abc
//= ..aa!

//# level 3 runtime library, dictionary reads distinguish missing and zero
type Counts = Record<string, number | undefined>;
function count(d: Counts, key: string): number {
    const n = d[key];
    return n === undefined ? -1 : n;
}
const counts: Counts = {zero: 0};
console.log(count(counts, "zero"), count(counts, "absent"), counts.absent);
function lookup<T>(d: Record<string, T | undefined>, key: string): T | undefined { return d[key]; }
console.log(lookup(counts, "absent") === undefined, lookup(counts, "zero")!);
counts.absent = 4;
console.log(counts.absent!);
const finite: Record<"one" | "two", number> = {one: 1, two: 2};
const array: number[] = [4];
const tuple: [number, string] = [8, "eight"];
const sum: number = finite.one + finite["two"] + array[0] + tuple[0];
console.log(sum);
//= 0 -1 undefined
//= true 0
//= 4
//= 15

//# runtime library, empty literals allocate at their inferred element type
function parts(root: boolean): string[] {
    const collected = [];
    collected.push("end");
    collected.unshift("start");
    const result = root ? [] : [...collected];
    result.push("tail");
    return result;
}
console.log(parts(false).join("/"));
console.log(parts(true).join("/"));
const mixed = [];
mixed.push(7);
mixed.push("eight");
console.log(mixed.join(","));
//= start/end/tail
//= tail
//= 7,eight

//# runtime library, for of visits arrays by index and strings by code point
const xs = [1, 2, 3];
let sum = 0;
for (const x of xs) {
  if (x === 2) continue;
  sum += x;
}
console.log(sum);
const grown = [1, 2];
for (const g of grown) {
  if (g < 4) grown.push(g + 2);
  console.log(g);
}
const fns: (() => number)[] = [];
for (const x of xs) fns.push(() => x * 10);
let last = 0;
for (let x of xs) { x = x + 1; last = x; }
console.log(fns.map(f => f()).join(",") + " " + last);
for (const ch of "ab😀é") console.log(ch);
let count = 0;
for (const c of "") count++;
console.log(count);
const grid = [[1, 2], [3]];
for (const row of grid) {
  for (const v of row) {
    if (v === 2) break;
    console.log(v);
  }
}
//= 4
//= 1
//= 2
//= 3
//= 4
//= 5
//= 10,20,30 4
//= a
//= b
//= 😀
//= é
//= 0
//= 1
//= 3

//# runtime library, format exact binary64
console.log((1.005).toFixed(2));
console.log((2.55).toFixed(1));
console.log((-1.25).toFixed(1));
console.log((0.9995).toPrecision(3));
console.log((9999).toExponential(2));
console.log((1e-7).toPrecision(3));
console.log((19.75).toFixed());
console.log((0.00001).toFixed(2));
console.log((0.5).toFixed(0));
console.log((0).toExponential(2));
console.log((0.1).toPrecision(75));
console.log(Number.MIN_VALUE.toExponential(20));
console.log(Number.MAX_VALUE.toPrecision(30));
//= 1.00
//= 2.5
//= -1.3
//= 1.00
//= 1.00e+4
//= 1.00e-7
//= 20
//= 0.00
//= 1
//= 0.00e+0
//= 0.100000000000000005551115123125782702118158340454101562500000000000000000000
//= 4.94065645841246544177e-324
//= 1.79769313486231570814527423732e+308

//# runtime library, includes uses same value zero and index of strict equality
const none: number[] = [];
const xs = [NaN, 1, -0, 2];
console.log(xs.includes(NaN));
console.log(xs.indexOf(NaN));
console.log(xs.includes(0));
console.log(xs.indexOf(0));
console.log(xs.includes(2, -1));
console.log(xs.includes(1, -1));
console.log(xs.indexOf(2, -1));
console.log(xs.indexOf(1, 2));
console.log(xs.indexOf(1, -100));
const words = ["a", "b", "a"];
console.log(words.indexOf("a", 1) + " " + words.includes("c"));
console.log([1, 2, 3].join() + "|" + [1, 2, 3].join(" - ") + "|" + ["x"].join("+") + "|" + none.join() + "|" + [true, false].join("&"));
console.log([0.1 + 0.2, 1e21, -0, 1e-7].join(" "));
//= true
//= -1
//= true
//= 2
//= true
//= false
//= 3
//= -1
//= 1
//= 2 false
//= 1,2,3|1 - 2 - 3|x||true&false
//= 0.30000000000000004 1e+21 0 1e-7

//# runtime library, integer radices use binary64 digits
for (const r of [2, 3, 7, 16, 36]) console.log((1e24).toString(r));
console.log(`${(-255).toString(16)} ${(35).toString(36)} ${(-0).toString(2)}`);
console.log(`${(1.25).toString(10)} ${(1.25).toString()} ${(-0).toString()}`);
console.log(`${(1 / 0).toString(3)} ${(0 / 0).toString(2)}`);
//= 11010011110000100001101111001110110011001110110110100000000000000000000000000000
//= 110112111011220022020121201011001100000000000000000
//= 21134501161546523613000000000
//= d3c21bcecceda0000000
//= 4iuaj6s1qvc00000
//= -ff z 0
//= 1.25 1.25 0
//= Infinity NaN

//# Number.toString truncates the radix and converts fractions.
for (const r of [1, 37, 2.5, 0 / 0, 16]) {
    try { console.log((2.5).toString(r)); }
    catch (e) { if (e instanceof RangeError) console.log(e.message); }
}
//= Invalid radix
//= Invalid radix
//= 10.1
//= Invalid radix
//= 2.8

//# runtime library, join profile tasks
async function work(x: number): Promise<number> { return x * 2; }
const tasks = [work(3), Promise.resolve(1)];
const all = Promise.all(tasks);
tasks[0] = work(7);
console.log((await all).join());
const p = Promise.resolve(4);
console.log(Promise.resolve(p) === p);
console.log(await p);
await Promise.resolve();
const set = new Set<Promise<number>>([Promise.resolve(3), Promise.resolve(6)]);
console.log((await Promise.all(set)).join());
const map = new Map<string, Promise<number>>([["a", p]]);
console.log((await Promise.all(map.values())).join());
const wide = await Promise.resolve<number | string>(4);
if (typeof wide === "number") console.log(wide + 1);
//= 6,1
//= true
//= 4
//= 3,6
//= 4
//= 5

//# level 3 runtime library, library edge cases
function convert(x: string | boolean): number { return Number(x); }
console.log(convert("2.5") + convert(true));
function sum(x: number[] | number): number {
    if (Array.isArray(x)) return x[0];
    return x;
}
console.log(sum([5]) + sum(3));
console.log([[[1, 2]], [[3]]].flat(2).join());
console.log([[1, 2]].flat(0)[0].join());
console.log([1, 2].flat().flatMap(x => x + 1).join());
function split(s: string | undefined): string { return "abba".split(s ?? ",", 2).join(":"); }
console.log(split(undefined));
console.log(split("b"));
console.log("ab".split(",", 0).length);
const d: Record<string, number> = {value: 3};
d.value = d.value! + 4;
console.log(d.value);
async function bad(e: Error): Promise<number> { throw e; }
const first = new Error("first");
try { await Promise.all([bad(first), bad(new Error("second"))]); }
catch (e) { if (e instanceof Error) console.log(e === first); }
const done = await Promise.all([Promise.resolve(), Promise.resolve()]);
console.log(done.length);
console.log(done[0] === undefined);
function fmt(d: number | undefined): string { return (2.5).toFixed(d); }
console.log(fmt(undefined) + ":" + fmt(2));
function pad(fill: string | undefined): string { return "x".padStart(3, fill); }
console.log(pad(undefined) + pad("0"));
const mixed: (number | string | undefined)[] = [1, "1", undefined, NaN];
console.log(mixed.includes(NaN));
console.log(mixed.indexOf(NaN));
console.log(mixed.indexOf(undefined));
const nullable: Record<string, string | undefined> = {a: undefined};
console.log(nullable.a === undefined);
const changing = [7, 8];
console.log(changing.find((v, i) => { changing[i] = 0; return true; }) ?? -1);
const empty = await Promise.all([]);
console.log(empty.length);
//= 3.5
//= 8
//= 1,2,3
//= 1,2
//= 2,3
//= abba
//= a:
//= 0
//= 7
//= true
//= 2
//= true
//= 3:2.50
//=   x00x
//= true
//= -1
//= 2
//= true
//= 7
//= 0

//# runtime library, math is the vms math
console.log(Math.floor(-1.5) + " " + Math.ceil(-1.5) + " " + Math.trunc(-1.7) + " " + Math.round(-1.5) + " " + Math.round(2.5) + " " + 1 / Math.round(-0.4));
console.log(Math.abs(-3) + " " + Math.abs(-0) + " " + Math.sign(-2) + " " + Math.sign(0) + " " + Math.sqrt(16) + " " + Math.cbrt(-27));
console.log(Math.pow(2, 10) + " " + Math.pow(2, 0.5) + " " + 2 ** -1);
console.log(Math.min() + " " + Math.max() + " " + Math.min(3, 1, 2) + " " + Math.max(1, 3, 2) + " " + Math.max(1, NaN) + " " + 1 / Math.min(0, -0) + " " + 1 / Math.max(-0, 0));
console.log(Math.sin(0) + " " + Math.cos(Math.PI) + " " + Math.tan(1) + " " + Math.asin(1) + " " + Math.acos(0.5) + " " + Math.atan(1) + " " + Math.atan2(1, -1));
console.log(Math.sinh(1) + " " + Math.cosh(1) + " " + Math.tanh(0.5) + " " + Math.asinh(1) + " " + Math.acosh(2) + " " + Math.atanh(0.5));
console.log(Math.exp(1) + " " + Math.expm1(1e-10) + " " + Math.log(10) + " " + Math.log1p(1e-10) + " " + Math.log2(1024) + " " + Math.log10(1e-3));
console.log(Math.E + " " + Math.LN10 + " " + Math.LN2 + " " + Math.LOG2E + " " + Math.LOG10E + " " + Math.PI + " " + Math.SQRT1_2 + " " + Math.SQRT2);
//= -2 -1 -1 -1 3 -Infinity
//= 3 0 -1 0 4 -3
//= 1024 1.4142135623730951 0.5
//= Infinity -Infinity 1 3 NaN -Infinity Infinity
//= 0 -1 1.5574077246549023 1.5707963267948966 1.0471975511965979 0.7853981633974483 2.356194490192345
//= 1.1752011936438014 1.5430806348152437 0.46211715726000974 0.881373587019543 1.3169578969248166 0.5493061443340548
//= 2.718281828459045 1.00000000005e-10 2.302585092994046 9.999999999500001e-11 10 -3
//= 2.718281828459045 2.302585092994046 0.6931471805599453 1.4426950408889634 0.4342944819032518 3.141592653589793 0.7071067811865476 1.4142135623730951

//# runtime library, math words and narrow floats
console.log(Math.hypot(3, 4));
console.log(Math.hypot(...[NaN, Infinity]));
console.log(Math.clz32(0) + Math.clz32(1));
console.log(Math.imul(0xffffffff, 0xffffffff));
console.log(Math.imul(-2147483648, 3));
console.log(Math.fround(1 + 2 ** -24));
console.log(Math.fround(1 + 3 * 2 ** -24));
console.log(Math.fround(1e-40));
console.log(Math.f16round(1.00048828125));
console.log(Math.f16round(65520));
//= 5
//= Infinity
//= 63
//= 1
//= -2147483648
//= 1
//= 1.000000238418579
//= 9.99994610111476e-41
//= 1
//= Infinity

//# runtime library, number and the global functions
console.log(Number.isInteger(5) + " " + Number.isInteger(5.5) + " " + Number.isInteger(Infinity) + " " + Number.isSafeInteger(2 ** 53) + " " + Number.isSafeInteger(2 ** 53 - 1));
console.log(Number.isFinite(1 / 0) + " " + Number.isFinite(1) + " " + Number.isNaN(0 / 0) + " " + Number.isNaN(1) + " " + isNaN(NaN) + " " + isFinite(-Infinity));
console.log(Number.EPSILON + " " + Number.MAX_SAFE_INTEGER + " " + Number.MIN_SAFE_INTEGER + " " + Number.MAX_VALUE + " " + Number.MIN_VALUE);
console.log(Number.POSITIVE_INFINITY + " " + Number.NEGATIVE_INFINITY + " " + Number.NaN + " " + NaN + " " + Infinity + " " + -Infinity);
console.log(parseInt("  -42abc") + " " + parseInt("ff", 16) + " " + parseInt("0x1A") + " " + parseInt("101", 2) + " " + parseInt("z", 36) + " " + parseInt("9", 37) + " " + parseInt("") + " " + parseInt("12", 0));
console.log(parseInt("123456789012345678901234567890") + " " + parseInt("-0") + " " + parseInt("  7"));
console.log(parseFloat("3.14xyz") + " " + parseFloat(".5") + " " + parseFloat("-Infinityx") + " " + parseFloat("1e400") + " " + parseFloat("1e-400") + " " + parseFloat("abc") + " " + parseFloat("  2e3 "));
console.log(Number.parseFloat("2.5") + Number.parseInt("7") + Number.parseInt("10", 8));
//= true false false false true
//= false true true false true false
//= 2.220446049250313e-16 9007199254740991 -9007199254740991 1.7976931348623157e+308 5e-324
//= Infinity -Infinity NaN NaN Infinity -Infinity
//= -42 255 26 5 35 NaN NaN 12
//= 1.2345678901234568e+29 0 7
//= 3.14 0.5 -Infinity Infinity 0 NaN 2000
//= 17.5

//# Large hexadecimal integers round to binary64 and reduce of an empty array throws.
try { console.log(parseInt("20000000000001", 16) === 2 ** 53); }
catch (e) {
    if (e instanceof Error) console.log(e instanceof RangeError, e.name, e.message);
}
const empty: number[] = [];
try { empty.reduce((a, b) => a + b); }
catch (e) {
    if (e instanceof TypeError) console.log(e instanceof Error, e.name, e.message);
}
//= true
//= true TypeError Reduce of empty array with no initial value

//# level 3 runtime library, profile library boundary values
console.log(Number.isNaN(Number("Infinity!")));
console.log(Number("-1e-999"));
console.log(Number.parseInt("20000000000000", 16));
try { console.log(Number.parseInt("20000000000001", 16)); }
catch (e) { if (e instanceof Error) console.log("too large"); }
console.log((-0).toFixed(2));
console.log((1e21).toFixed(1));
console.log("😀x".replaceAll("", "|"));
console.log("ab".replace("a", "$5"));
console.log(new Array<string>(3).join(":"));
console.log(new Array<boolean>(2).fill(false).join());
try { console.log((2).toFixed(-1)); } catch (e) { if (e instanceof RangeError) console.log(e.message); }
try { console.log(Math.imul(1.5, 2)); } catch (e) { if (e instanceof RangeError) console.log(e.message); }
function replace(text: string): string { return "aba".replaceAll("a", text); }
try { console.log(replace("$&")); } catch (e) { if (e instanceof RangeError) console.log("directive"); }
const rows: Record<string, string | undefined> = {};
console.log(rows["missing"]);
//= true
//= 0
//= 9007199254740992
//= too large
//= 0.00
//= 1000000000000000000000.0
//= |😀|x|
//= $5b
//= ::
//= false,false
//= Invalid digits for toFixed: use a whole number from 0 to 100.
//= Expected a 32-bit integer word
//= directive
//= undefined

//# runtime library, project map entries and visit live iterables
const m = new Map<number, string>([[1, "a"], [2, "b"]]);
const out = Array.from(m, ([key, value], index) => {
    if (index === 0) { m.delete(2); m.set(3, "c"); }
    return key + value + index;
});
console.log(out.join());
const size = {length: 1};
function makeMapper(): (v: undefined, i: number) => number {
    size.length = 3;
    return (_, i) => { size.length = 0; return i; };
}
console.log(Array.from(size, makeMapper()).join());
const list = [4, 1];
console.log(Array.from(list, (v, i) => { if (i === 0) list.push(6); return v; }).join());
const s = new Set<string>(["a", "b"]);
console.log(Array.from(s, (v, i) => { if (i === 0) s.add("c"); return v + i; }).join());
//= 1a0,3c1
//= 0,1,2
//= 4,1,6
//= a0,b1,c2

//# level 3 runtime library, push pop slice and concat work in place or copy
const a = [1, 2];
const alias = a;
console.log(a.push(3, 4));
console.log(alias.length);
console.log(a.push(...a));
console.log(alias.join(","));
console.log(a.pop());
console.log(a.length);
const s = a.slice(1, 3);
s[0] = 99;
console.log(s.join(",") + " " + a.join(","));
console.log(a.slice().join(",") + "|" + a.slice(-2).join(",") + "|" + a.slice(2, -1).join(",") + "|" + a.slice(5, 1).length);
console.log(a.slice(-100, 100).length + " " + a.slice(1.7).join(","));
const c = a.concat([7], [8, 9], []);
console.log(c.join(",") + " " + a.length);
console.log([0].concat(...[[1, 2], [3]]).join(","));
const copy = a.slice();
console.log(copy === a);
//= 4
//= 4
//= 8
//= 1,2,3,4,1,2,3,4
//= 4
//= 7
//= 99,3 1,2,3,4,1,2,3
//= 1,2,3,4,1,2,3|2,3|3,4,1,2|0
//= 7 2,3,4,1,2,3
//= 1,2,3,4,1,2,3,7,8,9 7
//= 0,1,2,3
//= false

//# level 3 runtime library, sort is stable in place and by text without a comparator
const words = ["pear", "fig", "apple", "kiwi", "date", "plum"];
const byLength = words.slice().sort((a, b) => a.length - b.length);
console.log(byLength.join(","));
console.log(words.slice().sort((a, b) => b.length - a.length).join(","));
const sorted = words.sort();
console.log(sorted === words);
console.log(words.join(","));
console.log(["😀", "\uE000", "z"].sort().join(","));
console.log([10, 9, 1, 100, 25, -5].sort((a, b) => a - b).join(","));
console.log([3, 2, 1].sort(() => 0).join(","));
console.log([2, 1].sort(() => NaN).join(","));
const one: number[] = [1];
console.log(one.sort((a, b) => b - a).join(","));
const many: number[] = [];
for (let i = 0; i < 100; i++) many.push((i * 37) % 101);
many.sort((a, b) => a - b);
let ordered = true;
for (let i = 1; i < many.length; i++) if (many[i - 1] > many[i]) ordered = false;
console.log(ordered + " " + many[0] + " " + many[99]);
//= fig,pear,kiwi,date,plum,apple
//= apple,pear,kiwi,date,plum,fig
//= true
//= apple,date,fig,kiwi,pear,plum
//= z,😀,
//= -5,1,9,10,25,100
//= 3,2,1
//= 2,1
//= 1
//= true 0 100

//# runtime library, spread splices arrays and copies when reached
const a = [1, 2];
const b = [3];
const all = [...a, 0, ...b, ...a];
console.log(all.join(","));
const copy = [...a];
copy.push(9);
console.log(a.join(",") + " " + copy.join(","));
const reached = [...a, a.push(5)];
console.log(reached.join(",") + " " + a.join(","));
console.log(Math.max(...all) + " " + Math.min(...all, -1));
const empty: number[] = [];
console.log([...empty].length + " " + [...empty, ...b].join(","));
console.log(String.fromCodePoint(...[72, 105]));
//= 1,2,0,3,1,2
//= 1,2 1,2,9
//= 1,2,3 1,2,5
//= 3 -1
//= 0 3
//= Hi

//# runtime library, string converts and templates join
console.log(String(1e21) + " " + String(0.1 + 0.2) + " " + String(-0) + " " + String(1000000) + " " + String(1e-7) + " " + String(true) + " " + String("s"));
const name = "world";
const n = 3;
console.log(`hello ${name}, ${n} + ${n} = ${n + n}; ${n > 2} ${1 / 3}`);
console.log(`${name}` + `` + `x${""}y`);
console.log(`a${n}${n}b` === "a33b");
console.log(`line one
line two`);
console.log(`tab\there \`tick\` \${literal} back\\slash \u00e9 \x41 \0end`.length);
console.log(`tab\there \`tick\` \${literal} back\\slash \u00e9 \u{1F600} \x41`);
console.log(`continued \
line`);
const parts = [1, 2].map(i => `<${i}>`);
console.log(parts.join(""));
//= 1e+21 0.30000000000000004 0 1000000 1e-7 true s
//= hello world, 3 + 3 = 6; true 0.3333333333333333
//= worldxy
//= true
//= line one
//= line two
//= 46
//= tab	here `tick` ${literal} back\slash é 😀 A
//= continued line
//= <1><2>

//# level 3 runtime library, string methods use profile defaults
const s = "  Hello, World  ";
const t = s.trim();
console.log(`[${t}] [${s.trimStart()}] [${s.trimEnd()}] [${"\t\n x \r".trim()}]`);
console.log(t.length + " " + t.charAt(1) + "[" + t.charAt(99) + "]" + t[0] + t[t.length - 1]);
console.log(t.slice(0, 5) + "|" + t.slice(-5) + "|" + t.slice(7, -1) + "|" + t.slice(3) + "|" + t.slice(5, 2) + "|");
console.log(t.substring(7) + "|" + t.substring(5, 0) + "|" + t.substring(-3, 2));
console.log(t.indexOf("o") + " " + t.indexOf("o", 5) + " " + t.indexOf("z") + " " + t.indexOf("") + " " + t.lastIndexOf("o") + " " + t.lastIndexOf("o", 5));
console.log(t.includes("World") + " " + t.includes("world") + " " + t.includes("H", 1));
console.log(t.startsWith("Hell") + " " + t.startsWith("World", 7) + " " + t.endsWith("ld") + " " + t.endsWith("Hello", 5));
console.log("7".padStart(3, "0") + " " + "ab".padEnd(5, "xy") + "|" + "x".padStart(3) + "|" + "long".padStart(2) + "|" + "a".padEnd(4, ""));
console.log("ab".repeat(3) + "[" + "x".repeat(0) + "]");
console.log(t.toLowerCase() + " " + t.toUpperCase());
console.log("a,b,,c".split(",").length + " " + "a,b,c".split(",", 2).join("+") + " " + "abc".split("").join(".") + " " + "abc".split("x").length + " " + "".split(",").length);
console.log(t.codePointAt(0)! + " " + t.at(0)! + t.at(-1)! + " " + t.at(1.9)!);
console.log(String.fromCodePoint(72, 105) + String.fromCodePoint(0x1F600) + String.fromCodePoint(233));
//= [Hello, World] [Hello, World  ] [  Hello, World] [x]
//= 12 e[]Hd
//= Hello|World|Worl|lo, World||
//= World|Hello|He
//= 4 8 -1 0 8 4
//= true false false
//= true true true true
//= 007 abxyx|  x|long|a
//= ababab[]
//= hello, world HELLO, WORLD
//= 4 a+b a.b.c 1 1
//= 72 Hd e
//= Hi😀é

//# runtime library, string spread from and iteration use code points
const s = "A😀e\u0301";
const a = ["<", ...s, ..."", ">"];
console.log(a.length, a.join("|"), Array.from(s).join("|"));
for (const point of s) console.log(point);
function copy<S extends string>(input: S): void {
    const wide: (number | string)[] = [0, ...input];
    let count = 0;
    for (const point of input) count++;
    console.log(count, wide.join("|"), Array.from(input).join("|"));
}
copy("😀x");
//= 6 <|A|😀|e|́|> A|😀|e|́
//= A
//= 😀
//= e
//= ́
//= 2 0|😀|x 😀|x

//# runtime library, sum precisely across binary64 range
console.log(Object.is(Math.sumPrecise([]), -0));
console.log(Object.is(Math.sumPrecise([-0, -0]), -0));
console.log(Object.is(Math.sumPrecise([-0, 0]), -0));
console.log(Math.sumPrecise([1e100, 1, -1e100]));
console.log(Math.sumPrecise([Number.MAX_VALUE, Number.MAX_VALUE, -Number.MAX_VALUE]));
console.log(Math.sumPrecise([-Number.MAX_VALUE, -Number.MAX_VALUE]));
console.log(Math.sumPrecise([Number.MIN_VALUE, -Number.MIN_VALUE]));
console.log(Math.sumPrecise([1, Number.EPSILON / 2]));
console.log(Math.sumPrecise([1, Number.EPSILON / 2, Number.MIN_VALUE]));
console.log(Math.sumPrecise(new Set<number>([1, 2, 3])));
const m = new Map<string, number>([["x", 8], ["y", -3]]);
console.log(Math.sumPrecise(m.values()));
console.log(Math.sumPrecise([Infinity, -Infinity]));
console.log(Math.sumPrecise([NaN, Infinity]));
//= true
//= true
//= false
//= 1
//= 1.7976931348623157e+308
//= -Infinity
//= 0
//= 1
//= 1.0000000000000002
//= 6
//= 5
//= NaN
//= NaN

//# runtime library, the program catches the library range error
const directive = "$&";
try { String.fromCodePoint(0xd800, -1); }
catch (e) {
    if (e instanceof RangeError) console.log(e instanceof Error, e.name, e.message);
}
//= true RangeError Invalid code point

//# A replacement directive expands only on a match.
const directive = "$&";
try { console.log("x".replaceAll("y", directive), "xy".replaceAll("y", directive)); }
catch (e) {
    if (e instanceof RangeError) console.log(e instanceof Error, e.name, e.message);
}
//= x xy

//# level 3 runtime library, utility type values
type Pair = { a: number; b: number };
function sum(x: number, y: number): number { return x + y; }
type Args = Parameters<typeof sum>;
const value: ReturnType<typeof sum> = sum(2, 4);
const a: Pick<Pair, "a"> = {a: value};
const b: Omit<Pair, "a"> = {b: 2};
const pair: Readonly<Pair> = {a: a.a, b: b.b};
const p: Partial<Pair> = {a: 3};
const req: Required<Partial<Pair>> = {a: 5, b: 4};
const n: NonNullable<number | null> = 7;
const arg: Args[0] = 5;
console.log(pair.a + pair.b + (p.a ?? 0) + req.a + n + arg);
const dict: Record<string, number> = {start: 2};
dict["end"] = 3;
dict["start"] = dict["start"]! + 4;
console.log(dict["start"]! + dict["end"]!);
//= 28
//= 9

//# statement, a comma in a for head runs both operands
let n = 0;
for (let i = 0; i < 3; i++, n++) { }
console.log(n);
let i = 0;
let j = 0;
for (i = 0, j = 5; i < 3; i++) { }
console.log(j);
let a = 0;
let b = 10;
for (; a < b; a++, b--) { }
console.log(a + " " + b);
let c = 0;
const value = (c++, c * 10);
console.log(value);
let m = 0;
while ((m++, m < 4)) { console.log("m " + m); }
console.log((console.log("left first"), 1));
//= 3
//= 5
//= 5 5
//= 10
//= m 1
//= m 2
//= m 3
//= left first
//= 1

//# statement, a do while runs its body before the condition
let once = 0;
do { once++; } while (once > 100);
console.log(once);
function countdown(n: number): number {
  let steps = 0;
  do {
    steps++;
    if (n === 2) { n -= 2; continue; }
    n--;
  } while (n > 0);
  return steps;
}
console.log(countdown(4));
console.log(countdown(0));
let readers: () => number = () => -1;
let r = 0;
do {
  const seen = r;
  if (r === 1) readers = () => seen;
  r++;
} while (r < 3);
console.log(readers());
//= 1
//= 3
//= 1
//= 1

//# statement, a switch falls through from the clause it enters
function classify(s: string): number {
  let r = 0;
  switch (s) {
    case "a":
    case "b":
      r += 10;
      break;
    default:
    case "c":
      r += 1000;
  }
  return r;
}
console.log(classify("a"));
console.log(classify("b"));
console.log(classify("c"));
console.log(classify("z"));
function none(x: number): string {
  let r = "unchanged";
  switch (x) { case 1: r = "one"; }
  return r;
}
console.log(none(5));
function flag(b: boolean): string { switch (true) { case b: return "yes"; default: return "no"; } }
console.log(flag(true));
console.log(flag(false));
class P { }
function which(p: P, first: P, second: P): number {
  switch (p) { case first: return 1; case second: return 2; }
  return 0;
}
const p1 = new P();
const p2 = new P();
console.log(which(p2, p1, p2));
console.log(which(new P(), p1, p2));
function nan(x: number): string { switch (x) { case 0 / 0: return "NaN matched"; case 0: return "zero"; default: return "other"; } }
console.log(nan(0 / 0));
console.log(nan(-0));
//= 10
//= 10
//= 1000
//= 1000
//= unchanged
//= yes
//= no
//= 2
//= 0
//= other
//= zero

//# statement, a switchs cases are evaluated in order until one matches
let log = "";
for (let i = 0; i < 6; i++) {
  switch (i % 3) {
    case 0:
      continue;
    case 1:
      log = log + "one" + i + " ";
      break;
    default:
      switch (i) {
        case 2: log = log + "inner2 "; break;
        default: log = log + "inner" + i + " ";
      }
  }
  log = log + "end" + i + " ";
}
console.log(log);
class Log {
  text: string = "";
  at(n: number): number { this.text = this.text + n + " "; return n; }
}
function pick(log: Log, v: number): string {
  switch (v) {
    case log.at(1): return "one";
    case log.at(2): return "two";
    default: return "other";
    case log.at(3): return "three";
  }
}
const first = new Log();
console.log(pick(first, 2) + ": " + first.text);
const second = new Log();
console.log(pick(second, 9) + ": " + second.text);
//= one1 end1 inner2 end2 one4 end4 inner5 end5 
//= two: 1 2 
//= other: 1 2 3 

//# level 2 statement, labelled jumps leave and continue the statement they name
function search(target: number): string {
  let found = "none";
  outer: for (let i = 0; i < 4; i++) {
    for (let j = 0; j < 4; j++) {
      try {
        if (i * j === target) { found = i + "," + j; break outer; }
        if (j > i) continue outer;
      } finally {
        console.log("visit " + i + j);
      }
    }
  }
  return found;
}
console.log(search(2));
let i = 0;
let s = "";
A: B: for (; i < 5; i++) {
  if (i === 1) continue A;
  if (i === 3) continue B;
  if (i === 4) break A;
  s = s + i;
}
console.log(s + " " + i);
let w = 0;
while (w < 5) {
  w++;
  block: {
    if (w === 3) break;
    if (w === 1) break block;
    console.log("in block " + w);
  }
  console.log("after block " + w);
}
let k = 0;
D: do {
  k++;
  for (let j = 0; j < 3; j++) { if (j === 1) continue D; console.log("k" + k + " j" + j); }
} while (k < 3);
console.log(k);
const ok = 1 > 0;
L: if (ok) { console.log("in if"); if (ok) break L; console.log("not reached"); }
//= visit 00
//= visit 01
//= visit 10
//= visit 11
//= visit 12
//= 1,2
//= 02 4
//= after block 1
//= in block 2
//= after block 2
//= k1 j0
//= k2 j0
//= k3 j0
//= 3
//= in if

//# level 2 statement, small statement forms run
let x: number;
const big = 3 > 2;
if (big) { x = 1; } else { x = 2; }
console.log(x);
let label: string;
switch (x) {
  case 1: label = "one"; break;
  default: label = "other";
}
console.log(label);
for (let k = 0; k < 2; k++) {
  let step: number;
  step = k * 10;
  console.log(step);
}
debugger;
interface Point { x: number; y: number }
type Count = number;
const count: Count = 7;
console.log(count);
//= 1
//= one
//= 0
//= 10
//= 7

//# tagged template, fresh array from a tag
const xs: string[] = ["a"];
const wide: (string | number)[] = xs.concat`b`;
wide.push(5);
console.log(xs.length, wide.length, typeof wide[1], typeof wide[2]);
//= 1 3 string number

//# tagged template, generic tag
function value<T>(s: readonly string[], v: T): T { return v; }
console.log(value`${21}` * 2);
//= 42

//# level 3 tagged template, imported tag
import { tag } from "Labels/labels.ts";
console.log(tag`unit=${"mm"}`);
//@ Labels/labels.ts
export function tag(s: TemplateStringsArray, v: string): string { return s.raw[0] + v; }
//= unit=mm

//# level 3 tagged template, local callable at initialization
const tag = (s: readonly string[], n: number) => s[0] + (n + 1) + s[1];
const label = tag`[${41}]`;
console.log(label);
//= [42]

//# level 3 tagged template, raw and cooked
function tag(s: TemplateStringsArray): string { return s[0] + "|" + s.raw[0]; }
console.log(tag`\x41`);
//= A|\x41

//# tagged template, raw library tag
console.log(String.raw`a\n${12}b`);
//= a\n12b

//# tagged template, substitution is an argument
class K { v = 1; }
function tag(s: TemplateStringsArray, k: K, m: Map<string, number>, u: unknown): number { return k.v + m.size; }
const u: unknown = new K();
console.log(tag`a${new K()}b${new Map([["a", 1]])}c${u}`);
//= 2

//# level 3 tested read, a declared place takes the default
const r: Record<string, number> = { a: 1 };
const words: Record<string, string> = {};
const xs: number[] = [];
const m = /a(b)?/.exec("a")!;
const entry: number | null = r["x"] ?? null;
const group: string | null = m[1] ?? null;
const position: number | null = xs[3] ?? null;
const chain: number | undefined = words["x"]?.length;
const other: { v: number | string } = { v: r["x"] ?? "none" };
const cast = (r["x"] ?? null) as number | null;
console.log(entry, group, position, chain, other.v, cast);
let later: string | null = "z";
later = words["x"] ?? null;
const chosen: string | null = m.length > 0 ? m[1] ?? null : null;
console.log(later, chosen);
class C { f: number | null = r["x"] ?? null; }
function p(a: number | null = r["x"] ?? null): number | null { return a; }
function back(k: string): number | string { return r[k] ?? "none"; }
const c = new C();
console.log(c.f, p(), back("a"), back("x"));
c.f = 5;
c.f = r["x"] ?? null;
console.log(c.f);
async function wait(k: string): Promise<number | null> { return r[k] ?? null; }
console.log(await wait("a"), await wait("x"));
function* each(): Generator<number | null> { yield r["x"] ?? null; }
for (const v of each()) console.log(v);
//= null null null undefined none null
//= null null
//= null null 1 none
//= null
//= 1 null
//= null

//# tested read, a default that never runs changes nothing
enum E { A, B }
const n: number = [1].length, s: string = "a", b: boolean = n === 1, m = new Map<string, number>(), o: { f: number } = { f: 2 };
const big: bigint = 5n, e: E = n === 1 ? E.B : E.A;
class P { toString() { return 'p'; } } const p = new P(); console.log(`${p ?? 1}`, String(p ?? 'z'));
//= p p

//# tested read, a default that never runs changes nothing
enum E { A, B }
const n: number = [1].length, s: string = "a", b: boolean = n === 1, m = new Map<string, number>(), o: { f: number } = { f: 2 };
const big: bigint = 5n, e: E = n === 1 ? E.B : E.A;
const f = <T extends number>(v: T) => { console.log(v ?? '-'); }; f(4);
//= 4

//# level 3 tested read, a position that must be there traps
const t: [string, number?] = ['a']; console.log(t[1]! + 1);
//^ trap TypeMismatch: main.ts:1:49: expected a value of type number

//# level 3 tested read, a position that must be there traps
const t: [number, ...string[]] = [1]; console.log(t[1]);
//^ trap InvalidArray: main.ts:1:51: InRange

//# level 3 tested read, a tested dictionary read is undefined for a missing key
class P { constructor(readonly n: number) {} twice(): number { return this.n * 2; } }
class Q extends P { }
const r: Record<string, number> = { a: 1 };
const [a, z] = ["a", "z"];
console.log(r[z] ?? r["y"] ?? 9, r[z] ?? r[a] ?? 9, (r[z]) ?? 3, r.z ?? 4, r[a] ?? 5);
console.log(r[z] === undefined, r[z] !== undefined, undefined === (r.z), r[a] === undefined, r.a !== undefined);
console.log(r[z] == null, r[z] != null, null == r.z, r[a] == null, r[z] == undefined);
const ps: Record<string, P> = { a: new P(2) };
console.log(ps[z]?.n ?? -1, ps[a]?.n ?? -1, ps.z?.twice() ?? -1, ps.a?.twice(), ps[z]?.n === undefined, ps[z]?.n == null);
console.log((ps[z] ?? new Q(8)).n, (ps[z] ?? ps[a]).n);
const fs: Record<string, () => number> = { a: () => 6 };
console.log(fs[z]?.() ?? 0, fs.a?.());
fs[z]?.();
const texts: Record<string, string> = { a: "x" };
console.log(texts[z] ?? "none", texts[z]?.length ?? 0, texts[z] === undefined ? "gone" : texts[z]);
const flags: Record<string, boolean> = { a: false };
console.log(flags[a] ?? true, flags[z] ?? true, flags.a === undefined);
const lists: Record<string, number[]> = { a: [1, 2] };
console.log(lists[z]?.length ?? 0, lists[a]?.[1], lists[z]?.[1] ?? 3, (lists[z] ?? []).length);
const maybe: Record<string, number> | undefined = r[a] === 1 ? r : undefined;
console.log(maybe?.[z] ?? 8, maybe?.a);
if (r[z] === undefined) r[z] = 12;
console.log(r[z]);
const counters: { [key: string]: { count: number } } = {};
(counters.q ??= { count: 0 }).count++;
console.log(counters.q.count, (counters.z ?? { count: 9 }).count, counters.z === undefined);
class Tally { counts: Record<string, number> = {}; add(k: string): void { this.counts[k] = (this.counts[k] ?? 0) + 1; } }
const tally = new Tally();
tally.add("p");
tally.add("p");
console.log(tally.counts.p);
const nested: Record<string, Record<string, number>> = { a: { b: 1 } };
console.log(nested[z]?.b ?? 5, nested[a]?.z ?? 2, nested[a]?.b);
//= 9 1 3 4 1
//= true false true false true
//= true false true false true
//= -1 2 -1 4 true true
//= 8 2
//= 0 6
//= none 0 gone
//= false true false
//= 0 2 3 0
//= 8 1
//= 12
//= 1 9 true
//= 2
//= 5 2 1

//# level 3 tested read, a tested position is undefined outside the array
const xs = [1, 2, 3], none: { y: number; f(): string }[] = [];
let i = 3;
console.log(xs[i] ?? 0, xs[-1] ?? 0, xs[0.5] ?? 0, xs[NaN] ?? 0, xs[2] ?? 0, (xs[i]) ?? xs[i + 1] ?? 9);
console.log(xs[i] === undefined, xs[0] === undefined, xs[i] != null, undefined !== xs[1]);
console.log(none[0]?.y ?? 6, none[0]?.f() ?? "f", none[0]?.y === undefined);
const s = "a😀";
console.log(s[1]?.charCodeAt(0) ?? "-", s[2]?.charCodeAt(0) ?? "-", s[-1] ?? "-", s[2] === undefined, s[0]?.length, s[5]?.length ?? 0);
const bytes = new Uint8Array([7]);
console.log(bytes[0] ?? 1, bytes[1] ?? 1, bytes[1] === undefined);
const grid = [[1, 2], [3]];
console.log(grid[1]?.[1] ?? 7, grid[5]?.[1] ?? 8, grid[0]?.[1]);
const either: number[] | string[] = i > 2 ? ["p"] : [1];
console.log(either[0] ?? "e", either[1] === undefined);
let n = 0;
const next = () => { n++; return xs; };
console.log(next()[n + 5] ?? 4, n);
while (xs[n] !== undefined) n++;
console.log(n);
function first<T>(items: T[], other: T): T { return items[0] ?? other; }
function has<T>(from: Record<string, T>, key: string): boolean { return from[key] !== undefined; }
function get<T>(from: Record<string, T>, key: string, other: T): T { return from[key] ?? other; }
console.log(first([], 4), first(["q"], "r"), has({ a: 1 }, "a"), has({ a: 1 }, "b"), get({ a: 1 }, "b", 2), get({ a: "s" }, "a", "t"));
//= 0 0 0 0 3 9
//= true false false true
//= 6 f true
//= 55357 56832 - false 1 0
//= 7 1 true
//= 7 8 2
//= p true
//= 4 1
//= 3
//= 4 q true false 2 s

//# tested read, a variable that took the default is tested
const r: Record<string, string> = { a: "one" };
function show(v: string | null): string { return v === null ? "null" : v; }
for (const k of ["a", "b"]) {
    const v: string | null = r[k] ?? null;
    const copy: string | null = v;
    const held: { v: string | null } = { v };
    console.log(v === null, v == null, v === "one", v ?? "dflt", v?.length, show(v), show(copy), show(held.v));
    if (v === null)
        continue;
    console.log(v.length);
}
const wide: string | number = r["b"] ?? 7;
const kind = (x: string | number) => typeof x;
console.log(kind(wide));
//= false false true one 3 one one one
//= 3
//= true true false dflt undefined null null null
//= number

//# tested read, an entry that is null is there
const r: Record<string, string | null> = { a: null, b: "x" };
console.log(r.a === undefined, r.z === undefined, r.b !== undefined, r.z !== undefined, r.a == null, r.z == null, r.a === null);
console.log(r.a ?? "d", r.z ?? "d", r.b ?? "d");
const xs: (number | null)[] = [null, 1];
let i = 2;
console.log(xs[0] === undefined, xs[i] === undefined, xs[i] == null, xs[0] == null, xs[i] ?? 7, xs[0] ?? 8);
const j: Record<string, JsonValue> = { a: null };
console.log(j.a === undefined, j.z === undefined, JSON.stringify(j.z ?? null));
//= false true true false true true true
//= d d x
//= false true true true 7 8
//= false true null

//# level 3 tested read, any other read traps
const r: Record<string, number> = {}; const o = r.a ?? 'x'; console.log(o);
//^ trap TypeMismatch: main.ts:1:49: KeyPresent

//# level 3 tested read, any other read traps
const xs: string[] = []; const n = xs[0]?.length; console.log(n);
//^ trap InvalidArray: main.ts:1:36: InRange

//# level 3 tested read, counting counts
const r: Record<string, number> = {};
for (const k of ["a", "b", "a"]) r[k] = (r[k] ?? 0) + 1;
r.name = (r.name ?? 10) + 1;
r["c"] ??= 5;
r.c ??= 6;
const got = (r.d ??= 7) + 1;
console.log(JSON.stringify(r), got);
const groups: Record<string, string[]> = {};
for (const word of ["ann", "bob", "al"]) (groups[word.slice(0, 1)] ??= []).push(word);
console.log(groups.a.join(), groups.b.join());
//= {"a":2,"b":1,"name":11,"c":5,"d":7} 8
//= ann,al bob

//# tested read, the default of another type is written
class P { toString() { return "p"; } }
const xs = [1], r: Record<string, number> = { a: 2 }, names = ["ab"], ps = [new P()], yes: boolean = xs.length === 1;
console.log(`${xs[5] ?? '-'} ${r.a ?? '-'}`, String(xs[5] ?? '-'), 'a' + (r.z ?? '-'), (xs[4] ?? 'q') + 'b');
//= - 2 - a- qb

//# tested read, the default of another type is written
class P { toString() { return "p"; } }
const xs = [1], r: Record<string, number> = { a: 2 }, names = ["ab"], ps = [new P()], yes: boolean = xs.length === 1;
console.log(xs[5] ?? r.z ?? '-', xs[5] ?? (r.a ?? '-'), yes ? xs[5] ?? '-' : 3, yes ? 3 : xs[5] ?? '-');
//= - 2 - 3

//# alone tested read, the place must hold the default
const r: Record<string, number> = {};
const v: number | null = r['x'] ?? null; console.log(v + 1);
//^ trap TypeMismatch: main.ts:2:54: expected Number

//# level 3 tested read, the place must hold the default
const r: Record<string, number> = {};
const rows: number[][] = [[1]]; console.log(typeof rows[3][0]);
//^ trap InvalidArray: main.ts:2:52: InRange

//# truthiness, a declared place takes the absent left
const lists: Record<string, number[]> = {}; const rows: number[][] = [[1]]; const flags: boolean[] = [true]; const seen: Record<string, boolean> = { t: true, f: false }; const o: { n: number | undefined } = { n: lists['x'] && lists['y'] && lists['y'].length }; console.log(o.n);
//= undefined

//# truthiness, a declared place takes the absent left
const lists: Record<string, number[]> = {}; const rows: number[][] = [[1]]; const flags: boolean[] = [true]; const seen: Record<string, boolean> = { t: true, f: false }; const f = (k: string): number[] | undefined => lists[k] && rows[0]; console.log(f('x') === undefined); lists['x'] = []; console.log(f('x') === undefined);
//= true
//= false

//# truthiness, a guarded spread copies its fields or nothing
interface Options { a?: number; b: number }
const f = (on: boolean): Options => ({ b: 1, ...(on && { a: 2 }) });
const g = (o?: { a: number }) => ({ b: 1, ...(o && { a: o.a }) });
console.log(f(true).a, f(false).a, f(false).b, g({ a: 3 }).a, g().a);
//= 2 undefined 1 3 undefined

//# level 3 truthiness, a predicates body tests the read
const lists: Record<string, number[]> = {}; const rows: number[][] = [[1]]; const flags: boolean[] = [true]; const seen: Record<string, boolean> = { t: true, f: false }; const keys = ['x', 't', 'f']; lists['t'] = []; console.log(keys.filter(k => lists[k]).join(), keys.filter(k => !lists[k]).join(), keys.filter(k => k !== 'f' && lists[k]).join(), keys.filter(k => seen[k] || lists[k]).join());
//= t x,f t t

//# level 3 truthiness, a predicates body tests the read
const lists: Record<string, number[]> = {}; const rows: number[][] = [[1]]; const flags: boolean[] = [true]; const seen: Record<string, boolean> = { t: true, f: false }; const keys = ['x', 't', 'f']; const count = <T,>(xs: T[], m: Record<string, T[]>) => xs.filter(x => m['t']).length; console.log(count([1], {}), count([1], { t: [] }), [0, 1].filter(i => rows[i]).join());
//= 0 1 0

//# truthiness, a read with a default gives it after a test that found nothing
const lists: Record<string, number[]> = {}; const f = (): number[] => { if (!lists['x']) return lists['x'] || [1]; return []; }; console.log(f().length);
//= 1

//# `r[k] ?? d` after a test that found nothing gives `d`, whose type the result has
const r: Record<string, number> = {}; const k = "a"; const xs: string[] = []; const text = "abc";
function next(n: number): number { return n + 1; }
if (r[k] === undefined) { const v = r[k] ?? 5; console.log(v + 1, next(r[k] ?? 6), `${r[k] ?? r["b"] ?? 4}`); }
if (xs[0] === undefined) console.log(xs[0] ?? "none", text[9] === undefined ? text[9] ?? "end" : "");
if (r[k] === undefined) { r[k] = 9; console.log(r[k] ?? 5); }
function pick<T>(from: Record<string, T>, key: string, other: T): T { if (from[key] === undefined) return from[key] ?? other; return from[key]; }
console.log(pick({}, "a", 3), pick<string>({ a: "x" }, "a", "d"));
//= 6 7 4
//= none end
//= 9
//= 3 x

//# level 4 A numeric default after a missing dictionary entry cannot initialize a string
// spec: CMP-HIL-005(1)
const r: Record<string, number> = {};
if (r["a"] === undefined) { const v: string = r["a"] ?? 5; console.log(v); }
//! TS2322

//# level 4 The fallback of a missing key supplies the inferred value
// spec: CMP-HIL-005(1)
const r: Record<string, number> = {};
if (r.missing === undefined) {
    const value = r.missing ?? "gone";
    console.log(value.toUpperCase());
}
//= GONE

//# level 4 A missing indexed element cannot supply an incompatible fallback
// spec: CMP-HIL-005(1)
const items: number[] = [];
if (items[0] === undefined) { const value: string = items[0] ?? 3; console.log(value); }
//! TS2322

//# level 3 truthiness, a read used as the value still traps
const lists: Record<string, number[]> = {}; const rows: number[][] = [[1]]; const flags: boolean[] = [true]; const seen: Record<string, boolean> = { t: true, f: false }; const has = (k: string) => seen[k]; console.log(['x'].filter(has).length);
//^ trap TypeMismatch: main.ts:1:198: KeyPresent

//# level 3 truthiness, a stale narrowing is tested as it is
class N { constructor(public v: number, public next: N | null = null) {} go(): string { return `go ${this.v}`; } }
let n: N | null = new N(1);
const clear = () => { n = null; };
n = new N(2); clear();
if (n) console.log("there"); else console.log("gone");
//= gone

//# level 3 truthiness, a tested read of a missing element is absent
class N { constructor(public v: number, public next: N | null = null) {} go(): string { return `go ${this.v}`; } }
const d: Record<string, N> = { a: new N(1) };
const xs = [new N(5)];
const [a, z] = ["a", "z"];
if (d[z]) console.log("there"); else console.log("missing");
console.log(!d[z], !!d.a, d[z] ? 1 : 2, xs[3] ? 1 : 2, !xs[-1], !xs[0.5]);
console.log((d[z] || new N(7)).v, (d[a] || new N(7)).v, (d[z] || d[a]).v, (d[z] || d.y || xs[4] || new N(8)).v);
console.log(((d[z] && d[z].next) || new N(3)).v, d[z] && d[z].v > 0 ? "yes" : "no", d[a] && d[a].v > 0 && !d[z] ? "yes" : "no");
const grid = [[true], [false, true]];
const at = (y: number, x: number) => grid[y] && x < grid[y].length && grid[y][x] ? "#" : ".";
console.log(at(0, 0), at(1, 1), at(1, 0), at(5, 0), at(0, 9));
const found = (k: string): N | undefined => d[z] && d[k];
console.log(found("a") === undefined);
d[z] ||= new N(9);
d[a] ||= new N(10);
d.q &&= new N(11);
console.log(Object.keys(d).join());
console.log(d[z].v, d[a].v);
let n = 0;
while (xs[n]) n++;
for (let i = 0; xs[i]; i++) n += 10;
console.log(n);
//= missing
//= true true 2 2 true true
//= 7 1 1 8
//= 3 no yes
//= # # . . .
//= true
//= a,z
//= 9 1
//= 11

//# truthiness, an operand is evaluated once and the right only when selected
class N { constructor(public v: number, public next: N | null = null) {} go(): string { return `go ${this.v}`; } }
let calls = 0;
const get = (there: boolean): N | undefined => { calls++; return there ? new N(1) : undefined; };
get(true) && get(false); console.log(calls); calls = 0;
get(false) && get(true); console.log(calls); calls = 0;
const a = get(true) || get(true); console.log(calls); calls = 0;
const b = get(false) || get(false); console.log(calls, a !== undefined, b === undefined); calls = 0;
if (!(get(true) && get(false)) || get(true)) console.log(calls);
//= 2
//= 1
//= 1
//= 2 true true
//= 2

//# truthiness, an unused logical is a statement
class N { constructor(public v: number, public next: N | null = null) {} go(): string { return `go ${this.v}`; } }
const run = (g?: () => void, quiet = false) => { g && g(); quiet || console.log("loud"); };
run(); run(() => console.log("called"), true);
//= loud
//= called

//# truthiness, every condition tests presence
class N { constructor(public v: number, public next: N | null = null) {} go(): string { return `go ${this.v}`; } }
function f(n?: N) {
    if (n) console.log("if"); else console.log("else");
    console.log(n ? "yes" : "no", !n, !!n);
    let k = n;
    while (k) { console.log(k.v); k = k.next ?? undefined; }
    for (let i = n; i; i = undefined) console.log("for");
    do { k = undefined; } while (k);
}
f(); f(new N(1, new N(0)));
const always = new N(3);
if (always) console.log("always"); console.log(!always, always ? 1 : 2);
type Mode = "on" | "off";
const mode = (m?: Mode, yes?: true) => (m ? m : "none") + (yes ? "!" : "");
console.log(mode(), mode("off", true));
//= else
//= no true false
//= if
//= yes false true
//= 1
//= 0
//= for
//= always
//= false 1
//= none off!

//# truthiness, logical assignment stores only when it assigns
class N { constructor(public v: number, public next: N | null = null) {} go(): string { return `go ${this.v}`; } }
class Box { n?: N; flag = false; }
let made = 0, reads = 0;
const make = () => new N(++made);
const box = new Box(), at = () => { reads++; return box; };
at().n ||= make(); at().n ||= make(); console.log(box.n?.v, made, reads);
at().n &&= make(); console.log(box.n?.v, made, reads);
const empty = new Box(); empty.n &&= make(); console.log(empty.n === undefined, made);
box.flag ||= true; console.log(box.flag);
//= 1 1 2
//= 2 2 3
//= true 2
//= true

//# truthiness, logical operators give the selected operand
class N { constructor(public v: number, public next: N | null = null) {} go(): string { return `go ${this.v}`; } }
const and = (n?: N) => n && n.v;
const zero = and(new N(-0)), nan = and(new N(NaN));
console.log(and() === undefined, zero !== undefined && Object.is(zero, -0), nan !== undefined && Number.isNaN(nan));
const or = (n?: N) => (n || new N(9)).v;
console.log(or(), or(new N(0)));
const chain = (flag: boolean, n: N | null) => flag && n && n.v;
console.log(chain(false, new N(1)), chain(true, null), chain(true, new N(0)));
const either = (flag: boolean, n: N | null) => (flag && n || new N(7)).v;
console.log(either(false, new N(1)), either(true, null), either(true, new N(2)));
const list = (xs?: number[]) => { const ys = xs || []; ys.push(1); return ys.length; };
console.log(list(), list([5]), ("ab".match(/\d/g) || []).length);
const call = (g?: (x: number) => number) => (g || (x => x * 2))(4);
console.log(call(), call(x => x));
const generic = <T extends object>(t: T | undefined, d: T): T => t || d;
console.log(generic(undefined, { a: 1 }).a);
//= true true true
//= 9 0
//= false null 0
//= 7 7 2
//= 1 2 0
//= 8 4
//= 1

//# truthiness, the operands own absent value is kept
class N { constructor(public v: number, public next: N | null = null) {} go(): string { return `go ${this.v}`; } }
const and = (n: N | null | undefined) => n && n.v;
console.log(and(null), and(undefined), and(null) === null, and(undefined) === undefined, typeof and(null));
const next = (n: N | null) => n && n.next;
console.log(next(null) === null, next(new N(1)) === null);
const or = (n: N | undefined, m: N | null) => n || m;
console.log(or(undefined, null) === null);
const mixed = (flag: boolean, n: N | null | undefined) => flag && n;
console.log(mixed(false, null) === false, mixed(true, null) === null, mixed(true, undefined) === undefined);
let kept: N | null | undefined = null;
kept &&= new N(2);
console.log(kept === null);
const generic = <T extends object>(t: T | null | undefined) => t && "x";
console.log(generic(null), generic(undefined));
//= null undefined true true object
//= true true
//= true
//= true true true
//= true
//= null undefined

//# truthiness, the suggested test is java scripts
function f(n?: number, s?: string, b?: boolean) {
    const Number = 1;
    const number = (n !== undefined && n !== 0 && n === n) ? n : -1;
    const text = (s !== undefined && s !== "") ? s : "none";
    return `${number} ${text} ${b === true} ${Number}`;
}
console.log(f()); console.log(f(0, "", false)); console.log(f(NaN)); console.log(f(-0)); console.log(f(2, "x", true));
//= -1 none false 1
//= -1 none false 1
//= -1 none false 1
//= -1 none false 1
//= 2 x true 1

//# level 3 unions and narrowing, a condition on an object judges its declared type
class Node2 { v: number; next: Node2 | null = null; constructor(v: number) { this.v = v; } }
function describe(o: Node2 | null): string {
  if (o === null) return "none";
  if (o) return "present " + o.v;
  return "unreachable";
}
console.log(describe(new Node2(1)) + " " + describe(null));
let best: Node2 | null = new Node2(2);
if (best) console.log("best " + best.v);
if (!best) console.log("no best");
let empty: Node2 | null = null;
if (empty) console.log("not printed");
if (!empty) console.log("empty is absent");
const f: (() => number) | null = () => 3;
if (f) console.log("f " + f());
const head = new Node2(4);
head.next = new Node2(5);
if (head.next) console.log("next " + head.next.v);
console.log(head.next ? "has next" : "no next");
let count = 0;
let cur: Node2 | null = head;
while (cur) { count++; cur = cur.next; }
console.log("count " + count);
class Holder { item: Node2 | null = null; clear(): boolean { this.item = null; return !this.item; } }
const h = new Holder();
h.item = new Node2(6);
if (h.item) console.log("held " + h.item.v);
console.log(h.clear());
function run(): void {
  let o: Node2 | null = new Node2(7);
  const reset = () => { o = null; };
  reset();
  if (o) console.log("present"); else console.log("absent");
  console.log(!o);
}
run();
//= present 1 none
//= best 2
//= empty is absent
//= f 3
//= next 5
//= has next
//= count 2
//= held 6
//= true
//= absent
//= true

//# unions and narrowing, a default applies to undefined
function d(x: number | undefined = 5): number { return x ?? -1; }
console.log(d());
console.log(d(undefined));
console.log(d(2));
//= 5
//= 5
//= 2

//# level 3 unions and narrowing, a failed narrowing traps
function read(b: boolean): number | string { return b ? 1 : "text"; }
console.log((read(true) as number) + 1);
console.log((read(false) as number) + 1);
//^ trap TypeMismatch: main.ts:3:14: expected a value of type number

//# level 3 unions and narrowing, a failed narrowing traps
class Box { v: number | null = 1; clear(): void { this.v = null; } }
const b = new Box();
if (b.v !== null) { b.clear(); console.log("after clear"); console.log(b.v + 1); }
//^ trap TypeMismatch: main.ts:3:72: Unchanged for number

//# unions and narrowing, a member of several union members may hold the union itself
type Expr = { readonly kind: "num"; readonly value: number } | { readonly kind: "add"; readonly left: Expr; readonly right: Expr } |
    { readonly kind: "sub"; readonly left: Expr; readonly right: Expr };
const num = (value: number): Expr => ({ kind: "num", value });
function evaluate(e: Expr): number {
    if (e.kind === "add" || e.kind === "sub") {
        const left = evaluate(e.left);
        return e.kind === "add" ? left + evaluate(e.right) : left - evaluate(e.right);
    }
    return e.value;
}
function first(e: Expr): Expr { return e.kind === "num" ? e : first(e.left); }
const tree: Expr = { kind: "sub", left: { kind: "add", left: num(3), right: num(4) }, right: num(2) };
console.log(evaluate(tree), first(tree).kind);
//= 5 num

//# unions and narrowing, a union is read by its members and enters a join by them
type Expr = { kind: "num"; value: number; name: string } | { kind: "add"; left: Expr; right: Expr; name: string } |
    { kind: "mul"; left: Expr; right: Expr; name: string };
interface Named { name: string; }
const num = (value: number, name: string): Expr => ({ kind: "num", value, name });
const text = (e: Expr): string => e.kind === "num" ? String(e.value) : `(${text(e.left)}${e.kind === "add" ? "+" : "*"}${text(e.right)})`;
const label = (e: Expr | undefined, other: Named): string => { const named: Named = e ?? other; return named.name; };
const product: Expr = { kind: "mul", left: num(2, "two"), right: num(3, "three"), name: "product" };
console.log(text({ kind: "add", left: num(1, "one"), right: product, name: "sum" }));
console.log(label(product.kind === "mul" ? product.left : undefined, { name: "none" }));
console.log(label(undefined, { name: "none" }));
//= (1+(2*3))
//= two
//= none

//# unions and narrowing, an instance of a generic class is asserted to its base
class Box<T> { constructor(public v: T) {} text(): string { return "box"; } }
class Named<T> extends Box<T> { override text(): string { return "named"; } }
const named = new Named(1);
const box = named as Box<number>, maybe = named as Box<number> | undefined;
console.log(box.text(), box === named, maybe?.v);
//= named true 1

//# unions and narrowing, coalescing and optional chains read their operand once and short circuit
class Link {
  value: number;
  next: Link | null;
  constructor(value: number, next: Link | null) { this.value = value; this.next = next; }
  sum(): number { return this.value + (this.next?.sum() ?? 0); }
  describe(): void { console.log("link " + this.value); }
}
const chain = new Link(1, new Link(2, new Link(3, null)));
console.log(chain.next?.next?.value ?? -1);
console.log(chain.next?.next?.next?.value ?? -1);
console.log(chain.sum());
console.log(chain.next?.sum() ?? 0);
chain.next?.describe();
chain.next?.next?.next?.describe();
function at(link: Link | null, steps: number): Link | null {
  let current = link;
  for (let i = 0; i < steps; i++) current = current?.next ?? null;
  return current;
}
console.log(at(chain, 2)?.value ?? -1);
console.log(at(chain, 5)?.value ?? -1);
console.log(at(null, 0)?.value ?? -1);
class Source {
  reads: number = 0;
  link: Link;
  constructor(link: Link) { this.link = link; }
  read(): Link | null { this.reads += 1; return this.reads === 1 ? this.link : null; }
}
const source = new Source(chain);
console.log(source.read()?.value ?? 0);
console.log(source.read()?.value ?? 0);
console.log(source.reads);
function thunk(n: number): (() => number) | null { return n > 0 ? () => n * 2 : null; }
console.log(thunk(21)?.() ?? 0);
console.log(thunk(0)?.() ?? 0);
function firstOf(a: number | null, b: number | null, c: number): number { return a ?? b ?? c; }
console.log(firstOf(1, 2, 3));
console.log(firstOf(null, 2, 3));
console.log(firstOf(null, null, 3));
console.log(firstOf(0, 2, 3));
//= 3
//= -1
//= 6
//= 5
//= link 2
//= 3
//= -1
//= -1
//= 1
//= 0
//= 2
//= 42
//= 0
//= 1
//= 2
//= 3
//= 0

//# unions and narrowing, defaults are ordinary expressions of the callee
function apply(g: () => number = () => 5, times: number = 2): number { return g() * times; }
console.log(apply());
console.log(apply(() => 1));
function capture(base: number, add: number = base * 2): () => number { return () => base + add; }
console.log(capture(1)());
console.log(capture(1, 1)());
class P { x: number; constructor(x: number = 3) { this.x = x; } }
class Q extends P { }
console.log(new Q().x);
console.log(new Q(8).x);
//= 10
//= 2
//= 3
//= 2
//= 3
//= 8

//# unions and narrowing, discriminated unions narrow by their readonly literal field
class Circle { readonly kind: "circle" = "circle"; radius: number; constructor(r: number) { this.radius = r; } }
class Square { readonly kind: "square" = "square"; side: number; constructor(s: number) { this.side = s; } }
class Rect { readonly kind: "rect" = "rect"; width: number; height: number; constructor(w: number, h: number) { this.width = w; this.height = h; } }
type Shape = Circle | Square | Rect;
function area(s: Shape): number {
  if (s.kind === "circle") return 3 * s.radius * s.radius;
  if (s.kind === "square") return s.side * s.side;
  return s.width * s.height;
}
function name(s: Shape): string { return s.kind; }
function make(n: number): Shape { return n === 0 ? new Circle(2) : n === 1 ? new Square(3) : new Rect(4, 5); }
let total = 0;
for (let i = 0; i < 3; i++) {
  const s = make(i);
  console.log(name(s) + " " + area(s));
  total += area(s);
}
console.log(total);
function isRound(s: Shape): boolean { return s.kind === "circle"; }
console.log(isRound(make(0)));
console.log(isRound(make(2)));
function width(s: Shape): number { return s.kind !== "rect" ? -1 : s.width; }
console.log(width(make(2)));
console.log(width(make(1)));
//= circle 12
//= square 9
//= rect 20
//= 41
//= true
//= false
//= 4
//= -1

//# unions and narrowing, each override applies its own default
class A { m(x: number = 5): number { return x; } }
class B extends A { override m(x: number = 1): number { return x * 2; } }
const a: A = new B();
console.log(a.m());
console.log(new A().m());
console.log(a.m(4));
//= 2
//= 5
//= 8

//# level 3 unions and narrowing, instanceof and casts narrow classes and a union uses its common base
class Shape {
  name: string;
  constructor(name: string) { this.name = name; }
  area(): number { return 0; }
}
class Circle extends Shape {
  radius: number;
  constructor(r: number) { super("circle"); this.radius = r; }
  override area(): number { return 3 * this.radius * this.radius; }
}
class Square extends Shape {
  side: number;
  constructor(s: number) { super("square"); this.side = s; }
  override area(): number { return this.side * this.side; }
}
function info(s: Shape): string {
  if (s instanceof Circle) return "circle r=" + s.radius;
  if (s instanceof Square) return "square s=" + s.side;
  return "shape " + s.name;
}
console.log(info(new Circle(2)));
console.log(info(new Square(3)));
console.log(info(new Shape("plain")));
function pick(flag: boolean): Circle | Square { return flag ? new Circle(1) : new Square(2); }
const p = pick(true);
console.log(p.area());
console.log(p.name);
const q = pick(false);
console.log(q instanceof Square ? q.side : -1);
const widened: Shape = q;
console.log(widened.area());
const maybe: Shape | null = pick(true);
console.log(maybe.area());
function lookup(n: number): Shape | null { return n > 0 ? new Square(n) : null; }
const found = lookup(4);
if (found) console.log("found " + found.name + " " + found.area());
if (!lookup(0)) console.log("not found");
console.log(lookup(5)!.area());
console.log((lookup(6) as Square).side);
console.log((q as Shape).area());
//= circle r=2
//= square s=3
//= shape plain
//= 3
//= circle
//= 2
//= 4
//= 3
//= found square 16
//= not found
//= 25
//= 6
//= 4

//# unions and narrowing, literal unions and equality narrowing
type Direction = "left" | "right";
function flip(d: Direction): Direction { return d === "left" ? "right" : "left"; }
console.log(flip("left"));
console.log(flip(flip("left")));
type Small = 1 | 2 | 3;
function next(n: Small): Small { return n === 3 ? 1 : n === 1 ? 2 : 3; }
console.log(next(3) + next(1) * 10);
function exact(x: number | string): string {
  if (x === 3) return "three " + (x + 1);
  if (x === "three") return "word " + x;
  return "other";
}
console.log(exact(3));
console.log(exact("three"));
console.log(exact(4));
function shout(text: string, suffix?: string): string {
  if (suffix !== undefined) return text + suffix;
  return text + "!";
}
console.log(shout("hey"));
console.log(shout("hey", "?"));
function side(d: Direction | null): string { return d === null ? "none" : d; }
console.log(side(null));
console.log(side("right"));
//= right
//= left
//= 21
//= three 4
//= word three
//= other
//= hey!
//= hey?
//= none
//= right

//# unions and narrowing, narrowed nullables numbers and loops over nullable links
class Link { value: number; next: Link | null; constructor(v: number, n: Link | null) { this.value = v; this.next = n; } }
function total(head: Link | null): number {
  let sum = 0;
  let node = head;
  while (node !== null) {
    sum += node.value;
    sum += node.value * 10;
    node = node.next;
  }
  return sum;
}
console.log(total(new Link(1, new Link(2, null))));
function joined(head: Link | null): string {
  let text = "";
  let node = head;
  while (node) {
    text = text + node.value;
    node = node.next;
  }
  return text;
}
console.log(joined(new Link(4, new Link(5, new Link(6, null)))));
function both(x: number | string, y: number | null): string {
  if (typeof x === "number" && y !== null) return "" + (x + y) + " " + (x * y) + " " + (x - y);
  return "no";
}
console.log(both(3, 4));
console.log(both("a", 4));
console.log(both(3, null));
function counted(start: number | null): number {
  let n = start;
  if (n === null) return 0;
  n++;
  n += 10;
  return n;
}
console.log(counted(1));
console.log(counted(null));
function pick(b: boolean): number | string { return b ? 1 : "one"; }
const e = pick(false);
console.log(typeof e === "string" ? e : "n");
//= 33
//= 456
//= 7 12 -1
//= no
//= no
//= 12
//= 0
//= one

//# level 3 unions and narrowing, nullable values flow through parameters returns and fields
class Holder {
  value: number | null;
  name: string | undefined;
  next: Holder | null;
  constructor(value: number | null, name: string | undefined, next: Holder | null) {
    this.value = value;
    this.name = name;
    this.next = next;
  }
}
function same(n: number | null): number | null { return n; }
function sameText(s: string | undefined): string | undefined { return s; }
function show(n: number | null): string { return n === null ? "absent" : "" + n; }
console.log(show(same(1.5)));
console.log(show(same(null)));
console.log(sameText("hi") ?? "absent");
console.log(sameText(undefined) ?? "absent");
const inner = new Holder(2.25, "inner", null);
const outer = new Holder(null, undefined, inner);
console.log(show(outer.next!.value));
console.log(outer.value === null);
console.log(outer.value == null);
console.log(outer.name === undefined);
console.log(inner.next === null);
console.log(inner.name !== undefined);
outer.value = 7;
console.log(show(outer.value));
outer.next = null;
console.log(outer.next === null);
//= 1.5
//= absent
//= hi
//= absent
//= 2.25
//= true
//= true
//= true
//= true
//= true
//= 7
//= true

//# unions and narrowing, optional fields and unassigned bindings hold the absent value
class Settings {
  title?: string;
  width?: number;
  parent?: Settings;
  depth(): number { return this.parent === undefined ? 0 : 1 + this.parent.depth(); }
}
const root = new Settings();
console.log(root.title === undefined);
console.log(root.width ?? -1);
console.log(root.depth());
const child = new Settings();
child.parent = root;
child.width = 640;
child.title = "child";
console.log(child.depth());
console.log((child.width ?? 0) * 2);
console.log(child.title ?? "untitled");
let later: Settings | undefined;
console.log(later === undefined);
later = child;
console.log(later.depth());
let count: number | undefined;
console.log(count === undefined);
//= true
//= -1
//= 0
//= 1
//= 1280
//= child
//= true
//= 1
//= true

//# unions and narrowing, optional parameters are absent and defaults apply when the argument is
function greet(name: string, greeting?: string): string {
  return (greeting ?? "Hello") + ", " + name;
}
console.log(greet("Ada"));
console.log(greet("Ada", "Hi"));
console.log(greet("Ada", undefined));
function scale(x: number, factor: number = 2, offset = 0.5): number { return x * factor + offset; }
console.log(scale(3));
console.log(scale(3, 10));
console.log(scale(3, 10, 1));
console.log(scale(3, undefined, 1));
class Counter {
  count: number;
  constructor(start: number = 10) { this.count = start; }
  bump(by = 1): number { this.count += by; return this.count; }
}
const k = new Counter();
console.log(k.bump());
console.log(k.bump(5));
console.log(new Counter(1).count);
function fresh(): Counter { return new Counter(100); }
function take(c: Counter = fresh()): number { return c.bump(); }
console.log(take());
console.log(take());
console.log(take(k));
function span(from: number, to: number = from + 10): number { return to - from; }
console.log(span(5));
console.log(span(5, 6));
//= Hello, Ada
//= Hi, Ada
//= Hello, Ada
//= 6.5
//= 30.5
//= 31
//= 7
//= 11
//= 16
//= 1
//= 101
//= 101
//= 17
//= 10
//= 1

//# unions and narrowing, strict equality compares across representations
class Box { v: number = 1; }
function num(n: number): number | string | null { return n; }
function str(s: string): number | string | null { return s; }
function none(): number | string | null { return null; }
function flag(b: boolean): boolean | null { return b; }
console.log(num(1) === num(1));
console.log(num(1) === str("1"));
console.log(str("ab") === str("a" + "b"));
console.log(num(0 / 0) === num(0 / 0));
console.log(num(-0) === num(0));
console.log(num(2) === 2);
console.log(2 === num(2));
console.log(num(2) !== 3);
console.log(str("x") === "x");
console.log(none() === null);
console.log(none() == null);
console.log(none() === num(1));
console.log(flag(true) === true);
console.log(flag(false) === true);
console.log(flag(false) === num(0));
const a = new Box();
const b = new Box();
function boxOrNull(x: Box | null): Box | null { return x; }
console.log(boxOrNull(a) === a);
console.log(boxOrNull(a) === b);
console.log(boxOrNull(null) === null);
console.log(boxOrNull(a) !== boxOrNull(b));
//= true
//= false
//= true
//= false
//= true
//= true
//= true
//= true
//= true
//= true
//= true
//= false
//= true
//= false
//= false
//= true
//= false
//= true
//= true

//# unions and narrowing, type predicates narrow and are checked
class Shape { name: string = "shape"; }
class Circle extends Shape { radius: number = 2; }
class Square extends Shape { side: number = 3; }
function isCircle(s: Shape): s is Circle { return s instanceof Circle; }
function describe(s: Shape): string { return isCircle(s) ? "circle " + s.radius : "other " + s.name; }
console.log(describe(new Circle()));
console.log(describe(new Square()));
function isText(x: number | string): x is string { return typeof x === "string"; }
function len(x: number | string): number { return isText(x) ? 100 : x + 1; }
console.log(len("abc"));
console.log(len(4));
//= circle 2
//= other shape
//= 100
//= 5

//# unions and narrowing, typeof narrows a union and names its kind
class Point { x: number; constructor(x: number) { this.x = x; } }
function describe(x: number | string | boolean | Point | null): string {
  if (x === null) return "absent";
  if (typeof x === "number") return "number " + (x * 2);
  if (typeof x === "string") return "string " + x;
  if (typeof x === "boolean") return x ? "yes" : "no";
  return "point " + x.x;
}
console.log(describe(21));
console.log(describe("hi"));
console.log(describe(false));
console.log(describe(new Point(5)));
console.log(describe(null));
function kind(x: number | string | boolean | Point | (() => number)): string { return typeof x; }
console.log(kind(1));
console.log(kind("a"));
console.log(kind(true));
console.log(kind(new Point(1)));
console.log(kind(() => 1));
function isText(x: number | string): boolean { return typeof x !== "number"; }
console.log(isText("t"));
console.log(isText(2));
function call(f: (() => number) | number): number { return typeof f === "function" ? f() : f; }
console.log(call(() => 7));
console.log(call(8));
function objectOrNot(x: Point | number): string { return typeof x === "object" ? "object " + x.x : "number " + x; }
console.log(objectOrNot(new Point(3)));
console.log(objectOrNot(4));
const n: number = 5;
console.log(typeof n);
console.log(typeof "s");
function absent(p: Point | undefined): string { return typeof p; }
console.log(absent(undefined));
console.log(absent(new Point(0)));
//= number 42
//= string hi
//= no
//= point 5
//= absent
//= number
//= string
//= boolean
//= object
//= function
//= true
//= false
//= 7
//= 8
//= object 3
//= number 4
//= number
//= string
//= undefined
//= object

//# unions and narrowing, unions of unrelated classes read fields and call methods per member
class Dog { sound: string = "woof"; legs: number = 4; speak(times: number): string { return this.sound + " x" + times; } greet(): void { console.log("the dog wags"); } }
class Bird { sound: string = "tweet"; legs: number = 2; speak(times: number): string { return this.sound + " *" + times; } greet(): void { console.log("the bird sings"); } }
class Fish { sound: string = "..."; legs: number = 0; speak(times: number): string { return "blub"; } greet(): void { console.log("the fish swims"); } }
function animal(n: number): Dog | Bird | Fish { return n === 0 ? new Dog() : n === 1 ? new Bird() : new Fish(); }
for (let i = 0; i < 3; i++) {
  const a = animal(i);
  console.log(a.sound + " " + a.legs);
  console.log(a.speak(i + 1));
  a.greet();
  if (a instanceof Bird) console.log("a bird with " + a.legs + " legs");
}
function maybeAnimal(n: number): Dog | Bird | null { return n === 0 ? new Dog() : n === 1 ? new Bird() : null; }
console.log(maybeAnimal(1)?.speak(2) ?? "none");
console.log(maybeAnimal(2)?.speak(2) ?? "none");
maybeAnimal(0)?.greet();
maybeAnimal(2)?.greet();
console.log(maybeAnimal(0)?.legs ?? -1);
//= woof 4
//= woof x1
//= the dog wags
//= tweet 2
//= tweet *2
//= the bird sings
//= a bird with 2 legs
//= ... 0
//= blub
//= the fish swims
//= tweet *2
//= none
//= the dog wags
//= 4

//# level 3 void operator, a discarded failure is reported
async function bad(): Promise<void> { throw new Error("lost"); }
const run = () => void bad(); run();
//^ trap Caldril.TypeScript.Runtime.Error: lost

//# level 3 void operator, a discarded failure is reported
async function bad(): Promise<void> { throw new Error("lost"); }
void bad();
//^ trap Caldril.TypeScript.Runtime.Error: lost

//# level 3 void operator, a function body discards its value
async function later(n: number): Promise<number> { await Promise.resolve(0); console.log("ran", n); return n; }
function f(): void { console.log("f"); }
function g(): number { console.log("g"); return 1; }
const run = () => void later(1);
const callback: () => void = () => void g();
const typed: (n: number) => undefined = n => void n;
function nothing(): void { return void g(); }
function absent(): undefined { return void f(); }
function generic<T>(x: T): T | undefined { return void x; }
console.log(run(), typed(1), absent(), generic(3));
callback(); nothing();
[1, 2].forEach(n => void console.log(n));
//= f
//= undefined undefined undefined undefined
//= g
//= g
//= 1
//= 2
//= ran 1

//# level 3 void operator, a statement evaluates its operand
async function later(n: number): Promise<number> { await Promise.resolve(0); console.log("ran", n); return n; }
function f(): void { console.log("f"); }
function g(): number { console.log("g"); return 1; }
void later(1);
void later(2).then(n => console.log("then", n));
void 0; void f(); void g(); void (void f());
let i = 0;
void i++; void (i += 5); void (i = i * 2);
void (i > 0 ? f() : g());
const o: { a?: { b(): number } } = {};
void o.a?.b(); void o;
for (let j = 0; j < 2; void j++) console.log(j);
console.log(i);
//= f
//= g
//= f
//= f
//= 0
//= 1
//= 12
//= ran 1
//= ran 2
//= then 2

//# level 3 void operator, its operand may suspend
async function later(n: number): Promise<number> { await Promise.resolve(0); console.log("ran", n); return n; }
function f(): void { console.log("f"); }
function g(): number { console.log("g"); return 1; }
async function main(): Promise<void> { void await later(1); const x = void await later(2); console.log(x); }
function* numbers(): Generator<number, void, number> {
    void (yield 1);
    const z = void (yield 2);
    console.log(z);
    void console.log(yield 3);
    return void 0;
}
const it = numbers();
for (let step = it.next(0); step.done !== true; step = it.next(7)) console.log(step.value);
async function* later2(): AsyncGenerator<number> { void (yield 4); void await later(5); }
async function read(): Promise<void> { for await (const n of later2()) console.log(n); }
await main().then(() => void read());
//= 1
//= 2
//= undefined
//= 3
//= 7
//= ran 1
//= ran 2
//= undefined
//= 4
//= ran 5

//# alone void operator, its value is undefined
async function later(n: number): Promise<number> { await Promise.resolve(0); console.log("ran", n); return n; }
function f(): void { console.log("f"); }
function g(): number { console.log("g"); return 1; }
const u: undefined = void 0;
let s: string | undefined = "a";
s = void g();
const o: { a?: number } = { a: void 0 };
const xs: (number | undefined)[] = [1, void g()];
class C { static s = void f(); x: number | undefined = void 0; }
console.log(u === undefined, s ?? "none", o.a === undefined, xs.length, typeof void 0, `${void 0}`, C.s, new C().x);
console.log(void f() === undefined);
//= g
//= g
//= f
//= true none true 2 undefined undefined undefined undefined
//= f
//= true

//# level 3 void operator, void zero is the undefined literal
async function later(n: number): Promise<number> { await Promise.resolve(0); console.log("ran", n); return n; }
function f(): void { console.log("f"); }
function g(): number { console.log("g"); return 1; }
function size(x?: string): number { if (x !== void 0) return x.length; return -1; }
function either(x: number | null): boolean { return x === null || x === void 0; }
console.log(size("abc"), size(), size(void 0), either(null), either(2));
void later(5).then(void 0, void 0);
//= 3 -1 -1 true false
//= ran 5

//# A presence check and a nonempty string can guard a loop together.
function loop(o: { x: number } | null, s: string) { while (o && s) { return true; } return false; }
console.log(loop(null, "a"), loop({ x: 1 }, ""), loop({ x: 1 }, "a"));
//= false false true

//# level 4 every tests the truthiness of an unknown callback result
const f = (x: number): unknown => x;
console.log([0].every(f), [1].every(f));
//= false true

//# level 4 some tests the number returned from a logical expression
console.log([{ n: 0 }].some(x => x && x.n), [{ n: 1 }].some(x => x && x.n));
//= false true

//# level 4 A generic condition tests both absence and falsy values
function f<T>(x: T | undefined) { return x ? 1 : 2; }
console.log(f(undefined), f(0), f(1));
//= 2 2 1

//# level 4 A conjunction can supply either false or the object for a condition
function f(on: boolean, y: { a: number }) { const x = on && y; return x ? 1 : 2; }
console.log(f(false, { a: 0 }), f(true, { a: 0 }));
//= 2 1

//# a tuple literal is made in the form that as asserts
const fs: (() => number)[] = [];
function shown(): string { const s = fs.map(f => f()).join(); fs.length = 0; return s; }
for (let [i, j = 5] = [0] as [number, number?]; i < 3; i++) { fs.push(() => i * 10 + j); j++;  }
console.log(shown());
function* turns(): Generator<number, void, void> { for (let [i, j = 5] = [0] as [number, number?]; i < 3; i++) { fs.push(() => i * 10 + j); j++; yield i; } }
for (const n of turns()) console.log(n);
console.log(shown());
async function run(): Promise<void> { for (let [i, j = 5] = [0] as [number, number?]; i < 3; i++) { fs.push(() => i * 10 + j); j++; await Promise.resolve(); } }
await run();
console.log(shown());
//= 6,17,28
//= 0
//= 1
//= 2
//= 6,17,28
//= 6,17,28

//# level 3 library declaration, an argument for this that names the object of the method changes nothing
class A { constructor(public k: number) { } m(x: number) { return x * this.k; } go(ys: number[]) { return ys.map(this.m, this); } }
const a = new A(3);
console.log([1].map(a.m, a).join(), a.go([2]).join(), ["1"].map(Number, undefined).join());
//= 3 6 1

//# level 4 A map callback written as an arrow ignores its this argument
const settings = { factor: 10 };
console.log([1, 2].map((n) => n * 2, settings).join(" "));
//= 2 4

//# level 4 A named map callback need not use its this argument
function f(x: number): number { return x; }
console.log([1, 2].filter(x => f(x) > 1).map(f, "m").join());
//= 2

//# level 4 Map and typed array methods accept an unused this argument
new Map([["a", 1]]).forEach((v, k) => { console.log(k, v); }, 1);
console.log(new Uint8Array([1, 2]).map(x => x * 2, 1).join());
//= a 1
//= 2,4

//# level 4 A hexadecimal enum initializer rounds to the nearest representable number
enum E { X = 0x20000000000003 }
console.log(E.X);
//= 9007199254740996

//# level 4 A binary enum initializer rounds to the nearest representable number
enum E { X = 0b100000000000000000000000000000000000000000000000000011 }
console.log(E.X);
//= 9007199254740996

//# statement, a pattern in a for head is bound afresh each turn
const fs: (() => number)[] = [];
function shown(): string { const s = fs.map(f => f()).join(); fs.length = 0; return s; }
for (let { a: i, b: { c: j } } = { a: 0, b: { c: 5 } }; i < 3; i++) { fs.push(() => i * 10 + j); j++;  }
console.log(shown());
function* turns(): Generator<number, void, void> { for (let { a: i, b: { c: j } } = { a: 0, b: { c: 5 } }; i < 3; i++) { fs.push(() => i * 10 + j); j++; yield i; } }
for (const n of turns()) console.log(n);
console.log(shown());
async function run(): Promise<void> { for (let { a: i, b: { c: j } } = { a: 0, b: { c: 5 } }; i < 3; i++) { fs.push(() => i * 10 + j); j++; await Promise.resolve(); } }
await run();
console.log(shown());
//= 6,17,28
//= 0
//= 1
//= 2
//= 6,17,28
//= 6,17,28

//# A condition (`if`, `while`, `do`, `for`, `!`, `?:`, the left of `&&` and `||`, and an array predicate's result) is a `boolean`
let on = true;
if (on) console.log("if");
let n = 0;
while (n < 1) { n++; console.log("while"); }
do { n++; console.log("do"); } while (n < 2);
for (; n < 3; n++) console.log("for");
if (!(n < 3)) console.log("not");
console.log(on ? "yes" : "no");
if (on && n > 0) console.log("and");
if (on || n < 0) console.log("or");
console.log([1, 2].filter(x => x < 2).length);
//= if
//= while
//= do
//= for
//= not
//= yes
//= and
//= or
//= 1

//# or a value whose every present value is true in JavaScript, which tests whether the value is there: an object, an array, a function, or `"on" | …
interface Values { object?: { x: number }; array?: number[]; call?: () => void; state?: "on" | "off" }
function show(v: Values): void {
  if (v.object) console.log("object");
  if (v.array) console.log("array");
  if (v.call) console.log("function");
  if (v.state) console.log(v.state);
}
show({ object: { x: 0 }, array: [], call: () => {}, state: "on" });
show({});
//= object
//= array
//= function
//= on

//# level 3 tested read, typeof tests the read
const r: Record<string, number> = { a: 1 };
const words: Record<string, string> = {};
const calls: Record<string, () => number> = {};
const nulls: Record<string, number | null> = { n: null };
const xs: string[] = [];
const rows: number[][] = [[1]];
const bytes = new Uint8Array(2);
const m = /a(b)?/.exec("a")!;
console.log(typeof r["x"], typeof r.x, typeof (r["x"]), typeof r.a, typeof nulls.n, typeof nulls.x);
console.log(typeof r["x"] === "number", typeof r["x"] === "undefined", typeof r["x"] !== "undefined", typeof r["a"] === "number");
console.log(typeof calls["f"] === "function", typeof words.x?.length, typeof (r["x"] ?? null), typeof (r["x"] ?? 3));
console.log(typeof xs[2], typeof xs[-1], typeof "ab"[5], typeof "ab"[1], typeof bytes[5], typeof bytes[1], typeof rows[0][4], typeof rows[3]?.[0], typeof m[1], typeof m[0]);
if (typeof r["a"] === "number")
    console.log(r["a"] + 1);
switch (typeof r["x"]) {
    case "number": console.log("number"); break;
    default: console.log("missing");
}
const last = <T>(items: T[]): string => typeof items[items.length];
console.log(last([1]));
const narrow: number | null = r["x"] ?? null;
const wide: number | string = r["x"] ?? "none";
console.log(typeof narrow, typeof narrow === "number", typeof wide, typeof wide === "number");
//= undefined undefined undefined number object undefined
//= false true false true
//= false undefined object number
//= undefined undefined undefined string undefined number undefined undefined undefined string
//= 2
//= missing
//= undefined
//= object false string false

//# A missing dictionary key short-circuits a logical conjunction.
const d: Record<string, { n: number }> = {};
function f(): number { return 1; }
const v = d["a"] && f(); console.log(v === undefined);
//= true

//# level 4 An optional call on a missing dictionary entry returns undefined
function f(d: Record<string, string>): boolean { const v = d.a?.trim(); return v === undefined; }
console.log(f({}), f({ a: " " }));
//= true false

//# level 4 Defaulting an absent capture to null makes a strict undefined test false
function f(m: RegExpMatchArray): boolean { return (m[1] ?? null) === undefined; }
const a = "b".match(/(a)?b/), b = "ab".match(/(a)?b/);
if (a && b) console.log(f(a), f(b));
//= false false

//# A strict comparison with null or undefined needs a value whose type includes that absent value
function f(x: number | null): number { if (x !== undefined) return x + 1; return 0; }
//! TS18047

//# truthiness, a condition tests the read
const lists: Record<string, number[]> = {}; const rows: number[][] = [[1]]; const flags: boolean[] = [true]; const seen: Record<string, boolean> = { t: true, f: false }; lists['x'] ||= [1]; seen['x'] ||= true; seen['f'] ||= true; seen['q'] &&= true; console.log(lists['x'].length, seen['x'], Object.keys(seen).join(), seen['f']);
//= 1 true t,f,x true

//# level 3 truthiness, a condition tests the read
const lists: Record<string, number[]> = {}; const rows: number[][] = [[1]]; const flags: boolean[] = [true]; const seen: Record<string, boolean> = { t: true, f: false }; async function f() { if (seen['x'] || await Promise.resolve(false)) return 1; return (rows[5] || await Promise.resolve([4]))[0]; } console.log(await f());
//= 4

//# Two absent values, `null` and `undefined`, told apart as in JavaScript.
const a: null | undefined = null as null | undefined;
const b: null | undefined = undefined as null | undefined;
console.log(`${a === b} ${a === undefined} ${b === undefined}`);
//= false false true

//# A missing optional argument … hold `undefined`.
function f(a?: number | null): string { return `${a === undefined} ${a === null}`; }
console.log(f());
//= true false

//# level 4 A number strictly compared with undefined is unequal
function f(a: number): boolean { return a === undefined; }
console.log(f(1));
//= false

//# enums statics accessors, enum powers and number text match runtime
enum Power { Value = 10 ** -4 }
const base = 10;
const exponent = -4;
let zero = 0;
zero = -zero;
const runtime = base ** exponent;
console.log(Power.Value, runtime, Power.Value === runtime, `${zero}`);
//= 0.00009999999999999999 0.00009999999999999999 true 0

//# `&`, `|`, `^`, `~`, `<<`, `>>`, `>>>` … take numbers
console.log(12 & 10, 12 | 10, 12 ^ 10, ~12, 12 << 2, -12 >> 2, -12 >>> 2);
//= 8 14 6 -13 48 -3 1073741821

//# the corresponding compound assignments take numbers
let a = 12; a &= 10;
let b = 12; b |= 10;
let c = 12; c ^= 10;
let d = 12; d <<= 2;
let e = -12; e >>= 2;
let f = -12; f >>>= 2;
console.log(a, b, c, d, e, f);
//= 8 14 6 48 -3 1073741821

//# `&&=` and `||=` take booleans under the same rule as `&&` and `||`.
let a = true;
a &&= false;
let b = false;
b ||= true;
console.log(a, b);
//= false true

//# under the same rule as `&&` and `||`
let box: { n: number } | undefined;
box ||= { n: 5 };
console.log(box.n);
//= 5

//# a yield on the right of ??= is reached only where it assigns
function* run(): Generator<number, void, number> {
  let a: number | undefined;
  a ??= yield 1;
  a ??= yield 2;
  console.log(a);
}
const i = run();
console.log(i.next().value, i.next(7).done);
//= 7
//= 1 true

//# level 4 A numeric string index still needs a presence check
const s = "ab";
console.log(s["0"]);
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.

//# level 3 Positions use UTF-16 and codePointAt combines a pair.
const s = "é😀a";
console.log(s.length);
console.log(s.charAt(1).charCodeAt(0));
console.log(s.slice(1));
console.log(s.indexOf("a"));
console.log(s.codePointAt(1)!);
console.log(s.at(-2)!.charCodeAt(0));
console.log(s[1].charCodeAt(0));
console.log("😀😀".padEnd(4, "é") + "|" + "x".padStart(3, "😀"));
console.log("a😀b".split("").length);
console.log("é".toUpperCase());
//= 4
//= 55357
//= 😀a
//= 3
//= 128512
//= 56832
//= 55357
//= 😀😀|😀x
//= 4
//= É

//# Relational comparisons use UTF-16 code units.
const high = "\u{10000}";
const low = "\uE000";
console.log(low < high, low <= high, low > high, low >= high);
//= false false true true

//# level 4 A literal can contain one unpaired UTF-16 code unit
const s = "\uD800";
console.log(s.length, s.charCodeAt(0));
//= 1 55296

//# An untagged template's substitution is a number, string, boolean or the absent value, a union of them
const mixed: number | string = "a" as number | string;
console.log(`${1} ${"a"} ${true} ${undefined} ${null} ${mixed}`);
//= 1 a true undefined null a

//# level 3 `s[i]` traps there (14, item 16)
const s = "a";
console.log(s[5]);
//^ trap InvalidArray: main.ts:2:13: InRange

//# A native handle used for anything but its methods' calls, its properties and its identity
/** @library test.values */
export interface Values { text(): string; }
/** @library test.values */
export declare const Values: {
    fromSource(values: object): Values;
    maybe(values?: object): string;
};
const tag = Values.maybe;
//! native-method-value

//# tagged template, site identity
function keep(s: TemplateStringsArray): TemplateStringsArray { return s; }
function atSite() { return keep`one`; }
const pieces = atSite();
const array: readonly string[] = pieces;
function erase<T>(x: T): unknown { return x; }
const erased = erase(pieces);
console.log(array === erased);
console.log(pieces === atSite(), pieces.raw === atSite().raw, pieces === keep`one`);
const seen = new Map<TemplateStringsArray, number>();
function count(s: TemplateStringsArray): number { const n = (seen.get(s) ?? 0) + 1; seen.set(s, n); return n; }
function count2<T>(s: TemplateStringsArray, x: T): number { return count(s); }
function tagged<T>(x: T): number { return count2`v${x}`; }
console.log(tagged(1), tagged("a"), tagged(true));
//= true
//= true true false
//= 1 2 3

//# level 3 tagged template, substitutions run once in order
const log: string[] = [];
function n(x: number): number { log.push("n" + x); return x; }
function tag(s: TemplateStringsArray, ...v: (string | number)[]): string {
    log.push("tag" + v.length);
    let text = s[0];
    for (let i = 0; i < v.length; i++) text += "<" + v[i] + ">" + s[i + 1];
    return text;
}
console.log(tag`a${tag`b${n(1)}c`}d${n(2)}`, log.join(","));
log.length = 0;
function three(s: TemplateStringsArray, a: number, b: number, c: number): number { log.push("three"); return a * 100 + b * 10 + c; }
function* steps(): Generator<number, number, number> { return three`a${n(1)}b${yield 7}c${n(3)}`; }
const it = steps();
it.next();
console.log(it.next(4).value, log.join(","));
//= a<b<1>c>d<2> n1,tag1,n2,tag2
//= 143 n1,n3,three

//# A tagged template calls its tag wherever an ordinary call is allowed. The first argument is a `TemplateStringsArray`
function tag(strings: TemplateStringsArray, value: number): string { return `${strings.join(",")} ${value}`; }
console.log(tag`a${1}b`);
//= a,b 1

//# containing one cooked piece before, between and after the substitutions, including empty pieces
function tag(strings: TemplateStringsArray, ...values: number[]): string {
  return `${strings.length} ${strings.map(s => `[${s}]`).join("")}`;
}
console.log(tag`${1}${2}`);
//= 3 [][][]

//# <, <=, > and >= compare two numbers, two strings, or bigints, and nothing else
function less(a: number | bigint, b: number | bigint): boolean { return a < b; } console.log(less(1n, 2));
//! Arithmetic that implicitly converts its operands is not in Caldril at level 4. Convert each operand to a number first.

//# `<`, `<=`, `>` and `>=` compare two numbers, two strings, or bigints
console.log(1 < 2, 1 <= 2, 1 > 2, 1 >= 2);
console.log("a" < "b", "a" <= "b", "a" > "b", "a" >= "b");
console.log(1n < 2n, 1n <= 2n, 1n > 2n, 1n >= 2n);
//= true true false false
//= true true false false
//= true true false false

//# an enum's value … compare as their values do
enum Level { Low = 1, High = 2 }
enum Name { A = "a", B = "b" }
const level: Level = Level.Low as Level;
const name: Name = Name.A as Name;
console.log(level < Level.High, name < Name.B);
//= true true

//# any other pair (two booleans, for example) is refused
const a: boolean = true;
const b: boolean = false;
console.log(a < b);
//! Arithmetic that implicitly converts its operands is not in Caldril at level 4. Convert each operand to a number first.

//# A generic alias that holds itself is held as the union it says
type Generic<T> = null | boolean | number | string | Generic<T>[] | { [k: string]: Generic<T> }; type J = Generic<number>; const value: J = null;
console.log(value);
//= null

//# type alias 'J' circularly references itself
type J = null | boolean | number | string | undefined | J[] | Record<string, J>; const value: J = null;
//! TS2456

//# `+` with a string operand joins it with a string, a number, a boolean, the absent value, or a union of them, each written by its member (14, item 37).
const absent: string | undefined = undefined as string | undefined;
const none: string | null = null as string | null;
const mixed: number | boolean = 2 as number | boolean;
console.log("s" + "a");
console.log("s" + 1);
console.log("s" + true);
console.log("s" + absent);
console.log("s" + none);
console.log("s" + mixed);
//= sa
//= s1
//= strue
//= sundefined
//= snull
//= s2

//# level 3 String `+=` reads its target once and uses the same text conversion as `+`, including `undefined` for absence
const xs = ["a"];
function index(): number { console.log("index"); return 0; }
xs[index()] += 1;
const absent: number | undefined = undefined as number | undefined;
xs[0] += absent;
console.log(xs[0]);
//= index
//= a1undefined

//# level 3 map and set, a negative zero key is held as zero
const zero = (x: number) => Object.is(x, 0);
const built = new Map<number, string>([[-0, "a"]]);
const added = new Set<number>().add(-0);
const inserted = new Map<number, boolean>();
console.log(zero([...built.keys()][0]), zero([...added][0]), inserted.getOrInsertComputed(-0, zero));
const mixed = new Map<number | string, number>([[-0, 1], ["-0", 2]]);
for (const k of mixed.keys()) console.log(typeof k === "number" ? zero(k) : k);
function first<T>(x: T): T { return [...new Set<T>([x])][0]; }
console.log(zero(first(-0)), Number.isNaN(first(NaN)), first("text"));
//= true true true
//= true
//= -0
//= true true text

//# `===` is identity for objects (including through structural views, P-1)
interface HasX { x: number }
const a = { x: 1, y: 2 };
const b = { x: 1, y: 2 };
const view: HasX = a;
console.log(a === b);
console.log(view === a);
//= false
//= true

//# value equality for primitives
const s = "a" + "b";
const n = 1 + 1;
const big = 1n + 1n;
const t = n > 1;
console.log(s === "ab", n === 2, big === 2n, t === true);
//= true true true true

//# statement, a closure in a for initializer keeps the initial value
const fs: (() => number)[] = [];
for (let [i, f] = [0, () => 7], g = () => i; i < 3; i++) { f = g; fs.push(() => i, f);  }
console.log(fs.map(f => f()).join());
fs.length = 0;
function* turns(): Generator<number, void, void> { for (let [i, f] = [0, () => 7], g = () => i; i < 3; i++) { f = g; fs.push(() => i, f); yield i; } }
for (const n of turns()) {}
console.log(fs.map(f => f()).join());
//= 0,0,1,0,2,0
//= 0,0,1,0,2,0

//# statement, a closure in a for initializer keeps the initial value
const fs: (() => number)[] = [];
for (let i = 0, f = () => i; i < 3; i++) { i += 0.5; fs.push(() => i, f);  }
console.log(fs.map(f => f()).join());
fs.length = 0;
function* turns(): Generator<number, void, void> { for (let i = 0, f = () => i; i < 3; i++) { i += 0.5; fs.push(() => i, f); yield i; } }
for (const n of turns()) {}
console.log(fs.map(f => f()).join());
//= 0.5,0,2,0
//= 0.5,0,2,0

//# Left to right for operands
function step(name: string, n: number): number { console.log(name); return n; }
console.log(step("a", 1) + step("b", 2));
//= a
//= b
//= 3

//# arguments
function step(name: string): string { console.log(name); return name; }
function f(x: string, y: string): void {}
f(step("a"), step("b"));
//= a
//= b

//# type 'void' is not assignable to type 'number'
function done(): void {} function f(): number { return done(); }
//! TS2322

//# level 4 A generic closure must handle the promise returned by its async callback
// spec: CMP-HIL-006(1,3)
function make<T>(x: T): () => Promise<T> { return async (): Promise<T> => x; }
class Queue<T> {
  private item: T;
  constructor(item: T) { this.item = item; }
  later(): () => Promise<T> { return async () => { console.log("running"); return this.item; }; }
}
function h<T>(x: T): number { const go = async (): Promise<void> => { console.log("void"); }; go(); return 1; }
async function run(): Promise<void> {
  const f = make<number>(4);
  console.log(await f());
  const g = new Queue<string>("q").later();
  const p = g();
  console.log("started");
  console.log(await p);
  console.log(h(true));
}
await run();
//! Ignoring a promise without handling it is not in Caldril at level 4. Await the promise or use void to mark an intentional discard.

//# level 3 Mark the discarded promise explicitly and await the generic closures
// spec: CMP-HIL-006(1,3)
function make<T>(x: T): () => Promise<T> { return async (): Promise<T> => x; }
class Queue<T> {
  private item: T;
  constructor(item: T) { this.item = item; }
  later(): () => Promise<T> { return async () => { console.log("running"); return this.item; }; }
}
function h<T>(x: T): number { const go = async (): Promise<void> => { console.log("void"); }; void go(); return 1; }
async function run(): Promise<void> {
  const f = make<number>(4);
  console.log(await f());
  const g = new Queue<string>("q").later();
  const p = g();
  console.log("started");
  console.log(await p);
  console.log(h(true));
}
await run();
//= 4
//= running
//= started
//= q
//= void
//= 1

//# iteration capability, an optional map takes a callback without a result
function f(a?: number[]): void {
    const none = a?.map(x => { console.log(x); });
    const more = a?.map(x => x + 1);
    console.log(none === undefined ? -1 : none.length, more?.join() ?? "none");
}
f([1, 2]); f();
const plain = [3].map(x => { console.log(x); });
console.log(plain.length);
//= 1
//= 2
//= 2 2,3
//= -1 none
//= 3
//= 1

//# local pattern, void forwarding
function done(): void { console.log("done"); }
function forward(): void { return done(); }
forward();
//= done

//# A void callback type does not erase the returned value.
const f: () => void = () => 5;
const v: void = f();
console.log(typeof v);
//= number

//# When a typed slot requires `void`, including a type argument
class Box<T> { constructor(readonly value: T) {} }
function f(): void {}
const box = new Box<void>(f());
console.log(typeof box.value);
//= undefined

//# level 4 A switch can evaluate a call that returns nothing
function f(): void {}
switch (f()) { default: console.log("x"); }
//= x

//# level 4 A void call in the selected conditional branch still runs
function f(): void { console.log("f"); }
const on: boolean = true;
const v = on ? f() : undefined;
console.log("end");
//= f
//= end

//# level 3 A task discarded with `void` that fails is reported as any task that nothing awaits.
async function f(): Promise<void> { throw new Error("bad"); }
void f();
//^ trap Caldril.TypeScript.Runtime.Error: bad

//# level 4 Concatenation calls an explicit zero-argument toString method
class Rule { toString(): string { return "rule"; } }
console.log("prefix" + new Rule());
//= prefixrule

//# + with an object
interface Rule { readonly id: string } const value: Rule = { id: "x" }; console.log("prefix" + value);
//! Implicitly converting an object to text or a number is not in Caldril at level 4. Read a field or call a conversion method explicitly.

//# A longer length is refused
const xs = [1]; xs.length += 1;
//! An array operation that can leave a hole is not in Caldril at level 4. Initialize every item. Use push to append or write an existing index.

//# level 4 Mapping String over an object whose toString requires an argument is refused
// spec: CMP-HIL-006(14)
class A<T> { constructor(public v: T) {} toString(x: T): string { return String(x); } }
console.log([new A(1)].map(String).join());
//! Converting a value whose toString requires an argument to text is not in Caldril at level 4. Call toString with its argument before converting or joining.

//# level 4 Array.from checks the text conversion performed by an alias of String
// spec: CMP-HIL-006(14)
const convert = String;
console.log(Array.from([new Map<string, number>()], convert).join());
//! Converting a Map to text is not in Caldril at level 4. Format the entries explicitly and join their text.

//# level 4 A zero-argument conversion supplied as a callback can use the class method
// spec: CMP-HIL-006(14)
class Label { toString(): string { return "ok"; } }
console.log([new Label()].map(String).join());
//= ok

//# level 4 An ordinary callback named String can format a Map explicitly
// spec: CMP-HIL-006(14)
function show(String: (value: Map<string, number>) => string): void {
    console.log([new Map<string, number>()].map(String).join());
}
show(value => "size=" + value.size);
//= size=0

//# level 4 An empty spread preserves the first callback position
// spec: CMP-HIL-006(14)
console.log([new Map<string, number>()].map(...[], String).join());
//! Converting a Map to text is not in Caldril at level 4. Format the entries explicitly and join their text.

//# level 4 A spread can supply the conversion callback itself
// spec: CMP-HIL-006(14)
const callbacks: [typeof String] = [String];
console.log([new Map<string, number>()].map(...callbacks).join());
//! Converting a Map to text is not in Caldril at level 4. Format the entries explicitly and join their text.

//# level 4 Array.from receives the conversion callback after a spread input
// spec: CMP-HIL-006(14)
const items = [new Map<string, number>()];
console.log(Array.from(...[items], String).join());
//! Converting a Map to text is not in Caldril at level 4. Format the entries explicitly and join their text.

//# level 4 Replacing a callback in a tuple changes the conversion used by map
// spec: CMP-HIL-006(14)
const callbacks: [(value: Map<string, number>) => string] = [String];
callbacks[0] = value => "size=" + value.size;
console.log([new Map<string, number>()].map(...callbacks).join());
//= size=0

//# A text conversion calls the toString() the value's type declares
class P { x = 1; } const p = new P(); console.log(`${p}`);
//! Implicitly converting an object to text or a number is not in Caldril at level 4. Read a field or call a conversion method explicitly.

//# A text conversion calls the toString() the value's type declares
interface Rule { readonly id: string } const value: Rule = { id: "x" }; console.log(`${value}`);
//! Implicitly converting an object to text or a number is not in Caldril at level 4. Read a field or call a conversion method explicitly.

//# A text conversion calls the toString() the value's type declares
class Rule { constructor(readonly id: string) {} }
const rule = new Rule("R1");
console.log(`${rule}`);
//! Implicitly converting an object to text or a number is not in Caldril at level 4. Read a field or call a conversion method explicitly.

//# level 4 Mapping String over a plain class instance uses the default object text
class W { a = 1; }
console.log([new W()].map(String).join());
//= [object Object]

//# String stored as a method converts its argument.
interface A { a: number } interface H { f(x: A): string } const h: H = { f: String }; console.log(h.f({ a: 2 }));
//= [object Object]

//# A text conversion calls the toString() the value's type declares
class NoText {}
const other: number = "wrong";
const text = `${new NoText()}`;
//! TS2322

//# A text conversion calls the toString() the value's type declares
import { NamedRule, Rule } from "Results/result.ts";
const rule = new Rule("x");
const named = new NamedRule("y");
console.log(`${rule}`, `${named}`);
const count: number = "unrelated";
//@ Results/result.ts
export class Rule { constructor(public key: string) {} }
export class NamedRule extends Rule { toString(): string { return this.key; } }
export function emit(value: JsonValue): void { console.log(JSON.stringify(value)); }
export function emitUnion(value: JsonValue | Rule): void {}
export function keys(): string[] { return ["b", "a"]; }
//! TS2322

//# level 4 String.raw converts an array substitution to its joined text
console.log(String.raw`${[1, 2]}`);
//= 1,2

//# level 4 Explicit String conversion of a generic value follows the supplied type
function f<T>(x: T): string { return String(x); }
console.log(f(42), f(true), f([1, 2]));
//= 42 true 1,2

//# A text conversion calls the toString() the value's type declares
class N { toString(): string { return "n"; } } class P { x = 1; } function f(u: N | P): string { return `${u}`; } console.log(f(new P()));
//! Implicitly converting an object to text or a number is not in Caldril at level 4. Read a field or call a conversion method explicitly.

//# A text conversion calls the toString() the value's type declares
interface I { x: number; } const i: I = { x: 1 }; console.log(`${i}`);
//! Implicitly converting an object to text or a number is not in Caldril at level 4. Read a field or call a conversion method explicitly.

//# level 4 String.raw refuses the text of a class constructor
class C {}
console.log(String.raw`${C}`);
//! = Caldril cannot yet compile the text of a Function. Write a function with the exact parameter and return types required here and call the original inside it.

//# A text conversion calls the toString() the value's type declares
function f(): void {} function* g() { yield 1; } class C {}  console.log(`${g()}`);
//! Implicitly converting an object to text or a number is not in Caldril at level 4. Read a field or call a conversion method explicitly.

//# an element of join calls the toString() that its static type declares or inherits, accessible and callable with no arguments
function f(xs: Function[]): string { return xs.join(); }
//! join-element-text

//# level 4 Reading a base array view observes the original elements
class S { a: number = 1; }
class C extends S { b: number = 2; }
const cs: C[] = [new C()];
const ss: S[] = cs;
console.log(ss.length, ss.at(0)?.a);
//= 1 1

//# level 2 Refused for implicitly converting an object to text or a number — json store diagnostics, library types with declared to string still have template text
const e = new Error("x");
console.log(`${e}`);
console.log(`${/x/}`);
//! Implicitly converting an object to text or a number is not in Caldril at level 2. Read a field or call a conversion method explicitly.
//! Implicitly converting an object to text or a number is not in Caldril at level 2. Read a field or call a conversion method explicitly.

//# An untagged template literal's substitution `${o}`, `String(o)` and an element of `join` call the `toString()` that `o`'s static type declares or …
class Point { constructor(readonly n: number) {} toString(): string { return "p" + this.n; } }
class More extends Point {}
console.log(`${new Point(1)}`);
console.log(String(new Point(1)));
console.log([new Point(1), new Point(2)].join("-"));
console.log(`${new More(3)}`);
//= p1
//= p1
//= p1-p2
//= p3

//# level 2 Refused for implicitly converting an object to text or a number — a class, an interface or an object type with a `toString` accessible at the conversion site
interface Texted { toString(): string; }
class Named { toString(): string { return "named"; } }
const view: Texted = new Named();
console.log(`${view}`);
const literal = { toString(): string { return "literal"; } };
console.log(String(literal));
function show(o: { toString(): string; n: number }): string { return `${o}`; }
console.log(show({ n: 1, toString() { return "typed"; } }));
//! Implicitly converting an object to text or a number is not in Caldril at level 2. Read a field or call a conversion method explicitly.
//! Implicitly converting an object to text or a number is not in Caldril at level 2. Read a field or call a conversion method explicitly.

//# the error's name, then `: ` and its message; the name alone when the message is empty, the message alone when the name is (`Error: x`, `Error`, …
console.log(new Error("x").toString());
console.log(new Error().toString());
console.log(new RangeError("r").toString());
const unnamed = new Error("only");
unnamed.name = "";
console.log(unnamed.toString());
//= Error: x
//= Error
//= RangeError: r
//= only

//# level 2 Refused for implicitly converting an object to text or a number — A subclass inherits it, may override it (with `override`) and reach it through `super.toString()`
class Plain extends Error {}
class Bracketed extends Error { override toString(): string { return "[" + super.toString() + "]"; } }
console.log(new Plain("a").toString());
console.log(new Bracketed("b").toString());
const error: Error = new Bracketed("b");
console.log(`${error}`);
//! Implicitly converting an object to text or a number is not in Caldril at level 2. Read a field or call a conversion method explicitly.

//# the constructor of `Error`, `RangeError`, `TypeError`, `SyntaxError` and of a subclass inheriting one of those constructors takes an optional …
class Own extends RangeError {}
const why = new Error("why");
const all: Error[] = [new Error("a", { cause: why }), new RangeError("b", { cause: why }), new TypeError("c", { cause: why }), new SyntaxError("d", { cause: why }), new Own("e", { cause: why })];
console.log(all[0].cause === why, all[1].cause === why, all[2].cause === why, all[3].cause === why, all[4].cause === why);
//= true true true true true

//# The `AggregateError` constructor takes an errors array first, copies its elements into its own `errors` array, and then takes the optional message …
const one = new Error("one");
const list: unknown[] = [one];
const error = new AggregateError(list, "all", { cause: one });
list.push(2);
console.log(error.errors.length, error.message, error.cause === one);
console.log(new AggregateError([]).errors.length, new AggregateError([]).message === "");
//= 1 all true
//= 0 true

//# level 2 Refused for accessing an object through `any` or `unknown` — an assertion to a readonly array keeps a template's array, and a copy of it may be written
import { force } from "Parts/force.ts";
function read(s: TemplateStringsArray): void { const u: unknown = s; const w = u as readonly string[]; console.log(w[0], w === s, force([...s]).length); }
read`abc`;
//@ Parts/force.ts
export function force(u: unknown): string[] { return u as string[]; }
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.

//# level 2 Refused for accessing an object through `any` or `unknown` — an assertion that would make a template's array writable traps
function write(s: TemplateStringsArray): void { const w = s as unknown as string[]; w[0] = "changed"; }
write`abc`;
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.

//# level 2 Refused for accessing an object through `any` or `unknown` — the raw array of a template is not writable either, also where another project asserts it
import { force } from "Parts/force.ts";
function write(s: TemplateStringsArray): void { force(s.raw); }
write`abc`;
//@ Parts/force.ts
export function force(u: unknown): string[] { const w = u as string[] | undefined; return w ?? []; }
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.

//# a value of type void is printed as undefined
function f(): void { console.log("called"); }
console.log(f()); console.log("a", f(), 1);
const v = f(); console.log(v);
console.log([1].forEach(x => console.log(x)));
//= called
//= undefined
//= called
//= a undefined 1
//= called
//= undefined
//= 1
//= undefined

//# A callback contextually typed void can still return a value.
function f(): void {} const give: () => void = () => 5;
function show(u: unknown): void { console.log(u === undefined, typeof u); }
const u: unknown = give(); show(u); show(f());
function g(): unknown { return give(); } show(g());
const o: { u: unknown } = { u: f() }; show(o.u);
function id<T>(x: T): T { return x; } show(id(give()));
//= false number
//= true undefined
//= false number
//= true undefined
//= false number

//# alone an async function gives undefined for a void value where unknown is promised
function f(): void {} async function g(): Promise<unknown> { return f(); }
console.log((await g()) === undefined);
//= true

//# an optional call of a void method gives undefined where its value is used
class A { m(): void { console.log("m"); } f: (() => void) | undefined = undefined; }
function show(u: unknown): void { console.log(u === undefined, typeof u); }
function f(a: A | undefined): void { const r = a?.m(); console.log(r); const u: unknown = a?.m(); show(u); show(a?.f?.()); }
f(undefined); const a = new A(); a.f = () => 5; f(a);
//= undefined
//= true undefined
//= true undefined
//= m
//= undefined
//= m
//= true undefined
//= true undefined

//# level 3 evaluation order, the old value, the object and the index come before the right side
function say(name: string, v: number): number { console.log(name); return v; }
const xs = [1, 2, 3];
function array(): number[] { console.log("array"); return xs; }
function callee(): (n: number) => void { console.log("callee"); return n => {}; }
let x = 1;
function bump(): number { x = 10; return 5; }
x += bump();
console.log(x);
array()[say("index", 0)] = say("value", 9);
callee()(say("argument", 1));
//= 6
//= array
//= index
//= value
//= callee
//= argument

//# level 4 A condition tests an unknown value at runtime
function test(x: unknown): string { return x ? "yes" : "no"; }
console.log(test(1), test(0), test(undefined));
//= yes no no

//# level 4 A condition accepts unconstrained type arguments
function test<T>(x: T): string { return x ? "yes" : "no"; }
console.log(test(1), test(""), test(null));
//= yes no no

//# assignment as an expression, steps give the old or the new value
let i = 1;
console.log(i++, i, ++i, i--, --i);
const sum = (i = 5) + i;
console.log(sum);
//= 1 2 3 3 1
//= 10

//# void, a void call is a branch of a statement and an optional one is returned
class H { f(): void { console.log("h"); } }
function g(h?: H): void { return h?.f(); }
g();
g(new H());
const on: boolean = true;
on ? console.log("yes") : console.log("no");
//= h
//= yes

//# text, an array held as unknown joins its items
const u: unknown = [1];
console.log(`${u}`);
//= 1

//# absence, a comparison with either absent value is allowed where the value is never absent
const n: number = 3, o = { a: 1 };
console.log(n ?? 9, o?.a, n == null, n != null);
//= 3 1 false true

//# text with +, an unknown value is refused
const u: unknown = "a";
console.log("s" + u);
//! Arithmetic on an `unknown` value is not in Caldril at level 4. Narrow the value first. Convert strings explicitly and handle bigint separately.

//# 'in' for a position that a tuple can be without
const t: [string, number?] = ["b"]; console.log(1 in t, t.length);
const v: [string, number?, boolean?] = ["b", 1]; console.log(0 in v, 1 in v, 2 in v, "1" in v);
function f(u: [string] | [string, number]): string { return 1 in u ? "two " + u[1] : "one"; } console.log(f(["a"]), f(["a", 3]));
function g(u: readonly [string, number?] | { a: 1 }): string { return "a" in u ? "o" : "t"; } console.log(g(["x"]), g({ a: 1 }));
//= false 1
//= true true false true
//= one two 3
//= t o

//# a whole number that a number holds, or that JavaScript writes for one, and a fraction are what they were
console.log(9007199254740991, 9007199254740994, 123456789012345680000, 1e23, 0.1, 1.79769313486231570814527423732e+308, 0xffffffffffff0000);
//= 9007199254740991 9007199254740994 123456789012345680000 1e+23 0.1 1.7976931348623157e+308 18446744073709486000

//# level 4 A decimal literal beyond the finite range becomes positive infinity
console.log(1e400);
//= Infinity

//# alone A callback declared void can still give a value
interface H { on?: (x: number) => void | Promise<void>; stop: () => void | string; }
const h: H = { stop: () => {} }; console.log(h.stop() === undefined); h.stop = () => "s"; console.log(h.stop());
const cb: () => void = () => 5;
class A { m(): void | number { return 1; } } class D extends A { override m(): number { return 7; } } const d: A = new D(); console.log(d.m());
function g(x: number): void | number { if (x > 0) return; return x; } console.log(g(1), g(-1));
function k(x: number): void | number { if (x > 0) return cb(); return x; } console.log(k(1), k(-1));
let y: number | void = 3; if (g(-1) === -1) y = cb(); const z: number | void = y; console.log(z);
const xs: (number | void)[] = [1, undefined, cb()]; console.log(xs.length, xs[2] === undefined);
const o: { r: number | void } = { r: cb() }; console.log(o.r === undefined, typeof o.r);

function u(v: string | void) { console.log(v ?? "none"); } u("t"); u();
const m = new Map<string, number | void>([["a", cb()]]); console.log(m.get("a") === undefined, m.has("a"));
const j: (x: number) => number | void = x => x > 1 ? x : undefined; console.log(j(2), j(1));
//= true
//= s
//= 7
//= undefined -1
//= 5 -1
//= 5
//= 3 false
//= false number
//= t
//= none
//= false true
//= 2 undefined

//# A function with the result `number | void`, called, mapped and narrowed
function f(x: number): number | void { if (x > 1) return x; } const a = f(2); if (typeof a === "number") console.log(a + 1); console.log(typeof f(0));
for (const v of [f(2), f(0)]) if (v !== undefined) console.log(v); console.log([1, 2, 3].map(f).filter(x => x !== undefined).length); console.log([1,2].map(f).length);
//= 3
//= undefined
//= 2
//= 2
//= 2

//# level 4 A callback with an erased return cannot promise string or void
const cb: () => void = () => 5;
const k: () => void | string = cb;
//! Using a callback that cannot accept all supplied arguments is not in Caldril at level 4. Wrap it in an arrow that passes only the accepted arguments.

//# level 4 A conditional with a void callback preserves its actual return value
const c = true as boolean;
const cb: () => void = () => 5;
const t: number | void = c ? cb() : 3;
console.log(t, typeof t);
//= 5 number

//# alone A method that gives nothing in one class of a union and a value in the other
class A { m(): void { console.log("a"); } }
class B { m(): number { console.log("b"); return 1; } }
function f(x: A | B): number | void { x.m(); return x.m(); }
console.log(f(new A()), f(new B()));
//= a
//= a
//= b
//= b
//= undefined 1

//# level 2 Refused for loose equality (`==` or `!=`) — `==` and `!=` between two values of one primitive type are `===` and `!==`
const t: string = "a", n: number = 3, m = new Map<string, number>([["a", 1]]);
console.log(t == "a", t != "a", n != 3, m.get("a") == 1, m.get("b") == 1, m.get("b") != 1);
type S = { k: "a"; x: number } | { k: "b"; y: string };
const f = (s: S) => s.k == "a" ? s.x : s.y; console.log(f({ k: "a", x: 1 }), f({ k: "b", y: "z" }));
const g = (v: string | number) => [typeof v != "string", typeof v == "number", "string" != typeof v].join(); console.log(g("a"), g(1));
async function h(p: Promise<string>): Promise<boolean> { return (await p) == "q"; } void h(Promise.resolve("q")).then(x => console.log(x));
const z = 0 / [0][0]; console.log(z == z);
//! Loose equality (`==` or `!=`) is not in Caldril at level 2. Use === or !==.
//! Loose equality (`==` or `!=`) is not in Caldril at level 2. Use === or !==.
//! Loose equality (`==` or `!=`) is not in Caldril at level 2. Use === or !==.
//! Loose equality (`==` or `!=`) is not in Caldril at level 2. Use === or !==.
//! Loose equality (`==` or `!=`) is not in Caldril at level 2. Use === or !==.
//! Loose equality (`==` or `!=`) is not in Caldril at level 2. Use === or !==.
//! Loose equality (`==` or `!=`) is not in Caldril at level 2. Use === or !==.
//! Loose equality (`==` or `!=`) is not in Caldril at level 2. Use === or !==.
//! Loose equality (`==` or `!=`) is not in Caldril at level 2. Use === or !==.
//! Loose equality (`==` or `!=`) is not in Caldril at level 2. Use === or !==.
//! Loose equality (`==` or `!=`) is not in Caldril at level 2. Use === or !==.
//! Loose equality (`==` or `!=`) is not in Caldril at level 2. Use === or !==.

//# undefined and null are equal for `==`, and an object or a type parameter can convert
function a(x: string | undefined, y: string | null): boolean { return x == y; }
function b<T extends string>(x: T, y: string): boolean { return x == y; }
console.log(a(undefined, null), b("p", "p"));
//! Loose equality (`==` or `!=`) is not in Caldril at level 4. Use === or !==.
//! Loose equality (`==` or `!=`) is not in Caldril at level 4. Use === or !==.

//# A dictionary beside a function, which `typeof` tells apart
type H = Record<string, string> | (() => Record<string, string>);
interface Options { readonly headers?: H }
const read = ({ headers }: Options): string => Object.keys(typeof headers === "function" ? headers() : headers ?? {}).join();
console.log(read({ headers: { a: "1" } }), read({ headers: () => ({ b: "1", c: "2" }) }), read({}), "-");
type V = string | number[] | Record<string, number> | ((n: number) => number);
function use(v: V): string { if (typeof v === "string") return v; if (typeof v === "function") return `f${v(1)}`; if (Array.isArray(v)) return v.join(); return Object.keys(v).join("|") + (v.a ?? 0); }
console.log(use("s"), use([1, 2]), use({ a: 1, b: 2 }), use((n) => n + 1));
const kinds: V[] = [{ z: 1 }, (n) => n, "t"]; console.log(kinds.map((k) => typeof k).join());
const make = (h: H): H => h; const h = make({ q: "1" }); const all: Record<string, string> = { ...(typeof h === "function" ? h() : h), w: "2" }; console.log(Object.keys(all).join());
const u: unknown = make(() => ({ z: "1" })); console.log(typeof u, h === make(h));
//= a b,c  -
//= s 1,2 a|b1 f2
//= object,function,string
//= q,w
//= function true

//# alone A number returned through void does not fit a string or void parameter
const cb: () => void = () => 5;
function u(v: string | void) { console.log(v ?? "none"); }
u(cb());
//^ trap TypeMismatch
