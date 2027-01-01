//# level 4 A collection union must have compatible operands
class A { v = 1; }
class B extends A {}
const all = new Set<A>([new A()]);
console.log(all.union(new Set<B>([new B()])).size);
//! = Caldril cannot yet compile a collection union. Specify the key and value types and add each entry separately.

//# arrays are dense (no holes), so an array literal with a hole ([1, , 3]) is refused
const a: (number | undefined)[] = [1, , 3];
console.log(a.length);
//! An omitted array element is not in Caldril at level 4. Use a dense list with a presence tag or store the present indices separately.

//# level 3 for await of, builtins are live and patterns retain their positions
const xs = [1, 2];
const captures: (() => number)[] = [];
for await (let n of xs) {
    captures.push(() => n);
    if (n === 1) xs.push(3);
    n += 10;
}
console.log(captures[0](), captures[1](), captures[2]());
for await (const cp of "A🍎") console.log(cp);
const map = new Map<string, number>();
map.set("a", 4); map.set("b", 5);
for await (const [key, value] of map) {
    console.log(key, value);
    if (key === "a") { map.delete("b"); map.set("c", 6); }
}
let left = 0, right = 0;
for await ([left, right] of [[7, 8]]) console.log(left, right);
const set = new Set<number>([9, 10]);
for await (const n of set) {
    console.log(n);
    if (n === 9) { set.delete(10); set.add(11); }
}
//= 11 12 13
//= A
//= 🍎
//= a 4
//= c 6
//= 7 8
//= 9
//= 11

//# `Map` and `Set` iterate in insertion order
const m = new Map([["b", 1], ["a", 2], ["c", 3]]);
m.set("b", 4);
console.log([...m.keys()].join(","), [...new Set(["b", "a", "c", "b"])].join(","));
//= b,a,c b,a,c

//# `sort` is stable
const rows = [{ n: "c", k: 2 }, { n: "b", k: 1 }, { n: "d", k: 2 }, { n: "a", k: 1 }];
rows.sort((x, y) => x.k - y.k);
console.log(rows.map(r => `${r.n}${r.k}`).join(" "));
//= b1 a1 c2 d2

//# level 3 a read or a write at any other index (negative, … traps `InvalidArray` (Q2)
function read(xs: number[], i: number): number { return xs[i]; }
read([1], -1);
//^ trap InvalidArray: main.ts:1:57: InRange

//# a longer length is refused (14, item 18): `a.length += n` … at compile time
const a = [1];
const n = 2;
a.length += n;
//! An array operation that can leave a hole is not in Caldril at level 4. Initialize every item. Use push to append or write an existing index.

//# The iterator of a Map can be kept
const m = new Map([["a", 1]]);
const it = m.entries();
for (const [k] of it) console.log(k);
//= a

//# an existing union whose members get new views (`number | A` read as `number | I`)
class A { a = 1; }
interface I { readonly a: number; }
class Holder { x: number | A = 1; }
const v: { readonly x: number | I } = new Holder();
console.log(typeof v.x);
//= number

//# `ReadonlyMap<K, V>` … expose the lookup, size and iteration operations
const m: ReadonlyMap<string, number> = new Map([["a", 1], ["b", 2]]);
console.log(m.get("a"), m.has("b"), m.size);
let s = "";
for (const [k, v] of m) s += k + v;
console.log(s);
let t = "";
m.forEach((v, k) => { t += k + v; });
console.log(t);
console.log([...m.keys()].join(""), [...m.values()].reduce((a, b) => a + b));
console.log([...m.entries()].length);
//= 1 true 2
//= a1b2
//= a1b2
//= ab 3
//= 2

//# `ReadonlySet<T>` expose the lookup, size and iteration operations
const s: ReadonlySet<number> = new Set([1, 2]);
let a = "", b = "";
for (const v of s) a += v;
s.forEach(v => { b += v; });
console.log(s.has(1), s.size, a, b, [...s.keys()].join(""), [...s.entries()].length);
//= true 2 12 12 12 2

