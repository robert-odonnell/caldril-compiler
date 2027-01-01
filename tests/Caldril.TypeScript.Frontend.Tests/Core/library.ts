//# A module-local console class can shadow the global name
import { size } from "./a.ts";
console.log(size);
//@ a.ts
class console { static n = 1; }
export const size = console.n;
//= 1

//# a spread of values of a type parameter without a constraint writes the values that are there
class Dog { name = "rex"; }
function f<T>(xs: T[]): void { console.log(...xs); }
f([1, 2]); f(["a", "b"]); f([new Dog(), new Dog()]); f<number | string | null>([1, "a", null]); f([[1], ["a"]]); f([]);
//= 1 2
//= a b
//= Dog { name: "rex" } Dog { name: "rex" }
//= 1 a null
//= [1] ["a"]
//=

//# A literal element access reads the size of a Map
const map = new Map<string, number>();
console.log(map["size"]);
//= 0

//# An optional call reaches a library function
console.log(parseFloat?.("1"));
//= 1

//# level 3 closing the gaps, a conditional joins a number and an array
function pick(c: boolean, n: number): number | number[] { return c ? n : [n, n * 2]; }
const a = pick(true, 3);
const b = pick(false, 4);
console.log(typeof a);
console.log(typeof b);
if (typeof a === "number") console.log(a + 1);
if (typeof b !== "number") console.log(b.length + b[1]);
const words: string | string[] = a === 3 ? ["x", "y"] : "z";
console.log(typeof words === "string" ? words : words.join("+"));
function orEmpty(xs: number[] | undefined): number[] { return xs ?? []; }
console.log(orEmpty(undefined).length);
console.log(orEmpty([7, 8]).length);
function either(n: number | undefined): number | number[] { return n ?? [0, 0, 0]; }
const e1 = either(5);
const e2 = either(undefined);
console.log(typeof e1 === "number" ? e1 : -1);
console.log(typeof e2 === "number" ? -1 : e2.length);
//= number
//= object
//= 4
//= 10
//= x+y
//= 0
//= 2
//= 5
//= 3

//# level 3 closing the gaps, a wrong cast to an array member traps
function pick(n: number): number | number[] | string { return n === 0 ? 1 : n === 1 ? [1] : "s"; }
const v = pick(2);
console.log("before");
console.log((v as number[]).length);
//^ trap TypeMismatch: main.ts:4:14: expected a value of type number[]

//# closing the gaps, an absent value joins as undefined
function s(n: number): string | undefined { return n > 0 ? "x" : undefined; }
function m(n: number): number | string | undefined { return n > 1 ? n : n > 0 ? "one" : undefined; }
console.log(`[${s(0)}] [${s(1)}]`);
console.log("v=" + m(0) + " " + m(1) + " " + m(2));
//= [undefined] [x]
//= v=undefined one 2

//# level 3 closing the gaps, arrays are union members everywhere a value goes
class Animal { speak(): string { return "..."; } }
class Dog extends Animal { override speak(): string { return "woof"; } }
class Cat extends Animal { override speak(): string { return "meow"; } }
function herd(c: boolean): number | Animal[] { return c ? 0 : [new Dog(), new Cat()]; }
const h = herd(false);
if (typeof h !== "number") console.log(h.map(a => a.speak()).join(" "));
console.log(typeof herd(true));
function total(xs: number[] | undefined): number {
  if (xs === undefined) return -1;
  let sum = 0;
  for (const x of xs) sum += x;
  return sum + xs.length;
}
console.log(total([1, 2, 3]));
console.log(total(undefined));
function firstOr(xs: number[] | null, fallback: number): number { return xs !== null ? xs[0] : fallback; }
console.log(firstOr([4], 0));
console.log(firstOr(null, 9));
function sure(xs: string[] | undefined): number { return xs!.length; }
console.log(sure(["a", "b"]));
class Store { rows: string[] | undefined; constructor(rows?: string[]) { this.rows = rows; } }
console.log(new Store(["r"]).rows?.length);
console.log(new Store().rows === undefined);
//= woof meow
//= number
//= 9
//= -1
//= 4
//= 9
//= 2
//= 1
//= true

//# closing the gaps, chains reach elements of every kind
interface Named { name: string }
class Dog { name: string; constructor(n: string) { this.name = n; } }
const rex = new Dog("rex");
const xs: Named[] | undefined = [rex, { name: "lit" }];
console.log(xs?.[1].name);
const grid: (number | null)[] | undefined = [1, null];
console.log(grid?.[1] ?? -1);
function f(u: Dog | number[]): number { return u instanceof Dog ? 1 : u.length; }
console.log(f(rex) + f([1, 2, 3]));
function g(ys?: number[]): number { return ys?.length ?? 0; }
console.log(g());
console.log(g([1]));
//= lit
//= -1
//= 4
//= 0
//= 1

//# closing the gaps, nullable and union values print as their members
function m(n: number): number | undefined { return n > 0 ? n * 1.5 : undefined; }
console.log(m(1));
console.log(m(-1));
function s(n: number): string | undefined { return n > 0 ? "yes" : undefined; }
console.log(s(1));
console.log(s(0));
function u(n: number): number | string | boolean { return n === 0 ? 0.5 : n === 1 ? "one" : true; }
console.log(u(0));
console.log(u(1));
console.log(u(2));
function flag(n: number): boolean | undefined { return n > 0 ? n > 1 : undefined; }
console.log(flag(2));
console.log(flag(1));
console.log(flag(0));
console.log(undefined);
const big: number | string = 1e21;
console.log(big);
class Counter { count = 0; next(): number | undefined { this.count++; return this.count > 1 ? undefined : this.count; } }
const k = new Counter();
console.log(k.next());
console.log(k.next());
console.log(k.count);
//= 1.5
//= undefined
//= yes
//= undefined
//= 0.5
//= one
//= true
//= true
//= false
//= undefined
//= undefined
//= 1e+21
//= 1
//= undefined
//= 2

//# closing the gaps, operands join at the structural type the context expects
interface Named { name: string }
class Dog { name: string; constructor(name: string) { this.name = name; } bark(): string { return "woof"; } }
class Cat { name: string; lives: number = 9; constructor(name: string) { this.name = name; } }
function choose(c: boolean): Named { return c ? new Dog("rex") : { name: "literal" }; }
console.log(choose(true).name);
console.log(choose(false).name);
function pet(c: boolean): Named { return c ? new Dog("fido") : new Cat("tom"); }
console.log(pet(true).name + " " + pet(false).name);
const rex = new Dog("rex");
const viewed: Named = rex.name === "rex" ? rex : { name: "other" };
console.log(viewed === rex);
function orDefault(d: Dog | undefined): Named { return d ?? { name: "nobody" }; }
console.log(orDefault(undefined).name);
console.log(orDefault(rex) === rex);
function describe(n: Named): string { return "<" + n.name + ">"; }
console.log(describe(rex.name.length > 1 ? new Cat("arg") : rex));
const all: Named[] = [rex, rex.name === "x" ? rex : { name: "elem" }];
console.log(all[1].name);
//= rex
//= literal
//= fido tom
//= true
//= nobody
//= true
//= <arg>
//= elem

//# level 3 closing the gaps, optional chains reach arrays strings and elements
function lengthOf(xs: number[] | undefined): number { return xs?.length ?? -1; }
console.log(lengthOf([1, 2, 3]));
console.log(lengthOf(undefined));
function first(xs: string[] | null): string | undefined { return xs?.[0]; }
console.log(first(["a", "b"]) ?? "none");
console.log(first(null) ?? "none");
const grid: number[][] = [[1, 2], [3, 4]];
console.log(grid[1]?.[0]);
function at(xs: number[] | undefined, i: number): number | undefined { return xs?.[i + 1]; }
console.log(at([5, 6, 7], 1));
console.log(at(undefined, 1));
function doubled(xs: number[] | undefined): number[] | undefined { return xs?.map(x => x * 2); }
console.log(doubled([1, 2])?.join(","));
console.log(doubled(undefined)?.join(",") ?? "none");
function fresh(n: number): number[] | undefined { return n > 0 ? [n] : undefined; }
let log = fresh(1);
log?.push(2);
log?.push(3, 4);
console.log(log?.length);
const none = fresh(0);
none?.push(5);
console.log(none?.length);
function shout(s: string | undefined): string | undefined { return s?.toUpperCase(); }
console.log(shout("hey"));
console.log(shout(undefined));
const word: string | undefined = "héllo";
console.log(word?.length);
console.log(word?.[1]);
class Bag { items?: number[]; label: string | null = null; }
const bag = new Bag();
console.log(bag.items?.length ?? 0);
bag.items = [9, 8];
console.log(bag.items?.[1]);
console.log(bag.items?.includes(8));
console.log(bag.label?.length ?? -1);
function maybeBag(b: boolean, it: Bag): Bag | undefined { return b ? it : undefined; }
console.log(maybeBag(true, bag)?.items?.[0]);
console.log(maybeBag(false, bag)?.items?.[0]);
console.log(maybeBag(true, bag)?.items?.slice(1).length);
function check(xs: number[] | undefined): string { if (xs) return "present " + xs.length; return "absent"; }
console.log(check([]));
console.log(check(undefined));
function negate(xs: number[] | undefined): boolean { return !xs; }
console.log(negate(undefined));
//= 3
//= -1
//= a
//= none
//= 3
//= 7
//= undefined
//= 2,4
//= none
//= 4
//= undefined
//= HEY
//= undefined
//= 5
//= é
//= 0
//= 8
//= true
//= -1
//= 9
//= undefined
//= 1
//= present 0
//= absent
//= true

//# closing the gaps, several arguments print on one line
console.log(1, "a", true);
console.log("a", 1, "b");
console.log();
console.log("x", undefined, undefined);
function maybe(n: number): number | string | undefined { return n === 0 ? undefined : n === 1 ? "one" : n; }
console.log(0, maybe(0), maybe(1), maybe(2));
console.log(`no directives`, 0.1 + 0.2);
//= 1 a true
//= a 1 b
//=
//= x undefined undefined
//= 0 undefined one 2
//= no directives 0.30000000000000004

