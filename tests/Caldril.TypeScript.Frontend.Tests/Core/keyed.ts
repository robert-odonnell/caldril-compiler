//# a member of an open T by its key, returned, stored and added to
interface P { name: string; age: number; ok?: boolean }
function get<T, K extends keyof T>(item: T, key: K): T[K] { return item[key]; }
const p: P = { name: "Ann", age: 3 };
console.log(get(p, "name"), get(p, "age") + 1, get(p, "ok"));
const n: number = get(p, "age"); const l = [get(p, "name")]; console.log(n, l.length, l[0].length);
console.log(get({ a: 1, b: "x" }, "b"));
//= Ann 4 undefined
//= 3 1 3
//= x

//# `pluck` gives a new list of the member
interface P { name: string; age: number }
function pluck<T, K extends keyof T>(xs: T[], key: K): T[K][] { return xs.map((x) => x[key]); }
const ps: P[] = [{ name: "Ann", age: 3 }, { name: "Bo", age: 5 }];
const names = pluck(ps, "name"); names.push("z");
console.log(names.join(), pluck(ps, "age").reduce((a, b) => a + b, 0));
//= Ann,Bo,z 8

//# `set` writes the member that the key selects
interface P { name: string; age: number }
function set<T, K extends keyof T>(item: T, key: K, value: T[K]): void { item[key] = value; }
const p: P = { name: "Ann", age: 3 };
set(p, "age", 7); set(p, "name", "Cy"); console.log(p.name, p.age);
const o = { a: [1], f: true }; set(o, "a", [1, 2]); set(o, "f", false); console.log(o.a.length, o.f);
//= Cy 7
//= 2 false

//# a member of a class: its own, a base class's, a getter and one of a generic class
function get<T, K extends keyof T>(item: T, key: K): T[K] { return item[key]; }
class A { x = 1; constructor(public s: string) {} get twice(): number { return this.x * 2; } }
class B extends A { y = "y"; }
class G<V> { constructor(public v: V) {} }
console.log(get(new A("q"), "x"), get(new A("q"), "s"), get(new B("r"), "y"), get(new B("r"), "s"), get(new A("q"), "twice"));
console.log(get(new G(4), "v") + 1, get(new G("s"), "v"));
//= 1 q y r 2
//= 5 s

//# a member that every member of a union of objects has
function get<T, K extends keyof T>(item: T, key: K): T[K] { return item[key]; }
type U = { kind: "a"; n: number } | { kind: "b"; n: number; z: string };
const u: U[] = [{ kind: "a", n: 1 }, { kind: "b", n: 2, z: "z" }];
console.log(get(u[0], "kind"), get(u[1], "n"));
//= a 2

//# a position of a tuple and of an array, and the length
function get<T, K extends keyof T>(item: T, key: K): T[K] { return item[key]; }
const t: [string, number] = ["a", 2];
console.log(get(t, 0), get(t, 1), get(t, "length"));
const xs = [5, 6]; console.log(get(xs, 1), get(xs, "length"));
//= a 2 2
//= 6 2

//# an entry of a dictionary, and a member of a Record over fixed names
function get<T, K extends keyof T>(item: T, key: K): T[K] { return item[key]; }
const d: Record<string, number> = { a: 1, b: 2 };
console.log(get(d, "a"), get(d, "b") + 1);
type C = "r" | "g"; const e: Record<C, number> = { r: 1, g: 2 }; console.log(get(e, "g"));
//= 1 3
//= 2

//# a constraint that says nothing of the key changes nothing: object, Record<string, unknown> and { id: number }
function get<T extends object, K extends keyof T>(item: T, key: K): T[K] { return item[key]; }
function get2<T extends Record<string, unknown>, K extends keyof T>(item: T, key: K): T[K] { return item[key]; }
function get3<T extends { id: number }, K extends keyof T>(item: T, key: K): T[K] { return item[key]; }
const o = { id: 1, name: "n" };
console.log(get(o, "name"), get2(o, "name"), get3(o, "name"), get3(o, "id"));
//= n n n 1

//# `groupBy` by a member
interface P { name: string; age: number }
function groupBy<T, K extends keyof T>(xs: T[], key: K): Map<T[K], T[]> {
  const m = new Map<T[K], T[]>();
  for (const x of xs) { const k = x[key]; const g = m.get(k); if (g) g.push(x); else m.set(k, [x]); }
  return m;
}
const ps: P[] = [{ name: "Ann", age: 3 }, { name: "Bo", age: 5 }, { name: "Cy", age: 3 }];
for (const [k, g] of groupBy(ps, "age")) console.log(k, g.map((p) => p.name).join());
console.log(groupBy(ps, "name").get("Bo")?.length);
//= 3 Ann,Cy
//= 5 Bo
//= 1

//# `sortBy` by a member of either type
interface P { name: string; age: number }
function sortBy<T, K extends keyof T>(xs: T[], key: K): T[] {
  return [...xs].sort((a, b) => a[key] < b[key] ? -1 : a[key] > b[key] ? 1 : 0);
}
const ps: P[] = [{ name: "Bo", age: 3 }, { name: "Ann", age: 5 }];
console.log(sortBy(ps, "name").map((p) => p.name).join(), sortBy(ps, "age").map((p) => p.age).join());
//= Ann,Bo 3,5

//# level 3 `indexBy` in a Map and in a dictionary by the member's text
interface P { id: number; name: string }
function indexBy<T, K extends keyof T>(xs: T[], key: K): Map<T[K], T> { return new Map(xs.map((x) => [x[key], x])); }
function indexText<T>(xs: T[], key: keyof T): Record<string, T> { const r: Record<string, T> = {}; for (const x of xs) r[String(x[key])] = x; return r; }
const ps: P[] = [{ name: "Bo", id: 3 }, { name: "Ann", id: 5 }];
console.log(indexBy(ps, "id").get(5)?.name, indexText(ps, "id")["3"].name, indexText(ps, "name")["Bo"].id);
//= Ann Bo 3

//# a class that reads, writes and compares the members of its T
interface P { count: number; name: string }
class Store<T> {
  constructor(private state: T) {}
  get<K extends keyof T>(key: K): T[K] { return this.state[key]; }
  set<K extends keyof T>(key: K, value: T[K]): void { this.state[key] = value; }
  has<K extends keyof T>(key: K, value: T[K]): boolean { return this.state[key] === value; }
}
const s = new Store<P>({ count: 1, name: "n" }); s.set("count", s.get("count") + 1);
console.log(s.get("count"), s.get("name"), s.has("count", 2), s.has("name", "x"));
//= 2 n true false

//# level 3 a key that is a union at the call gives the union of the members' types
interface P { name: string; age: number; tags: string[] }
function get<T, K extends keyof T>(item: T, key: K): T[K] { return item[key]; }
const p: P = { name: "Ann", age: 3, tags: ["t"] };
const ks: ("name" | "age")[] = ["name", "age"];
for (const k of ks) { const v = get(p, k); console.log(typeof v === "string" ? v.length : v + 1); }
const every: (keyof P)[] = ["name", "tags"]; for (const k of every) { const v = get(p, k); console.log(typeof v === "object" ? v[0] : v); }
//= 3
//= 4
//= Ann
//= t

//# the member goes on to another such function, a tuple, a comparison and a callback
interface P { name: string; age: number }
function get<T, K extends keyof T>(item: T, key: K): T[K] { return item[key]; }
function both<T, K extends keyof T>(a: T, b: T, key: K): [T[K], T[K]] { return [get(a, key), get(b, key)]; }
function same<T, K extends keyof T>(a: T, b: T, key: K): boolean { return a[key] === b[key]; }
function use<T, K extends keyof T, R>(a: T, key: K, f: (v: T[K]) => R): R { return f(a[key]); }
const p: P = { name: "Ann", age: 3 }, q: P = { name: "Bo", age: 3 };
console.log(both(p, q, "name").join(), same(p, q, "age"), same(p, q, "name"), use(p, "name", (s) => s.length), use(p, "age", (n) => "n" + n));
function wrap<T, K extends keyof T>(a: T, key: K): { key: K; value: T[K] } { return { key, value: a[key] }; }
const w = wrap(p, "age"); console.log(w.key, w.value + 1);
//= Ann,Bo true false 3 n3
//= age 4

//# a selector that is made for a key, and the text of any member
interface P { name: string; age: number }
function get<T, K extends keyof T>(item: T, key: K): T[K] { return item[key]; }
function show<T>(item: T, key: keyof T): string { return `${String(item[key])}`; }
const by = <T, K extends keyof T>(key: K) => (x: T) => x[key];
const p: P = { name: "Ann", age: 3 };
console.log(show(p, "name"), show(p, "age"), by<P, "name">("name")(p));
console.log([p, p].map((x) => get(x, "age")).join());
//= Ann 3 Ann
//= 3,3

//# the order of strings, numbers, bigints and dates
interface P { name: string; age: number; big: bigint; when: Date; ok: boolean; nick?: string }
const ps: P[] = [{ name: "Bo", age: 3, big: 5n, when: new Date(5), ok: true }, { name: "Ann", age: 5, big: 2n, when: new Date(1), ok: false }];
function sortBy<T, K extends keyof T>(xs: readonly T[], key: K, compare: (left: T[K], right: T[K]) => number): T[] { return [...xs].sort((a, b) => compare(a[key], b[key])); }
function maxBy<T extends object, K extends keyof T>(xs: T[], key: K): T | undefined { let m: T | undefined; for (const x of xs) if (!m || x[key] > m[key]) m = x; return m; }
console.log(sortBy(ps, "name", (a, b) => a < b ? -1 : a > b ? 1 : 0).at(0)?.name, sortBy(ps, "age", (a, b) => a - b).at(0)?.name, sortBy(ps, "big", (a, b) => a < b ? -1 : a > b ? 1 : 0).at(0)?.name, sortBy(ps, "when", (a, b) => a.getTime() - b.getTime()).at(0)?.name);
console.log(maxBy(ps, "age")?.name, maxBy(ps, "name")?.name);
//= Ann Bo Ann Ann
//= Ann Bo

//# a member copied from one object to another by one key, which may be any key
interface P { name: string; age: number }
function copy<T, K extends keyof T>(from: T, to: T, ...keys: K[]): void { for (const k of keys) to[k] = from[k]; }
function copy2<T>(from: T, to: T, keys: (keyof T)[]): void { for (const k of keys) to[k] = from[k]; }
const a: P = { name: "A", age: 1 }, b: P = { name: "B", age: 2 };
copy(a, b, "name", "age"); console.log(b.name, b.age); b.age = 9; b.name = "z"; copy2(b, a, ["age"]); console.log(a.name, a.age);
//= A 1
//= A 9

//# values by any key: a Map of counts, a list, and an absent one
interface P { name: string; age: number; tags: string[] }
function count<T>(xs: T[], key: keyof T): Map<T[keyof T], number> { const m = new Map<T[keyof T], number>(); for (const x of xs) m.set(x[key], (m.get(x[key]) ?? 0) + 1); return m; }
function values<T>(x: T, keys: (keyof T)[]): T[keyof T][] { return keys.map((k) => x[k]); }
function first<T>(x: T, keys: (keyof T)[]): T[keyof T] | undefined { return keys.length > 0 ? x[keys[0]] : undefined; }
const p: P = { name: "A", age: 1, tags: ["q"] };
const m = count([p, p, { name: "B", age: 1, tags: [] }], "name"); console.log(m.get("A"), m.get("B"), m.size);
for (const v of values(p, ["name", "age", "tags"])) console.log(typeof v === "object" ? v.length : v);
const f = first(p, ["age"]); console.log(typeof f === "number" ? f + 1 : "no", first(p, []));
function deep<T>(x: T, k: keyof T): string { return `${first(x, [k])}`; } console.log(deep(p, "name"), deep({ z: true }, "z"));
//= 2 1 2
//= A
//= 1
//= 1
//= 2 undefined
//= A true

//# a table class with a column, a filter, a patch, a sort and a text by key
class Table<T extends { id: number }> {
  private rows: T[] = [];
  add(row: T): this { this.rows.push(row); return this; }
  column<K extends keyof T>(key: K): T[K][] { return this.rows.map((r) => r[key]); }
  where<K extends keyof T>(key: K, value: T[K]): T[] { return this.rows.filter((r) => r[key] === value); }
  patch<K extends keyof T>(id: number, key: K, value: T[K]): boolean { const r = this.rows.find((x) => x.id === id); if (!r) return false; r[key] = value; return true; }
  sort<K extends keyof T>(key: K, compare: (a: T[K], b: T[K]) => number): T[] { return this.rows.slice().sort((a, b) => compare(a[key], b[key])); }
  describe(key: keyof T): string { return this.rows.map((r) => `${String(key)}=${r[key]}`).join(" "); }
}
interface U { id: number; name: string; active: boolean }
const t = new Table<U>().add({ id: 1, name: "z", active: true }).add({ id: 2, name: "b", active: false });
console.log(t.column("name").join(), t.where("active", true).length, t.patch(2, "active", true), t.where("active", true).length, t.sort("name", (a, b) => a < b ? -1 : a > b ? 1 : 0).at(0)?.id, t.describe("name"), t.describe("active"));
//= z,b 1 true 2 2 name=z name=b active=true active=true