//# A WeakMap or WeakSet key is a non-null object, function or array, compared by identity
console.log(new WeakMap<bigint, string>().get(1n));
//! TS2344

//# `WeakMap<K, V>` has `get`, `set`, `has`, `delete`, `getOrInsert` and `getOrInsertComputed`
const m = new WeakMap<object, number>();
const k = { a: 1 }, k2 = { a: 2 };
m.set(k, 1);
console.log(m.get(k), m.has(k), m.delete(k), m.has(k), m.getOrInsert(k, 2), m.getOrInsert(k, 9), m.getOrInsertComputed(k2, () => 3));
//= 1 true true false 2 2 3

//# `WeakSet<T>` has `add`, `has` and `delete`.
const s = new WeakSet<object>();
const k = { a: 1 };
s.add(k);
console.log(s.has(k), s.delete(k), s.has(k));
//= true true false

//# a primitive, string or nullable key type is refused.
const m = new WeakMap<number, number>();
//! TS2344

//# Set algebra takes another typed Set or ReadonlySet of the same element type and uses Set key equality.
const a = new Set([1, NaN]), b: ReadonlySet<number> = new Set([NaN, 2]);
console.log(a.intersection(b).size, a.difference(b).size, a.intersection(new Set([NaN])).has(NaN));
//= 1 1 true

//# Union, difference and symmetric difference return fresh sets in receiver order, followed where applicable by right-only elements in operand order.
const a = new Set([3, 1, 2]), b = new Set([5, 2, 4]);
console.log([...a.union(b)].join());
console.log([...a.difference(b)].join());
console.log([...a.symmetricDifference(b)].join());
console.log([...a].join());
//= 3,1,2,5,4
//= 3,1
//= 3,1,5,4
//= 3,1,2

//# A writable Map's `getOrInsert(key, value)` evaluates both arguments and returns an existing value (including absence) or inserts the supplied value.
const seen: string[] = [];
const map = new Map<string, number | undefined>([["a", 1], ["none", undefined]]);
function key(k: string): string { seen.push("key"); return k; }
function value(v: number): number { seen.push("value"); return v; }
const old = map.getOrInsert(key("a"), value(9));
console.log(seen.splice(0).join(" "), old);
const added = map.getOrInsert(key("b"), value(5));
console.log(seen.join(" "), added, map.get("b"));
const absent = map.getOrInsert("none", 7);
console.log(absent === undefined, map.size);
//= key value 1
//= key value 5 5
//= true 3

//# `getOrInsertComputed(key, compute)` calls `compute(key)` only for a missing key, then sets the returned value in the current table.
const map = new Map<string, string>([["a", "1"]]);
function compute(key: string): string { console.log("computed " + key); map.set(key, "other"); return key + "!"; }
console.log(map.getOrInsertComputed("a", compute));
console.log(map.getOrInsertComputed("b", compute), map.get("b"));
//= 1
//= computed b
//= b! b!

//# A Map's keys and values and a Set's elements can have any representable value type, including type parameters in a generic class or function.
class Table<K, V> {
    private readonly map = new Map<K, V>();
    private readonly seen = new Set<V>();
    set(key: K, value: V): void { this.map.set(key, value); this.seen.add(value); }
    get(key: K): V | undefined { return this.map.get(key); }
    size(): number { return this.seen.size; }
}
const byObject = new Map<{ n: number }, () => string>();
const key = { n: 1 };
byObject.set(key, () => "a");
const table = new Table<string, number[]>();
const list = [1];
table.set("x", list);
console.log(byObject.size, byObject.get(key)?.(), table.get("x") === list, table.size());
//= 1 a true 1

//# Instantiating the collection preserves the equality rule for its key type.
function count<T>(items: T[]): number { return new Set<T>(items).size; }
console.log(count([NaN, NaN]), count(["ab", "a" + "b"]), count([{ n: 1 }, { n: 1 }]));
//= 1 1 2

