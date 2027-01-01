//# an optional call of a declared function and of a static method
import { far } from "./a.ts";
function f(): number { return 1; }
function add(a = 1, ...rest: number[]) { return a + rest.length; }
function same<T>(value: T): T { return value; }
function find(there: boolean): { x: number } | undefined { return there ? { x: 4 } : undefined; }
function say(): void { console.log("said"); }
class A { static count = 0; static s(by: number) { A.count += by; return this.count; } static twice() { return this.s?.(1) + A.s?.(1); } }
console.log(f?.(), (f)?.(), add?.(), add?.(1, 2, 3), same?.("a"), far?.(2));
console.log(find?.(true)?.x, find?.(false)?.x);
say?.();
console.log(A.s?.(2), A.twice?.());
//@ a.ts
export function far(n: number) { return n * 2; }
//= 1 1 1 3 a 4
//= 4 undefined
//= said
//= 2 7

//# level 4 A Record with numeric keys can read an entry
type Numbered = Record<number, string>;
const d: Numbered = { 1: "a" };
console.log(d[1] ?? "-");
//= a

//# language gate, a generic function stores and returns what it awaits
async function retry<T>(work: () => Promise<T>, limit: number): Promise<T> {
  for (let i = 0; ; i++) {
    try { const result: T = await work(); return result; } catch (e) { if (i >= limit) throw e; }
  }
}
async function all<T>(items: Promise<T>[]): Promise<T[]> {
  const out: T[] = [];
  for (const item of items) out.push(await item);
  return out;
}
let calls = 0;
console.log(await retry(async () => { calls++; if (calls < 3) throw new Error("no"); return calls; }, 5));
console.log((await all([Promise.resolve("a"), Promise.resolve("b")])).join(","));
//= 3
//= a,b

//# level 3 language gate, tested reads and void pass the gate
const r: Record<string, number> = {}, k = "a";
const count = r[k] ?? 0, gone = r[k] === undefined;
const m = "ab".match(/(a)(c)?/)!;
const group = m[2] ?? "";
function f(): number { console.log("f"); return 1; }
void f();
const nothing = void f();
console.log(count, gone, group === "", nothing);
function first(xs: number[]) { return xs[0] ?? 7; }
console.log(first([]) + 1);
//= f
//= f
//= 0 true true undefined
//= 8

//# upstream check, what the checks allow compiles
function size(n: number): string {
    switch (n) {
        case 0:
        case 1: return "small";
        case 2: { console.log("two"); break; }
        default: return "big";
    }
    return "middle";
}
function report(n: number): void { if (n > 1) return; console.log("one"); }
function fail(): never { throw new Error("never"); }
function pick(n: number): number { if (n > 0) return n; fail(); }
outer: for (const a of [1, 2]) for (const b of [1, 2]) { if (b > a) continue outer; console.log(a, b); }
report(1); report(2);
console.log(size(0), size(1), size(2), size(3), pick(4));
//= 1 1
//= 2 1
//= 2 2
//= one
//= two
//= small small middle big 4

//# variable 'rows' implicitly has type 'any[]' in some locations where its type cannot be determined
const rows = [];
["a", "bb"].forEach(id => rows.push({ id, n: id.length }));
console.log(rows.length, rows[1].n);
const parts = [];
["a"].forEach(function (id) { parts.unshift(id); });
[0].forEach(i => { parts[i] = "b"; });
console.log(parts.join(","));
//! TS7005
//! TS7005
//! TS7034
//! TS7034

//# It then checks the Caldril profile on the typed program.
var n: number = 1;
console.log(n);
//! A var declaration is not in Caldril at level 4. Use let or const and declare the binding before its first use.

//# expression expected
export function* f(): Generator<number, number, number> {
    let a = 1 + yield 0;
    return a;
}
//! TS1005
//! TS1109

//# property 'level' is used before being assigned
class Meter {
  level: number;
  constructor() { console.log(this.level); this.level = 1; }
}
new Meter();
//! TS2565