//# a list of a class with methods, sorted by a key
class User { constructor(readonly name: string, public age: number) {} greet(): string { return "hi " + this.name; } }
function sortBy<T>(xs: T[], key: keyof T): T[] { return [...xs].sort((a, b) => (a[key] < b[key] ? -1 : a[key] > b[key] ? 1 : 0)); }
function pluck<T, K extends keyof T>(xs: T[], key: K): T[K][] { return xs.map((x) => x[key]); }
const us = [new User("b", 1), new User("a", 2)]; console.log(sortBy(us, "name").at(0)?.greet(), pluck(us, "age").join());
const k: keyof User = "name"; console.log(pluck(us, k).length);
//= hi a 1,2
//= 2

//# a member that may be absent: its tests, its default and a chain before it
interface Opt { a?: number; b: string | null }
function get<T, K extends keyof T>(x: T, key: K): T[K] { return x[key]; }
function or<T, K extends keyof T>(x: T, key: K, d: NonNullable<T[K]>): NonNullable<T[K]> { return x[key] ?? d; }
function has<T, K extends keyof T>(x: T, key: K): boolean { return x[key] !== undefined && x[key] !== null; }
function maybe<T, K extends keyof T>(x: T | undefined, key: K): T[K] | undefined { return x?.[key]; }
const o: Opt = { b: null }; console.log(get(o, "a"), get(o, "b"), or(o, "a", 5), or(o, "b", "d"), has(o, "a"), has({ q: 1 }, "q"));
console.log(maybe({ z: 3 }, "z"), maybe<{ z: number }, "z">(undefined, "z"));
//= undefined null 5 d false true
//= 3 undefined

//# a member that a constraint makes a number
function sum<T>(xs: T[], pick: (x: T) => number): number { let n = 0; for (const x of xs) n += pick(x); return n; }
function sumBy<T extends Record<K, number>, K extends keyof T>(xs: T[], key: K): number { let n = 0; for (const x of xs) n += x[key]; return n; }
type NumKeys<T> = { [K in keyof T]: T[K] extends number ? K : never }[keyof T];
console.log(sum([{ a: 1 }, { a: 2 }], (x) => x.a), sumBy([{ a: 1, b: "x" }, { a: 2, b: "y" }], "a"));
//= 3 3

//# arrow functions, a selector, a nested function and a member of an object
interface P { name: string; age: number }
const get = <T, K extends keyof T>(item: T, key: K): T[K] => item[key];
const prop = <T, K extends keyof T>(key: K) => (item: T): T[K] => item[key];
function outer(): void { function inner<T, K extends keyof T>(item: T, key: K): T[K] { return item[key]; } console.log(inner({ q: 5 }, "q") + 1); }
const p: P = { name: "A", age: 1 }; outer();
console.log(get(p, "name"), [p].map(prop("age")).join(), prop<P, "name">("name")(p));
const fs = { get }; console.log(fs.get(p, "age") + 1);
//= 6
//= A 1 A
//= 2

//# the text of a key and of its member
function d<T extends { id: number }>(x: T, key: keyof T): string { return `${String(key)}=${x[key]}`; }
console.log(d({ id: 1 }, "id"));
//= id=1

//# a key that is a string: `keyof T & string` and `Extract<keyof T, string>`
function d<T extends object, K extends keyof T & string>(x: T, key: K): string { return `${key}=${x[key]}` + key.length; }
console.log(d({ a: 1 }, "a"));
function e<T>(x: T, key: Extract<keyof T, string>): string { return key + ":" + `${x[key]}`; }
console.log(e({ a: 1 }, "a"));
//= a=11
//= a:1

//# the keys at which two objects differ
function eq<T, K extends keyof T>(x: T, y: T, keys: K[]): boolean { return keys.every((k) => x[k] === y[k]); }
function diff<T extends object>(x: T, y: T, keys: (keyof T)[]): (keyof T)[] { return keys.filter((k) => x[k] !== y[k]); }
console.log(eq({ a: 1, b: 2 }, { a: 1, b: 3 }, ["a"]), diff({ a: 1, b: 2 }, { a: 1, b: 3 }, ["a", "b"]).join());
//= true b

//# a member and a position with a number for its name
function g<T, K extends keyof T>(x: T, key: K): T[K] { return x[key]; }
const n = { id: 1, 5: "five" }; console.log(g(n, 5), g(n, "id"));
const t: [number, string] = [1, "b"]; console.log(g(t, 1), g(t, 0) + 1, g(t, "length")); 
//= five 1
//= b 2 2

//# a member of a class of errors
class HttpError extends Error { constructor(public status: number, message: string) { super(message); } }
function g<T, K extends keyof T>(x: T, key: K): T[K] { return x[key]; }
const e = new HttpError(404, "nf"); console.log(g(e, "status"), g(e, "message"));
//= 404 nf

//# a class with a type parameter for the key: a getter and a setter over the member
class Field<T, K extends keyof T> { constructor(private readonly o: T, readonly key: K) {} get value(): T[K] { return this.o[this.key]; } set value(v: T[K]) { this.o[this.key] = v; } }
const p = { x: 1, y: "s" }; const f = new Field(p, "x"); f.value = f.value + 4; console.log(p.x, new Field(p, "y").value, f.key);
function field<T, K extends keyof T>(o: T, k: K): Field<T, K> { return new Field(o, k); }
console.log(field(p, "y").value.length);
//= 5 s x
//= 1

//# an object seen as an interface with fewer members, and a union whose members have the key at two types
interface A { a: number } interface B extends A { b: string }
function g<T, K extends keyof T>(x: T, key: K): T[K] { return x[key]; }
const b: B = { a: 1, b: "z" }; const a: A = b; console.log(g(a, "a"), g(b, "b"), g(b, "a"));
const u: { k: "x"; v: number } | { k: "y"; v: string } = Math.abs(1) === 1 ? { k: "y", v: "s" } : { k: "x", v: 2 };
console.log(g(u, "v"), g(u, "k"));
function h<T extends A>(x: T): number { return g(x, "a"); } console.log(h(b));
//= 1 z 1
//= s y
//= 1

//# level 3 `set` of a position, a union, a function, a list, a setter and a dictionary entry
function set<T, K extends keyof T>(x: T, key: K, v: T[K]): void { x[key] = v; }
const arr = [1, 2, 3]; set(arr, 1, 9); console.log(arr.join());
const o: { a: number | string; f: (n: number) => number; l: number[] } = { a: 1, f: (n) => n + 1, l: [] };
set(o, "a", "s"); set(o, "f", (n) => n * 10); set(o, "l", [4]); console.log(o.a, o.f(3), o.l[0]);
let hits = 0; class Acc { private v = 1; get w(): number { return this.v; } set w(x: number) { hits++; this.v = x * 2; } } const q = new Acc(); set(q, "w", 4); console.log(q.w, hits);
const d: Record<string, number> = {}; set(d, "k", 3); console.log(d.k);
//= 1,9,3
//= s 30 4
//= 8 1
//= 3

//# any key of a T that has at least an id: a name of the constraint, a default and a field
interface U { id: number; name: string }
function g<T extends { id: number }>(x: T, key: keyof T): T[keyof T] { return x[key]; }
function label<T extends { id: number }>(x: T, key: keyof T): string { const all: (keyof T)[] = ["id", key]; const d: keyof T = "id"; return all.map((k) => String(k) + (k === "id" ? "!" : "") + (k === d)).join(); }
function ids<T extends { id: number }>(x: T): T["id"] { return x["id"]; }
class Grid<T extends { id: number }> { sort: keyof T = "id"; constructor(readonly rows: T[]) {} by(k: keyof T): this { this.sort = k; return this; } top(): T | undefined { return this.rows.slice().sort((a, b) => { const x = a[this.sort], y = b[this.sort]; if (typeof x === "number" && typeof y === "number") return x - y; return String(x) < String(y) ? -1 : 1; }).at(0); } }
const u: U = { id: 4, name: "z" }; console.log(g(u, "name"), label(u, "name"), ids(u));
console.log(new Grid<U>([u, { id: 1, name: "zz" }]).top()?.name, new Grid<U>([u, { id: 1, name: "zz" }]).by("name").top()?.id);
//= z id!true,namefalse 4
//= zz 4

//# an abstract method with a K, and its override
abstract class Repo<T extends { id: number }> { rows: T[] = []; abstract by<K extends keyof T>(k: K, v: T[K]): T | undefined; }
class Mem<T extends { id: number }> extends Repo<T> { by<K extends keyof T>(k: K, v: T[K]): T | undefined { return this.rows.find((r) => r[k] === v); } }
interface Q { id: number; n: string }
const m = new Mem<Q>(); m.rows.push({ id: 3, n: "q" }); console.log(m.by("n", "q")?.id, m.by("id", 9));
function use(r: Repo<Q>): void { console.log(r.by("id", 3)?.n); }
use(m);
//= 3 undefined
//= q

//# level 2 Refused for asserting an object type without a distinguishing tag — the names of the members of a T as its keys
interface P { id: number; name: string }
function keys<T extends object>(item: T): (keyof T)[] { return Object.keys(item) as (keyof T)[]; }
const p: P = { id: 1, name: "a" }; for (const k of keys(p)) console.log(k, p[k]);
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 2 Refused for asserting an object type without a distinguishing tag — the keys of an interface, a literal, a class and a dictionary, and the text of each member
interface P { id: number; name: string; nick?: string }
interface Small { id: number }
function keys2<T extends object>(item: T): (keyof T)[] { return Object.keys(item) as (keyof T)[]; }
function show<T extends object>(item: T): string { let s = ""; for (const k of keys2(item)) s += String(k) + "=" + String(item[k]) + ";"; return s; }
const p: P = { id: 1, name: "a" }; const n: P = { name: "z", id: 2, nick: "q" };
console.log(keys2(p).join(), keys2(n).join(), show(p), show(n), show({ x: true }));
class C { a = 1; b = "two"; } console.log(keys2(new C()).join(), show(new C()));
const d: Record<string, number> = { u: 1, v: 2 }; console.log(keys2(d).join(), show(d));
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 2 Refused for a `for...in` loop — `for (const k in item)`, the names as strings, and the keys of an object of a known type
interface P { id: number; name: string }
function count<T extends object>(item: T): number { let n = 0; for (const k in item) { n++; console.log(k); } return n; }
const p: P = { id: 1, name: "a" }; console.log(count(p), count({ q: 1 }));
function names<T extends object>(item: T): string[] { return Object.keys(item); }
console.log(names(p).join());
const ks = Object.keys(p) as (keyof P)[]; for (const k of ks) console.log(k, p[k]);
(Object.keys(p) as Array<keyof P>).forEach((k) => { console.log(k, p[k]); });
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 2 Refused for asserting an object type without a distinguishing tag — two objects compared by each of their keys, and the keys at which they differ
interface P { id: number; name: string }
function equal<T extends object>(a: T, b: T): boolean { return (Object.keys(a) as (keyof T)[]).every((k) => a[k] === b[k]); }
const p: P = { id: 1, name: "a" }; console.log(equal(p, { id: 1, name: "a" }), equal(p, { id: 1, name: "b" }));
function diff<T extends object>(a: T, b: T): (keyof T)[] { const out: (keyof T)[] = []; for (const k in a) if (a[k] !== b[k]) out.push(k); return out; }
console.log(diff(p, { id: 1, name: "b" }).join());
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.

//# each call lists the names of its own type
interface P { id: number; name: string } interface Q { q: number }
function names<T extends object>(item: T): string[] { return Object.keys(item); }
const p: P = { id: 1, name: "a" };
console.log(names(p).join()); console.log(names({ q: 1 }).join());
//= id,name
//= q

//# level 2 Refused for asserting an object type without a distinguishing tag — a class and nested generic functions list the members of the T that they are given
interface P { id: number; name: string; nick?: string }
class Table<T extends object> { constructor(private rows: T[]) {} header(): string { return this.rows.length === 0 ? "" : Object.keys(this.rows[0]).join("|"); }
  cells(): string[] { return this.rows.map((r) => (Object.keys(r) as (keyof T)[]).map((k) => String(r[k])).join("|")); } }
const t = new Table<P>([{ id: 1, name: "a", nick: "n" }, { id: 2, name: "b" }]); console.log(t.header(), t.cells().join(" / "));
const inner = <U extends object>(u: U): number => Object.keys(u).length;
function outer<T extends object>(t: T): number { return inner(t) + inner({ z: 1 }); }
const p: P = { id: 1, name: "q" }; console.log(outer(p), inner({ a: 1, b: 2, c: 3 }));
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# an abstract method that lists the members, and its overrides
interface P { id: number; name: string }
abstract class L { abstract names<T extends object>(x: T): string[]; }
class M extends L { names<T extends object>(x: T): string[] { return Object.keys(x); } }
class N extends L { names<T extends object>(x: T): string[] { return ["none"]; } }
const p: P = { id: 1, name: "q" }; const ls: L[] = [new M(), new N()]; for (const l of ls) console.log(l.names(p).join());
//= id,name
//= none

//# level 2 Refused for a `for...in` loop — an empty object, a copy member by member and an equality
function isEmpty<T extends object>(x: T): boolean { for (const _ in x) return false; return true; }
function shallow<T extends object>(x: T): T { const out: T = { ...x }; for (const k in x) out[k] = x[k]; return out; }
const e = {}; console.log(isEmpty({ a: 1 })); console.log(shallow({ a: 1, b: "x" }).b);
function same<T extends object>(a: T, b: T): boolean { const ka = Object.keys(a) as Array<keyof T>; const kb = Object.keys(b) as Array<keyof T>; if (ka.length !== kb.length) return false; for (const k of ka) { if (a[k] !== b[k]) return false; } return true; }
console.log(same({ a: 1, b: 2 }, { a: 1, b: 2 }), same({ a: 1, b: 2 }, { a: 1, b: 3 }));
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# the names of a union of objects are those of the one it holds
type S = { k: "a"; x: number } | { k: "b"; y: number };
function names<T extends object>(x: T): string[] { return Object.keys(x); }
const s: S = { k: "a", x: 1 } as S; console.log(names(s).join());
//= k,x