//# A parameter's default gives the undefined of a chain that found nothing, where the parameter's type has it
const r: Record<string, string> = { b: "xy" };
const text = (n: number | undefined = r["a"]?.length): string => n === undefined ? "none" : n.toFixed(1);
function f(n: number | undefined = r["b"]?.length): string { return String(n); }
class C { constructor(public n: number | undefined = r["a"]?.length) {} }
console.log(text(), text(2), f(), new C().n);
//= none 2.0 2 undefined

//# Map and Set, their methods say what they found and return the collection
const m = new Map<string, number | undefined>([["a", 1], ["b", 2], ["a", 3]]);
console.log([...m.keys()].join(), m.get("a"), m.size);
console.log(m.set("c", undefined) === m, m.get("c"), m.has("c"), m.get("d"), m.has("d"));
console.log(m.delete("c"), m.delete("c"), m.size);
m.forEach((value, key, all) => { console.log(value, key, all === m); });
m.clear();
const s = new Set<number>();
console.log(m.size, s.add(7) === s, s.add(7).size, s.delete(8));
s.forEach((value, key, all) => { console.log(value, key, all === s); });
//= a,b 3 2
//= true undefined true undefined false
//= true false 2
//= 3 a true
//= 2 b true
//= 0 true 1 false
//= 7 7 true

//# level 3 an array's length, a number that is no length throws
function f(a: number[], n: number): string {
    try { a.length = n; return "ok"; } catch (e) { return e instanceof RangeError ? "RangeError" : "other"; }
}
console.log(f([1, 2], -1), f([1, 2], 1.5), f([1, 2], NaN), f([1, 2], 2 ** 40), f([1, 2], 1));
//= RangeError RangeError RangeError RangeError ok

//# tested read, a default after a test that found nothing
const r: Record<string, number> = {};
if (r["a"] === undefined) { const v: number = r["a"] ?? 5; console.log(v); }
//= 5

//# Writing at length appends an item.
const xs = [1];
xs[xs.length] = 2; console.log(xs.length, xs.join());
//= 2 1,2

//# dictionary, the pairs a callback makes for Object.fromEntries take the dictionary's value type
const emit = (value: JsonValue): void => { console.log(JSON.stringify(value)); };
const keys = ["a", "b"];
const nulls: Record<string, number | null> = Object.fromEntries(keys.map(k => [k, 1]));
const written: Record<string, number | undefined> = Object.fromEntries(keys.map((k): [string, number] => [k, 2]));
const pair = (k: string): [string, number] => [k, 3];
const named: Record<string, JsonValue> = Object.fromEntries(keys.map(pair));
const kept: [string, number] = ["z", 9];
const some: Record<string, number | null> = Object.fromEntries(keys.map(k => k === "a" ? [k, 4] : kept));
const from: Record<string, number | null> = Object.fromEntries(Array.from(keys, (k): [string, number] => [k, 5]));
const flat: Record<string, number | null> = Object.fromEntries(keys.flatMap((k): [string, number][] => [[k, 6]]));
console.log(JSON.stringify(nulls)); console.log(written["b"]); emit(named); console.log(JSON.stringify(some)); console.log(JSON.stringify(from)); console.log(JSON.stringify(flat));
emit(Object.fromEntries(keys.map(k => [k, 7])));
//= {"a":1,"b":1}
//= 2
//= {"a":3,"b":3}
//= {"a":4,"z":9}
//= {"a":5,"b":5}
//= {"a":6,"b":6}
//= {"a":7,"b":7}