//# closing the gaps, strings join unions of primitives by their member
function id(n: number): number | string { return n > 0 ? n * 0.5 : "none"; }
console.log("#" + id(3));
console.log(id(0) + "!");
console.log(`[${id(1)}|${id(-1)}]`);
function flag(n: number): boolean | string { return n > 0 ? n > 1 : "?"; }
console.log(`${flag(2)} ${flag(1)} ${flag(0)}`);
class Source { n = 0; next(): number | string { this.n++; return this.n % 2 === 0 ? "even" : this.n; } }
const src = new Source();
console.log(`${src.next()} ${src.next()} ${src.next()} ${src.n}`);
//= #1.5
//= none!
//= [0.5|none]
//= true false ?
//= 1 even 3 3

//# closing the gaps, unannotated fields and conditionals used as statements
class Counter { count = 0; label = "c"; ready = false; step = 2.5; }
const k = new Counter();
k.count += 3;
console.log(k.count + " " + k.label + " " + k.ready + " " + k.step);
function note(n: number): void { console.log("note " + n); }
let hits = 0;
for (let i = 0; i < 4; i++) {
  i % 2 === 0 ? note(i) : hits++;
}
console.log(hits);
const flag = hits > 1;
flag ? note(100) : note(200);
(flag ? note(1) : flag) ;
let a = 0;
let b = 0;
flag ? a = 5 : b = 6;
console.log(a + " " + b);
!flag ? (a += 1, b += 1) : (a -= 1, b -= 1);
console.log(a + " " + b);
for (let j = 0; j < 3; j % 2 === 0 ? j += 1 : j += 2) console.log("j " + j);
//= 3 c false 2.5
//= note 0
//= note 2
//= 2
//= note 100
//= note 1
//= 5 0
//= 4 -1
//= j 0
//= j 1

//# global this, a local global this is an ordinary value
function bump(globalThis: { Math: number }): number {
    globalThis.Math++;
    return globalThis.Math;
}
console.log(bump({ Math: 4 }));
//= 5

//# global this, qualified console error writes formatted arguments to standard error
let n = 0;
globalThis.console.error(++n, ++n, true);
globalThis["console"]["error"]();

//# level 3 global this, reads use the original binding and preserve function identity
function read(Math: number, parseInt: number): number {
    return (globalThis).Math.max(Math, globalThis["parseInt"]("20", 16)) + parseInt;
}
globalThis.console.log(read(7, 10), globalThis.Math.PI === Math.PI);
const abs: typeof globalThis.Math.abs = globalThis[`M\u0061th`][`a\u0062s`];
const finite: typeof globalThis.Number.isFinite = n => typeof n === "number" && globalThis.isFinite(n);
type N = typeof globalThis.NaN;
const eps: N = (globalThis.Number).EPSILON;
const num = globalThis[("Number")];
(globalThis["console"]["log"])(abs === Math.abs, num === Number, num("17"), eps === Number.EPSILON, finite(1));
console.log(globalThis.isNaN(globalThis.NaN), globalThis.Infinity === Infinity,
    globalThis.undefined === undefined);
const parts = new globalThis.Array<number>(2).fill(0);
parts[0] = await globalThis.Promise.resolve(9);
const dictionary: Record<string, number> = { first: 1 };
console.log(parts.join(","), globalThis.Object.keys(dictionary).join(","));
const set = new globalThis.Set<number>([2, 2]);
console.log(set.size, globalThis.Array.of(1, 2).length);
const e = new globalThis.TypeError("bad");
console.log(e instanceof globalThis.Error, e.message);
//= 42 true
//= true true 17 true true
//= true true true
//= 9,0 first
//= 1 2
//= true bad

//# An array of two classes and a number can flow to a structural Iterable
interface S { readonly k: string }
class A { readonly k = "a"; }
class B { readonly k = "b"; }
function f(xs: Iterable<S | number>): string { return [...xs].map(x => typeof x === "number" ? x : x.k).join(" "); }
const m: (A | B | number)[] = [new A(), new B(), 3];
console.log(f(m));
//= a b 3

//# A variable, parameter, result or field declared as the library's `Iterable<T>` … takes an array, a string, a `Map`, a `Set`, a typed array, a …
class Pair { *[Symbol.iterator](): Generator<number> { yield 1; yield 2; } }
function count<T>(xs: Iterable<T>): number { let n = 0; for (const _ of xs) n++; return n; }
function* g(): Generator<number> { yield 1; yield 2; }
const m = new Map([["a", 1]]);
console.log(count([1, 2]), count("ab"), count(m), count(new Set([1, 2])), count(new Uint8Array(3)), count(g()), count(m.keys()), count(m.values()), count(m.entries()), count(new Pair()));
//= 2 2 1 2 3 2 1 1 1 2

//# A variable, … declared as the library's `Iterable<T>` … takes an array
let xs: Iterable<number> = [1, 2];
let n = 0;
for (const x of xs) n += x;
xs = new Set([1, 2]);
let t = "";
for (const x of xs) t += x;
console.log(n, t);
//= 3 12

//# Iterable aliases keep the identity of their source
function f(xs: Iterable<number>, ys: Iterable<number>): boolean { return xs === ys; }
const a = [1];
console.log(f(a, [1]), f(a, a));
//= false true

//# value of type 'MapConstructor' is not callable
Map<string, number>();
//! TS2348

//# value of type 'typeof C' is not callable
class C {} C();
//! TS2348

//# Utility types are included.
interface P { a: number; b?: string }
const a: Partial<P> = { a: 1 };
const b: Required<P> = { a: 2, b: "" };
const c: Readonly<P> = { a: 3 };
const d: Pick<P, "a"> = { a: 4 };
const e: Omit<P, "b"> = { a: 5 };
const f: Record<"k", number> = { k: 6 };
type Fn = (x: number) => string;
const g: Parameters<Fn>[0] = 7;
const h: ReturnType<Fn> = "8";
const i: Exclude<"x" | "y", "x"> = "y";
const j: Extract<"x" | "y", "x"> = "x";
const k: NonNullable<string | null> = "";
const l: Awaited<Promise<number>> = 1;
console.log(a.a, b.a, c.a, d.a, e.a, f.k, g, h);
//= 1 2 3 4 5 6 7 8

//# alone Resizing an ArrayBuffer needs runtime support
// spec: CMP-HIL-006(6)
const b = new ArrayBuffer(8);
b.resize(4);
//! = Caldril cannot yet compile ArrayBuffer.resize. Use one concrete view type, an ArrayBuffer and numeric offsets.

//# A consumer that only reads a numeric dictionary can see a wider value type
// spec: CMP-HIL-006(12)
const r: Record<string, number> = { a: 1 };
const f = (q: Record<string, number | string>) => console.log(q.a ?? 0);
f(r);
//= 1

//# A writable dictionary's value type is invariant
const r: Record<string, number> = { a: 1 };
const h = new Map<string, Record<string, number | null>>(); h.set('a', r);
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is 'Record<string, number>' and the destination is 'Record<string, number | null>'. Expose a readonly view or copy the fields.

//# A stored String conversion accepts a tuple spread
const s = String;
const t: [number] = [1];
const text = s(...t);
console.log(text, typeof text);
//= 1 string

//# `Number`, `String` and `Boolean` used as values are unary functions with the types TypeScript declares for them.
const n: (value: string) => number = Number;
const s = String;
const b: (value: string) => boolean = Boolean;
console.log(n("12"), s(5), b("x"));
//= 12 5 true

//# so `xs.map(Number)` converts each element.
const xs = ["1", "2", "3"];
console.log(xs.map(Number).join());
//= 1,2,3

//# An alias retains the static members of Number
const n = Number;
console.log(n.EPSILON);
//= 2.220446049250313e-16

//# A dynamic key selects a Map or a string
const o = { a: new Map<string, number>(), b: "t" };
for (const k of ["a", "b"] as ("a" | "b")[]) console.log(typeof o[k]);
//= object
//= string

//# Array.isArray distinguishes both arms of a Map or array union
function f(x: Map<string, number> | string[]): number { return Array.isArray(x) ? 1 : 2; }
console.log(f([]), f(new Map<string, number>()));
//= 1 2

//# A global native factory cannot be re-exported as a local binding
import * as a from './a.ts';
const all = a;
export { all };
//@ a.ts
export { create as open };
//! TS2661

//# A generic key reads an array of the corresponding element type.
type M<T> = { [K in keyof T]: T[K][] }; function f<T, K extends keyof T>(m: M<T>, k: keyof T) { return m[k]; }
console.log(f<{ n: number }, "n">({ n: [2] }, "n").join());
//= 2

//# An optional lookup can return void or undefined
function f(d: Record<string, void> | undefined): void { return d?.x; }
console.log(f({ x: undefined }), f(undefined));
//= undefined undefined

//# alone Reading a union of weak maps needs a shared value representation
// spec: CMP-HIL-006(6)
const k = {};
function f(w: WeakMap<object, number> | WeakMap<object, string>) { return w.get(k); }
console.log(f(new WeakMap([[k, 1]])), f(new WeakMap([[k, "a"]])));
//! = Caldril cannot yet compile a weak collection view. Use a declared object type for keys and insert each key separately.

//# level 3 The iterator of a typed array can be kept
const bytes = new Uint8Array([7, 8, 9]);
const it = bytes.values();
console.log(it.next().value);
bytes[1] = 5;
console.log([...it].join(), bytes.keys().next().value, it.next().done);
function* all(): Generator<number> { yield* bytes.values(); }
console.log([...all()].join());
//= 7
//= 5,9 0 true
//= 7,5,9

//# an imported generic carries a map or a string through the same signature
import { id, mk } from "lib/lib.ts";
const m = new Map<string, number>(); const q: boolean = m.size > 0; id(q ? m : "s"); mk<Map<string, number> | string>(); console.log(1);
//@ lib/lib.ts
export function id<T>(x: T): T { return x; } export function mk<T>(): T | undefined { return undefined; }
//= 1

//# A numeric computed key becomes an own property
function f(k: number) { return { [k]: 2 }; }
const o = f(4);
console.log(Object.keys(o).join(), o[4] ?? 0);
//= 4 2

//# An empty enum can be passed as a value
enum E {}
function f(x: typeof E): void { console.log(x === E, Object.keys(x).length); }
f(E);
//= true 0

//# An optional callback can contribute a void array element
function f(g?: () => void) { return [g && g()]; }
console.log(f(() => console.log("called")).at(0), f().at(0));
//= called
//= undefined undefined