//# level 2 Refused for a `for...in` loop — members chosen by a list of keys, in a dictionary
interface P { id: number; name: string; ok: boolean }
function pick<T extends object, K extends keyof T>(item: T, keys: K[]): Record<string, unknown> { const out: Record<string, unknown> = {}; for (const k of keys) out[String(k)] = item[k]; return out; }
function omit<T extends object>(item: T, ...keys: (keyof T)[]): Record<string, unknown> { const out: Record<string, unknown> = {}; for (const k in item) if (!keys.includes(k)) out[k] = item[k]; return out; }
const p: P = { id: 1, name: "a", ok: true }; console.log(Object.keys(pick(p, ["id", "ok"])).join(), pick(p, ["name"]).name, Object.keys(omit(p, "id")).join());
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.

//# level 3 `update`: a copy with the member that a key selects
interface P { id: number; name: string }
function update<T, K extends keyof T>(item: T, key: K, value: T[K]): T { return { ...item, [key]: value }; }
const p: P = { id: 1, name: "a" }; const q = update(p, "name", "b"); const r = update(q, "id", 5); console.log(q.id, q.name, r.id, r.name, p.name, q === p);
//= 1 b 5 b a false

//# level 3 a copy with a readonly member, an optional one and a list replaced
interface P { readonly id: number; name: string; nick?: string; tags: string[] }
function update<T, K extends keyof T>(item: T, key: K, value: T[K]): T { return { ...item, [key]: value }; }
const p: P = { id: 1, name: "a", tags: ["t"] };
const q = update(p, "id", 7); const r = update(q, "nick", "nn"); const s = update(r, "tags", []);
console.log(q.id, p.id, r.nick, q.nick, s.tags.length, p.tags.length, s.name, Object.keys(s).join());
//= 7 1 nn undefined 0 1 a id,name,tags,nick

//# level 3 a store, a list and a reducer that replace a member by its key
interface S { count: number; name: string }
class Store<T extends object> { constructor(private state: T) {} get(): T { return this.state; } patch<K extends keyof T>(key: K, value: T[K]): void { this.state = { ...this.state, [key]: value }; } }
const first: S = { count: 0, name: "n" }; const s = new Store<S>(first); s.patch("count", 5); s.patch("name", "m"); console.log(s.get().count, s.get().name, first.count);
function setIn<T, K extends keyof T>(xs: readonly T[], at: number, key: K, value: T[K]): T[] { return xs.map((x, i) => i === at ? { ...x, [key]: value } : x); }
console.log(setIn([first, first], 1, "name", "q").map((x) => x.name).join());
const reducer = <T, K extends keyof T>(state: T, action: { key: K; value: T[K] }): T => ({ ...state, [action.key]: action.value });
console.log(reducer(first, { key: "count", value: 3 }).count);
function u2<T, K extends keyof T>(item: T, key: K, value: T[K]): T { const next: T = { ...item, [key]: value }; return next; }
console.log(u2(first, "count", 8).count);
//= 5 m 0
//= n,q
//= 3
//= 8

//# level 3 the copy in a variable without a type
function u3<T extends object, K extends keyof T>(item: T, key: K, value: T[K]): T { const next = { ...item, [key]: value }; return next; }
console.log(u3({ a: 1 }, "a", 8).a);
//= 8

//# level 2 Refused for a `for...in` loop — defaults member by member, a map over the members, and a repository that replaces one
interface P { id: number; name: string; at?: number }
function defaults<T extends object>(item: T, base: T): T { const out: T = { ...base }; for (const k in item) if (item[k] !== undefined) out[k] = item[k]; return out; }
const p: P = { id: 1, name: "a" }; const q = defaults(p, { id: 0, name: "z", at: 5 }); console.log(q.id, q.name, q.at === undefined ? "none" : q.at);
function mapValues<T extends object>(item: T, f: (v: T[keyof T], k: keyof T) => string): string[] { return (Object.keys(item) as (keyof T)[]).map((k) => f(item[k], k)); }
console.log(mapValues(p, (v, k) => `${String(k)}:${String(v)}`).join());
class Repo<T extends { id: number }> { private items: T[] = []; add(t: T): this { this.items.push(t); return this; }
  update<K extends keyof T>(id: number, key: K, value: T[K]): T | undefined { this.items = this.items.map((x) => x.id === id ? { ...x, [key]: value } : x); return this.items.find((x) => x.id === id); }
  columns(): string { const f = this.items[0]; return f ? Object.keys(f).join() : ""; } }
const r = new Repo<P>().add(p).add({ id: 2, name: "b" }); console.log(r.update(2, "name", "bb")?.name, r.columns(), p.name);
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# two type parameters, a class with a base class, a nested function and an optional member
interface P { id: number; name: string }
function bothNames<A extends object, B extends object>(a: A, b: B): string { return Object.keys(a).join() + "|" + Object.keys(b).join(); }
class Q { x = 1; } class R extends Q { y = 2; }
const p: P = { id: 1, name: "a" }; console.log(bothNames(p, new R()), bothNames({ z: [1] }, { w: null as string | null, v: () => 1 }));
function nested<T extends object>(xs: T[]): string[] { return xs.flatMap((x) => { const go = (): string[] => Object.keys(x); return go(); }); }
console.log(nested([p, p]).length, nested<{ a?: number; b: number }>([{ b: 1 }, { a: 1, b: 2 }]).join());
//= id,name|x,y z|w,v
//= 4 b,a,b

//# level 3 a replaced member that is an object, in a callback, and of a union of objects
interface P { id: number; name: string }
function update<T, K extends keyof T>(item: T, key: K, value: T[K]): T { return { ...item, [key]: value }; }
let p: P | null = { id: 1, name: "a" }; const f: P = { id: 3, name: "f" };
console.log(update(f, "name", "g").name); const ps = [f].map((x) => update(x, "id", x.id + 1)); console.log(ps[0].id);
const m = update({ n: 1, inner: { a: 1 } }, "inner", { a: 2 }); console.log(m.inner.a);
type U = { k: "a"; v: number } | { k: "b"; v: number }; const u = { k: "a", v: 1 } as U; const w = update(u, "v", 5); console.log(w.k, w.v);
//= g
//= 4
//= 2
//= a 5

//# level 3 a state holder with a setter by key
interface P { id: number; name: string }
const update = <T extends object, K extends keyof T>(item: T, key: K, value: T[K]): T => ({ ...item, [key]: value });
function useState<T extends object>(initial: T) { let state = initial; return { get: (): T => state, set: <K extends keyof T>(key: K, value: T[K]): void => { state = { ...state, [key]: value }; } }; }
const s = useState<P>({ id: 1, name: "a" }); s.set("name", "b"); console.log(s.get().name, update(s.get(), "id", 4).id);
//= b 4

//# the own enumerable names of an error
function names<T extends object>(item: T): string[] { return Object.keys(item); }
class E extends Error { a = 1; } console.log(names(new E()).length);
//= 1

//# the own names omit prototype methods and array length
function names<T extends object>(item: T): string[] { return Object.keys(item); }
class M { a = 1; f(): number { return this.a; } } console.log(names(new M()).join());
console.log(names([1, 2]).join());
//= a
//= 0,1

//# level 4 keys that leave a member of the object out
interface P { id: number; name: string }
const p: P = { id: 1, name: "q" };
const bad = Object.keys(p) as ("id")[]; console.log(bad.length);
//! Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.

//# a copy with a member of a union of keys, and by a key that is no K
interface S { count: number; name: string }
const s: S = { count: 0, name: "n" };
function update<T, K extends keyof T>(item: T, key: K, value: T[K]): T { return { ...item, [key]: value }; }
const k: keyof S = s.count > 0 ? "count" : "name"; update(s, k, 4);
function any<T extends object>(item: T, key: keyof T, value: T[keyof T]): T { return { ...item, [key]: value }; }
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# a copy with a member of another type
interface S { count: number; name: string }
function bad<T, K extends keyof T>(item: T, key: K, v: number): T { return { ...item, [key]: v }; }
const s: S = { count: 0, name: "n" }; console.log(bad(s, "name", 3).name);
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# a copy of an instance of a class
function update<T, K extends keyof T>(item: T, key: K, value: T[K]): T { return { ...item, [key]: value }; }
class C { n = 1; } update(new C(), "n", 2);
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 4 a hidden member of a generic copy by its name
function u3<T extends object, K extends keyof T>(item: T, key: K, value: T[K]): T[K] { const next = { ...item, [key]: value }; return next["a"]; }
console.log(u3({ a: 1 }, "a", 8));
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! A lookup that assumes the key exists is not in Caldril at level 4. Check key in object before reading object[key], or handle undefined at the read.

//# level 3 types of one member name whose members are held alike
interface Opt { b: string | null }
interface L { b: string[]; }
interface F { b: ((n: number) => string) | null }
interface O { b?: { x: number } }
interface M { b: Map<string, number> }
function get<T, K extends keyof T>(x: T, key: K): T[K] { return x[key]; }
function set<T, K extends keyof T>(x: T, key: K, v: T[K]): void { x[key] = v; }
function update<T, K extends keyof T>(x: T, key: K, v: T[K]): T { return { ...x, [key]: v }; }
const o: Opt = { b: null }; const l: L = { b: ["q"] }; const f: F = { b: null }; const p: O = {}; const m: M = { b: new Map([["k", 2]]) };
console.log(get(o, "b"), get(l, "b").length, get(f, "b") === null, get(p, "b") === undefined, get(m, "b").get("k"));
set(o, "b", "s"); set(l, "b", ["x", "y"]); set(f, "b", (n) => "n" + n); set(p, "b", { x: 4 }); set(m, "b", new Map([["k", 7]]));
console.log(get(o, "b"), l.b.length, f.b?.(3), get(f, "b")?.(4), p.b?.x, get(p, "b")?.x, m.b.get("k"));
const o2 = update(o, "b", null); const l2 = update(l, "b", ["z"]); const p2 = update(p, "b", { x: 9 }); const f2 = update(f, "b", null);
console.log(o2.b, l2.b.join(), p2.b?.x, f2.b === null, o.b, l.b.join(), p.b?.x, f.b === null);
//= null 1 true true 2
//= s 2 n3 n4 4 4 7
//= null z 9 true s x,y 4 false

//# level 3 a name for the keys of a T
type Key<T> = Extract<keyof T, string>;
type Any<T> = keyof T;
interface P { id: number; name: string }
function get<T, K extends Key<T>>(x: T, k: K): T[K] { return x[k]; }
function set<T, K extends Any<T>>(x: T, k: K, v: T[K]): void { x[k] = v; }
function str<T>(x: T, k: Key<T>): string { return k + ":" + String(x[k]); }
function patch<T, K extends Any<T>>(x: T, k: K, v: T[K]): T { return { ...x, [k]: v }; }
class Box<T> { constructor(private x: T) {} at<K extends Key<T>>(k: K): T[K] { return get(this.x, k); } }
const p: P = { id: 1, name: "a" }; set(p, "id", 4); console.log(get(p, "id") + 1, str(p, "name"), new Box(p).at("name"), patch(p, "name", "q").name, p.name);
//= 5 name:a a q a

//# a name for the keys of a T that may be numbers
type Any<T> = keyof T;
type Str<T> = keyof T & string;
function get<T, K extends Any<T>>(x: T, k: K): T[K] { return x[k]; }
function fwd<T, K extends Str<T>>(x: T, k: K): T[K] { return get(x, k); }
console.log(get([5, 6], 1), get({ 1: "a" }, 1), fwd({ q: 2 }, "q"));
//= 6 a 2

//# level 3 a store that replaces its state and tells its listeners
interface Todo { id: number; title: string; done: boolean; due: Date | null; tags: readonly string[]; meta?: { by: string } }
type Action<T> = { type: "set"; key: keyof T } | { type: "reset" };
class Store<T extends object> {
  private listeners = new Set<(key: keyof T, state: T) => void>();
  constructor(private state: T, private readonly initial: T = state) {}
  get<K extends keyof T>(key: K): T[K] { return this.state[key]; }
  set<K extends keyof T>(key: K, value: T[K]): this { if (this.state[key] !== value) { this.state = { ...this.state, [key]: value }; this.listeners.forEach((l) => l(key, this.state)); } return this; }
  update<K extends keyof T>(key: K, f: (old: T[K]) => T[K]): this { return this.set(key, f(this.get(key))); }
  subscribe(l: (key: keyof T, state: T) => void): () => void { this.listeners.add(l); return () => { this.listeners.delete(l); }; }
  reset(): void { this.state = this.initial; }
  has<K extends keyof T>(key: K, value: T[K]): boolean { return this.state[key] === value; }
}
const s = new Store<Todo>({ id: 1, title: "a", done: false, due: null, tags: [] });
const log: string[] = []; const off = s.subscribe((k, st) => { log.push(String(k) + ":" + st.title); });
s.set("title", "b").set("title", "b").update("id", (n) => n + 1).update("tags", (t) => [...t, "x"]).set("due", new Date(0)).set("meta", { by: "me" });
off(); s.set("done", true);
console.log(log.join(), s.get("id"), s.get("tags").length, s.get("due")?.getTime(), s.get("meta")?.by, s.has("done", true), s.has("title", "a"));
s.reset(); console.log(s.get("title"), s.get("meta") === undefined);
//= title:b,id:b,tags:b,due:b,meta:b 2 1 0 me true false
//= a true