//# level 3 A Map or Set stands beside a type that cannot be iterated, and `typeof` tells them apart
type Sizes = Map<string, number> | number;
const m = new Map([["a", 1], ["b", 2]]);
const size = (x: Sizes | undefined): number => typeof x === "number" ? x : x?.size ?? -1;
const sizes: Sizes[] = [m, 7];
class Box { held: Set<string> | boolean | null = null; }
const box = new Box(), before = box.held;
box.held = new Set(["x"]);
function* each(): Generator<Sizes> { yield m; yield 4; }
let text = "";
for (const x of each()) text += typeof x === "object" ? [...x.keys()].join("") : x;
console.log(size(m), size(7), size(undefined), sizes[0] === m, typeof sizes[1], before === null, typeof box.held === "object" ? box.held.has("x") : 0, text);
//= 2 7 -1 true number true true ab4

//# A Map or a number is the type of a conditional expression
const pick = (n: number) => n > 0 ? new Map([["n", n]]) : n;
const x = pick(3), y = pick(-3);
const z = [1, 0].map(n => n === 1 ? new Set([n, 5]) : n);
console.log(typeof x === "number" ? x : x.get("n"), typeof y, z.map(s => typeof s === "number" ? s : s.size).join());
//= 3 number 2,0

//# A Map stands beside a class and a function, which `instanceof` and `typeof` tell apart
class Point { constructor(readonly x: number) {} }
function f(v: Map<string, number> | Point | (() => number)): number { return typeof v === "function" ? v() : v instanceof Point ? v.x : v.size; }
console.log(f(new Map([["a", 1]])), f(new Point(5)), f(() => 9));
//= 1 5 9

//# A Map or a number crosses projects
import { find, sizeOf } from "Maps/find.ts";
const a = find(true), b = find(false);
console.log(typeof a, typeof b, sizeOf(a), sizeOf(b), sizeOf(new Map<string, number>()));
//@ Maps/find.ts
export function find(all: boolean): Map<string, number> | number { return all ? new Map([["k", 1]]) : 8; }
export function sizeOf(x: Map<string, number> | number): number { return typeof x === "number" ? x : x.size; }
//= object number 1 8 0

//# level 3 A Map or a number cast to the one it is not traps
const xs: (Map<string, number> | number)[] = [new Map<string, number>(), 2];
(xs[1] as Map<string, number>).size;
//^ trap TypeMismatch: object is not assignable to 'Caldril.TypeScript.Runtime.collections.ts.Map`2<string, f64>'

//# compile Map, set and iterable unions can appear in signatures
function a(x: Map<string, number> | string): void {}
function b(x: Map<string, number> | Map<number, string>): void {}
function c(x: Map<string, number> | Set<string>): void {}
function d(x: Set<number> | Uint8Array): void {}
function e(x: Map<string, number> | object): void {}
function f(x: Map<string, number> | Record<string, number>): void {}

//# A Map is not given where a Map of more, or a number, is wanted
const m = new Map<string, number>();
const wide: Map<string, number | string> | number = m;
//! Assigning a method that accepts fewer values than callers may pass is not in Caldril at level 4. The source type is 'Map<string, number>' and the destination is 'number | Map<string, string | number>' at 'set'. Match the method parameter types at the declaration.

//# A WeakMap or WeakSet stands beside another type
class Key { constructor(readonly n: number) {} }
const k = new Key(4), w = new WeakMap<Key, number>([[k, 6]]), s = new WeakSet<Key>([k]);
const read = (x: WeakMap<Key, number> | string | number[]): string => typeof x === "string" ? x : Array.isArray(x) ? x.join() : `${x.get(k)}`;
const has = (x: WeakSet<Key> | Key | undefined): boolean => x === undefined ? false : x instanceof Key ? x.n > 4 : x.has(k);
const picked = (n: number) => n > 0 ? w : n;
const p = picked(1);
console.log(read(w), read("t"), read([1, 2]), has(s), has(k), has(undefined), typeof p === "number" ? p : p.has(k));
//= 6 t 1,2 true false false true