//# property 'x' has no initializer and is not definitely assigned in the constructor
class C { x: string; constructor(b: boolean, n: number) { if (b) { this.x = 'a'; } else { n++; } } }
console.log(new C(true, 0).x);
//! TS2564

//# level 3 field initialization, a field the constructor assigns is read before the assignment
class Gauge {
  level: number;
  constructor() { this.report(); this.level = 1; }
  report(): void { console.log(this.level); }
}
new Gauge();
//^ trap NullDeref: main.ts:4:32: FirstValue of level

//# A construct that a rule refuses is refused when the program is compiled
const xs = [1, , 3];
console.log(xs.length);
//! An omitted array element is not in Caldril at level 4. Use a dense list with a presence tag or store the present indices separately.

//# function size(x: unknown): number {
function size(x: unknown): number { return typeof x === "string" ? x.length : 0; }
console.log(size("abc"));
//= 3

//# level 4 A function can return its local enum object
function pick() { enum Color { Red, Green } return Color; }
console.log(pick().Green);
//= 1

//# level 4 Reading an overloaded function does not rely on either return type
function f(n: number): void; function f(n: string): string;
function f(n: number | string): string | undefined { return typeof n === "string" ? n : undefined; }
const g = f;
console.log(typeof g);
//= function

//# level 4 A nonzero number satisfies a condition
function f(count: number): void { if (count) console.log(1); }
f(1);
//= 1

//# `==` and `!=` between values of two types convert one of them
function f(a: string | number, b: number): boolean { return a == b; }
console.log(f("1", 1));
//! Loose equality (`==` or `!=`) is not in Caldril at level 4. Use === or !==.

//# Structural types
interface Point { x: number; y: number }
function sum(p: Point): number { return p.x + p.y; }
const p = { x: 1, y: 2 };
console.log(sum(p));
//= 3

//# generics and constraints
function longer<T extends { length: number }>(a: T, b: T): T { return a.length >= b.length ? a : b; }
console.log(longer({ length: 2 }, { length: 3 }).length);
//= 3

//# The key must be a literal or a union of member names.
const o = { a: 1, b: 2 };
function get(k: "a" | "b"): number { return o[k]; }
console.log(get("a"), o["b"]);
//= 1 2

//# Literal
const side: "left" | "right" = "left";
console.log(side);
//= left

//# `keyof`
interface P { x: number; y: number }
function read(p: P, k: keyof P): number { return p[k]; }
console.log(read({ x: 1, y: 2 }, "x"));
//= 1

//# indexed access
interface P { name: string }
const s: P["name"] = "a";
console.log(s);
//= a

//# Adding or deleting properties.
const o: { a?: number } = { a: 1 };
delete o.a;
console.log(o.a);
//! Deleting a property with `delete` is not in Caldril at level 4. Use a Map with delete or assign undefined to an optional slot.
//! Relying on an earlier null check across a possible change is not in Caldril at level 4. Save the checked value in a const before the call.

//# arithmetic
console.log(`${0.1 + 0.2} ${-5 % 2} ${2 ** 3} ${5 / 2}`);
//= 0.30000000000000004 -1 8 2.5

//# evaluation order
function say(name: string, n: number): number { console.log(name); return n; }
console.log(say("a", 1) + say("b", 2) + say("c", 3));
//= a
//= b
//= c
//= 6

//# String length counts UTF-16 code units.
console.log("😀".length);
//= 2

//# Class types are nominal.
class Point { constructor(public x: number, public y: number) {} }
function len(p: Point): number { return p.x; }
console.log(len({ x: 3, y: 4 }));
//! Using a plain object as a class instance is not in Caldril at level 4. The source type is '{ x: number; y: number; }' and the destination is 'Point'. Construct an instance with new.

//# Interfaces and type literals stay structural.
interface PointLike { x: number; y: number }
function len(p: PointLike): number { return p.x + p.y; }
console.log(len({ x: 3, y: 4 }));
//= 7