//# what is counted, indexed, sorted and shown by a key
interface E1 { name: string; dept: string; pay: number }
const es: E1[] = [{ name: "a", dept: "x", pay: 3 }, { name: "b", dept: "y", pay: 1 }, { name: "c", dept: "x", pay: 2 }];
function countBy<T, K extends keyof T>(xs: T[], key: K): Map<T[K], number> { return xs.reduce((m, x) => m.set(x[key], (m.get(x[key]) ?? 0) + 1), new Map<T[K], number>()); }
function indexBy<T, K extends keyof T>(xs: T[], key: K): Map<T[K], T> { return new Map(xs.map((x) => [x[key], x] as const)); }
function groupObj<T>(xs: T[], key: keyof T): Record<string, T[]> { const r: Record<string, T[]> = {}; for (const x of xs) (r[String(x[key])] ??= []).push(x); return r; }
function maxBy<T, K extends keyof T>(xs: T[], key: K): T | undefined { let best: T | undefined; for (const x of xs) if (best == null || x[key] > best[key]) best = x; return best; }
function cmp<T, K extends keyof T>(key: K): (a: T, b: T) => number { return (a, b) => a[key] < b[key] ? -1 : a[key] > b[key] ? 1 : 0; }
function distinct<T, K extends keyof T>(xs: T[], k: K): T[K][] { return [...new Set(xs.map((x) => x[k]))]; }
function table<T, K extends keyof T>(xs: T[], cols: K[]): string { return xs.map((x) => cols.map((c) => String(x[c])).join("|")).join(";"); }
function zip<T, A extends keyof T, B extends keyof T>(x: T, a: A, b: B): [T[A], T[B]] { return [x[a], x[b]]; }
console.log([...countBy(es, "dept")].map(([k, n]) => k + n).join(), indexBy(es, "name").get("b")?.pay, Object.keys(groupObj(es, "dept")).join(), groupObj(es, "pay")["3"]?.length);
console.log(maxBy(es, "pay")?.name, [...es].sort(cmp<E1, "pay">("pay")).map((e) => e.name).join(), distinct(es, "dept").join(), table(es, ["name", "pay"]));
const first = es.at(0); if (first !== undefined) { const [n, p] = zip(first, "name", "pay"); console.log(n.length + p); }
//= x2,y1 1 x,y 1
//= a b,c,a x,y a|3;b|1;c|2
//= 4

//# level 4 A key list assertion cannot prove membership in keyof T
// spec: CMP-HIL-006(1,9)
interface P { id: number; name: string }
function eq<T>(a: T, b: T, keys: readonly (keyof T)[]): boolean { return keys.every((k) => a[k] === b[k]); }
function changed<T extends object>(a: T, b: T): (keyof T)[] { return (Object.keys(a) as (keyof T)[]).filter((k) => a[k] !== b[k]); }
function entries<T extends object>(o: T): [keyof T, T[keyof T]][] { return (Object.keys(o) as (keyof T)[]).map((k): [keyof T, T[keyof T]] => [k, o[k]]); }
function swap<T, K extends keyof T>(a: T, b: T, k: K): void { const t = a[k]; a[k] = b[k]; b[k] = t; }
function assign<T extends object, K extends keyof T>(to: T, from: T, ...keys: K[]): T { for (const k of keys) to[k] = from[k]; return to; }
const a: P = { id: 1, name: "a" }, b: P = { id: 1, name: "b" };
console.log(eq(a, b, ["id"]), eq(a, b, ["id", "name"]), changed(a, b).join(), entries(a).map(([k, v]) => k + "=" + v).join());
swap(a, b, "name"); console.log(a.name, b.name, assign(a, b, "name", "id").name);
//! Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.

//# level 3 a lens, a default and a cache of a member
interface Cfg { host: string; port: number; tls: { on: boolean } }
const defaults: Cfg = { host: "h", port: 80, tls: { on: false } };
function setting<K extends keyof Cfg>(k: K, over: Partial<Cfg>): Cfg[K] { return over[k] ?? defaults[k]; }
function lens<T, K extends keyof T>(k: K): { get: (x: T) => T[K]; set: (x: T, v: T[K]) => T } { return { get: (x) => x[k], set: (x, v) => ({ ...x, [k]: v }) }; }
const port = lens<Cfg, "port">("port"); console.log(setting("port", {}), setting("host", { host: "z" }), port.get(port.set(defaults, 8)), defaults.port);
function memo<T extends object, K extends keyof T>(o: T, k: K, cache: Map<K, T[K]>): T[K] { let v = cache.get(k); if (v === undefined) { v = o[k]; cache.set(k, v); } return v; }
const c = new Map<"host", string>(); console.log(memo(defaults, "host", c), c.size);
//= 80 z 8 80
//= h 1

//# a repository and the columns of a table
interface P { id: number; name: string }
abstract class Repo<T, K extends keyof T> { protected items = new Map<T[K], T>(); constructor(private readonly key: K) {} add(x: T): this { this.items.set(x[this.key], x); return this; } find(k: T[K]): T | undefined { return this.items.get(k); } abstract label(x: T): string; all(): string { return [...this.items.values()].map((x) => this.label(x)).join(); } }
class People extends Repo<P, "id"> { constructor() { super("id"); } label(p: P): string { return p.name; } }
const r = new People().add({ id: 1, name: "a" }).add({ id: 2, name: "b" }).add({ id: 1, name: "c" }); console.log(r.find(2)?.name, r.all(), r.find(7) === undefined);
interface Column<T> { key: keyof T; title: string; format?: (v: T[keyof T]) => string }
const cols: Column<P>[] = [{ key: "id", title: "Id", format: (v) => "#" + v }, { key: "name", title: "Name" }];
function render<T>(rows: T[], cs: Column<T>[]): string { return rows.map((x) => cs.map((c) => c.format?.(x[c.key]) ?? String(x[c.key])).join(" ")).join("\n"); }
console.log(render([{ id: 1, name: "a" }, { id: 2, name: "b" }], cols));
//= b c,b true
//= #1 a
//= #2 b

//# level 2 Refused for asserting an object type without a distinguishing tag — a member that is absent, null and an object, read, replaced and listed
interface A { v?: number; w: string } interface B { v: string[]; w: string } interface C { v: { q: number } | null; w: string }
function get<T, K extends keyof T>(x: T, k: K): T[K] { return x[k]; }
function update<T, K extends keyof T>(x: T, k: K, v: T[K]): T { return { ...x, [k]: v }; }
function keys<T extends object>(x: T): (keyof T)[] { return Object.keys(x) as (keyof T)[]; }
const a: A = { w: "a" }, b: B = { v: ["b"], w: "b" }, c: C = { v: null, w: "c" };
const a2 = update(a, "v", 4), b2 = update(b, "v", []), c2 = update(c, "v", { q: 1 });
console.log(get(a, "v"), get(a2, "v"), get(b2, "v").length, get(c2, "v")?.q, get(b, "v")[0], get(c, "v"));
console.log(keys(a).join(), keys(a2).join(), keys(b2).join(), keys(c2).join());
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# a key of a union of objects, and a key of two members
function get<T, K extends keyof T>(x: T, k: K): T[K] { return x[k]; }
type A = { v: number; s: string }; type B = { v: string; s: string };
const xs: (A | B)[] = [{ v: 1, s: "a" }, { v: "q", s: "b" }];
console.log(xs.map((x) => get(x, "v")).join(), xs.map((x) => get(x, "s")).join());
const key: "v" | "s" = xs.length > 1 ? "v" : "s"; const u = get(xs[0], key as "v" | "s"); console.log(typeof u, u);
const maybe: A | undefined = xs.length > 5 ? { v: 1, s: "" } : undefined; console.log(maybe === undefined ? "none" : get(maybe, "v"));
console.log("abc".length, get({ f(n: number) { return n * 2; }, g: 1 }, "g"));
//= 1,q a,b
//= number 1
//= none
//= 3 1

//# level 3 the copy of an object without members, beside other copies
function copy<T extends object>(x: T): T { return { ...x }; }
function update<T, K extends keyof T>(item: T, key: K, value: T[K]): T { return { ...item, [key]: value }; }
function tag<T extends object>(item: T): T & { id: number } { return { ...item, id: 7 }; }
const e = {}; const c = copy(e); console.log(c === e, tag(e).id);
console.log(update({ a: 1, b: { c: 1 } }, "b", { c: 2 }).b.c, copy(tag({})).id);
type U = { k: "a"; v: number } | { k: "b"; v: number }; const u = { k: "a", v: 1 } as U; console.log(copy(u).v, update(u, "v", 3).v);
//= false 7
//= 2 7
//= 1 3

//# a copy of an instance of a class, asked through another function
function update<T, K extends keyof T>(item: T, key: K, value: T[K]): T { return { ...item, [key]: value }; }
function through<T, K extends keyof T>(item: T, key: K, value: T[K]): T { return update(item, key, value); }
class C { n = 1; } const c = through(new C(), "n", 2); console.log(c.n);
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# a write of a readonly member
interface R { readonly id: number; name: string }
function set<T, K extends keyof T>(item: T, key: K, value: T[K]): void { item[key] = value; }
const r: R = { id: 1, name: "a" };
set(r, "id", 2);
//! Writing readonly member 'id' through a generic key is not in Caldril at level 4. Select one writable key and pass a value of that member's type.

//# a write by a key that is a union of members of different types
interface R { id: number; name: string }
function set<T, K extends keyof T>(item: T, key: K, value: T[K]): void { item[key] = value; }
const r: R = { id: 1, name: "a" }; const k: keyof R = r.id === 1 ? "id" : "name";
set(r, k, 2); console.log(r.id, r.name);
//! Writing through a key with different member types is not in Caldril at level 4. Select one writable key and pass a value of that member's type.

//# a key that names no member
function get<T, K extends keyof T>(item: T, key: K): T[K] { return item[key]; }
console.log(get({ a: 1 }, "b"));
//! TS2345

//# an order of booleans and of a member that may be absent
interface P { name: string; ok: boolean; nick?: string }
const ps: P[] = [];
function maxBy<T extends object, K extends keyof T>(xs: T[], key: K): T | undefined { let m: T | undefined; for (const x of xs) if (!m || x[key] > m[key]) m = x; return m; }
maxBy(ps, "ok"); maxBy(ps, "nick");
function sortBy<T>(xs: T[], key: keyof T): T[] { return [...xs].sort((a, b) => (a[key] < b[key] ? -1 : 1)); }
sortBy([{ a: true }], "a");
//! Arithmetic on an `unknown` value is not in Caldril at level 4. Narrow the value first. Convert strings explicitly and handle bigint separately.
//! Arithmetic on an `unknown` value is not in Caldril at level 4. Narrow the value first. Convert strings explicitly and handle bigint separately.

//# level 4 a write by any key
interface P { name: string; age: number }
function setAny<T>(item: T, key: keyof T, value: T[keyof T]): void { item[key] = value; }
const a: P = { name: "A", age: 1 }; setAny(a, "name", 5); console.log(a.name);
//! Writing through a key with different member types is not in Caldril at level 4. Select one writable key and pass a value of that member's type.

//# level 4 a method selected by its key cannot use a missing receiver
class User { constructor(public name: string) {} greet(): string { return "hi " + this.name; } }
function get<T, K extends keyof T>(x: T, key: K): T[K] { return x[key]; }
console.log(get(new User("a"), "greet")());
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.

//# a number key of an object whose constraint declares a string key
interface N { id: number; 5: string }
function g<T extends { id: number }>(x: T, key: keyof T): T[keyof T] { return x[key]; }
const n: N = { id: 1, 5: "five" }; const r = g(n, 5); console.log(r, g(n, "id"));
//= five 1

//# a member that is filled where it is absent
interface C { hits?: number; name: string }
function bump<T, K extends keyof T>(x: T, key: K, d: NonNullable<T[K]>): T[K] { x[key] ??= d; return x[key]; }
const c: C = { name: "a" }; console.log(bump(c, "hits", 5), bump(c, "hits", 6));
//= 5 5