//# A WeakMap beside a promise is told from it, and an await gives either
async function kind(x: WeakMap<object, number> | Promise<number>): Promise<string> { const y = await x; return typeof y === "number" ? "number " + y : "map"; }
console.log(await kind(new WeakMap()), await kind(Promise.resolve(1)));
//= map number 1

//# compile Awaiting a map or a promised set can discard the result
async function one(x: Map<string, number> | Promise<Set<number>>): Promise<void> { await x; }
async function each(xs: (Map<string, number> | Promise<Set<number>>)[]): Promise<void> { for await (const x of xs) {} }

//# compile Weak collections can appear in unions with other key types
function a(x: WeakMap<object, number> | WeakMap<object, string>): void {}
function b(x: WeakSet<object> | Record<string, number>): void {}

//# a member that the default of a tested read lacks is undefined where it is shown
// spec: CMP-HIL-005(11)
const d: Record<string, { n: number }> = {}; const x = d["q"] ?? {}; x.n; console.log(x.n, "n" in x);
//= undefined false

//# alone a read of a member that the default of a tested read lacks traps, 1
// spec: CMP-HIL-005(11)
const d: Record<string, { n: number }> = {}; const x = d["q"] ?? {}; console.log(x.n + 1);
//^ trap TypeMismatch: main.ts:1:82: expected Number

//# a pattern whose defaults cover what the default of a read lacks takes them
const d: Record<string, { n: number }> = { p: { n: 1 } }; const { n = 3 } = d["q"] ?? {}; const { n: m = 4 } = d["p"] ?? {}; console.log(n, m);
//= 3 1

//# alone a read of a member that the default of a tested read lacks traps, 2
const l: { n: number; s: string }[] = []; const { n, s } = l[0] ?? { s: "d" };
//^ trap TypeMismatch: main.ts:1:60: expected Number

//# a read of a member that the default of a tested read lacks traps, 3
const l: { p: { n: number } }[] = []; const x = l[0] || { p: {} }; x.p.n;
//^ trap TypeMismatch: object is not assignable to '{n: f64}'

//# an object literal beside a tested read, taken apart by a pattern with defaults, is taken as it is
interface Item { n: number; k: string; list: number[]; }
const items: Record<string, Item> = {};
const rows: Item[] = [];
const { n = 3, k = "d", list = [1] } = items["q"] ?? {};
console.log(n, k, list.length);
const { n: m = 4, k: l } = rows[0] || { k: "z" };
console.log(m, l);
let o = 0;
({ n: o = 5 } = items["q"] ?? {});
console.log(o);
items["q"] = { n: 6, k: "there", list: [] };
({ n: o = 5 } = items["q"] ?? {});
const { k: kept = "no" } = items["q"] || {};
const { n: only } = rows[0] ?? { n: 7 };
console.log(o, kept, only);
//= 3 d 1
//= 4 z
//= 5
//= 6 there 7

//# a loop's pattern with defaults takes the literal beside a tested read as it is
const rows: { n: number; k: string }[] = [{ n: 1, k: "a" }];
for (const { n = 3, k = "z" } of [rows[0] ?? {}]) console.log(n, k);
for (const { n = 3, k = "z" } of [rows[1] || {}]) console.log(n, k);
for (const { n = 3, k } of [rows[2] ?? { k: "u" }]) console.log(n, k);
//= 1 a
//= 3 z
//= 3 u

//# level 3 an object spread out of a missing item and an empty literal has what the literal has
const d: Record<string, { n: number }> = {};
const free: { n?: number; z: number } = { ...(d["q"] ?? {}), z: 1 };
console.log(free.z, free.n);
//= 1 undefined

//# level 3 a read of a member that a copy of a missing item lacks traps
const d: Record<string, { n: number }> = {};
const o = { ...(d["q"] ?? {}), z: 1 };
o.n;
//^ trap TypeMismatch: main.ts:2:7: expected Number