//# level 4 A reader can inspect names through a base class array view
class Animal { name = "a"; }
class Dog extends Animal { alive = true; }
function names(a: Animal[]): string { return a.map(x => x.name).join(); }
const dogs = [new Dog()];
console.log(names(dogs));
//= a

//# A Dog[] is read as a readonly Animal[]
class Animal { name = "a"; }
class Dog extends Animal { alive = true; }
function names(a: readonly Animal[]): string { return a.map(x => x.name).join(); }
const dogs = [new Dog()];
console.log(names(dogs));
//= a

//# level 4 A class prototype cannot supply a static method
class C { m(): number { return 1; } }
console.log(C.prototype.m());
//! = Caldril cannot yet compile a static member without a field. Name the class and its base at module scope and declare its fields and methods directly.

//# Copy into a new array.
class Animal { name = "a"; }
class Dog extends Animal { alive = true; }
function names(a: Animal[]): string { return a.map(x => x.name).join(); }
const dogs = [new Dog()];
console.log(names([...dogs]));
//= a

//# level 4 A JSON view cannot widen a shared string array
const keys = ["a"];
const v: JsonValue = { keys };
console.log(JSON.stringify(v));
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is 'string[]' and the destination is '(() => ArrayIterator<number>) | JsonValue | undefined'. Expose a readonly view or copy the fields.

//# A fresh array needs no copy: a literal, or the result of `map`, `filter` or `slice`
class Animal { name = "a"; }
class Dog extends Animal { alive = true; }
function names(a: Animal[]): string { return a.map(x => x.name).join(); }
const dogs = [new Dog()];
const keys = ["a"];
const v: JsonValue = { keys: keys.map(k => k + "!") };
console.log(names(dogs.filter(d => d.alive)), names([new Dog()]), names(dogs.slice(0, 1)));
console.log(JSON.stringify(v));
//= a a a
//= {"keys":["a!"]}

//# level 4 A default numeric sort compares the text of its items
const xs = [10, 9, 1];
xs.sort();
console.log(xs.join());
//= 1,10,9

//# level 3 Where TypeScript is unsound, the compiler…checks at run time; it never trusts.
function f(v: unknown): number { return (v as number) + 1; }
console.log(f("a"));
//^ trap TypeMismatch: main.ts:1:42: expected a value of type number

//# Without a comparator, `sort` takes only strings.
const xs = [10, 9, 1];
xs.sort((a, b) => a - b);
const ys = ["b", "a"];
ys.sort();
console.log(xs.join());
console.log(ys.join());
//= 1,9,10
//= a,b

//# the profile's own assignability checks refuse some programs TypeScript accepts
console.log('a-b'.replace(/(a)/, (m, c) => c === undefined ? 0 : 1));
//! TS2769

//# type 'number' is not assignable to type 'string'
const d: Record<string, number> = { a: 1 }; const s: string = d['a']; console.log(s);
//! TS2322

//# the profile's type must hold every value of TypeScript's
const mixed = [];
mixed.push(1);
mixed.push("two");
console.log(mixed.length);
//= 2

//# target ES2026
console.log(`${Math.sumPrecise([1, 2, 3])} ${[...new Set([1, 2, 3]).difference(new Set([2]))].join(",")} ${Math.f16round(1)}`);
//= 6 1,3 1

//# the profile's own assignability checks
interface Wide { v: string | number }
const narrow: { v: string } = { v: "a" };
const wide: Wide = narrow;
wide.v = 1;
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is '{ v: string; }' and the destination is 'Wide' at 'v'. Write through the original type or make a separate copy.

//# level 4 A method must accept all promised argument types
interface A { m(v: string | number): void }
class C { m(v: string): void { console.log(v); } }
const a: A = new C();
a.m("x");
//! Assigning a method that accepts fewer values than callers may pass is not in Caldril at level 4. The source type is 'C' and the destination is 'A' at 'm'. Match the method parameter types at the declaration.

//# A value typed `{ id: string }` is written
function f(row: { id: string }): string { return JSON.stringify(row); }
console.log(f({ id: "a" }));
//= {"id":"a"}