//# A variable, parameter, field, result, member or expression whose type the compiler cannot represent is refused where it is declared or used
type U = Record<string, (a: string) => void> | string[]; const u: U = { map: a => { console.log(a); } }; console.log(u === u);
//! TS7006

//# A stored namespace exposes an export whose declaration is a union
import * as N from "./n";
const x = N;
console.log(x.a);
//@ n.ts
export const a: Map<string, number> | string = "1";
//= 1

//# An alias of a generic Map wrapper keeps its symbol key
const mark = Symbol();
class Counts<E extends Record<string, unknown>> { counts = new Map<keyof E, number>(); }
type MarkedCounts = Counts<{ x: number; [mark]: number }>;
function consume(value: MarkedCounts): void {
  value.counts.set(mark, 3);
  console.log(value.counts.get(mark));
}
consume(new Counts<{ x: number; [mark]: number }>());
//= 3

//# A map keyed by keyof can use a symbol key.
const mark = Symbol();
class Counts<E extends Record<string, unknown>> {
  counts = new Map<keyof E, number>();
}
const c = new Counts<{ x: number; [mark]: number }>();
c.counts.set(mark, 2); console.log(c.counts.get(mark));
//= 2

//# A Set of keys can contain a symbol.
const mark = Symbol();
class Box<E extends Record<string, unknown>> { keys = new Set<keyof E>(); }
function make<T extends Record<string, unknown>>() { return new Box<T>(); }
const b = make<{ x: number; [mark]: number }>();
b.keys.add(mark); console.log(b.keys.has(mark));
//= true

//# A numeric key can select a dictionary value type.
class Buffer<E,K extends keyof E> { values: E[K][] = []; }
const b = new Buffer<{ [key: string]: number }, number>();
b.values.push(4); console.log(b.values.join());
//= 4

//# A mapped class field preserves the identity of its symbol key
// spec: CMP-HIL-008(1), CMP-HIL-008(4)
const mark = Symbol();
type Columns<E> = { [P in keyof E]: E[P][] };
class Table<E extends Record<string, unknown>> {
  fields: Columns<E>;
  constructor(fields: Columns<E>) { this.fields = fields; }
}
function f(t: Table<{ x: number; [mark]: number }>): void {
  console.log(t.fields.x.join(), t.fields[mark].join());
}
f(new Table<{ x: number; [mark]: number }>({ x: [1], [mark]: [2] }));
//= 1 2

//# alone A resolved dictionary retains the declared type of its ids
const p = Promise.resolve<{ readonly [key: string]: (number | string)[]; ids: number[] }>({ ids: [1] });
console.log((await p).ids.join());
//= 1

//# `console` and `Math` in a variable are the object by another name
const c = console;
const m = Math;
const again: Math = m;
let k = globalThis.Math;
c.log(m.abs(-1), again.max(1, 5, 3), m.PI === Math.PI, k.floor(2.5), m.abs === Math.abs, [4, 9].map(m.sqrt).join());
function f(x: number): number { const inner = m; const g = (): number => inner.round(x); return g(); }
const say: (x: number) => void = c.log;
say(f(1.5));
{ const Math = { abs: (x: number): number => x + 100 }; c.log(Math.abs(1), m.abs(-1)); }
//= 1 5 true 2 true 2,3
//= 2
//= 101 1

//# a variable that holds `Math` can be exported, and read from another file
import { m, out } from "./tools.ts";
import * as tools from "./tools.ts";
out.log(m.abs(-2), tools.m.sqrt(4));
tools.out.log("a");
tools.log("b");
//@ tools.ts
export const m = Math;
export const out = console;
export const { log } = console;
//= 2 2
//= a
//= b

//# Aliased console and Math retain their methods
const c = console;
const m = Math;
class Hidden { private toString(): string { return "h"; } }
c.log(new Hidden());
c.log(m?.abs(-1));
//= h
//= 1

//# A local alias retains the Math object.
const m = Math;
function f(x: Math): number { return x.abs(-1); }
console.log(f(m));
//= 1

//# A mutable variable can hold Math
let m = Math;
m = Math;
console.log(m.abs(-3));
//= 3

//# An exported alias of Math can be read through its namespace
import * as tools from "./tools.ts";
console.log(typeof tools.m);
//@ tools.ts
export const m = Math;
//= object

//# a library exports a reference to the built-in Math object
import { m } from "Tools/tools.ts";
console.log(m.abs(-1));
//@ Tools/tools.ts
export const m = Math;
//= 1

//# a namespace has a name for `Math`
namespace N { export const m = Math; }
console.log(N.m.abs(-1));
//= 1

//# Storing the console in a record preserves its identity
const c = console;
const o = { c };
c.log(typeof c, o.c === c);
//= object true

//# alone library, an isolate without a console has none through a variable
const c = console;
const { log } = console;
function tried(run: () => void): string { try { run(); return "ran"; } catch (e) { return e instanceof Error ? e.message : "?"; } }
c.log(tried(() => runIsolated(() => { console.log("x"); return ""; })) === tried(() => runIsolated(() => { c.log("x"); return ""; })));
c.log(tried(() => runIsolated(() => { log("x"); return ""; })));
//= true
//= grant lookup: isolate holds no console grant

//# A constructor value can have its own type parameters
class Box<T> { items: T[] = []; }
const make: new <T>() => Box<T> = Box;
console.log(new make<number>().items.length);
//= 0

//# A promise carrying a library object still requires handling
// spec: CMP-HIL-006(3)
Promise.all([Promise.resolve(console)]); console.log(1);
//! Ignoring a promise without handling it is not in Caldril at level 4. Await the promise or use void to mark an intentional discard.

//# String has no byte_length or cut member in the standard declarations.
const values = [-3, 2].map(Math.abs);
let text = "aé";
const bytes = text.byte_length;
const cut = text.cut;
const same = bytes === text.byte_length;
text = "z";
console.log(values.join(), Math.abs === Math.abs, bytes(), cut(1, 3), same);
//! TS2339
//! TS2339
//! TS2339

//# The scalar `Math` intrinsics and `Math.abs`, `Math.round` and `Math.sign` are shared function values
const f: (x: number) => number = Math.sqrt;
console.log(f === Math.sqrt, Math.floor === Math.floor, Math.sin === Math.sin, Math.abs === Math.abs, Math.round === Math.round, Math.sign === Math.sign);
//= true true true true true true

//# The scalar `Math` intrinsics … are shared function values
const fs: ((x: number) => number)[] = [Math.acos, Math.asin, Math.atan, Math.ceil, Math.cos, Math.exp, Math.floor, Math.log, Math.log10, Math.log2, Math.sin, Math.sqrt, Math.tan, Math.trunc, Math.cbrt, Math.sinh, Math.cosh, Math.tanh, Math.expm1, Math.log1p];
console.log(fs.length);
//= 20

//# `parseFloat`, `isNaN`, `isFinite` and `BigInt` are function values, each one value
const p = parseFloat;
const fs: ((x: number) => boolean)[] = [isNaN, isFinite];
console.log(p("1.5x"), ["1", "2.5"].map(parseFloat).join(), [1, NaN].filter(isNaN).length, fs.map(f => f(1)).join());
console.log(parseFloat === p, isNaN === isNaN, isFinite === globalThis.isFinite);
const big = BigInt;
console.log(big(3), big("4"), big(true), [1, 2].map(BigInt).join(), big === BigInt);
try { big(1.5); } catch (e) { if (e instanceof RangeError) console.log(e.message); }
//= 1.5 1,2.5 1 false,true
//= true true true
//= 3n 4n 1n 1,2 true
//= Invalid integer

//# An alias of BigInt retains its static methods
const big = BigInt;
console.log(big.asIntN(8, 1n));
//= 1n

//# A stored parseInt accepts an explicit radix
const f = parseInt;
console.log(f("f", 16));
//= 15

//# `String` where a function of one narrower parameter type is expected
class P { constructor(public x: number) {} toString(): string { return "P" + this.x; } }
const f: (value: number) => string = String;
const s = String;
const g: (value: boolean) => string = s;
const h: (value: P) => string = globalThis.String;
console.log(f(3), g(true), h(new P(4)));
interface Column { text: (value: number | undefined) => string }
const c: Column = { text: String };
const m: Record<string, (value: number) => string> = { a: String, b: v => v.toFixed(1) };
const o: ((value: number) => string) | undefined = String;
console.log(c.text(1), c.text(undefined), m["a"]?.(2), m["b"]?.(2), o?.(5));
function show<T>(xs: T[], text: (x: T) => string): string { return xs.map(text).join("|"); }
console.log(show([1, 2], String), show([new P(1)], String), show([true], String));
//= 3 true P4
//= 1 undefined 2 2.0 5
//= 1|2 P1 true

//# a constant that holds `String` or a function of `console` is read in a function, where a local has the library's name
const { log: say } = console;
const s = String;
function f(): void {
    const log = 5;
    const String = 6;
    const g: (x: number) => void = say;
    const h: (x: number) => string = s;
    g(log + String);
    (say)(h(7));
}
f();
//= 11
//= 7

//# in generic code `String` is read at the type parameter
function texts<T extends number | string>(xs: T[]): string { const f: (x: T) => string = String; return xs.map(f).join("|"); }
console.log(texts([1, 2]), texts(["a"]));
//= 1|2 a

//# at one function type `String` is one value
const f: (value: number) => string = String;
const g: (value: number) => string = globalThis.String;
console.log(f === g, f === String, String === f);
switch (f) { case String: console.log("same"); break; default: console.log("other"); }
//= true true true
//= same

//# `Number`, `Boolean` and `BigInt` at a narrower parameter type
const n: (value: boolean) => number = Number;
const b: (value: number) => boolean = Boolean;
const i: (value: number) => bigint = BigInt;
const t: (value: string) => bigint = BigInt;
console.log(n(true), b(0), i(7), t("8"));
//= 1 false 7n 8n

//# The stored String function converts an object.
const f: (x: { a: number }) => string = String;
console.log(f({ a: 1 }));
//= [object Object]

//# Other library functions and methods are called where named.
const f = "a b".split;
console.log(f(" ").length);
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.

//# An alias of Object retains its is method
const o = Object;
console.log(o.is(1, 1));
//= true