//# project export, `get`, `set`, `pluck` and `sortBy` of a library take the program's objects
import { get, set, pluck, sortBy, count, Store } from "Lib/a.ts";
interface Person { name: string; age: number; born: Date }
class Pet { constructor(public name: string, public owner: Person | null) {} }
const bo: Person = { name: "Bo", age: 30, born: new Date(9) }, ann: Person = { name: "Ann", age: 41, born: new Date(3) }; const people = [bo, ann];
console.log(get(bo, "name"), get(bo, "age") + 1);
set(bo, "age", 50);
console.log(pluck(people, "age").join(), sortBy(people, "name", (a, b) => a < b ? -1 : a > b ? 1 : 0).at(0)?.name, sortBy(people, "born", (a, b) => a.getTime() - b.getTime()).at(0)?.name, sortBy(people, "age", (a, b) => a - b).at(0)?.name);
const rex = new Pet("Rex", ann), tom = new Pet("Tom", null);
console.log(get(rex, "owner")?.name, get(tom, "owner"), count([rex, tom], "name", "Tom"));
const store = new Store<{ size: number; tag?: string }>({ size: 1 });
store.set("tag", "t"); store.set("size", 4);
console.log(store.get("tag"), store.get("size"), get([5, 6], 1), get(new Map([["a", 1]]).size === 1 ? { a: 2 } : { a: 3 }, "a"));
const table: Record<string, number> = { x: 1 };
set(table, "y", 2); console.log(get(table, "y"));
//@ Lib/a.ts
export function get<T, K extends keyof T>(item: T, key: K): T[K] { return item[key]; }
export function set<T, K extends keyof T>(item: T, key: K, value: T[K]): void { item[key] = value; }
export function pluck<T, K extends keyof T>(xs: T[], key: K): T[K][] { return xs.map((x) => get(x, key)); }
export function sortBy<T, K extends keyof T>(xs: readonly T[], key: K, compare: (left: T[K], right: T[K]) => number): T[] { return [...xs].sort((a, b) => compare(a[key], b[key])); }
export function count<T, K extends keyof T>(xs: T[], key: K, value: T[K]): number { return xs.filter((x) => x[key] === value).length; }
export class Store<T> {
    constructor(private readonly state: T) {}
    get<K extends keyof T>(key: K): T[K] { return this.state[key]; }
    set<K extends keyof T>(key: K, value: T[K]): void { this.state[key] = value; }
}
//= Bo 31
//= 50,41 Ann Ann Ann
//= Ann null 1
//= t 4 6 2
//= 2

//# level 4 Ordering an unchecked value in the library fails before the client is compiled
// spec: CMP-HIL-006(1,3)
import { reset, most, get } from "Lib/a.ts";
interface P { readonly id: number; name: string; ok: boolean }
const p: P = { id: 1, name: "a", ok: true };
console.log(get(p, "id"));
function through<T, K extends keyof T>(x: T, k: K, v: T[K]): void { reset(x, k, v); }
reset(p, "id", 2);
through(p, "id", 2);
const either: "name" | "ok" = p.id === 1 ? "name" : "ok" as "name" | "ok";
reset<P, "name" | "ok">(p, either, 5 > 4);
most([p], "ok");
//@ Lib/a.ts
function set<T, K extends keyof T>(item: T, key: K, value: T[K]): void { item[key] = value; }
export function reset<T, K extends keyof T>(item: T, key: K, value: T[K]): void { set(item, key, value); }
export function get<T, K extends keyof T>(item: T, key: K): T[K] { return item[key]; }
export function most<T extends object, K extends keyof T>(xs: T[], key: K): T | undefined { let m: T | undefined; for (const x of xs) if (!m || x[key] > m[key]) m = x; return m; }
//! Arithmetic on an `unknown` value is not in Caldril at level 4. Narrow the value first. Convert strings explicitly and handle bigint separately.

//# level 4 The library cannot write readonly fields or different types through the same key
// spec: CMP-HIL-006(15)
import { reset, get } from "Lib/a.ts";
interface P { readonly id: number; name: string; ok: boolean }
const p: P = { id: 1, name: "a", ok: true };
console.log(get(p, "id"));
function through<T, K extends keyof T>(x: T, k: K, v: T[K]): void { reset(x, k, v); }
reset(p, "id", 2);
through(p, "id", 2);
const either: "name" | "ok" = p.id === 1 ? "name" : "ok" as "name" | "ok";
reset<P, "name" | "ok">(p, either, 5 > 4);
//@ Lib/a.ts
function set<T, K extends keyof T>(item: T, key: K, value: T[K]): void { item[key] = value; }
export function reset<T, K extends keyof T>(item: T, key: K, value: T[K]): void { set(item, key, value); }
export function get<T, K extends keyof T>(item: T, key: K): T[K] { return item[key]; }
//! Writing readonly member 'id' through a generic key is not in Caldril at level 4. Select one writable key and pass a value of that member's type.
//! Writing readonly member 'id' through a generic key is not in Caldril at level 4. Select one writable key and pass a value of that member's type.
//! Writing through a key with different member types is not in Caldril at level 4. Select one writable key and pass a value of that member's type.

//# level 2 Refused for asserting an object type without a distinguishing tag — project export, `keys`, `differ` and a table of a library list the members of the program's objects
import { keys, differ, row, Table } from "Lib/a.ts";
interface Person { name: string; age: number; nick?: string }
const ann: Person = { name: "Ann", age: 41 };
const bo: Person = { name: "Bo", age: 41, nick: "b" };
console.log(keys(ann).join(), keys(bo).join(), keys({ x: 1 }).join());
console.log(differ(ann, bo).join(), row(bo).join());
function through<T extends object>(x: T): number { return keys(x).length; }
console.log(through(ann), through({ a: 1, b: 2, c: 3 }), new Table<Person>([ann]).header());
//@ Lib/a.ts
export function keys<T extends object>(item: T): (keyof T)[] { return Object.keys(item) as (keyof T)[]; }
export function differ<T extends object>(a: T, b: T): string[] { const out: string[] = []; for (const k in a) if (a[k] !== b[k]) out.push(k); return out; }
export function row<T extends object>(item: T): string[] { return keys(item).map((k) => String(item[k])); }
export class Table<T extends object> {
    constructor(private readonly rows: T[]) {}
    header(): string { return Object.keys(this.rows[0]).join("|"); }
}
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.

//# project export, listing own keys of a class excludes its methods
import { names } from "Lib/a.ts";
class Pet { a = 1; speak(): string { return "x"; } }
console.log(names(new Pet()).join());
//@ Lib/a.ts
export function names<T extends object>(item: T): string[] { return Object.keys(item); }
//= a

//# level 3 project export, `update` of a library copies the program's objects, and its own, with a member replaced
import { update, Store, own, patchAll } from "Lib/a.ts";
interface Person { readonly id: number; name: string; tags?: string[] }
const ann: Person = { id: 1, name: "Ann" };
const bo = update(ann, "name", "Bo"); const cy = update(bo, "id", 3); const di = update(cy, "tags", ["x"]);
console.log(ann.name, bo.name, bo.id, cy.id, cy.name, di.tags?.length, cy.tags === undefined, bo === ann);
function through<T, K extends keyof T>(x: T, k: K, v: T[K]): T { return update(x, k, v); }
console.log(through({ a: 1, b: "q" }, "b", "z").b, own());
const s = new Store<Person>(ann); s.set("name", "Eve"); s.set("tags", ["t", "u"]);
console.log(s.get("name"), s.get("tags")?.join(), ann.name, patchAll([ann, bo], "id", 9).map((p) => p.id + p.name).join());
console.log(Object.keys(update({ z: 1, y: 2 }, "z", 5)).join());
//@ Lib/a.ts
export function update<T, K extends keyof T>(item: T, key: K, value: T[K]): T { return { ...item, [key]: value }; }
export function patchAll<T, K extends keyof T>(xs: readonly T[], key: K, value: T[K]): T[] { return xs.map((x) => update(x, key, value)); }
export function own(): number { return update({ n: 1, m: "x" }, "n", 7).n; }
export class Store<T extends object> {
    constructor(private state: T) {}
    get<K extends keyof T>(key: K): T[K] { return this.state[key]; }
    set<K extends keyof T>(key: K, value: T[K]): void { this.state = { ...this.state, [key]: value }; }
}
//= Ann Bo 1 3 Bo 1 true false
//= z 7
//= Eve t,u Ann 9Ann,9Bo
//= z,y

//# level 4 The generic updater cannot copy the hidden fields of the input
// spec: CMP-HIL-006(1)
import { update } from "Lib/a.ts";
class C { n = 1; }
console.log(update(new C(), "n", 2).n);
console.log(update([1], 0, 2).length);
//@ Lib/a.ts
export function update<T, K extends keyof T>(item: T, key: K, value: T[K]): T { return { ...item, [key]: value }; }
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 3 Object spread copies own fields and omits the array length
// spec: CMP-HIL-006(1)
import { update } from "Lib/a.ts";
class C { n = 1; }
console.log(update(new C(), "n", 2).n);
console.log(update([1], 0, 2).length);
//@ Lib/a.ts
export function update<T, K extends keyof T>(item: T, key: K, value: T[K]): T { return { ...item, [key]: value }; }
//= 2
//= undefined

//# level 3 project export, a library reads, writes and calls the members of a mapped type by a key
import { check, checkAll, Form, first, put, own, type Rules, type Lists } from "Lib/a.ts";
interface User { name: string; age: number; nick?: string }
const rules: Rules<User> = { name: (v) => v.length > 0, age: (v) => v >= 18, nick: (v) => v === undefined || v.length < 5 };
console.log(check(rules, "name", "Ann"), check(rules, "age", 12), check(rules, "nick", undefined), check(rules, "nick", "long name"));
console.log(checkAll(rules, { name: "", age: 20 }, ["name"]).join(), own());
const form = new Form<{ n: number; p: { x: number } }>({ n: { value: 1 }, p: { value: { x: 2 } } });
form.set("n", 5); form.set("p", { x: 7 }); console.log(form.get("n") + form.get("p").x);
const lists: Lists<{ a: number; b: string }> = { a: [1, 2], b: ["q"] };
put(lists, "a", [9]); console.log(first(lists, "a") + 1, first(lists, "b"), lists.a.length);
const dict: Lists<Record<string, number>> = { z: [4] }; put(dict, "y", [6]); console.log(first(dict, "z"), dict["y"][0]);
console.log(first(lists, "b"), first({ c: [true] }, "c"));
//@ Lib/a.ts
export type Rules<E> = { [K in keyof E]-?: (value: E[K]) => boolean };
export type Lists<E> = { [K in keyof E]: E[K][] };
export type Fields<E> = { [K in keyof E]: { value: E[K] } };
export function check<E, K extends keyof E>(rules: Rules<E>, key: K, value: E[K]): boolean { const rule = rules[key]; return rule(value); }
export function checkAll<E, K extends keyof E>(rules: Rules<E>, item: E, keys: K[]): K[] { return keys.filter((k) => !rules[k](item[k])); }
export function first<E, K extends keyof E>(l: Lists<E>, k: K): E[K] { return l[k][0]; }
export function put<E, K extends keyof E>(l: Lists<E>, k: K, v: E[K][]): void { l[k] = v; }
export function own(): number { return first({ m: [3] }, "m"); }
export class Form<E> { constructor(readonly m: Fields<E>) {} get<K extends keyof E>(k: K): E[K] { return this.m[k].value; } set<K extends keyof E>(k: K, v: E[K]): void { this.m[k].value = v; } }
//= true false true false
//= name 3
//= 12
//= 10 q 1
//= 4 6
//= q true

//# level 3 project export, a library reads a mapped type by a key and makes no object of its own
import { first, type Lists } from "Lib/a.ts";
const l: Lists<{ a: number }> = { a: [3] };
console.log(first(l, "a"));
//@ Lib/a.ts
export type Lists<E> = { [K in keyof E]: E[K][] };
export function first<E, K extends keyof E>(l: Lists<E>, k: K): E[K] { return l[k][0]; }
//= 3

//# level 4 Check the argument of a mapped callback for every possible key and reject readonly writes
import { check, put, Form, type Rules, type Lists } from "Lib/a.ts";
interface User { name: string; age: number }
const rules: Rules<User> = { name: (v) => v.length > 0, age: (v) => v >= 18 };
function pass<K extends keyof User>(k: K, v: User[K]): boolean { return check<User, K>(rules, k, v); }
console.log(pass("name", "x"));
const key = (rules.name("x") ? "name" : "age") as "name" | "age";
console.log(check<User, "name" | "age">(rules, key, 5));
new Form<User>(rules).check<"name" | "age">(key, 5);
const l: Lists<{ readonly a: number }> = { a: [1] };
put(l, "a", [2]);
//@ Lib/a.ts
export type Rules<E> = { [K in keyof E]: (value: E[K]) => boolean };
export type Lists<E> = { [K in keyof E]: E[K][] };
export function check<E, K extends keyof E>(rules: Rules<E>, key: K, value: E[K]): boolean { return rules[key](value); }
export function put<E, K extends keyof E>(l: Lists<E>, k: K, v: E[K][]): void { l[k] = v; }
export class Form<E> { constructor(readonly m: Rules<E>) {} check<K extends keyof E>(k: K, v: E[K]): boolean { return check(this.m, k, v); } }
//! Calling a member through a key with different argument types is not in Caldril at level 4. Select one key or pass the value selected by that same key.
//! Calling a member through a key with different argument types is not in Caldril at level 4. Select one key or pass the value selected by that same key.
//! Writing readonly member 'a' through a generic key is not in Caldril at level 4. Select one writable key and pass a value of that member's type.

//# project export, a name of a library for the keys of a T, in the program's own functions
import { get, type Key } from "Lib/a.ts";
function own<T, K extends Key<T>>(x: T, k: K): T[K] { return x[k]; }
function put<T, K extends Key<T>>(x: T, k: K, v: T[K]): void { x[k] = v; }
const p = { id: 1, name: "a" }; put(p, "id", 4);
console.log(get(p, "id") + 1, own(p, "name"));
//@ Lib/a.ts
export type Key<T> = Extract<keyof T, string>;
export function get<T, K extends Key<T>>(x: T, k: K): T[K] { return x[k]; }
//= 5 a

//# project export, a write by a library's name for the keys of a T asks the member
import { type Key } from "Lib/a.ts";
function put<T, K extends Key<T>>(x: T, k: K, v: T[K]): void { x[k] = v; }
const r: { readonly a: number } = { a: 1 };
put(r, "a", 2);
//@ Lib/a.ts
export type Key<T> = Extract<keyof T, string>;
//! Writing readonly member 'a' through a generic key is not in Caldril at level 4. Select one writable key and pass a value of that member's type.