//# level 4 Implicit object conversion requires a suitable method
class Point { constructor(public x: number, public y: number) {} }
const p = new Point(1, 2);
console.log(`p = ${p}`);
//! Implicitly converting an object to text or a number is not in Caldril at level 4. Read a field or call a conversion method explicitly.

//# level 4 String concatenation calls an explicit toString method
class P { toString(): string { return "p"; } }
const p = new P();
console.log("p = " + p);
//= p = p

//# names that the library does not have, eval and Reflect, and Object.assign of an object whose members may be more than its type says
eval("1");
Reflect.has({ a: 1 }, "a");
const o = { a: 1 }, p = { a: 2 }; Object.assign(o, p);
//! Executing code from a string is not in Caldril at level 4. Pass a function or parse data with JSON.parse.
//! Defining or intercepting properties at run time is not in Caldril at level 4. Declare fields or accessors in a class.

//# absence as a condition, an object, an array and a function are tested for being there
function there(o: { a: number } | null, xs: number[] | undefined, f: (() => void) | undefined): string {
  return (o ? "object" : "-") + (xs ? " array" : " -") + (f ? " function" : " -");
}
console.log(there({ a: 0 }, [], () => {}));
console.log(there(null, undefined, undefined));
//= object array function
//= - - -

//# absence as a condition, x == null and x != null test for either absent value
function tests(x: number | null | undefined): string { return `${x == null} ${x != null} ${x === null}`; }
console.log(tests(1), tests(null), tests(undefined));
//= false true false true false true true false false

//# var is refused, also in a function that nothing calls
function f(): number { var n = 1; return n; }
//! A var declaration is not in Caldril at level 4. Use let or const and declare the binding before its first use.

//# an array of objects as json, the objects are made where JsonValue[] is expected
class Row { constructor(readonly id: string, readonly n: number) {} }
const rows = [new Row("a", 1), new Row("b", 2)];
const out: JsonValue[] = rows.map(r => ({ id: r.id, n: r.n }));
console.log(JSON.stringify(out));
//= [{"id":"a","n":1},{"id":"b","n":2}]

//# numbers as text, the shortest digits, the exponent forms and minus zero
console.log(`${0.1 + 0.2} ${1e20} ${1e21} ${1e-6} ${1e-7} ${-0}`);
//= 0.30000000000000004 100000000000000000000 1e+21 0.000001 1e-7 0

//# A mapped type over a written union of names
type Marks = { [P in "a" | "b"]: number };
const m: Marks = { a: 1, b: 2 };
m.a = 5;
const r: Record<"a" | "b", number> = m;
let k: "a" | "b" = "b";
console.log(r.a + r[k], Object.keys(m).join(" "));
type Loose = { readonly [P in "a" | "c-d"]?: string };
const l: Loose = { "c-d": "x" };
console.log(l.a, l["c-d"]);
type Of<V> = { [P in "x" | "y"]: V };
function both<V>(v: V): Of<V> { return { x: v, y: v }; }
console.log(both(4).y, both("s").x);
//= 7 a b
//= undefined x
//= 4 s

//# A table of handlers over the tags of a union
type S = { s: "idle"; n: number } | { s: "busy"; job: string };
type Handlers = { [K in S["s"]]: (x: Extract<S, { s: K }>) => string };
const h: Handlers = { idle: (x) => `idle ${x.n}`, busy: (x) => `busy ${x.job}` };
const go = (x: S): string => x.s === "idle" ? h.idle(x) : h.busy(x);
console.log(go({ s: "idle", n: 3 }), go({ s: "busy", job: "j" }));
//= idle 3 busy j

//# A mapped type over some of the names of another type
type Without<T, K extends keyof T> = { [P in Exclude<keyof T, K>]: T[P] };
interface P { id: number; name: string; note?: string }
interface More extends Without<P, "note"> { z: number }
const w: Without<P, "id"> = { name: "x", note: undefined };
const e: More = { id: 1, name: "q", z: 3 };
console.log(w.name, w.note, e.id, e.name, e.z);
//= x undefined 1 q 3