//# Array.map passes each index to parseInt as the radix
console.log(["1", "2"].map(parseInt).join());
//= 1,NaN

//# so is a check that fails with an error the program catches.
try { "a".repeat(-1); } catch (e) { if (e instanceof Error) console.log(e.name); }
//= RangeError

//# A numeric dictionary key has a string spelling
const d: Record<string, number> = { 0: 1 };
console.log(Object.keys(d).join(), d["0"] ?? 0);
//= 0 1

//# A dictionary whose key is not a string ([key
const key = Symbol(); const d: Record<string, number> = {}; console.log(d[key]);
//! TS2538

//# Object.values cannot be used to enumerate Map entries at level 4
// spec: CMP-HIL-006(3)
const m = new Map<string, number>(); console.log(Object.values(m).length);
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# Object.values cannot be used to enumerate Set entries at level 4
// spec: CMP-HIL-006(3)
const s = new Set<number>([1]); console.log(Object.values(s).length);
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# element implicitly has an 'any' type because expression of type 'string' can't be used to index type 'typeof globalThis'
let key = 'Math'; globalThis[key];
//! TS7053

//# property 'misspelled' does not exist on type 'Math'
globalThis.Math.misspelled();
//! TS2339

//# A writable Map cannot widen the value type accepted by set
// spec: CMP-HIL-006(3)
const m = new Map<string, 'a'>(); const widened: Map<string, string> = m;
//! Assigning a method that accepts fewer values than callers may pass is not in Caldril at level 4. The source type is 'Map<string, "a">' and the destination is 'Map<string, string>' at 'set'. Match the method parameter types at the declaration.

//# An assertion cannot widen a record's literal values for writing
// spec: CMP-HIL-006(3)
enum E { A, B } function f(r: Record<E, 1>): void { const w = r as Record<E, number>; w[E.A] = 2; }
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is 'Record<E, 1>' and the destination is 'Record<E, number>' at '0'. Write through the original type or make a separate copy.

//# each send one line to the console service
console.log("a");
console.log("b");
//= a
//= b

//# `console.log` writes to standard output.
console.log("out");
//= out

//# JSON and BigInt, read through globalThis
console.log(globalThis.JSON.stringify([1]), globalThis.BigInt(4), globalThis["JSON"].parse("1") === 1);
const b = globalThis.BigInt;
const j = globalThis.JSON;
console.log(b(5), j.stringify("x"), b === BigInt);
{ const JSON = 1; console.log(globalThis.JSON.stringify(JSON)); }
//= [1] 4n true
//= 5n "x" true
//= 1

//# alone library, the library's own functions, read through globalThis
console.log(globalThis.runIsolated(() => globalThis.request("a"), { onRequest: q => q + "!" }));
//= a!

//# globalThis selects a declared global or a declared member of one, by a literal name, and only reads it
type T = typeof globalThis.missing;
//! TS7017

//# An array assignment cannot overwrite globalThis.Number
// spec: CMP-HIL-006(3)
[globalThis.Number] = [Number];
//! Assigning to a global or one of its properties is not in Caldril at level 4. Keep the value in a local binding.

//# An object assignment cannot overwrite NaN
// spec: CMP-HIL-006(3)
({ a: NaN } = { a: 1 });
//! Assigning to a global or one of its properties is not in Caldril at level 4. Keep the value in a local binding.

//# A loop cannot assign to globalThis.Infinity
// spec: CMP-HIL-006(3)
for (globalThis.Infinity of [1]) {}
//! Assigning to a global or one of its properties is not in Caldril at level 4. Keep the value in a local binding.

//# selects the profile's declared global binding, even when a local declaration shadows `name`.
function f(Math: number): string { return globalThis.Math.max(1, Math) + " " + globalThis["Math"].max(1, Math); }
console.log(f(3));
//= 3 3

//# A string literal or a template literal without substitutions can supply the key.
console.log(globalThis["Math"].abs(-2), globalThis[`Math`].abs(-2));
//= 2 2

//# JSON is an object on globalThis
console.log(typeof globalThis.JSON);
//= object

//# A stored globalThis refers to the same object
const g = globalThis;
console.log(typeof g, g === globalThis);
//= object true

//# A direct assignment cannot overwrite globalThis.NaN
// spec: CMP-HIL-006(3)
globalThis.NaN = 1;
//! Assigning to a global or one of its properties is not in Caldril at level 4. Keep the value in a local binding.

//# deletion through a global binding are refused.
delete globalThis.NaN;
//! TS2790

//# alone Calling provide through globalThis is unsupported
// spec: CMP-HIL-006(6)
interface A { a: number }
globalThis.provide(1, 2);
//! = Caldril cannot yet compile `provide`. Call a named function directly with separate arguments of the declared types.

//# alone An optional chain on Promise needs library lowering
// spec: CMP-HIL-006(6)
console.log(await Promise?.all([Promise.resolve(1)]));
//! = Caldril cannot yet compile `Promise`. Use a Promise with one explicit result type and return a value without a custom then method.

//# console.log as a callback writes every argument that it gets
const names = ["a"]; names.map(console.log);
new Map([["k", 1]]).forEach(console.log);
//= a 0 ["a"]
//= 1 k Map(1) { "k" => 1 }

//# a spread writes each entry of a Map
const xs = new Map<string, number>([["a", 1], ["b", 2]]); console.log(...xs);
//= ["a", 1] ["b", 2]