//# a generic function over a key, held in an object, tests the member with ===
interface Named { name: string }
function matches<E extends Named, K extends keyof E>(item: E, key: K, value: E[K]): boolean { return key === "name" && item.name === value; }
const helpers = { matches };
const user = { name: "Ann", age: 41 };
console.log(helpers.matches(user, "name", "Ann"), helpers.matches(user, "age", 41));
//= true false

//# a value or a function of the old value, told apart by typeof
function next<T, K extends keyof T>(o: T, k: K, v: T[K] | ((old: T[K]) => T[K])): T[K] { return typeof v === "function" ? (v as (old: T[K]) => T[K])(o[k]) : v; }
console.log(next({ a: 1 }, "a", 4), next({ a: 3 }, "a", x => x + 1));
function plain<T>(old: T, v: T | ((old: T) => T)): T { return typeof v === "function" ? (v as (old: T) => T)(old) : v; }
console.log(plain(1, 4), plain<number>(3, x => x + 1));
//= 4 4
//= 4 4

//# project export, an arrow function that reads a member by its key
import { has } from "Lib/a.ts";
console.log(has({ a: 1 }, "a"), has({ a: null, b: 2 }, "a"));
//@ Lib/a.ts
export const has = <T, K extends keyof T>(o: T, k: K): boolean => o[k] !== null;
//= true false

//# project export, arrow functions that read and write a member by its key
import { read, put, move } from "Lib/a.ts";
const p = { a: 1, b: "x" }; put(p, "a", 5); move(p, { a: 7, b: "y" }, "b"); console.log(read(p, "a") + 1, read(p, "b"));
//@ Lib/a.ts
export const read = <T extends object, K extends keyof T>(o: T, k: K): T[K] => o[k];
export const put = <T extends object, K extends keyof T>(o: T, k: K, v: T[K]): void => { o[k] = v; };
export const move = <T extends object, K extends keyof T>(to: T, from: T, k: K): void => { to[k] = from[k]; };
//= 6 y

//# project export, arrow functions that order the members
import { least } from "Lib/a.ts";
const p = { a: 2, b: "x" }; console.log(least([p, { a: 1, b: "y" }], "a", (a, b) => a - b).b);
//@ Lib/a.ts
export const least = <T extends object, K extends keyof T>(xs: T[], k: K, compare: (a: T[K], b: T[K]) => number): T => { const first = xs.at(0); if (first === undefined) throw new Error("empty"); let m: T = first; for (const x of xs) if (compare(x[k], m[k]) < 0) m = x; return m; };
//= y

//# level 4 project export, copying unknown fields in an exported and a local arrow
//@ Lib/a.ts
export const set = <T extends object, K extends keyof T>(o: T, k: K, v: T[K]): T => ({ ...o, [k]: v });
const inner = <T extends object>(o: T): T => ({ ...o }); console.log(inner({ a: 1 }).a);
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# project export, an arrow function that a wrapper gives to a parameter
import { has, use } from "Lib/a.ts";
const same = has; console.log(use((o, k) => has(o, k)), same({ a: null }, "a"), [{ a: 1 }].map(o => has(o, "a")).join());
//@ Lib/a.ts
export const has = <T extends object, K extends keyof T>(o: T, k: K): boolean => o[k] !== null;
export function use(f: (o: { a: number }, k: "a") => boolean): boolean { return f({ a: 1 }, "a"); }
//= true false true

//# level 4 Ordering object values cannot rely on an unchecked first item and open member
// spec: CMP-HIL-005(2,6), CMP-HIL-006(1)
import { least } from "Lib/a.ts";
least([{ a: { b: 1 } }], "a");
//@ Lib/a.ts
export const least = <T extends object, K extends keyof T>(xs: T[], k: K): T => { let m = xs[0]; for (const x of xs) if (x[k] < m[k]) m = x; return m; };
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.
//! Arithmetic on an `unknown` value is not in Caldril at level 4. Narrow the value first. Convert strings explicitly and handle bigint separately.

//# project export, an arrow function that writes a readonly member
import { put } from "Lib/a.ts";
const p: { readonly a: number } = { a: 1 }; put(p, "a", 5);
//@ Lib/a.ts
export const put = <T extends object, K extends keyof T>(o: T, k: K, v: T[K]): void => { o[k] = v; };
//! Writing readonly member 'a' through a generic key is not in Caldril at level 4. Select one writable key and pass a value of that member's type.

//# project export, a generic arrow function on an object
import { tools } from "Lib/a.ts"; console.log(tools.has({ a: 1 }, "a"), tools.has({ a: null }, "a"));
//@ Lib/a.ts
export const tools = { has: <T, K extends keyof T>(o: T, k: K): boolean => o[k] !== null };
//= true false

//# project export, a generic arrow function in a static field
import { Tools } from "Lib/a.ts"; console.log(Tools.has({ a: 1 }, "a"), Tools.has({ a: null }, "a"));
//@ Lib/a.ts
export class Tools { static readonly has = <T, K extends keyof T>(o: T, k: K): boolean => o[k] !== null; }
//= true false

//# project export, a function that returns generic arrow functions
import { tools } from "Lib/a.ts"; for (const has of tools()) console.log(has({ a: 1 }, "a"), has({ a: null }, "a"));
//@ Lib/a.ts
export function tools() { return [<T, K extends keyof T>(o: T, k: K): boolean => o[k] !== null]; }
//= true false

//# project export, an arrow function under other names, and through another file
import { exists, same, later } from "Lib/b.ts";
console.log(exists({ a: 1 }, "a"), same({ a: null }, "a"), later({ a: 1 }, "a"));
//@ Lib/a.ts
const has = <T, K extends keyof T>(o: T, k: K): boolean => o[k] !== null;
export { has as exists };
export const same = has;
export let later = has;
//@ Lib/b.ts
export { exists, same, later } from "./a.ts";
//= true false true

//# project export, an arrow function that is the default
import has from "Lib/a.ts";
console.log(has({ a: 1 }, "a"));
//@ Lib/a.ts
export default <T, K extends keyof T>(o: T, k: K): boolean => o[k] !== null;
//= true

//# project export, an arrow function that lists the members
import { names } from "Lib/a.ts";
console.log(names({ id: 1, name: "a" }).join());
//@ Lib/a.ts
export const names = <T extends object>(o: T): string[] => Object.keys(o);
//= id,name

//# project export, an arrow function with two keys
import { both } from "Lib/a.ts";
function through<U extends { a: number }>(u: U): boolean { return both(u, "a", { b: 1 }, "b"); }
console.log(both({ a: 1 }, "a", { b: null }, "b"), through({ a: 1 }));
//@ Lib/a.ts
export const both = <T, K extends keyof T, U, L extends keyof U>(o: T, k: K, p: U, l: L): boolean => o[k] !== null && p[l] !== null;
//= false true

//# level 3 a copy of an object with changes that are a `Partial<T>`
interface P { readonly id: number; name: string; tag?: string; note: string | null }
const p: P = { id: 1, name: "a", note: null };
type Part<T> = { [K in keyof T]?: T[K] };
function update<T extends object>(item: T, changes: Partial<T>): T { return { ...item, ...changes }; }
function opt<T extends object>(item: T, changes?: Part<T>): T { const next = { ...item, ...changes }; return next; }
function two<T extends object>(item: T, a: Partial<T>, b: Partial<T>): T { return { ...item, ...a, ...b }; }
function keep<T extends { readonly id: number }>(item: T, changes: Partial<T>): T { return { ...item, ...changes, id: item.id }; }
class Store<T extends object> { constructor(private state: T) {} set(c: Partial<T>): void { this.state = { ...this.state, ...c }; } get(): T { return this.state; } }
class Builder<T extends object> { private made: Part<T> = {}; with<K extends keyof T>(key: K, value: T[K]): this { this.made[key] = value; return this; } build(base: T): T { return { ...base, ...this.made }; } }
const q = update(p, { name: "b" }); console.log(q.id, q.name, "tag" in q, p.name, update(p, {}).name, update(p, { tag: "t" }).tag, Object.keys(update(p, { tag: "t", note: "n" })).join());
console.log(opt(p).name, opt(p, { note: "n" }).note, two(p, { name: "x", tag: "1" }, { name: "y" }).name, keep(p, { id: 7, name: "k" }).id);
const s = new Store({ n: 1, open: false }); s.set({ open: true }); s.set({ n: 2 }); console.log(s.get().n, s.get().open, new Builder<P>().with("name", "z").build(p).name);
//= 1 b false a a t id,name,note,tag
//= a n y 1
//= 2 true z

//# level 2 Refused for a `for...in` loop — changes that are applied, compared and filtered by their keys
interface P { id: number; name: string; tag?: string; note: string | null }
function show(o: Partial<P>): string { return Object.keys(o).join() + "|" + String(o.id) + o.name + o.tag + o.note; }
const p: P = { id: 1, name: "a", note: "n" };
function apply<T extends object>(item: T, changes: Partial<T>): void { for (const k in changes) { const v = changes[k]; if (v !== undefined) item[k] = v; } }
function apply2<T extends object>(item: T, changes: Partial<T>): void { for (const k of Object.keys(changes) as (keyof T)[]) { const v = changes[k]; if (v !== undefined) item[k] = v; } }
function apply3<T extends object>(item: T, changes: Partial<T>): void { for (const k of Object.keys(changes) as (keyof T)[]) if (changes[k] !== undefined) item[k] = changes[k]!; }
function diff<T extends object>(a: T, b: Partial<T>): (keyof T)[] { return (Object.keys(b) as (keyof T)[]).filter((k) => a[k] !== b[k]); }
apply(p, { name: "b", note: null }); console.log(show({ ...p })); apply2(p, { tag: "t", id: 4 }); console.log(show({ ...p }));
apply3(p, { name: undefined, id: 5 }); console.log(show({ ...p }));
console.log(diff(p, { name: "z", id: 6 }).join());
function pickBy<T extends object>(item: T, keep: (k: keyof T) => boolean): Partial<T> { const out: Partial<T> = {}; for (const k of Object.keys(item) as (keyof T)[]) if (keep(k)) out[k] = item[k]; return out; }
console.log(show(pickBy(p, (k) => k !== "id")));
function changed<T extends object>(a: T, b: T): Partial<T> { const out: Partial<T> = {}; for (const k in b) if (a[k] !== b[k]) out[k] = b[k]; return out; }
console.log(show(changed(p, { ...p, name: "q" })));
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.

//# level 2 such a change whose value is asserted to be of any member's type
interface P { id: number; name: string; tag?: string; note: string | null }
const p: P = { id: 1, name: "a", note: "n" };
function apply4<T extends object>(item: T, changes: Partial<T>): void { (Object.keys(changes) as Array<keyof T>).forEach((k) => { const v = changes[k]; if (v !== undefined) { item[k] = v as T[keyof T]; } }); }
apply4(p, { name: "z" }); console.log(p.name);
//! Writing through a key with different member types is not in Caldril at level 2. Select one writable key and pass a value of that member's type.

//# level 4 Refuse hidden fields, deletion and unproved mapped views of shared objects
// spec: CMP-HIL-006(1,12)
type T1 = { a: number; b: string }; type T2 = { a: number; b: string[] | null }; type T3 = { a: number; b: string | null };
function update<T extends object>(item: T, changes: Partial<T>): T { return { ...item, ...changes }; }
function omit<T extends object, K extends keyof T>(item: T, keys: readonly K[]): Omit<T, K> { const out = { ...item }; for (const k of keys) delete out[k]; return out; }
function pick<T, K extends keyof T>(item: T, keys: readonly K[]): Pick<T, K> { const out = {} as Pick<T, K>; for (const k of keys) out[k] = item[k]; return out; }
const a: T1 = { a: 1, b: "x" }; const b: T2 = { a: 2, b: ["y"] }; const c: T3 = { a: 3, b: "z" };
console.log(update(a, { b: "n" }).b, update(b, { b: ["m", "k"] }).b?.length, update(c, { b: null }).b, update(b, { b: null }).b, update(c, { a: 9 }).b);
console.log(omit(a, ["a"]).b, omit(b, ["a"]).b?.length, omit(c, ["a"]).b, omit(c, ["b"]).a);
console.log(pick(a, ["b"]).b, pick(b, ["b"]).b?.length, pick(c, ["b"]).b, pick(c, ["a", "b"]).a);
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Deleting a property with `delete` is not in Caldril at level 4. Use a Map with delete or assign undefined to an optional slot.
//! Assuming an undeclared optional member has the requested type is not in Caldril at level 4. The source type is 'T' and the destination is 'Omit<T, K>'. Declare the optional member in the source type.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.

//# level 3 A partial update preserves id and copies an explicit undefined.
interface P { id: number; name: string }
function update<T extends object>(item: T, changes: Partial<T>): T { return { ...item, ...changes }; }
const c: Partial<P> = { name: undefined }; const result = update({ id: 1, name: "a" }, c); console.log(result.id, result.name === undefined);
//= 1 true