//# level 3 an object literal beside a tested read is what is written, and lacks the rest
type Row = { n: number; k: string };
const table: Record<string, Row> = { q: { n: 1, k: "q" } }, list = [{ n: 1, k: "z" }];
const none = list[3] ?? { k: "none" };
const has = (row: Row) => "n" in row;
const wide: { readonly n?: number; readonly k: string } = none;
console.log(none.k, has(none), has(list[0]!), "n" in (table["q"] ?? {}), "n" in (table["r"] ?? {}), "k" in (table["r"] || {}));
console.log(wide.n, "n" in wide, wide.k);
const spread = { ...(table["r"] ?? {}), z: 1 }, full = { ...(table["q"] ?? {}), z: 2 };
console.log("n" in spread, "k" in spread, spread.z, "n" in full, full.n, full.k, full.z);
console.log(none, { ...none }, spread, full, table["r"] ?? {}, Object.keys(table["r"] ?? {}).length, [table["r"] ?? {}]);
//= none false true true false false
//= undefined false none
//= false false 1 true 1 q 2
//= { k: "none" } { k: "none" } { z: 1 } { n: 1, k: "q", z: 2 } {} 0 [{}]

//# what is written in the array of a collection's constructor is made at the type of the collection
type F<T> = { v: T; n?: number };
type U = { readonly k: "a"; readonly n: number } | { readonly k: "b"; readonly n: number };
type A = { x: number };
type B = { y: string };
class Kept { constructor(readonly k: "a" | "b", readonly n: number) {} }
class At { constructor(public x: number) {} }
const set = new Set<F<number> | F<string>>([{ v: 1 }, { v: "x", n: 2 }]);
for (const e of set) console.log(e.v, e.n);
const map = new Map<string, F<number> | F<string>>([["a", { v: 1 }], ["b", { v: "x", n: 2 }]]);
for (const [k, e] of map) console.log(k, e.v, e.n);
const kept = new Kept("b", 4);
for (const e of new Set<U>([kept])) console.log(e.k === "b" ? e.n : "other");
const read = new Map<string, U>([["q", kept]]).get("q");
console.log(read?.k === "b" ? read.n : "none");
const held = [new At(1)];
for (const e of new Set<A | B>([...held, { y: "" }, new At(2)])) console.log("x" in e, "y" in e);
function pick(k: boolean): number { return [...new Set<A | B>(k ? [{ y: "" }] : [{ x: 4 }, new At(3)])].map(e => "x" in e ? e.x : 0).reduce((a, b) => a + b, 0); }
console.log(pick(true), pick(false));
//= 1 undefined
//= x 2
//= a 1 undefined
//= b x 2
//= 4
//= 4
//= true false
//= false true
//= true false
//= 0 7

//# each arm of a conditional that a collection is made of is made at the type of the collection
type A = { x: number };
type B = { y: string };
class At { constructor(public x: number) {} }
for (const k of [true, false]) {
    const set = new Set<A | B>(k ? [{ x: 4 }, new At(3)] : [{ y: "" }]);
    const map = new Map<string, A | B>(k ? [["a", { x: 1 }], ["b", new At(2)]] : []);
    const record = Object.fromEntries<A | B>(k ? [["a", { x: 1 }], ["b", new At(2)]] : []);
    const list = Array.from<A | B>(k ? [{ x: 4 }, new At(3)] : []);
    console.log(set.size, map.size, Object.keys(record).length, list.length, new Set(k ? undefined : [2]).size, new Set(k ? new Set([1, 3]) : [2]).size);
}
//= 2 2 2 2 0 2
//= 1 0 0 0 1 1