//# an instance of a class without toString() is written as its class and its public fields
class Dog { name: string = "rex"; private secret = 1; protected kept = 2; #hidden = 3; "a-b" = [true]; get full(): number { return this.secret + this.#hidden; } bark(): void {} }
class Puppy extends Dog { toy?: Dog; }
class Loud extends Dog { toString(): string { return "loud"; } }
class Empty {}
class Box<T> { constructor(public value: T, public next: Box<T> | null = null) {} }
class Words extends Box<string> { size = 1; }
function find(n: number): Dog | undefined { return n > 0 ? new Dog() : undefined; }
console.log(find(1), find(0), new Empty());
const p = new Puppy(); p.toy = new Dog();
const dogs: Dog[] = [p, new Loud()];
console.log(dogs[0], dogs[1]);
console.log(dogs, { d: new Empty() }, new Map([[1, new Empty()]]));
console.log(new Box(1), new Box("a", new Box("b")), new Words("w"));
const Named = class { x = 1; };
console.log(new Named(), new (class { y = 2; })());
const o: object = new Dog();
console.log(o);
//= Dog { name: "rex", "a-b": [true] } undefined Empty {}
//= Puppy { name: "rex", "a-b": [true], toy: Dog { name: "rex", "a-b": [true] } } loud
//= [Puppy { name: "rex", "a-b": [true], toy: Dog { name: "rex", "a-b": [true] } }, loud] { d: Empty {} } Map(1) { 1 => Empty {} }
//= Box { value: 1, next: null } Box { value: "a", next: Box { value: "b", next: null } } Words { value: "w", next: null, size: 1 }
//= Named { x: 1 } class { y: 2 }
//= Dog { name: "rex", "a-b": [true] }

//# level 3 an instance that contains itself ends, and one that is being made has the fields that it has by then
class Node1 { next: Node1 | null = null; constructor(readonly v: number) {} }
const n = new Node1(1); n.next = n;
console.log(n);
class Base { b = 1; constructor() { console.log(this); } }
class Derived extends Base { d = "x"; late!: string; }
console.log(new Derived());
//= Node1 { v: 1, next: Node1 { v: 1, next: Node1 { v: 1, next: Node1 { v: 1, next: Node1 {...} } } } }
//= Derived { b: 1 }
//= Derived { b: 1, d: "x", late: undefined }

//# an array, an object, a dictionary, a Map and a Set are written by their contents
console.log([1, 2], ["x", 1], []);
console.log({ name: "Ann", age: 30, "a-b": true }, {});
const d: Record<string, number> = { a: 1, "b c": 2 };
const e: Record<string, number> = {};
console.log(d, e);
console.log(new Map([["a", 1]]), new Set([1, 2]), new Map<string, number>(), new Set<string>());
console.error([1]);
//= [1, 2] ["x", 1] []
//= { name: "Ann", age: 30, "a-b": true } {}
//= { a: 1, "b c": 2 } {}
//= Map(1) { "a" => 1 } Set(2) { 1, 2 } Map(0) {} Set(0) {}

//# a value inside another is written by its own rule, and a string has quotes there
class Dog { constructor(readonly n: string) {} toString() { return "dog " + this.n; } }
console.log(["a", "q\"uote\n"], [true, null, undefined, 1n, 0.1]);
console.log([new Dog("a")], { d: new Dog("b"), e: new Error("bad") });
const xs: unknown[] = [1, "a", null, 2n];
console.log(xs);
//= ["a", "q\"uote\n"] [true, null, undefined, 1n, 0.1]
//= [dog a] { d: dog b, e: Error: bad }
//= [1, "a", null, 2n]

//# an object is written by the members of its type
interface P { x: number; y?: number; z?: string | undefined }
interface Q extends P { w: boolean }
interface R { x: number }
class Kept implements R { x = 5; private secret = 2; peek() { return this.secret; } }
const a: P = { x: 1 };
const b: P = { x: 1, y: 2, z: undefined };
const q: Q = { x: 1, w: true };
const k: R = new Kept();
console.log(a, b, q);
console.log(k);
//= { x: 1 } { x: 1, y: 2, z: undefined } { x: 1, w: true }
//= Kept { x: 5 }

//# level 3 an object is written in the order in which it got its members
interface P { a: number; b?: string; c: number }
class Base { z = 1; }
class D extends Base { a = 2; }
const p: P = { c: 1, a: 2 };
p.b = "x";
const d: { a: number; z: number } = new D();
const copy = { ...p, d: 4 };
const { c, ...rest } = copy;
console.log(p, [p]);
console.log(d);
console.log(copy, rest);
console.log(JSON.stringify({ b: 1, a: { d: 2, c: 3 } }));
//= { c: 1, a: 2, b: "x" } [{ c: 1, a: 2, b: "x" }]
//= D { z: 1, a: 2 }
//= { c: 1, a: 2, b: "x", d: 4 } { a: 2, b: "x", d: 4 }
//= {"b":1,"a":{"d":2,"c":3}}

//# level 2 Refused for exposing a class accessor as a data property — an accessor of a class is not written, as Object.keys does not give it
class G { get full(): string { return "f"; } a = 1; }
const v: { a: number; readonly full: string } = new G();
const w: { readonly full: string } = new G();
console.log(v, w, Object.keys(v).join(), Object.keys(w).length);
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'G' and the destination is '{ a: number; readonly full: string; }' at 'full'. Declare the accessor in the exposed type.
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'G' and the destination is '{ readonly full: string; }' at 'full'. Declare the accessor in the exposed type.

//# An Error retains its identity through a structural view.
const e: { message: string; name: string } = new Error("m");
console.log(e);
//= Error: m

//# a union is written by the member that is there, also inside a value
type U = { kind: "a"; x: number } | { kind: "b"; y: string } | string | number[] | string[] | null;
const us: U[] = [{ kind: "a", x: 1 }, { kind: "b", y: "t" }, "s", [1], ["q"], null];
console.log(us);
for (const u of us) console.log(u);
type V = { a: number } | { a: number; b: string };
const vs: V[] = [{ a: 1 }, { a: 1, b: "x" }];
console.log(vs);
//= [{ kind: "a", x: 1 }, { kind: "b", y: "t" }, "s", [1], ["q"], null]
//= { kind: "a", x: 1 }
//= { kind: "b", y: "t" }
//= s
//= [1]
//= ["q"]
//= null
//= [{ a: 1 }, { a: 1, b: "x" }]

//# what lies inside four others is left out, so a value that contains itself ends
interface N { name: string; next?: N }
const n: N = { name: "n" };
n.next = n;
console.log(n);
console.log([[[[[1]]]]], [[[[new Map([["a", 1]])]]]]);
console.log([[[["a"]]]]);
//= { name: "n", next: { name: "n", next: { name: "n", next: { name: "n", next: {...} } } } }
//= [[[[[...]]]]] [[[[Map(1) {...}]]]]
//= [[[["a"]]]]

//# a buffer and its views
console.log(new Uint8Array([1, 2]), new Float64Array([0.5]), new BigInt64Array([1n]), new Uint8Array(0));
console.log(new ArrayBuffer(8), new DataView(new ArrayBuffer(3)), [new Uint8Array(2)]);
//= Uint8Array(2) [1, 2] Float64Array(1) [0.5] BigInt64Array(1) [1n] Uint8Array(0) []
//= ArrayBuffer(8) DataView(3) [Uint8Array(2) [0, 0]]

//# a type parameter inside a value is written by its constraint
interface Cell<T> { value: T; more?: T[] }
function f<T extends string | number>(xs: T[], m: Map<string, T>, c: Cell<T>, o: T | undefined): void { console.log(xs, m, c, [o]); }
f<number>([1, 2], new Map([["a", 1]]), { value: 3 }, undefined);
f<string>(["a"], new Map([["a", "b"]]), { value: "c", more: ["d"] }, "e");
function g<T extends string>(xs: (T | number)[]): void { console.log(xs); console.log(...xs); }
g<string>(["a", 1]);
class Box<T extends string> { constructor(readonly v: T[]) {} show(): void { console.log(this.v, { v: this.v }); } }
new Box(["a"]).show();
//= [1, 2] Map(1) { "a" => 1 } { value: 3 } [undefined]
//= ["a"] Map(1) { "a" => "b" } { value: "c", more: ["d"] } ["e"]
//= ["a", 1]
//= a 1
//= ["a"] { v: ["a"] }

//# a value whose contents say nothing is written as what it is, also inside another
class A { n = 1; }
console.log([new A()], { a: new A(), run() { return 1; } });
console.log({ f: (): number => 1, k: A }, new Map([["f", (): number => 1]]));
console.log([Promise.resolve(1)], [new WeakMap<object, number>()]);
//= [A { n: 1 }] { a: A { n: 1 }, run: [Function] }
//= { f: [Function], k: [class A] } Map(1) { "f" => [Function] }
//= [[Promise]] [[WeakMap]]

//# A private toString method does not prevent an object from being logged inside a container
class Hidden { private toString(): string { return "h"; } }
console.log([new Hidden()]);
console.log({ h: new Hidden() });
//= [h]
//= { h: h }

//# the result of a function that returns nothing is written as undefined inside a value too
function nothing(): void {}
console.log([nothing()], { a: nothing(), b: 1 }, nothing());
//= [undefined] { a: undefined, b: 1 } undefined

//# level 4 own methods and function properties both print on object literals
interface Cell<T> { set: (v: T) => void; get(): T; next: Promise<T> | null; first?: T }
function cell<T>(init: T): Cell<T> { let c = init; return { set: v => { c = v; }, get: () => c, next: null, first: init }; }
const b = cell(3); const u: unknown = b; console.log(b, u);
const rows = [{ foo: 0, m() { return 7; } }, { bar: 1 }]; const w: unknown = rows; console.log(rows, w);
//= { set: [Function], get: [Function], next: null, first: 3 } { set: [Function], get: [Function], next: null, first: 3 }
//= [{ foo: 0, m: [Function] }, { bar: 1 }] [{ foo: 0, m: [Function] }, { bar: 1 }]

//# a union with a kind of value writes the member that is there
const f = (b: boolean) => b ? new WeakMap<object, number>() : 1; console.log(f(true), f(false), [f(true)]);
//= [WeakMap] 1 [[WeakMap]]

//# a value that is known only as an iterable is not read for its text
const it: Iterable<number> = [1, 2]; console.log(it, [it]);
let n = 0; for (const x of it) n += x; console.log(n);
//= [1, 2] [[1, 2]]
//= 3

//# a value of a type parameter without a constraint is written as the value that is there
class Dog { name = "rex"; }
class Named { toString(): string { return "named"; } }
class Holder<T> { constructor(public t: T, public list: T[]) {} show(): void { console.log(this.t, this.list, this); } }
function show<T>(x: T): void { console.log(x, [x]); }
function wrap<T>(x: T): { v: T; n: number } { return { v: x, n: 1 }; }
show(1); show("s"); show(10n); show(null); show(undefined);
show(new Dog()); show(new Named()); show([1, 2]); show({ a: 1, b: { c: ["x"] } });
show(new Set([1])); show(new Map([[1, "a"]])); show((): number => 1); show(Dog); show(Promise.resolve(1));
show(new Error("bad")); show(new Uint8Array(1)); show("ab".match(/a/));
show(wrap(1)); show(wrap(new Dog()));
new Holder("a", ["b"]).show();
//= 1 [1]
//= s ["s"]
//= 10n [10n]
//= null [null]
//= undefined [undefined]
//= Dog { name: "rex" } [Dog { name: "rex" }]
//= named [named]
//= [1, 2] [[1, 2]]
//= { a: 1, b: { c: ["x"] } } [{ a: 1, b: { c: ["x"] } }]
//= Set(1) { 1 } [Set(1) { 1 }]
//= Map(1) { 1 => "a" } [Map(1) { 1 => "a" }]
//= [Function] [[Function]]
//= [class Dog] [[class Dog]]
//= [Promise] [[Promise]]
//= Error: bad [Error: bad]
//= Uint8Array(1) [0] [Uint8Array(1) [0]]
//= ["a"] [["a"]]
//= { v: 1, n: 1 } [{ v: 1, n: 1 }]
//= { v: Dog { name: "rex" }, n: 1 } [{ v: Dog { name: "rex" }, n: 1 }]
//= a ["b"] Holder { t: "a", list: ["b"] }

//# a symbol, a generator and what its next() gives
const s = Symbol("d"); const bare = Symbol();
function* gen(): Generator<number> { yield 1; }
async function* later(): AsyncGenerator<number> { yield 1; }
const g = gen();
console.log(s, [s], bare, g, later(), new Map([[1, 2]]).keys());
console.log(g.next(), g.next());
//= Symbol(d) [Symbol(d)] Symbol() [Iterator] [AsyncIterator] [Iterator]
//= { value: 1, done: false } { value: undefined, done: true }

//# an instance of another project's class, and one of this project that another prints
import { Cat, show, type Pet } from "Lib/lib.ts";
class Dog extends Cat { bark = true; }
const pet: Pet = new Cat("tom");
console.log(new Cat("tom"), [new Dog("rex")], pet);
show(new Dog("rex")); show({ a: 1 }); show([new Cat("tom")]);
//@ Lib/lib.ts
export interface Pet { name: string }
export class Cat implements Pet { #lives = 9; constructor(public name: string) {} left(): number { return this.#lives; } }
export function show<T>(x: T): void { console.log(x); }
//= Cat { name: "tom" } [Dog { name: "rex", bark: true }] Cat { name: "tom" }
//= Dog { name: "rex", bark: true }
//= { a: 1 }
//= [Cat { name: "tom" }]

//# a WeakMap, a WeakSet, a function, a class and a promise are written as what they are
class Dog { name = "rex"; }
abstract class Shape {}
function named(): void {}
console.log(new WeakMap<object, number>(), new WeakSet<object>());
console.log(() => 1, named, class {}, Dog, Shape);
console.log(Promise.resolve(1));
//= [WeakMap] [WeakSet]
//= [Function] [Function] [class] [class Dog] [class Shape]
//= [Promise]

//# the result of a match is written as the array of its texts, and a date as its ISO text
const m = "xab".match(/a(b)(z)?/);
console.log(m, "x".match(/a/), [m]);
console.log(new Date(0), [new Date(5)]);
function tag(pieces: TemplateStringsArray, ...values: number[]): void { console.log(pieces, values); }
tag`a${1}b`;
//= ["ab", "b", undefined] null [["ab", "b", undefined]]
//= 1970-01-01T00:00:00.000Z [1970-01-01T00:00:00.005Z]
//= ["a", "b"] [1]

//# alone an unknown value is written by the contents of what it holds
const us: unknown[] = [[1, ["a"]], { a: 1, b: [null] }, new Set(["x"]), (): number => 1, Promise.resolve(1)];
for (const u of us) console.log(u);
const d: Record<string, number> = { a: 1 };
const held: unknown = d;
console.log(held);
//= [1, ["a"]]
//= { a: 1, b: [null] }
//= Set(1) { "x" }
//= [Function]
//= [Promise]
//= { a: 1 }

//# an unknown value that is a dictionary or a Map with string keys, where the program has both
const d: Record<string, number> = { a: 1 };
const m = new Map([["a", 1]]);
const u: unknown = d["a"] === m.get("a") ? m : d;
console.log(u);
const both: unknown[] = [d, m]; console.log(both);
//= Map(1) { "a" => 1 }
//= [{ a: 1 }, Map(1) { "a" => 1 }]

//# A spread of objects with a private toString method reaches the console
class Hidden { private toString(): string { return "h"; } show(): string { return this.toString(); } }
const xs = [new Hidden()];
console.log(...xs);
//= h

//# closing the gaps, console prints each value of a spread
const xs: string[] = ["x", "y"];
const none: string[] = [];
const mixed: (number | string | undefined)[] = [1, "b", undefined];
const pair: [string, number] = ["t", 2];
const big: bigint[] = [3n];
const live: number[] = [1];
function add(): string { live.push(2); return "add"; }
function* two(): Generator<number> { yield 1; yield 2; }
function show<T extends string | number>(ts: readonly T[]): void { console.log(...ts, "end"); }
console.log(...xs);
console.log(...none, "z", ...none);
console.log("a", ...mixed, ...pair, ...big);
console.log(...none);
console.log(...live, add(), ...live);
console.log(...new Set([true, false]), ...two(), ..."hi");
show([1.5]); show(["s"]);
function both<T extends string | number>(ts: [T, T]): void { console.log(...ts); }
both([7, 8]);
//= x y
//= z
//= a 1 b undefined t 2 3n
//=
//= 1 add 1 2
//= true false 1 2 h i
//= 1.5 end
//= s end
//= 7 8

//# closing the gaps, console prints percent signs literally
function label(): string { return "%d items"; }
console.log(label(), 3);
//= %d items 3

//# level 3 library and values, object values uses the checked value type
function snapshot<T>(d: Record<string, T>): T[] { return Object.values(d); }
const words: Record<string, string> = { first: "one" };
const rows: Record<string, number[]> = { first: [2, 3] };
console.log(snapshot(words)[0].toUpperCase(), snapshot(rows)[0].join(","));
function local(Object: { values(x: number): number }): number { return Object.values(4); }
console.log(local({ values: (x: number) => x + 1 }));
//= ONE 2,3
//= 5

//# Each argument is evaluated once, left to right.
let n = 0;
console.log(++n, ++n, ++n);
//= 1 2 3

//# joined to the others with one space between arguments.
console.log("a", "b", "", "c");
//= a b  c

//# Call the remaining library functions where named or wrap the call in an arrow.
const log = (text: string): void => console.log(text);
log("a");
console.log("b");
//= a
//= b

//# host names, the library does not declare process
console.log(process.argv);
//! TS2304

//# shared memory, the library does not declare it
const b = new SharedArrayBuffer(8);
Atomics.load(new Int32Array(1), 0);
//! Using shared memory or atomic operations is not in Caldril at level 4. Use ArrayBuffer and ordinary typed array operations. Copy or transfer data to the other isolate.
//! Using shared memory or atomic operations is not in Caldril at level 4. Use ArrayBuffer and ordinary typed array operations. Copy or transfer data to the other isolate.

//# console.warn leaves standard output alone
console.warn("a");
console.log("after");
//= after

//# console, an unknown value that holds an object
const held: unknown = { a: 1 };
console.log(held);
//= { a: 1 }

//# level 3 Object.fromEntries of a type parameter over a pair
function f<E extends [string, number]>(xs: E[]): void { const m = Object.fromEntries(xs); console.log(m["a"]); }
f([["a", 1]]);
//= 1

//# the library's conversions at a narrower type, by a shorthand property
const { log } = console;
const o: { String: (x: number) => string; Number: (x: string) => number; log: (x: string) => void } = { String, Number, log };
o.log(o.String(3) + o.Number("4"));
//= 34

//# a library value beside an adapted function of the program
function text(x: number, prefix = "n"): string { return prefix + x; }
const both: ((x: number) => string)[] = [String, text];
console.log(both.map(f => f(4)).join(), both[0] === String, both[1] === text);
//= 4,n4 true true

//# level 2 Refused for declaring getters or setters in object literals — functions of the library in an object with accessors, a dictionary and an evolving let
const m = Math;
const { max } = m;
const tools = { factor: 2, get root() { return m.sqrt(this.factor * 8); }, set root(x: number) { this.factor = m.abs(x); } };
tools.root = -8;
const by: Record<string, (x: number) => number> = { abs: m.abs, floor: m.floor };
let best;
best = max(tools.root, by["abs"]!(-3));
console.log(best, Object.keys(by).map(k => by[k]!(-1.5)).join());
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# alone library, conversions through an overloaded function and a timer in generic code
function later(x: number, f: (x: number) => string): void;
function later(x: string, f: (x: string) => string): void;
function later<T>(x: T, f: (x: T) => string): void;
function later<T>(x: T, f: (x: T) => string): void { const { log } = console; setTimeout((y: T) => log(f(y)), 0, x); }
later(1, String);
later("a", x => x + "!");
later(true, String);
//= 1
//= a!
//= true

//# every argument is evaluated before the first is written
const l = [1]; console.log(l, l.push(2));
const o = { n: 1 }; console.log(o, o.n = 2, o, ++o.n);
const d: Record<string, number> = { a: 1 }; console.log(d, d["b"] = 2);
const m = new Map([["k", 1]]); console.log(m, m.set("j", 2).size, [m]);
class Count { made = 0; get next(): number { return ++this.made; } toString(): string { return "count " + this.made; } }
const c = new Count(); console.log(c, c.next, `${c}`, c.next); console.error(c, c.next);
let x = 1; console.log(x, x = 2, x);
//= [1, 2] 2
//= { n: 3 } 2 { n: 3 } 3
//= { a: 1, b: 2 } 2
//= Map(2) { "k" => 1, "j" => 2 } 2 [Map(2) { "k" => 1, "j" => 2 }]
//= count 2 1 count 1 2
//= 1 2 2

//# level 3 A single object argument is evaluated once, including a call inside a literal or a spread
let count = 0;
function make() { return { n: ++count }; }
console.log(make());
console.log({ item: make() });
console.log({ ...make() });
console.error(make());
function empty() { const { n, ...rest } = make(); return rest; }
console.log(empty());
console.log(count);
//= { n: 1 }
//= { item: { n: 2 } }
//= { n: 3 }
//= {}
//= 5

//# a toString() that changes something runs after every argument is evaluated
let n = 0; class Loud { toString(): string { n++; return "loud " + n; } }
console.log(new Loud(), n, new Loud(), n);
function nothing(): void { n = 10; }
console.log(new Loud(), nothing(), n);
//= loud 1 0 loud 2 0
//= loud 11 undefined 10

//# level 3 a spread is read when its turn comes, and its values are written after the last argument
const row = [[1], [2]]; const names = ["a", "b"];
const add = (): string => { row[0].push(5); row.push([9]); names.push("c"); return "added"; };
console.log(...row, ...names, add(), ...names, row.length);
const pair: [number[], number] = [[1], 2]; console.log(...pair, pair[0].push(3), ...[]);
//= [1, 5] [2] a b added a b c 3
//= [1, 3] 2 2

//# an argument that awaits comes before every text
const l = [1]; const later = async (): Promise<number> => { await Promise.resolve(1); return l.push(2); };
console.log(l, await later(), ...l);
//= [1, 2] 2 1 2

//# object literals of different members in the call itself
console.log([{ a: 1 }, { b: "t" }], [{ a: 1, b: 2 }, { b: "t" }, { c: [true] }]);
const xs = [{ a: 1 }, { b: "t" }]; console.log(xs);
const o: { a: number; s?: undefined } = { a: 1 }; console.log(o, { q: undefined, z: null });
//= [{ a: 1 }, { b: "t" }] [{ a: 1, b: 2 }, { b: "t" }, { c: [true] }]
//= [{ a: 1 }, { b: "t" }]
//= { a: 1 } { q: undefined, z: null }

//# console.log as a value without a written type writes what a direct call writes
const o = { log: console.log }; o.log([1]); o.log({ a: 1 }, "x", new Map([["k", 1]]));
const f = (g = console.log): void => { g("x", { a: 1 }); }; f();
class D { n = 1; } const w = console.log; w(new D(), [new D()]);
//= [1]
//= { a: 1 } x Map(1) { "k" => 1 }
//= x { a: 1 }
//= D { n: 1 } [D { n: 1 }]

//# two instantiations of one interface share a storage, and each prints what it holds
interface F<T> { v: T; next?: F<T>; n: number }
const xs: (F<number> | F<string> | F<number[]>)[] = [{ v: 1, n: 0 }, { v: "a", n: 1, next: { v: "b", n: 2 } }, { v: [1], n: 3 }]; console.log(xs);
const one: F<number> | F<string> = xs.length > 2 ? { v: "z", n: 9 } : { v: 1, n: 8 }; console.log(one);
const r = await Promise.allSettled([Promise.resolve(1), Promise.resolve("s"), Promise.reject(new Error("e"))]); console.log(r);
//= [{ v: 1, n: 0 }, { v: "a", n: 1, next: { v: "b", n: 2 } }, { v: [1], n: 3 }]
//= { v: "z", n: 9 }
//= [{ status: "fulfilled", value: 1 }, { status: "fulfilled", value: "s" }, { status: "rejected", reason: Error: e }]

//# level 2 Refused for defining a class inside a function — a class held as unknown prints as the class
class E { constructor(readonly v: number) {} }
class O { constructor(a: number); constructor(a: string); constructor(readonly a: number | string) {} }
const make = () => class L { n = 1; };
const u: unknown = E; const l: unknown[] = [E, make(), () => 1]; const c: new (a: number) => O = O; const o: unknown = c;
const show = <T>(x: T) => { console.log(x); };
console.log(u, E, l, new Map<string, unknown>([["e", E]]), o); show(E);
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# two literals print by themselves when a library makes instantiations with the same members
import { wrap } from "Lib/lib.ts"; wrap(1); wrap("a");
const u = [{ v: 1 }, { v: "x" }]; for (const w of u) console.log(w); console.log(u, wrap(2), wrap("b"));
//@ Lib/lib.ts
export interface Box<T> { v: T }
export const wrap = <T>(v: T): Box<T> => ({ v });
//= { v: 1 }
//= { v: "x" }
//= [{ v: 1 }, { v: "x" }] { v: 2 } { v: "b" }

//# two literals print by themselves beside instantiations with the same members
interface Box<T> { v: T }
const bn: Box<number> = { v: 5 }, bs: Box<string> = { v: "b" }; console.log(bn, bs);
const u = [{ v: 1 }, { v: "x" }]; for (const w of u) console.log(w, [w]);
const x: Box<number> | { v: string } = u.length > 1 ? { v: "q" } : { v: 2 }; console.log(x);
type D = { k: "a"; v: number } | { k: "b"; v: string }; interface KB<T> { k: string; v: T }
const kk: KB<number>[] = [{ k: "z", v: 1 }]; const ds: D[] = [{ k: "a", v: 1 }, { k: "b", v: "s" }]; for (const d of ds) console.log(d, kk);
//= { v: 5 } { v: "b" }
//= { v: 1 } [{ v: 1 }]
//= { v: "x" } [{ v: "x" }]
//= { v: "q" }
//= { k: "a", v: 1 } [{ k: "z", v: 1 }]
//= { k: "b", v: "s" } [{ k: "z", v: 1 }]

//# Date.UTC adds 1900 to years 0 through 99
for (const year of [-1, 0, 50, 99, 100]) {
  try { console.log(new Date(Date.UTC(year, 0)).toISOString()); } catch (error) { console.log(year, error instanceof RangeError); }
}
//= -000001-01-01T00:00:00.000Z
//= 1900-01-01T00:00:00.000Z
//= 1950-01-01T00:00:00.000Z
//= 1999-01-01T00:00:00.000Z
//= 0100-01-01T00:00:00.000Z

//# level 2 Refused for defining a class inside a function — a class held as unknown, by a type parameter or in an array prints as the class
class D { d = 1; } const u: unknown = D; console.log(u, D);
const g = <T>(x: T): void => { console.log(x, [x]); }; g(D); g(() => 1);
const l: unknown[] = [D, class { n = 1; }, class E {}]; console.log(l, { D });
abstract class Q { abstract q(): void; } const q: unknown = Q; console.log(q);
function f(k: number): void { class L { m = k; } const v: unknown = L; console.log(v, L); } f(1);
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# a library prints what the program gives it as unknown
import { show, own, mine } from "Lib/lib.ts";
const sy = Symbol("s");
class D { d = 1; }
show(new Map([[1, 1]])); show(new Set(["a"])); const r: Record<string, number> = { a: 1 }; show(r);
show(new Map([["k", { n: 1 }]])); show(new Map([[new D(), [new Set([1n])]]])); show(own); show(D); const both: unknown[] = [D, r]; show(both);
show(new Map()); show(new Set<number>()); show(new WeakMap<object, number>()); show(new WeakSet<object>());
show(new Date(0)); show(new Uint8Array([1, 2])); show(/a/g); show(/(b)/.exec("abc")); show(new Error("e")); show(sy);
function* n() { yield 1; } show(n()); show(n().next()); show(null); show(undefined); mine();
//@ Lib/lib.ts
export const own = new Map([["t", 1]]);
export const show = (x: unknown): void => console.log(x);
export const mine = (): void => { const d: Record<string, number> = { z: 1 }; show(d); };
//= Map(1) { 1 => 1 }
//= Set(1) { "a" }
//= { a: 1 }
//= Map(1) { "k" => { n: 1 } }
//= Map(1) { D { d: 1 } => [Set(1) { 1n }] }
//= Map(1) { "t" => 1 }
//= [class D]
//= [[class D], { a: 1 }]
//= Map(0) {}
//= Set(0) {}
//= [WeakMap]
//= [WeakSet]
//= 1970-01-01T00:00:00.000Z
//= Uint8Array(2) [1, 2]
//= /a/g
//= ["b", "b"]
//= Error: e
//= Symbol(s)
//= [Iterator]
//= { value: 1, done: false }
//= null
//= undefined
//= { z: 1 }

//# level 2 Refused for deleting a property with `delete` — a dictionary and a Map with text keys side by side, however each is made
const p = (x: unknown): void => console.log(x);
const m = new Map([["a", 1], ["b", 2]]); const d: Record<string, number> = { a: 1 };
p(m); p(d); p(new Map(m)); p(new Map(Object.entries(d))); 
p(Object.fromEntries(m)); p(Object.fromEntries([["q", 1]])); p(Object.fromEntries(m.entries())); p(new Map(m.entries()));
const j: unknown = JSON.parse('{"x":{"y":[1]}}'); p(j); p(/(?<w>a)/.exec("a")!.groups); m.delete("a"); m.set("c", 5); p(m); m.clear(); p(m);
let e: Record<string, number> = {}; e["k"] = 1; delete e["k"]; p(e); const deep: unknown[] = [d, [d]]; const all: unknown[] = [m, d, deep]; p(all);
//! Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.

//# what generic code makes and holds as unknown prints as what it is
function mk<K, V>(k: K, v: V): unknown { return new Map([[k, v]]); } console.log(mk("a", 1), mk(1, "a"), mk([1], { a: 1 }));
function rec<V>(v: V): unknown { const r: Record<string, V> = { a: v }; return r; } console.log(rec(1), rec("x"));
class C { private p = 1; m = new Map([["k", 1]]); d: Record<string, number> = { z: 2 }; } const c: unknown = new C(); console.log(c);
//= Map(1) { "a" => 1 } Map(1) { 1 => "a" } Map(1) { [1] => { a: 1 } }
//= { a: 1 } { a: "x" }
//= C { m: Map(1) { "k" => 1 }, d: { z: 2 } }

//# an instance of the program's own error class says which members it has
class M extends Error { code(): number { return 1; } } class N extends M { z = 1; }
const os: object[] = [new M("m"), new N("n")];
for (const o of os) console.log("code" in o, "z" in o, "message" in o, o);
//= true false true Error: m
//= true true true Error: n

//# alone a Map as unknown prints the same whatever dictionaries the program holds
const m: unknown = new Map([["a", 1]]); console.log(m, [m], { m });
//= Map(1) { "a" => 1 } [Map(1) { "a" => 1 }] { m: Map(1) { "a" => 1 } }

//# alone a Map and a dictionary as unknown print right beside others with the same storage
const d: Record<string, number> = { z: 1 }; const o = JSON.parse('{"q":1}') as unknown; const n = new Map<string, unknown>([["w", d]]);
const m: unknown = new Map([["a", 1]]); const us: unknown[] = [m, d, o, n]; for (const u of us) console.log(u);
//= Map(1) { "a" => 1 }
//= { z: 1 }
//= { q: 1 }
//= Map(1) { "w" => { z: 1 } }

//# a function of `Math`, a conversion and a function of `console` are each one value at one type
type Two = (a: number, b: number) => number;
const m: Two = Math.max, n: Two = Math.max, low: Two = Math.min;
const s: (x: number) => string = String, t: (x: number) => string = String;
const p: (x: string) => void = console.log, q: (x: string) => void = console.log;
p(s(m(1, 2)) + t(n(3, 4)) + low(5, 6));
console.log(m === n, m === low, s === t, p === q);
//= 245
//= true false true true

//# level 3 an object without members that an unknown holds is written as `{}`
const u: unknown = {}; const { a, ...rest } = { a: 1 }; const left: unknown = rest;
console.log(u, [u], { a: u }, left, a);
//= {} [{}] { a: {} } {} 1

//# `encodeURIComponent`, `encodeURI` and what reads their texts back
const t = "a b&c=é/€😀~*'()!.-_%?#"; const c = encodeURIComponent(t), w = encodeURI(t);
console.log(c); console.log(w); console.log(decodeURIComponent(c) === t, decodeURI(w) === t, decodeURI("%2F%20%c3%a9%3B"), decodeURIComponent("%2F+%41"));
console.log(encodeURIComponent(12.5), encodeURIComponent(true), ["a b", "ü"].map(encodeURIComponent).join(), ["%20", "x"].map(decodeURIComponent).length);
for (const bad of ["%", "%4", "%zz", "%ff", "%c3", "%c3a", "%80", "%ed%a0%80", "%f5%80%80%80", "a%e2%82"]) {
  try { console.log(decodeURIComponent(bad)); } catch (e) { console.log(e instanceof URIError, e instanceof TypeError, e instanceof Error && `${e.name}: ${e.message}`); }
}
class Bad extends URIError {} try { throw new Bad("q"); } catch (e) { console.log(e instanceof URIError, String(e)); }
//= a%20b%26c%3D%C3%A9%2F%E2%82%AC%F0%9F%98%80~*'()!.-_%25%3F%23
//= a%20b&c=%C3%A9/%E2%82%AC%F0%9F%98%80~*'()!.-_%25?#
//= true true %2F é%3B /+A
//= 12.5 true a%20b,%C3%BC 2
//= true false URIError: URI malformed
//= true false URIError: URI malformed
//= true false URIError: URI malformed
//= true false URIError: URI malformed
//= true false URIError: URI malformed
//= true false URIError: URI malformed
//= true false URIError: URI malformed
//= true false URIError: URI malformed
//= true false URIError: URI malformed
//= true false URIError: URI malformed
//= true URIError: q

//# `Object.is` of values of any type, in generic code and as a function value
type Eq<T> = (a: T, b: T) => boolean;
function changed<T>(a: T, b: T, equal: Eq<T> = Object.is): boolean { return !equal(a, b); }
const o = { a: 1 };
console.log(changed(1, 1), changed("a", "b"), changed(NaN, NaN), changed(o, o), changed(o, { a: 1 }), changed<number>(0, -0), changed<string | null>(null, null));
console.log(Object.is(o, o), Object.is("a", "a"), Object.is(null, undefined));
const f: Eq<string> = Object.is; console.log(f("q", "q"));
//= false true false false true true false
//= true true false
//= true

//# `Object.is` of bigints, objects, functions, enums and absent values
console.log(Object.is(1n, 1n), Object.is(1n, 2n));
const xs = [1], u: unknown = 1n; console.log(Object.is(xs, xs), Object.is(u, 1n), Object.is(1, "1"), Object.is(undefined, undefined), Object.is(true, true));
enum E { A, B } class C {} const c = new C(); const g = () => 1; console.log(Object.is(E.A, E.B), Object.is(c, c), Object.is(g, g), Object.is(E.A, 0));
console.log([1, 2].filter((x) => Object.is(x, 2)).join(), Object.is(xs as readonly number[], xs));
//= true false
//= true true false true true
//= false true true true
//= 2 true

//# console.log writes a list of one of several types with the elements that it has
const f = (y: { a: number }[] | null[]): void => console.log(y);
f([{ a: 1 }]); f([null]);
const g = (y: { a: number }[] | { b: string }[] | undefined[]): void => console.log(y, { l: y });
g([{ b: "x" }]); g([{ a: 1 }]); g([undefined]); g([]);
type T = { k: "a"; n: number }[] | { k: "b"; s: string }[];
const h = (t: T): void => console.log(t);
h([{ k: "b", s: "q" }]); h([{ k: "a", n: 1 }]);
const m = (y: number[] | { a: number }[] | string[] | string[][] | null): void => console.log(y);
m([1]); m([{ a: 1 }]); m(["x"]); m([["y"]]); m(null);
const x = [{ a: 1 }], w = [null]; const y = [1].length > 0 ? x : w; console.log(y, [x, w]);
//= [{ a: 1 }]
//= [null]
//= [{ b: "x" }] { l: [{ b: "x" }] }
//= [{ a: 1 }] { l: [{ a: 1 }] }
//= [undefined] { l: [undefined] }
//= [] { l: [] }
//= [{ k: "b", s: "q" }]
//= [{ k: "a", n: 1 }]
//= [1]
//= [{ a: 1 }]
//= ["x"]
//= [["y"]]
//= null
//= [{ a: 1 }] [[{ a: 1 }], [null]]

//# level 3 Object.assign into a new object is a spread
interface Opt { a: number; b?: string; readonly c?: boolean }
const base: Opt = { a: 1, b: "x" };
const m = Object.assign({}, base, { a: 5 }, { a: 6, c: true }); console.log(m.a, m.b, m.c, base.a);
function make(over: Partial<Opt>): Opt { return Object.assign({ a: 0 }, base, over); } console.log(make({}).a, make({ a: 9 }).a, make({ b: "z" }).b);
function gen<T extends { id: number }>(x: T): T { return Object.assign({}, x, { id: 4 }); } console.log(gen({ id: 1, n: "a" }).n, gen({ id: 1, n: "a" }).id);
type U = { k: "a"; x: number } | { k: "b"; y: string }; const copy = (v: U): U => Object.assign({}, v); const c = copy({ k: "b", y: "q" }); console.log(c.k === "b" ? c.y : c.x);
//= 6 x true 1
//= 1 9 z
//= a 4
//= q

//# Object.assign into a named object writes the members of a literal, all of them evaluated first
const k = { a: 1, b: 2 }; Object.assign(k, { a: k.b, b: k.a }); console.log(k.a, k.b, Object.assign(k, { a: 7 }) === k, k.a);
class P { x = 0; y = 0; constructor() { Object.assign(this, { x: 3, y: 4 }); } set(x: number): this { return Object.assign(this, { x }); } }
const p = new P(); console.log(p.x + p.y, p.set(10).x);
class Acc { private v = 1; get value() { return this.v; } set value(n: number) { this.v = n * 2; } } const acc = new Acc(); Object.assign(acc, { value: 4 }); console.log(acc.value);
//= 2 1 true 7
//= 7 10
//= 8

//# Object.assign writes only a member that the object declares, writable and of its type
const o = { a: 1 }; Object.assign(o, { b: 2 });
const r: { readonly a: number } = { a: 1 }; Object.assign(r, { a: 2 });
//! Adding a field the target type does not declare is not in Caldril at level 4. Spread the values into a new object or declare the member on the target.
//! Treating a readonly member as writable is not in Caldril at level 4. Make a writable copy first.

//# An effectful Object.assign argument runs before copying the first source
const b = { a: 1 }; const load = () => { b.a = 2; return { c: 1 }; };
const o = Object.assign({}, b, load()); console.log(o);
//= { a: 2, c: 1 }

//# level 3 an error type and Array called without new construct
function f(n: number): number { if (n > 1) throw RangeError("big " + n); return n; }
try { f(2); } catch (e) { console.log(e instanceof RangeError, (e as Error).message); }
console.log(Error("x", { cause: 3 }).cause, Array(3).fill(0).length, Array<string>(2).fill("q").join());
//= true big 2
//= 3 3 q,q

//# a class of the program is not called without new
class My extends Error {} const e = My("m");
//! TS2348

//# alone Assigning an array to an iterator interface with a length member needs a conversion
// spec: CMP-HIL-006(6)
interface Items { length: number; [Symbol.iterator](): Iterator<number>; }
const xs: Items = [1, 2];
for (const x of xs) console.log(x);
//! = Caldril cannot yet compile converting between these source and destination types. Use the same explicit element type at both sites. A loop can convert items into a new array if a copy is intended.

//# an own interface with only an iterator takes arrays, Sets, literals and classes
interface Words { [Symbol.iterator](): Iterator<string>; }
function show(w: Words): string { const out: string[] = []; for (const x of w) out.push(x.toUpperCase()); return out.join(); }
console.log(show(["a", "b"]), show(new Set(["c"])), show({ *[Symbol.iterator]() { yield "q"; } }));
const w: Words = ["k"]; console.log([...w].length, Array.from(w).join());
class Bag { constructor(private xs: string[]) {} [Symbol.iterator](): Iterator<string> { return this.xs[Symbol.iterator](); } }
class Bag2 { *[Symbol.iterator](): Generator<string> { yield "g1"; yield "g2"; } }
console.log(show(new Bag(["m", "n"])), show(new Bag2()));
//= A,B C Q
//= 1 k
//= M,N G1,G2

//# an own interface with an iterator takes generators, keys() and an Iterable<T>
interface Lines { [Symbol.iterator](): Iterator<string>; }
function count(lines: Lines): number { let total = 0; for (const line of lines) total += line.length; return total; }
function* g(): Generator<string> { yield "ab"; yield "c"; }
const m = new Map([["k", 1], ["long", 2]]);
console.log(count(g()), count(m.keys()), count(["x"].values()));
const as: Iterable<string> = ["1", "2"]; const l: Lines = as; console.log(count(l), count(as)); const back: Iterable<string> = l; console.log([...back].join());
//= 3 5 1
//= 2 2
//= 1,2

//# a generic own interface with an iterator
interface Col<T> { [Symbol.iterator](): Iterator<T>; }
function last<T>(c: Col<T>): T | undefined { let r: T | undefined; for (const x of c) r = x; return r; }
console.log(last([1, 2]), last(new Set(["z"])), last<number>({ *[Symbol.iterator]() { yield 5; } }));
type Rows = { [Symbol.iterator](): Iterator<number[]> }; const rows: Rows = [[1], [2, 3]]; for (const r of rows) console.log(r.length);
//= 2 z 5
//= 1
//= 2

//# an interface that only extends Iterable<string>
interface Names extends Iterable<string> {} const n: Names = ["a", "b"]; for (const x of n) console.log(x);
function show(w: Names): number { return [...w].length; } console.log(show(["q"]), show(new Set(["a", "b"])));
//= a
//= b
//= 1 2

//# arrays and Sets stored in a Record and an array of an own iterable interface
interface Lines { [Symbol.iterator](): Iterator<string>; }
const all: Record<string, Lines> = { a: ["x"], b: new Set(["y", "z"]) }; for (const k of Object.keys(all)) console.log(k, [...all[k]!].join());
const list: Lines[] = [["p"], new Set(["r"])]; console.log(list.map(x => [...x].join()).join("/"));
const f: (l: Lines) => number = l => [...l].length; console.log(f(["1", "2"]));
//= a x
//= b y,z
//= p/r
//= 2

//# a string as an own iterable interface
interface Lines { [Symbol.iterator](): Iterator<string>; }
const s: Lines = "xyz"; console.log([...s].join());
//= x,y,z

//# encodeURIComponent and decodeURIComponent, also as function values, and what is not UTF-8 throws
for (const t of ["a b", "é/%", "", "日本😀!~*'()", "-_.azAZ09[]"]) { const e = encodeURIComponent(t); console.log(e, decodeURIComponent(e) === t); }
console.log(["a b", "c&d"].map(encodeURIComponent).join("&"));
for (const bad of ["%", "%4", "%zz", "%80", "%C3", "%C3%28", "%E0%80%80", "%ED%A0%80", "%F5%80%80%80", "x%41%c3%a9y"])
  try { console.log(decodeURIComponent(bad)); } catch (e) { console.log(String(e), e instanceof Error); }
//= a%20b true
//= %C3%A9%2F%25 true
//=  true
//= %E6%97%A5%E6%9C%AC%F0%9F%98%80!~*'() true
//= -_.azAZ09%5B%5D true
//= a%20b&c%26d
//= URIError: URI malformed true
//= URIError: URI malformed true
//= URIError: URI malformed true
//= URIError: URI malformed true
//= URIError: URI malformed true
//= URIError: URI malformed true
//= URIError: URI malformed true
//= URIError: URI malformed true
//= URIError: URI malformed true
//= xAéy
//# A union of weak map types keeps identity when passed to a function
// spec: CMP-HIL-008(1)
function f(w: WeakMap<object, number> | WeakMap<object, string>) { return w === w; }
console.log(f(new WeakMap<object, number>()), f(new WeakMap<object, string>()));
//= true true

//# The same mapped class stores a record and a dictionary
// spec: CMP-HIL-008(1), CMP-HIL-009(6)
const mark = Symbol();
type Columns<E> = { [P in keyof E]: E[P][] };
class Table<E extends Record<string, unknown>> {
  fields: Columns<E>;
  constructor(fields: Columns<E>) { this.fields = fields; }
}

const a = new Table<{ x: number; [mark]: string }>({ x: [3], [mark]: ["hello"] });
const b = new Table<Record<string, number>>({ key: [4] });
a.fields.x.push(5);
b.fields.k = [6];
console.log(a.fields.x.join(), a.fields[mark].at(0)?.length, b.fields.key?.join(), b.fields.k?.join());
//= 3,5 5 4 6