//# level 4 a generic patch loop cannot write a readonly member
// spec: CMP-HIL-006(15)
class C { constructor(public id: number) {} hi(): string { return "hi"; } }
function update<T extends object>(item: T, changes: Partial<T>): T { return { ...item, ...changes }; }
console.log(update(new C(1), { id: 2 }).hi(), update([1], [2]));
interface P { readonly id: number; name: string }
function apply<T extends object>(item: T, changes: Partial<T>): void { for (const k in changes) { const v = changes[k]; if (v !== undefined) item[k] = v; } }
const r: P = { id: 1, name: "a" }; apply(r, { id: 2 });
//! Writing readonly member 'id' through a generic key is not in Caldril at level 4. Select one writable key and pass a value of that member's type.

//# level 4 Check the readonly field at the call through the generic patch loop
// spec: CMP-HIL-006(15)
class C { constructor(public id: number) {} hi(): string { return "hi"; } }
function update<T extends object>(item: T, changes: Partial<T>): T { return { ...item, ...changes }; }
console.log(update(new C(1), { id: 2 }).hi(), update([1], [2]));
interface P { readonly id: number; name: string }
function apply<T extends object>(item: T, changes: Partial<T>): void { for (const k in changes) { const v = changes[k]; if (v !== undefined) item[k] = v; } }
const r: P = { id: 1, name: "a" }; apply(r, { id: 2 });
//! Writing readonly member 'id' through a generic key is not in Caldril at level 4. Select one writable key and pass a value of that member's type.

//# level 2 Refused for writing readonly member 'id' through a generic key — `pick` in the ways it is written
interface P { readonly id: number; name: string; tag?: string; list: number[] }
const p: P = { id: 1, name: "a", list: [1] };
function pick<T, K extends keyof T>(item: T, keys: readonly K[]): Pick<T, K> { const out = {} as Pick<T, K>; for (const k of keys) out[k] = item[k]; return out; }
function rest<T extends object, K extends keyof T>(item: T, ...keys: K[]): Pick<T, K> { return keys.reduce((out, k) => { out[k] = item[k]; return out; }, {} as Pick<T, K>); }
function each<T extends object, K extends keyof T>(item: T, keys: K[]): Pick<T, K> { const out = {} as Pick<T, K>; keys.forEach((k) => { out[k] = item[k]; }); return out; }
function there<T extends object, K extends keyof T>(item: T, keys: K[]): Pick<T, K> { const out = {} as Pick<T, K>; for (const k of keys) if (k in item) out[k] = item[k]; return out; }
const q = pick(p, ["name", "id"]); console.log(q.id + 1, q.name, Object.keys(q).join());
const FIELDS = ["list", "name"] as const; console.log(pick(p, FIELDS).list.length, rest(p, "tag", "name").name, each(p, ["list"]).list[0], Object.keys(there(p, ["tag", "id"])).join());
const some: ("id" | "name")[] = ["id"]; const s = pick(p, some); console.log(s.id, Object.keys(s).length, [p, { ...p, id: 2 }].map((x) => pick(x, ["id"]).id).join());
//! Writing readonly member 'id' through a generic key is not in Caldril at level 2. Select one writable key and pass a value of that member's type.
//! Writing readonly member 'id' through a generic key is not in Caldril at level 2. Select one writable key and pass a value of that member's type.
//! Writing readonly member 'id' through a generic key is not in Caldril at level 2. Select one writable key and pass a value of that member's type.
//! Writing readonly member 'id' through a generic key is not in Caldril at level 2. Select one writable key and pass a value of that member's type.

//# level 2 Refused for deleting a property with `delete` — `omit` by delete from a copy, and by a rest beside the key
interface P { readonly id: number; name: string; tag?: string; list: number[] }
const p: P = { id: 1, name: "a", list: [1] };
function omit<T extends object, K extends keyof T>(item: T, keys: readonly K[]): Omit<T, K> { const out = { ...item }; for (const k of keys) delete out[k]; return out; }
function omita<T extends object, K extends keyof T>(item: T, ...keys: K[]): Omit<T, K> { const result = { ...item }; for (let i = 0; i < keys.length; i++) { delete result[keys[i]]; } return result as Omit<T, K>; }
const q = omit(p, ["id"]); console.log(q.name, Object.keys(q).join(), q.list.length, Object.keys(p).length);
const r = omita(p, "list", "name"); console.log(r.id, r.tag === undefined, Object.keys(r).join());
const { list, ...more } = omit({ ...p, tag: "t" }, ["id"]); console.log(list.length, more.tag, more.name);
console.log(omit({ a: 1, b: { c: 2 } }, ["a"]).b.c);
function without<T extends object, K extends keyof T>(item: T, key: K): Omit<T, K> { const { [key]: _, ...rest } = item; return rest; }
const q2 = without(p, "id"); console.log(q2.name, Object.keys(q2).join(), q2.list.length);
function split<T extends object, K extends keyof T>(item: T, key: K): [T[K], Omit<T, K>] { const { [key]: value, ...rest } = item; return [value, rest]; }
const [v, r2] = split(p, "name"); console.log(v.length, r2.id, Object.keys(r2).length);
function noId<T extends { readonly id: number }>(item: T): Omit<T, "id"> { const { id, ...rest } = item; console.log(id); return rest; }
console.log(noId(p).name, noId({ id: 3, z: true }).z);
//! Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.
//! Assuming an undeclared optional member has the requested type is not in Caldril at level 2. The source type is 'T' and the destination is 'Omit<T, K>'. Declare the optional member in the source type.
//! Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.
//! Assuming an undeclared optional member has the requested type is not in Caldril at level 2. The source type is 'T' and the destination is 'Omit<T, K>'. Declare the optional member in the source type.

//# `delete` by a key from what others hold, in a callback, and without a result type
function clear<T extends object, K extends keyof T>(item: T, key: K): void { delete item[key]; }
function cb<T extends object, K extends keyof T>(item: T, keys: K[]): Omit<T, K> { const out = { ...item }; keys.forEach((k) => { delete out[k]; }); return out; }
function noType<T extends object, K extends keyof T>(item: T, keys: K[]) { const out = { ...item }; for (const k of keys) delete out[k]; return out; }
clear({ a: 1 }, "a"); console.log(cb({ a: 1, b: 2 }, ["a"]).b, noType({ a: 1, b: 2 }, ["a"]).b);
//! Deleting a property with `delete` is not in Caldril at level 4. Use a Map with delete or assign undefined to an optional slot.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Deleting a property with `delete` is not in Caldril at level 4. Use a Map with delete or assign undefined to an optional slot.
//! Assuming an undeclared optional member has the requested type is not in Caldril at level 4. The source type is 'T' and the destination is 'Omit<T, K>'. Declare the optional member in the source type.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Deleting a property with `delete` is not in Caldril at level 4. Use a Map with delete or assign undefined to an optional slot.

//# level 2 Refused for accessing an object through `any` or `unknown` — the values and the entries of an object of a type parameter
interface P { id: number; name: string; tag?: string }
const p: P = { id: 1, name: "a" };
function vals<T extends object>(x: T): number { return Object.values(x).length; }
function shown<T extends object>(x: T): string { return Object.entries(x).map(([k, v]) => `${k}=${String(v)}`).join("&"); }
console.log(vals(p), shown(p));
function values<T extends object>(x: T): T[keyof T][] { return Object.values(x) as T[keyof T][]; }
function entries<T extends object>(x: T): [keyof T, T[keyof T]][] { return Object.entries(x) as [keyof T, T[keyof T]][]; }
console.log(values(p).length, entries(p).length);
for (const [k, v] of entries(p)) console.log(k, v);
function total<T extends Record<string, number>>(x: T): number { return Object.values(x).reduce((a, b) => a + b, 0); }
function mapv<T extends Record<string, number>>(x: T): string { return Object.entries(x).map(([k, v]) => k + (v + 1)).join(); }
function has<T extends object>(x: T, k: string): boolean { return Object.values(x).includes(k); }
console.log(total({ a: 1, b: 2 }), mapv({ a: 1, b: 2 }), has({ a: "q" }, "q"));
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. The source type is 'any[]' and the destination is 'T[keyof T][]' at '[]'. Check the fields and construct a typed object.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 2 Refused for accessing an object through `any` or `unknown` — values of a type parameter asserted to a type that one of them does not have
interface P { id: number; name: string; tag?: string }
const p: P = { id: 1, name: "a" };
function f<T extends object>(x: T): string[] { return Object.values(x) as string[]; }
console.log(f(p).length);
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. The source type is 'any[]' and the destination is 'string[]' at '[]'. Check the fields and construct a typed object.

//# level 2 Refused for asserting an object type without a distinguishing tag — the values and the entries of changes
interface P { id: number; name: string; tag?: string }
const p: P = { id: 1, name: "a" };
function cv<T>(c: Partial<T>): string { let s = ""; for (const v of Object.values(c) as (T[keyof T] | undefined)[]) s += String(v); return s; }
function ce<T extends object>(item: T, c: Partial<T>): string { let s = ""; for (const [k, v] of Object.entries(c) as [keyof T, T[keyof T] | undefined][]) { s += String(k) + (v === item[k]) + ";"; } return s; }
console.log(cv<P>({ id: 5, tag: undefined }), ce(p, { name: "a", id: 7 }), p.id);
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# a `Pick<T, K>` and an `Omit<T, K>` made from a dictionary
interface P { id: number; name: string; tag?: string }
const p: P = { id: 1, name: "a" };
function m<T extends object, K extends keyof T>(item: T, keys: K[]): Pick<T, K> { return Object.fromEntries(keys.map((k) => [String(k), item[k]])) as Pick<T, K>; }
function o<T extends object, K extends keyof T>(item: T, keys: K[]): Omit<T, K> { return Object.fromEntries(Object.entries(item).filter(([k]) => !keys.includes(k as never))) as Omit<T, K>; }
console.log(m(p, ["id"]).id, o(p, ["id"]).name);
//! Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Asserting a primitive type without a check is not in Caldril at level 4. Check the primitive with typeof first.

//# level 4 An empty record cannot establish the fields promised by Pick
// spec: CMP-HIL-006(1,9)
interface P { id: number; name: string; tag?: string }
const p: P = { id: 1, name: "a" };
function pick<T, K extends keyof T>(item: T, keys: readonly K[]): Pick<T, K> { const out = {} as Pick<T, K>; for (const k of keys) out[k] = item[k]; return out; }
const some: ("id" | "name")[] = ["id"]; const s = pick(p, some); console.log(s.name);
//! Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.

//# level 3 a member that a key selects is counted up, or filled where it is absent
interface P { id: number; name: string; tag?: string; n: number | null }
const p: P = { id: 1, name: "", n: null };
function init<T, K extends keyof T>(x: T, k: K, d: NonNullable<T[K]>): void { x[k] ??= d; }
function initv<T, K extends keyof T>(x: T, k: K, d: NonNullable<T[K]>): NonNullable<T[K]> { return x[k] ??= d; }
init(p, "tag", "t"); init(p, "tag", "u"); init(p, "n", 4); init(p, "name", "zz"); console.log(p.tag, p.n, p.name, Object.keys(p).join());
const p2: P = { id: 1, name: "", n: null }; console.log(initv(p2, "tag", "v"), initv(p2, "tag", "w"), initv(p2, "n", 3), p2.n);
let runs = 0; const val = (): number => { runs++; return 9; }; function lazy<T, K extends keyof T>(x: T, k: K, d: () => NonNullable<T[K]>): void { x[k] ??= d(); } lazy(p2, "n", val); p2.n = null; lazy(p2, "n", val); console.log(runs, p2.n);
let calls = 0; const same = (): P => { calls++; return p; }; function side<T, K extends keyof T>(f: () => T, k: K, v: NonNullable<T[K]>): void { f()[k] ??= v; } side(same, "n", 5); console.log(calls, p.n);
const d: Record<string, number | undefined> = {}; init(d, "q", 5); init(d, "q", 6); console.log(d["q"]);
function bump<T extends Record<string, number>, K extends keyof T>(o: T, k: K): void { o[k]++; ++o[k]; }
function next<T extends Record<string, number>, K extends keyof T>(o: T, k: K): number { return o[k]++ + --o[k]; }
type C = { a: number; b: number }; const c: C = { a: 1, b: 2 }; bump(c, "a"); console.log(c.a, next(c, "b"), c.b);
function each<T extends { a: number; b: number }, K extends keyof T & ("a" | "b")>(o: T, k: K): void { o[k]--; }
each(c, "b"); console.log(c.b);
const r: Record<string, number> = { z: 1 }; bump(r, "z"); console.log(r["z"], next(r, "z"));
//= t 4  id,name,n,tag
//= v v 3 3
//= 1 9
//= 1 4
//= 5
//= 3 4 2
//= 1
//= 3 6

//# a member that a key selects is written with `&&=` only when truthy
function f<T, K extends keyof T>(x: T, k: K, d: T[K]): void { x[k] &&= d; }
const o = { a: 1, b: 0 }; f(o, "a", 2); f(o, "b", 3); console.log(o.a, o.b);
//= 2 0