//# an array written in a choice is made at the type of the library's call or the Iterable that takes it
type A = { x: number };
class At { constructor(public x: number) {} }
const k = [1].length > 0;
const none: A[] | undefined = k ? undefined : [];
const pairs: [string, A][] | undefined = k ? undefined : [];
const at = [new At(7)];
const sum = (xs: Iterable<A>): number => { let n = 0; for (const e of xs) n += e.x; return n; };
console.log(sum(new Set<A>(none ?? [{ x: 4 }, new At(3)])), sum(new Set<A>(none || [{ x: 4 }, new At(3)])), sum(new Set<A>(k ? ([{ x: 4 }, new At(3)]) : (none ?? []))));
console.log(sum(Array.from<A>(k ? [{ x: 4 }, new At(3)] : [])), sum(Array.from<A>(none ?? [{ x: 4 }, new At(3)])), Array.from<A, number>(k ? [{ x: 4 }, new At(3)] : [], e => e.x).join());
console.log(sum(k ? [{ x: 1 }, new At(2)] : []), sum(none ?? [{ x: 1 }, new At(2)]), sum(k ? at : []), sum(k ? [] : at), sum(k ? at : [{ x: 4 }]));
console.log(sum(new Map<string, A>(pairs ?? [["a", { x: 4 }], ["b", new At(3)]]).values()), Object.keys(Object.fromEntries<A>(pairs || [["a", { x: 4 }], ["b", new At(3)]])).join());
console.log(Array.from(k ? at : []).length, Array.from(k ? [] : at).length, Array.from(k ? "ab" : "c").join(), sum(([{ x: 1 }] as A[]).concat(k ? [{ x: 4 }, new At(3)] : [])));
//= 7 7 7
//= 7 7 4,3
//= 3 3 7 0 7
//= 7 a,b
//= 1 0 a,b 8

//# Array.from of a choice between two sources of different types
const k = [1].length > 0;
console.log(Array.from(k ? new Set([1]) : [2, 3]).length, Array.from(k ? [2, 3] : new Set([1])).join());
//= 1 2,3

//# level 3 a literal that is stored in a variable holds what a changed variable in it holds
let x: string | null = "a"; const change = (): void => { x = null; }; change();
const l = [x]; const o = { k: x ?? null, in: [x, "b"] }; console.log(l, l.length, l[0], o, o.k);
const named = { x }; console.log(named.x ?? "none", named.x === null, `${named.x}`);
let again: number | undefined = 1; [1].forEach(() => { again = undefined; }); const n = { again, more: { again } }; console.log(n, n.more.again ?? 2);
let kept: string | null = "k"; const other = (): void => { kept = null; }; const u = { kept }; other(); console.log(u.kept.length, u);
//= [null] 1 null { k: null, in: [null, "b"] } null
//= none true null
//= { again: undefined, more: { again: undefined } } 2
//= 1 { kept: "k" }

//# level 3 a literal whose uses rely on the type found stops at the changed variable in it
let x: string | null = "a"; const change = (): void => { x = null; }; change();
const l = [x]; console.log(l[0].length);
//^ trap TypeMismatch: main.ts:2:28: expected String

//# a Map of fixed pairs of which one holds null or undefined and another an object
const m = new Map([["x", { a: 1 }], ["w", null], ["v", undefined]] as const); console.log(m, [...m.values()]);
const l = [["x", { a: 1 }], ["w", null]] as const; console.log(Object.fromEntries(l), new Map(l).get("w"));
function* g() { yield ["x", { a: 1 }] as const; yield ["w", null] as const; } console.log(new Map(g()));
//= Map(3) { "x" => { a: 1 }, "w" => null, "v" => undefined } [{ a: 1 }, null, undefined]
//= { x: { a: 1 }, w: null } null
//= Map(2) { "x" => { a: 1 }, "w" => null }

//# a pair written `as const` beside the pairs of a Map or a list that holds more
const n = new Map<string, number | null>([["p", 1]]);
console.log(new Map([...n, ["r", 3] as const]), [...n, ["r", 3] as const], Object.fromEntries([...n, ["r", null] as const]));
//= Map(2) { "p" => 1, "r" => 3 } [["p", 1], ["r", 3]] { p: 1, r: null }