//# level 4 A membership check cannot justify the asserted Pick, enumeration or unchecked reads
// spec: CMP-HIL-006(1,9)
interface P { id: number; name: string; tag?: string }
const p: P = { id: 1, name: "a" };
function has<T extends object, K extends keyof T>(item: T, key: K): boolean { return key in item; }
function hask<T extends object>(item: T, key: keyof T): boolean { return key in item && !(key in item === false); }
function some<T extends object, K extends keyof T>(item: T, keys: readonly K[]): Pick<T, K> { const out = {} as Pick<T, K>; for (const k of keys) if (k in item) out[k] = item[k]; return out; }
console.log(has(p, "tag"), has(p, "id"), hask(p, "name"), hask(p, "tag"), Object.keys(some(p, ["tag", "id"])).join());
p.tag = undefined; console.log(has(p, "tag"), has({ 1: "a", b: 2 }, 1), has({ x: 1 } as Record<string, number>, "y"), has({ x: 1 } as Record<string, number>, "x"));
class Q { a = 1; b?: number; } console.log(has(new Q(), "a"));
function def<T extends object>(item: T, defaults: Partial<T>): T { const out = { ...item }; for (const k in defaults) if (!(k in item)) out[k] = defaults[k]!; return out; }
const e: P = { id: 1, name: "a" }; console.log(def(e, { name: "z", tag: "d" }).tag, def(e, { name: "z", tag: "d" }).name);
//! Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! A `for...in` loop is not in Caldril at level 4. Iterate over Object.keys with for of.
//! The non-null assertion operator `!` is not in Caldril at level 4. Test for null and undefined first.

//# level 3 members written after the one that a key selects, and two `Partial<T>` in one
interface P { id: number; name: string; tag?: string; note: string | null }
function part<T, K extends keyof T>(key: K, value: T[K]): Partial<T> { const o: Partial<T> = {}; o[key] = value; return o; }
function both<T>(a: Partial<T>, b?: Partial<T>): Partial<T> { return { ...a, ...b }; }
function three<T>(a: Partial<T>, b: Partial<T>, c: Partial<T>): Partial<T> { const all: Partial<T> = { ...a, ...b, ...c }; return all; }
function stamp<T extends { id: number }, K extends keyof T>(item: T, key: K, value: T[K]): T { return { ...item, [key]: value, id: item.id + 5 }; }
function add<T extends object, K extends keyof T>(item: T, key: K, value: T[K], n: number): T & { version: number } { const c: T = { ...item, [key]: value }; return { ...c, version: n }; }
const p: P = { id: 1, name: "a", note: null };
console.log(part<P, "id">("id", 4).id);
const j = both<P>({ id: 1, tag: "t" }, { name: "z", id: 2 }); console.log(j.id, j.name, j.tag, "note" in j, Object.keys(j).join(), Object.keys(both<P>({ note: null })).join());
const u = both<P>({ tag: "t" }, { tag: undefined }); console.log(u.tag, "tag" in u, Object.keys(three<P>({ name: "n" }, {}, { note: null, name: "m" })).join());
const s = stamp(p, "name", "q"); console.log(s.id, s.name, Object.keys(s).join()); const s2 = stamp(p, "id", 100); console.log(s2.id, p.id);
type O = { id: number; b?: string; a?: string }; function late<T extends O, K extends keyof T>(item: T, key: K, value: T[K], x: string): T { return { ...item, [key]: value, a: x, b: x }; }
const o: O = { id: 1 }; console.log(Object.keys(late(o, "b", "k", "x")).join(), late(o, "b", "k", "x").b, Object.keys(late(o, "id", 2, "x")).join());
let log = ""; const say = <V>(t: string, v: V): V => { log += t; return v; };
function ord<T extends { id: number }, K extends keyof T>(item: T, key: K, value: T[K]): T { return { ...say("i", item), [say("k", key)]: say("v", value), id: say("l", 3) }; } console.log(ord(p, "name", "o").id, log);
const m: Record<string, number> = {}; console.log(add(p, "name", "w", 7).version, Object.keys(both<Record<string, number>>({ a: 1 }, { b: 2 })).join());
//= 4
//= 2 z t false id,tag,name note
//= undefined true name,note
//= 6 q id,name,note
//= 6 1
//= id,b,a x id,a,b
//= 3 ikvl
//= 7 a,b

//# level 3 an optional member of the type parameter is written beside a spread
type O = { id: number; b?: string; a?: string };
function late<T extends O>(item: T, x: string): T { return { ...item, a: x, b: x }; }
const o: O = { id: 1 }; console.log(Object.keys(late(o, "x")).join());
//= id,a,b

//# level 2 Refused for asserting an object type without a distinguishing tag — project export, a library selects and updates members of its caller's object
import { pick, omit, no, update, apply, both } from "Lib/a.ts";
interface P { id: number; name: string; tag?: string }
const p: P = { id: 1, name: "a" };
console.log(pick(p, ["id"]).id);
console.log(update(p, { name: "b" }).name);
apply(p, { name: "c" }); console.log(p.name);
console.log(both<P>({ id: 2 }, { name: "d" }).id);
console.log(omit(p, ["id"]).name, Object.keys(omit(p, ["id"])).join());
console.log(no(p, "id").name, Object.keys(no(p, "id")).join(), p.id);
//@ Lib/a.ts
export function pick<T, K extends keyof T>(item: T, keys: readonly K[]): Pick<T, K> { const out = {} as Pick<T, K>; for (const k of keys) out[k] = item[k]; return out; }
export function omit<T extends object, K extends keyof T>(item: T, keys: readonly K[]): Omit<T, K> { const out = { ...item }; for (const k of keys) delete out[k]; return out; }
export function no<T extends object, K extends keyof T>(item: T, key: K): Omit<T, K> { const { [key]: _, ...rest } = item; return rest; }
export function update<T extends object>(item: T, changes: Partial<T>): T { return { ...item, ...changes }; }
export function apply<T extends object>(item: T, changes: Partial<T>): void { for (const k in changes) { const v = changes[k]; if (v !== undefined) item[k] = v; } }
export function both<T>(a: Partial<T>, b: Partial<T>): Partial<T> { return { ...a, ...b }; }
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.
//! Assuming an undeclared optional member has the requested type is not in Caldril at level 2. The source type is 'T' and the destination is 'Omit<T, K>'. Declare the optional member in the source type.
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.

//# level 3 project export, values, entries, keys that are there and members that are counted up in a library
import { vals, ents, has, bump, fill } from "Lib/a.ts";
interface P { id: number; name: string; tag?: string }
const p: P = { id: 1, name: "a" };
const c = { a: 1 }; bump(c, "a"); fill(p, "tag", "t"); console.log(vals(p), ents(p), has(p, "tag"), c.a, p.tag);
//@ Lib/a.ts
export function vals<T extends object>(x: T): number { return Object.values(x).length; }
export function ents<T extends object>(x: T): string { return Object.entries(x).map(([k, v]) => k + String(v)).join(); }
export function has<T extends object, K extends keyof T>(x: T, k: K): boolean { return k in x; }
export function bump<T extends Record<string, number>, K extends keyof T>(x: T, k: K): void { x[k]++; }
export function fill<T, K extends keyof T>(x: T, k: K, d: NonNullable<T[K]>): void { x[k] ??= d; }
//= 3 id1,namea,tagt true 2 t

//# level 3 generic updates that pass their types on, in classes and in reducers
type S = { kind: "a"; n: number } | { kind: "b"; s: string; n: number };
function update<T extends object>(item: T, changes: Partial<T>): T { return { ...item, ...changes }; }
function through<U extends { n: number }>(x: U, c: Partial<U>): U { return update(x, c); }
function twice<U extends object>(x: U, c: Partial<U>, d: Partial<U>): U { return update<U>(update(x, c), d); }
console.log(through({ n: 1, z: "q" }, { z: "w" }).z, twice({ a: 1, b: 2 }, { a: 3 }, { b: 4 }).b);
class Model<T extends object = { n: number }> { constructor(protected data: T) {} change(c: Partial<T>): this { this.data = { ...this.data, ...c }; return this; } get value(): T { return this.data; } }
class Sub extends Model<{ n: number; list: number[] }> { bump(): this { return this.change({ n: this.data.n + 1 }); } }
console.log(new Sub({ n: 1, list: [] }).bump().bump().value.n, new Model({ x: null as string | null }).change({ x: "v" }).value.x);
//= w 4
//= 3 v

//# level 4 Refuse unchecked copies and deletion even when the generic fields are objects or functions
// spec: CMP-HIL-006(1,12)
type Deep = { id: number; inner: { a: number; b?: string }; f: (x: number) => number };
function update<T extends object>(item: T, changes: Partial<T>): T { return { ...item, ...changes }; }
function omit<T extends object, K extends keyof T>(item: T, keys: readonly K[]): Omit<T, K> { const out = { ...item }; for (const k of keys) delete out[k]; return out; }
function pick<T, K extends keyof T>(item: T, keys: readonly K[]): Pick<T, K> { const out = {} as Pick<T, K>; for (const k of keys) out[k] = item[k]; return out; }
const d: Deep = { id: 1, inner: { a: 1 }, f: (x) => x + 1 };
console.log(update(d, { inner: { a: 2, b: "x" } }).inner.b, update(d, { f: (x) => x * 10 }).f(3), omit(d, ["id"]).f(1), pick(d, ["f", "inner"]).inner.a);
const view: Omit<Deep, "f"> = omit(d, ["f"]); const small: Pick<Deep, "id"> = pick(d, ["id"]); console.log(view.id, small.id, { ...view, extra: 1 }.extra, Object.keys({ ...small, id: 4 }).join());
const list = [d, d].map((x) => omit(x, ["inner", "f"])); console.log(list.map((x) => x.id).join());
const again = omit(omit({ a: 1, b: 2, c: 3 }, ["a"]), ["b"]); console.log(again.c, Object.keys(again).join());
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Deleting a property with `delete` is not in Caldril at level 4. Use a Map with delete or assign undefined to an optional slot.
//! Assuming an undeclared optional member has the requested type is not in Caldril at level 4. The source type is 'T' and the destination is 'Omit<T, K>'. Declare the optional member in the source type.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 2 Refused for asserting an object type without a distinguishing tag — functions over the members of any object
class Pt { constructor(public x: number, public y: number) {} }
function keysOf<T extends object>(o: T): (keyof T)[] { return Object.keys(o) as (keyof T)[]; }
function mapValues<T extends object, R>(o: T, f: (v: T[keyof T], k: keyof T) => R): Record<string, R> { const out: Record<string, R> = {}; for (const k of keysOf(o)) out[String(k)] = f(o[k], k); return out; }
function invert<T extends Record<string, string>>(o: T): Record<string, string> { return Object.fromEntries(Object.entries(o).map(([k, v]) => [v, k])); }
function equal<T extends object>(a: T, b: T): boolean { const ka = Object.keys(a) as (keyof T)[]; return ka.length === Object.keys(b).length && ka.every((k) => k in b && a[k] === b[k]); }
function count<T>(xs: T[], f: (x: T) => string): Record<string, number> { const c: Record<string, number> = {}; for (const x of xs) { const k = f(x); c[k] ??= 0; c[k]++; } return c; }
console.log(Object.keys(mapValues({ a: 1, b: "x" }, (v) => typeof v)).join(), mapValues({ a: 1, b: "x" }, (v, k) => k)["b"], invert({ a: "1", b: "2" })["2"], equal(new Pt(1, 2), new Pt(1, 2)), equal({ a: 1, b: 2 }, { a: 1, b: 3 }), count(["a", "b", "a"], (x) => x)["a"]);
function sum<T extends object>(o: T): number { let t = 0; for (const v of Object.values(o)) if (typeof v === "number") t += v; return t; } console.log(sum({ a: 1, b: "x", c: 4 }), sum(new Pt(2, 3)));
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 3 changes in lists, and in the actions of a reducer
interface Item { id: number; name: string; done?: boolean }
const mergeAll = <T extends object>(base: T, list: Partial<T>[]): T => list.reduce<T>((acc, c) => ({ ...acc, ...c }), base);
const setAll = <T extends object>(xs: T[], c: Partial<T>): T[] => xs.map((x) => ({ ...x, ...c }));
function reducer<S extends object>(state: S, action: { type: "set"; changes: Partial<S> } | { type: "none" }): S { switch (action.type) { case "set": return { ...state, ...action.changes }; default: return state; } }
const i: Item = { id: 1, name: "a" };
console.log(mergeAll(i, [{ name: "b" }, { done: true }]).name, setAll([i, i], { id: 3 }).map((x) => x.id).join(), reducer(i, { type: "set", changes: { name: "r" } }).name, reducer(i, { type: "none" }) === i);
//= b 3,3 r true

//# level 2 Refused for asserting an object type without a distinguishing tag — a `Pick<T, K>` and an `Omit<T, K>` that start as a `Partial<T>`
interface Item { id: number; name: string; done?: boolean }
function omit<T extends object, K extends keyof T>(obj: T, keys: readonly K[]): Omit<T, K> { const drop = new Set<keyof T>(keys); const out: Partial<T> = {}; for (const k of Object.keys(obj) as (keyof T)[]) if (!drop.has(k)) out[k] = obj[k]; return out as Omit<T, K>; }
const i: Item = { id: 1, name: "a" }; console.log(Object.keys(omit(i, ["id"])).join());
function pick<T, K extends keyof T>(obj: T, keys: readonly K[]): Pick<T, K> { const result: Partial<T> = {}; for (const key of keys) result[key] = obj[key]; return result as Pick<T, K>; }
console.log(Object.keys(pick(i, ["id"])).join());
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# a mapped numeric field read through a dictionary with an explicit fallback
interface P { id: number; a: number }
function dictionary<T extends P>(d: { [K in keyof T]: number }): number { return (d as Record<string, number>)["a"] ?? 0; }
console.log(dictionary<P>({ id: 1, a: 1 }));
//= 1

//# an object whose members the caller names is asserted to an object type
interface P { id: number; a: number }
function shape<T extends P>(d: Partial<Omit<T, "id">>): number { return (d as { a?: number }).a ?? 0; }
console.log(shape<P>({ a: 4 }), shape<P>({}));
//= 4 0
