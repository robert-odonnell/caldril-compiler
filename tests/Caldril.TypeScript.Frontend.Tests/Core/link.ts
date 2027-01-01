//# level 3 a library's generic function with a rest parameter, given to the methods of an array
import { count, see, seen, down } from "Lib/lib.ts";
[1, 2].forEach(see);
console.log([1, 2].map(count).join(), [1, 2].filter(count).join(), [1, 2, 3].reduce(count, 0), [1, 3, 2].sort(down).join(), seen());
//@ Lib/lib.ts
let total = 0;
export function count<T>(...r: T[]): number { return r.length; }
export function see<T>(...r: T[]): void { total += r.length; }
export function seen(): number { return total; }
export function down<T>(...r: T[]): number { return (r[1] as unknown as number) - (r[0] as unknown as number) + r.length - 2; }
//= 3,3 1,2 4 3,2,1 6

//# a library's class with further optional parameters, and its object with a property that selects its type
import { type Logger, type Label, Plain, Word, use, show } from "Lib/lib.ts";
class Loud implements Logger { log(text: string, times = 2): string { return text.repeat(times); } }
const own: Logger = { log: (text: string, level?: number) => text + (level ?? "-") };
console.log(use(new Loud()), use(own), use(new Plain()), show({ v: new Word("w") }), show({ v: 3 }));
class Held { v: Word | number = new Word("h"); }
const wide: { readonly v: Label | number } = new Held();
console.log(show(wide));
//@ Lib/lib.ts
export interface Logger { log(text: string): string }
export interface Label { readonly label: string | number }
export class Word implements Label { constructor(readonly label: string) {} }
export class Plain implements Logger { log(text: string, level = 1, ...rest: string[]): string { return text + level + rest.length; } }
export function use(logger: Logger): string { return logger.log("t"); }
export function show(x: { readonly v: Label | number }): string { return typeof x.v === "number" ? `${x.v}` : `${x.v.label}`; }
//= tt t- t10 w 3
//= h

//# an object of a class of this project, with a readonly property of two values, given to a library
import { type U, type HasCode, show, text } from "Lib/lib.ts";
class C { constructor(readonly kind: "a" | "b", readonly n: number) {} }
class Failure extends Error { code = 3; }
const u: U = new C("b", 2);
console.log(show(new C("a", 1)), show(u), text(new Failure("m")), text({ code: 1 }));
//@ Lib/lib.ts
export type U = { readonly kind: "a"; readonly n: number } | { readonly kind: "b"; readonly n: number };
export interface HasCode { readonly code: number }
export function show(u: U): string { return u.kind === "a" ? `A${u.n}` : `B${u.n}`; }
export function text(x: HasCode): string { return x instanceof Error ? x.message + x.code : `${x.code}`; }
//= A1 B2 m3 1

//# A readonly discriminant and payload cross the module boundary.
import { C } from "Lib/lib.ts";
type U = { readonly kind: "a"; readonly n: number } | { readonly kind: "b"; readonly n: number };
const u: U = new C("a", 1); console.log(u.kind, u.n);
//@ Lib/lib.ts
export class C { constructor(readonly kind: "a" | "b", readonly n: number) {} }
//= a 1

//# an object literal of the values of a library's object, given to a library's union
import { C, type U, show } from "Lib/lib.ts";
function of(c: C): U { return { kind: c.kind, n: c.n }; }
console.log(show(of(new C("a", 1))), show(of(new C("b", 2))), show({ kind: new C("b", 3).kind, n: 3 }));
//@ Lib/lib.ts
export class C { constructor(readonly kind: "a" | "b", readonly n: number) {} }
export type U = { kind: "a"; n: number } | { kind: "b"; n: number };
export function show(u: U): string { return u.kind === "a" ? `A${u.n}` : `B${u.n}`; }
//= A1 B2 B3

//# level 3 moved value, a function reaches an imported overload
import { O } from "Lib/lib.ts";
const o = new O();
console.log(o.f([1, 2]), o.f(null, () => 5), o.h(x => x + 1), o.h(x => x + 1, 5));
console.log(o.on("a", i => { console.log(i.id, i.tag); }), o.on("b", i => { console.log(i.id); }, 4));
console.log(o.m(i => i ?? { id: 5 }).id, o.m(null, 6).id, o.m(i => ({ id: i === null ? 8 : 0 }), 6).id);
//@ Lib/lib.ts
export interface It { id: number; tag?: string }
export class O {
    f(x: number[]): string; f(x: null, y: () => number): number;
    f(x: number[] | null, y?: () => number): string | number { return x === null ? y!() : "s" + x.length; }
    h(x: (n: number) => number): number; h(x: (n: number) => number, y: number): number;
    h(x: (n: number) => number, y = 2): number { return x(y); }
    on(k: "a", cb: (i: It) => void): string; on(k: "b", cb: (i: It) => void, more: number): string;
    on(k: "a" | "b", cb: (i: It) => void, more = 0): string { cb({ id: more }); return k; }
    m(cb: (i: It | null) => It): It; m(cb: ((i: It | null) => It) | null, n: number): It;
    m(cb: ((i: It | null) => It) | null, n = 1): It { return cb === null ? { id: n } : cb(null); }
}
//= s2 5 3 6
//= 0 undefined
//= 4
//= a b
//= 5 6 8

//# moved value, a function that returns only null is called
interface Finder { find(name: string): string | null; count(): number | null }
class Never implements Finder { find(name: string): null { return null; } count(): null { return null; } }
const f: Finder = new Never(), none = (): null => null, g: () => number | null = none, h: () => string | number | null = none, u: () => unknown = none;
console.log(f.find("a"), f.count(), g() === null, h() === null, u() === null);
//= null null true true true

//# level 3 moved value, a type parameter tested against both absent values is non nullable
function either<T>(x: T): NonNullable<T> { if (x === null || x === undefined) throw new Error("absent"); return x; }
function both<T>(x: T): NonNullable<T> { if (x !== undefined && x !== null) return x; throw new Error("absent"); }
function held<T>(x: T): T & {} { if (x === null) throw new Error("null"); if (x === undefined) throw new Error("undefined"); const y: NonNullable<T> = x; return y; }
console.log(either<number | null>(3) + 1, either("a"), both<string | undefined>("b"), held<boolean | null>(true));
try { either(null); } catch (e) { console.log((e as Error).message); }
//= 4 a b true
//= absent

//# moved value, a union of imported errors reads the fields of error
import { Missing, Denied } from "Lib/lib.ts";
const show = (e: Missing | Denied): string => e.name + " " + e.message;
const either = (e: Missing | TypeError | null): string => e?.message ?? "none";
console.log(show(new Missing("m")), show(new Denied()), either(new TypeError("t")), either(new Missing("n")), either(null));
//@ Lib/lib.ts
export class Missing extends Error { code = 1; }
export class Denied extends RangeError { code = 2; constructor() { super("denied"); } }
//= Error m RangeError denied t n none

//# level 3 moved value, an absent constant is stored where a place may be absent
class C { }
const n: null = null, u: undefined = undefined;
function f(): null { return null; }
const a: (string | null)[] = [n, "x"];
a.push(n); a.push(f()); a.unshift(n); a[2] = n;
const b: (C | undefined)[] = [u];
b.push(u); b.fill(u);
const m = new Map<string | null, C | null | undefined>([[n, u]]);
m.set(n, n); m.set("k", u);
const s = new Set<string | null | undefined>([n]);
s.add(n); s.add(u);
function count(...xs: (string | null)[]): number { return xs.filter(x => x === null).length; }
const d: Record<string, string | null> = { a: n };
d["b"] = n;
const g: (((x: number) => number) | null)[] = [n], o: ({ a: number } | null)[] = [n], l: (number[] | null)[] = [n];
g.push(n); o.push(n); l.push(n);
console.log(a.length, a.every(x => x === null), b.length, b[1] === undefined, m.get(null) === null, m.get("k") === undefined, m.size);
const ns: null[] = [n, n];
console.log(s.size, count(n, "a", n, ...a), count(...ns), d["b"] === null, g[1] === null, o[1] === null, l[1] === null);
//= 5 true 2 true true true 2
//= 2 7 2 true true true true

//# moved value, an array test of a primitive is false
enum E { A = "a" }
const d: string | string[] = "x";
console.log(Array.isArray(d) ? d.length : "text");
function f(v: E | number | E[]): number { if (Array.isArray(v)) return v.length; if (Array.isArray(v)) { const w = v; return w.length; } return -1; }
function g(v: boolean): number { if (Array.isArray(v)) { return v.length; } return 0; }
console.log(f(E.A), f([E.A]), f(3), g(true));
//= text
//= -1 1 -1 0

//# level 3 moved value, an imported non nullable is the value
import { present, widen, Box, Full } from "Lib/lib.ts";
enum E { A, B }
console.log(present<number | null>(3) + 1, present<boolean | undefined>(true), present<string | null>("s"), present<E | null>(E.B), present<number | string | null>(4), present(5));
console.log(widen<number | null>(3), new Box<number | null>(6).get() + 1, new Box(1).as<number | undefined>(7) + 1, new Full<number | null>(8).get());
//@ Lib/lib.ts
export function present<T>(x: T): NonNullable<T> { if (x === null || x === undefined) throw new Error("absent"); return x; }
export function widen<T>(x: NonNullable<T>): T { return x; }
export class Box<T> { constructor(private v: T) { } get(): NonNullable<T> { return this.v!; } as<U>(u: U): NonNullable<U> { return u!; } }
export class Full<T> { #v: T; constructor(v: NonNullable<T>) { this.#v = v; } get(): T { return this.#v; } }
//= 4 true s 1 4 5
//= 3 7 8 8

//# moved value, an imported overload takes arrays tuples and functions
import { H } from "Lib/lib.ts";
const h = new H(), xs: (number | null)[] = [1, null];
console.log(h.a(xs, 4) === xs, h.a(xs).length, xs[1], xs.at(2));
console.log(h.t([1, "a"]), h.t([1, "a"], [2, "b"]));
console.log(h.f(x => x, 1)({ i: 6 })?.i, h.f(x => x)({ i: 6 }) === null);
//@ Lib/lib.ts
export interface I { i: number }
export class H {
    a(x: (number | null)[]): (number | null)[]; a(x: (number | null)[], n: number): (number | null)[];
    a(x: (number | null)[], n = 0): (number | null)[] { x.push(n); return x; }
    t(x: [number, string]): string; t(x: [number, string], y: [number, string]): string;
    t(x: [number, string], y?: [number, string]): string { return x[1] + x[0] + (y === undefined ? "-" : y[1] + y[0]); }
    f(x: (x: I) => I | null): (x: I) => I | null; f(x: (x: I) => I | null, n: number): (x: I) => I | null;
    f(x: (x: I) => I | null, n = 0): (x: I) => I | null { return n > 0 ? x : () => null; }
}
//= true 4 null 4
//= a1- a1b2
//= 6 true

//# alone moved value, equality in generic code is the values own
enum E { A, B }
class C { }
const c = new C();
class Held<T> { constructor(private readonly value: T) { } is(other: T): boolean { return this.value === other; } }
function chosen<T>(a: T, b: T): boolean { switch (a) { case b: return true; default: return false; } }
function all<T>(a: T, b: T): string {
    return [a === b, !(a !== b), chosen(a, b), new Held(a).is(b), ((x: T) => x === b)(a)].map(x => x ? "=" : "!").join("");
}
console.log(0, all<number>(1, 1), all<number>(1, 2));
console.log(1, all<number | null>(1, 1), all<number | null>(1, null));
console.log(2, all<number | undefined>(0, -0), all<number | undefined>(0, undefined));
console.log(3, all<number | string>(1, 1), all<number | string>(1, "1"));
console.log(4, all<number | string>("a", "a"), all<number | string>("a", "b"));
console.log(5, all<boolean | null>(true, true), all<boolean | null>(true, false));
console.log(6, all<bigint | undefined>(5n, BigInt("5")), all<bigint | undefined>(5n, 6n));
console.log(7, all<E | undefined>(E.B, E.B), all<E | undefined>(E.B, E.A));
console.log(8, all<unknown>(1, 1), all<unknown>(1, true));
console.log(9, all<unknown>(null, null), all<unknown>(null, undefined));
console.log(10, all<C | number>(c, c), all<C | number>(c, new C()));
console.log(11, all<C | null>(c, c), all<C | null>(c, null));
function same<T>(a: T): boolean { return a === a; }
console.log(same<number | null>(NaN), same(NaN), same<number | null>(null));
//= 0 ===== !!!!!
//= 1 ===== !!!!!
//= 2 ===== !!!!!
//= 3 ===== !!!!!
//= 4 ===== !!!!!
//= 5 ===== !!!!!
//= 6 ===== !!!!!
//= 7 ===== !!!!!
//= 8 ===== !!!!!
//= 9 ===== !!!!!
//= 10 ===== !!!!!
//= 11 ===== !!!!!
//= false false true

//# level 3 alone moved value, the named repairs run
type U = { kind: "a"; value: Map<string, number> } | { kind: "b"; value: string[] };
function f(x: U): number { return x.kind === "a" ? x.value.size : x.value.length; }
class B<K, V> { constructor(public k: K, public v: V) { } }
class Q { n!: number; }
const b: B<number, number | null> = new B<number, number | null>(3, null), q = new Q();
let v: number;
v = 2; q.n = 5;
console.log(f({ kind: "a", value: new Map([["x", 1]]) }), f({ kind: "b", value: [] }), b.v, q.n, v);
//= 1 0 null 5 2

//# project export refusal, both ways to meet an interface work
import { type Options, show } from "Classes/held.ts";
import { Held } from "Classes/held.ts";
const h = new Held();
console.log(show({ x: h.x, label: h.label, text: (width) => h.text(width) }));
//@ Classes/held.ts
export interface Options { x?: number; readonly label: string; text(width: number): string }
export function show(o: Options): string { return `${"x" in o} ${o.label} ${o.text(2)}`; }
export class Held { x?: number; readonly label: string = "h"; text(width: number): string { return `${width}`; } }
//= true h 2

//# project export refusal, both ways to meet an interface work
import { type Options, show } from "Interfaces/options.ts";
import { Held } from "Classes/held.ts";
const h = new Held();
const o: Options = h; const u: Options | undefined = o; const all: Options[] = [h]; all.push(h);
console.log(show(h), show(h as Options), u === o, all[1] === o);
//@ Interfaces/options.ts
export interface Options { x?: number; readonly label: string; text(width: number): string }
export function show(o: Options): string { return `${"x" in o} ${o.label} ${o.text(2)}`; }
//@ Classes/held.ts
import { type Options } from "Interfaces/options.ts";
export class Held implements Options { x?: number; readonly label: string = "h"; text(width: number): string { return `${width}`; } }
//= true h 2 true h 2 true true

//# project export, a generic class is instantiated across projects
import { Box, boxed } from "Boxes/box.ts";
const numbers = new Box<number>(1);
numbers.set(numbers.get() + 41);
const words = new Box<string>("old");
console.log(numbers.get() + " " + words.swap("new") + " " + words.get());
const made: Box<number> = boxed(7);
console.log(made.get() * 2);
function unbox(box: Box<string>): string { return box.get(); }
console.log(unbox(words));
//@ Boxes/box.ts
export class Box<T> {
    private item: T;
    constructor(item: T) { this.item = item; }
    get(): T { return this.item; }
    set(item: T): void { this.item = item; }
    swap(item: T): T { const old = this.item; this.item = item; return old; }
}
export function boxed(value: number): Box<number> { return new Box<number>(value); }
//= 42 old new
//= 14
//= new

//# level 3 project export, a librarys derived instance is an instance of its generic base
import { type Base, Der, Pair, Opt, read, first, present } from "Bases/lib.ts";
function up<U>(d: Der<U>): Base<U> { return d; }
const list: Base<number>[] = [new Der<number>(3)];
console.log(read(new Der<number>(2)), list[0].v, up(new Der<string>("s")).get());
console.log(first(new Pair<string, number>("p", [4])), first(null), present(new Opt(undefined)));
//@ Bases/lib.ts
export class Base<T> { constructor(readonly v: T) {} get(): T { return this.v; } }
export class Der<T> extends Base<T> {}
export class Pair<A, B> extends Der<B[]> { constructor(readonly a: A, b: B[]) { super(b); } }
export class Opt extends Base<number | undefined> {}
export function read(b: Base<number>): number { return b.get(); }
export function first(b: Base<number[]> | null): number { return b === null ? 0 : b.get()[0]; }
export function present(b: Base<number | undefined>): boolean { return b.get() !== undefined; }
//= 2 3 s
//= 4 0 false

//# project export, a program catches a library error with its original fields and dispatch
import { Fault, fail, send } from "Lib/errors.ts";
try { fail(); } catch (e) {
    if (e instanceof Error) {
        const view: Error = e;
        console.log(view.name + "/" + view.message + "/" + view.toString());
        view.message = "changed";
    }
    if (e instanceof Fault) console.log(e.code + "/" + e.message);
}
class AppFault extends Fault {
    override toString(): string { return super.toString() + "/app"; }
}
const original = new AppFault("again", { cause: 42 });
console.log(original.cause === 42);
try { send(original); } catch (e) {
    if (e instanceof AppFault) console.log((e === original) + "/" + e.toString());
}
//@ Lib/errors.ts
export class Fault extends RangeError {
    code = 42;
    override toString(): string { return super.toString() + "!"; }
}
export function fail(): void { throw new Fault("bad"); }
export function send(error: Error): void { throw error; }
//= RangeError/bad/RangeError: bad!
//= 42/changed
//= true
//= true/RangeError: again!/app

//# project export, a program extends an imported abstract class
import { Base, show } from "Core/base.ts";
class Child extends Base {
    extra = 2;
    constructor(x: number) { super(x + 1); }
    override describe(): string { return super.describe() + "!"; }
    total(): number { return this.value + this.extra; }
}
console.log(show(new Child(4)));
//@ Core/base.ts
export abstract class Base {
    value: number;
    constructor(x: number) { this.value = x; }
    describe(): string { return "base"; }
    abstract total(): number;
}
export function show(b: Base): string { return b.describe() + ":" + b.total(); }
//= base!:7

//# project export, a program extends an imported generic class
import { Box, read } from "Boxes/box.ts";
class Label extends Box<string> {
    suffix = "!";
    override get(): string { return super.get() + this.suffix; }
}
class Child<T> extends Box<T> {
    override get(): T { return super.get(); }
}
const child = new Child("open");
console.log(read(child) + " " + child.item);
const label = new Label("tag");
console.log(label.item + " " + read(label));
function isBox(value: unknown): boolean { return value instanceof Box; }
console.log(isBox(child) + "/" + isBox(label) + "/" + isBox("box"));
//@ Boxes/box.ts
export class Box<T> {
    item: T;
    constructor(item: T) { this.item = item; }
    get(): T { return this.item; }
}
export function read(box: Box<string>): string { return box.get(); }
//= open open
//= tag tag!
//= true/true/false

//# project export, a program iterates and mutates a library map and set
import { keys, table, contains, Store, lookup } from "Lib/tables.ts";
const m = table();
for (const [k, v] of m) console.log(k + "=" + v);
keys.delete(0); keys.add(5);
for (const k of keys) console.log(k);
console.log(contains(5));
const store = new Store();
store.values.set(3, "three");
console.log(store.values.get(3));
const counts = new Map<string, number>();
counts.set("key", 9);
console.log(lookup(counts, "key"));
//@ Lib/tables.ts
export const keys: Set<number> = new Set<number>([0 / 0, -0, 3]);
export function table(): Map<number, string> {
    const m = new Map<number, string>();
    m.set(0 / 0, "nan"); m.set(-0, "zero"); m.set(0 / 0, "updated");
    return m;
}
export function contains(k: number): boolean { return keys.has(k); }
export class Store {
    values: Map<number, string> = table();
}
export function lookup<K extends string>(m: Map<K, number>, k: K): number {
    return m.get(k) ?? 0;
}
//= NaN=updated
//= 0=zero
//= NaN
//= 3
//= 5
//= true
//= three
//= 9

//# project export, a subclass of an imported base converts to the base
import { Numbers, show, showAll, tableOf } from "Parts/numbers.ts";
class Machine extends Numbers { k = 2; override name(): string { return "machine"; } }
const m = new Machine(1);
const xs: Numbers[] = [m, tableOf(() => new Machine(3))];
console.log(`${show(m)} ${showAll([m])} ${showAll(xs)} ${xs[1].n} ${m.hold(m)}`);
//@ Parts/numbers.ts
export abstract class Numbers {
    private readonly held: Numbers[] = [];
    constructor(readonly n?: number) {}
    name(): string { return "numbers"; }
    hold(x: Numbers): string { this.held.push(x); return x.name(); }
}
export function show(n: Numbers): string { return n.name(); }
export function showAll(ns: readonly Numbers[]): string { return ns.map(x => x.name()).join(","); }
export function tableOf<T extends Numbers>(make: () => T): T { return make(); }
//= machine machine machine,machine 3 machine

//# project export, an imported base keeps its ancestors fields and virtual slots
import { Branch, show } from "Tree/tree.ts";
class Leaf extends Branch {
    override amount = 5;
    override title(): string { return super.title() + "/" + this.step; }
}
console.log(show(new Leaf()));
//@ Tree/tree.ts
export abstract class Root {
    abstract amount: number;
    title(): string { return "root"; }
}
export abstract class Branch extends Root {
    step = 2;
    override title(): string { return super.title() + "/branch"; }
}
export function show(r: Root): string { return r.title() + "=" + r.amount; }
//= root/branch/2=5

//# project export, an imported base keeps its interface accessors and overridden methods
import { Base, update } from "Views/view.ts";
class Child extends Base { override text(): string { return "child"; } }
const child = new Child();
console.log(update(child) + "/" + child.value);
//@ Views/view.ts
export interface View { value: number; text(): string; }
export class Base implements View { value = 7; text(): string { return "base"; } }
export function update(v: View): string { v.value += 2; return v.text(); }
//= child/9

//# alone project export, an imported constructor cannot read an uninitialized subclass field through an override
import { Base } from "Tree/tree.ts";
class Leaf extends Base {
    value = 7;
    read(): number { return this.value; }
}
new Leaf();
//@ Tree/tree.ts
export abstract class Base {
    constructor() { this.read(); }
    abstract read(): number;
}
//^ trap NullDeref: main.ts:4:29: FirstValue of value

//# project export, an interface is a shape both projects share
import { type Shape, describe, unit, larger } from "Shapes/shape.ts";
class Circle implements Shape {
    readonly name: string = "circle";
    readonly radius: number;
    constructor(radius: number) { this.radius = radius; }
    area(): number { return 3 * this.radius * this.radius; }
}
const mine: Shape = new Circle(2);
console.log(describe(mine));
const theirs = unit();
console.log(theirs.name + " " + theirs.area());
console.log(larger(theirs, mine).name + " " + describe(larger(mine, unit())));
console.log(describe(new Circle(1)));
//@ Shapes/shape.ts
export interface Shape { readonly name: string; area(): number; }
export class Square implements Shape {
    readonly name: string = "square";
    side: number;
    constructor(side: number) { this.side = side; }
    area(): number { return this.side * this.side; }
}
export function unit(): Shape { return new Square(1); }
export function describe(shape: Shape): string { return shape.name + "=" + shape.area(); }
export function larger(a: Shape, b: Shape): Shape { return a.area() >= b.area() ? a : b; }
//= circle=12
//= square 1
//= circle circle=12
//= circle=3

//# project export, another projects class is viewed as a shape it implements
import { type Shape, Square, Cube, total } from "Shapes/shape.ts";
class Circle implements Shape { area(): number { return 3; } }
const square = new Square(3);
const shape: Shape = square;
const cube: Shape = new Cube(1);
console.log(shape.area() + " " + cube.area() + " " + total([square, new Cube(2), new Circle()]) + " " + (shape === square));
//@ Shapes/shape.ts
export interface Shape { area(): number; }
export class Square implements Shape {
    side: number;
    constructor(side: number) { this.side = side; }
    area(): number { return this.side * this.side; }
}
export class Cube extends Square {
    override area(): number { return 6 * this.side * this.side; }
}
export function total(shapes: Shape[]): number { let sum = 0; for (const shape of shapes) sum = sum + shape.area(); return sum; }
//= 9 6 36 true

//# project export, conversion values share identity across projects
import { same, Word } from "Conversions/values.ts";
console.log(same(Number, String, Boolean));
function edit(w: Word, k: "x" | "y") { w[k]++; return w[k]; }
console.log(edit(new Word(), "y"));
console.log([new Word()].map(String).join());
//@ Conversions/values.ts
export class Word { x = 3; y = 4; toString(): string { return "word"; } }
export function same(n: (x: string) => number, s: (x: string) => string, b: (x: string) => boolean): boolean {
    return n === Number && s === String && b === Boolean;
}
//= true
//= 5
//= word

//# project export, imported generic join uses its declared constraint
import { Labels, show } from "Labels/labels.ts";
class A { toString(): string { return "a"; } }
class B extends A { override toString(): string { return "b"; } }
console.log(show<A>([new B(), new A()]));
class Other { toString(): string { return "other"; } }
console.log(new Labels<Other>().line([new Other()]));
//@ Labels/labels.ts
export interface Label { toString(): string; }
export function show<T extends Label>(xs: T[]): string { return xs.join("|"); }
export class Labels<T extends Label> { line(xs: T[]): string { return xs.join("|"); } }
//= b|a
//= other

//# level 3 project export, imported overloads use the selected signature
import { label, size, sum } from "Labels/labels.ts";
const xs = [1, 2, 3];
console.log(label(2) + 1, label("ab").length, size(1, 2), size(...xs), sum([3, 4]));
//@ Labels/labels.ts
export function sum([x, y]: [number, number]): number { return x + y; }
export function label(x: string): string;
export function label(x: number): number;
export function label(x: number | string): number | string { return x; }
export function size(a: number, b: number): number;
export function size(...xs: number[]): number;
export function size(...xs: number[]): number { return xs.length; }
//= 3 2 2 3 7

//# alone project export, imported static fields read and write the declaring state
import { Part, change, items } from "Parts/part.ts";
console.log(Part.step, Part.total += change(), Part.total, Part.items === items());
//@ Parts/part.ts
export class Part<T> {
    static readonly step = 2;
    static total = Part.step;
    static readonly items: number[] = [1];
    protected static hidden = 4;
}
export function change(): number { Part.total = 20; return 3; }
export function items(): number[] { return Part.items; }
//= 2 5 5 true

//# project export, inherited library statics use the published receiver evidence
import { Sub, Part } from "Parts/part.ts";
class Client extends Part {}
Part.total = 3;
console.log(Sub.count, Sub.twice(), Client.total);
//@ Parts/part.ts
export class Part {
    static count = 2;
    static get total(): number { return Part.count; }
    static set total(n: number) { this.count = n; }
    static twice(): number { return Part.total * 2; }
    static own(): number { return this.count; }
}
export class Sub extends Part {}
//= 3 6 3

//# level 4 Reading the selected source in the derived view requires a bound
// spec: CMP-HIL-005(2,6), CMP-HIL-006(1)
import { Point, make, type Source } from "Geo/lib.ts";
const o: Pick<typeof Point, "origin" | "Unit"> = { origin: (): Point => { console.log("user"); return new Point(5); }, Unit: 7 };
console.log(Point.origin().x, o.origin().x, Point.Unit, o.Unit);
interface Maker extends Readonly<Pick<typeof Point, "origin">> { }
function through(maker: Maker): number { return maker.origin().x; }
console.log(make(1).x, through(o));
class First implements Source { readonly name = "first"; build(): number { return 17; } }
class Second implements Source { readonly name = "second"; build(): number { return 29; } }
const rows: readonly [string, readonly string[], Source][] = [["a", ["x"], new First()], ["b", ["y"], new Second()]];
for (const [id, names, source] of rows) console.log(id, names[0], source.name, source.build());
//@ Geo/lib.ts
export interface Source { readonly name: string; build(): number; }
export class Point {
    static readonly Unit: number = 1.5;
    constructor(readonly x: number) {}
    static origin(): Point { return new Point(0); }
}
export function make(x: number): Point { return new Point(x); }
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.

//# level 3 project export, library members through a value of a derived type are the values
// spec: CMP-HIL-005(2,6), CMP-HIL-006(1)
import { Point, make, type Source } from "Geo/lib.ts";
const o: Pick<typeof Point, "origin" | "Unit"> = { origin: (): Point => { console.log("user"); return new Point(5); }, Unit: 7 };
console.log(Point.origin().x, o.origin().x, Point.Unit, o.Unit);
interface Maker extends Readonly<Pick<typeof Point, "origin">> { }
function through(maker: Maker): number { return maker.origin().x; }
console.log(make(1).x, through(o));
class First implements Source { readonly name = "first"; build(): number { return 17; } }
class Second implements Source { readonly name = "second"; build(): number { return 29; } }
const rows: readonly [string, readonly string[], Source][] = [["a", ["x"], new First()], ["b", ["y"], new Second()]];
for (const [id, names, source] of rows) console.log(id, names[0], source.name, source.build());
//@ Geo/lib.ts
export interface Source { readonly name: string; build(): number; }
export class Point {
    static readonly Unit: number = 1.5;
    constructor(readonly x: number) {}
    static origin(): Point { return new Point(0); }
}
export function make(x: number): Point { return new Point(x); }
//= user
//= 0 5 1.5 7
//= user
//= 1 5
//= a x first 17
//= b y second 29

//# Call an explicit structural view of the factory and read the source name with at
// spec: CMP-HIL-005(2,6), CMP-HIL-006(1)
import { Point, make, type Source } from "Geo/lib.ts";
const o: { origin(): Point; Unit: number } = { origin: (): Point => { console.log("user"); return new Point(5); }, Unit: 7 };
console.log(Point.origin().x, o.origin().x, Point.Unit, o.Unit);
interface Maker { origin(): Point }
function through(maker: Maker): number { return maker.origin().x; }
console.log(make(1).x, through(o));
class First implements Source { readonly name = "first"; build(): number { return 17; } }
class Second implements Source { readonly name = "second"; build(): number { return 29; } }
const rows: readonly [string, readonly string[], Source][] = [["a", ["x"], new First()], ["b", ["y"], new Second()]];
for (const [id, names, source] of rows) console.log(id, names.at(0), source.name, source.build());
//@ Geo/lib.ts
export interface Source { readonly name: string; build(): number; }
export class Point {
    static readonly Unit: number = 1.5;
    constructor(readonly x: number) {}
    static origin(): Point { return new Point(0); }
}
export function make(x: number): Point { return new Point(x); }
//= user
//= 0 5 1.5 7
//= user
//= 1 5
//= a x first 17
//= b y second 29

//# project export, published conversions state type scripts types
import { choose, held, text } from "Conversions/values.ts";
class Word { toString(): string { return "word"; } }
console.log(text(new Word()), held.number("3"), choose()(null), text === String);
//@ Conversions/values.ts
export const text = String;
export const held = { number: Number };
export function choose() { return String; }
//= word 3 null true

//# level 3 static overload project, a program calls each overload
import { own, Pair, Point } from "Shapes/point.ts";
import * as shapes from "Shapes/point.ts";
class Near extends Point {}
const a = Point.of(1, 2), b = Point.of("3,4");
console.log(a.x, a.y, b.x + b.y, own());
const length: number = Point.size("abc"), text: string = Point.size(4), scaled: string = Point.size(4, 3);
console.log(length + 1, text, scaled, Pair.make(3).first, Pair.make(3, true).first);
Point.note("a");
Point.note(2);
console.log(shapes.Point.of("7,8").x, Near.of(9, 1).x);
//@ Shapes/point.ts
export class Point {
    constructor(readonly x: number, readonly y: number) {}
    static of(x: number, y: number): Point;
    static of(text: string): Point;
    static of(first: number | string, y?: number): Point {
        if (typeof first === "string") { const parts = first.split(","); return new Point(Number(parts[0]), Number(parts[1])); }
        return new Point(first, y!);
    }
    static size(value: string): number;
    static size(value: number, scale?: number): string;
    static size(value: string | number, scale = 2): number | string {
        return typeof value === "string" ? value.length : `n${value * scale}`;
    }
    static note(text: string): void;
    static note(count: number): void;
    static note(value: string | number): void { console.log("note", value); }
}
export class Pair<T> {
    constructor(readonly first: T) {}
    static make(value: number): Pair<number>;
    static make(value: number, twice: boolean): Pair<number>;
    static make(value: number, twice?: boolean): Pair<number> { return new Pair(twice === true ? value * 2 : value); }
}
export function own(): string { return `${Point.of("5,6").y} ${Point.size("ab")} ${Point.size(1)}`; }
//= 1 2 7 6 2 n2
//= 4 n8 n12 3 6
//= note a
//= note 2
//= 7 9

//# level 3 or an instance of another project's class into an object
import { Gear } from "Parts/a.ts";
const o = { ...new Gear(), a: 1 };
o.size += 2;
const { size, ...rest } = o, maybe: typeof o | null = rest.a === 1 ? o : null;
console.log(o.a, o.size, size, rest.a, maybe?.size, o["size"], `${"size" in o}`);
//@ Parts/a.ts
export class Gear { size = 1; }
//= 1 3 3 1 3 3 true

//# level 3 spreading an instance of another project's class into an object
import { G, P, Q, maybe, widened } from "Lib/lib.ts";
const p = new P();
const o: { a: number; b: number } = { b: 1, ...p };
p.a = 5;
const both = { ...p, ...new Q("q"), z: true };
console.log(o.a, o.b, both.a, both.name, both.z, both.inner.n, both.opt === undefined);
const g = { ...new G(7, ["x"]) };
console.log(g.value + 1, g.list.join());
const kept = new Q("k"), copy = { ...kept, name: "other" };
console.log(copy.inner === kept.inner, copy.name, kept.name);
function pick(on: boolean): string { const one = { a: 0, ...(on ? p : null) }, two = { a: 0, ...maybe(on) }; return `${one.a} ${two.a}`; }
console.log(pick(true), pick(false));
class R extends P { c = 3; }
const r = { ...new R() };
console.log(r.a, r.c);
//@ Lib/lib.ts
export class P { a = 1; }
export class Q { inner = { n: 1 }; opt?: number; constructor(public name: string, private hidden = 1) {} get twice(): string { return this.name + this.name; } static s = 1; }
export class G<T> { constructor(public value: T, readonly list: string[]) {} }
export function maybe(on: boolean): P | undefined { return on ? new P() : undefined; }
class Wide extends P { more = 2; }
export function widened(): P { return new Wide(); }
//= 1 1 5 q true 1 true
//= 8 x
//= true other k
//= 5 1 0 0
//= 1 3

//# level 3 a spread includes the subclass fields hidden by a library's declared result
import { widened } from "Lib/lib.ts";
const w = { ...widened() };
console.log(w.a, Object.keys(w).join());
//@ Lib/lib.ts
export class P { a = 1; }
class Wide extends P { more = 2; }
export function widened(): P { return new Wide(); }
//= 1 a,more

//# level 3 a spread of a library's instance beside other members, and of a field that is assigned late
import { Late, P } from "Lib/lib.ts";
const o: { a: number; b: number } = { ...new P(), b: 4 };
console.log(o.a, o.b);
function f(p: P): { a: number; b: number } { return { b: 1, ...p }; }
console.log(f(new P()).b);
console.log({ ...new Late() }.x);
//@ Lib/lib.ts
export class P { a = 1; }
export class Late { x!: number; constructor() { this.x = 3; } }
//= 1 4
//= 1
//= 3

//# a class spread cannot prove all its keys at level 4
import { P } from "Lib/lib.ts";
const o = { ...new P() };
//@ Lib/lib.ts
export class P { a = 1; m(): number { return 1; } }
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# another TypeScript project imports its files
import { twice } from "Units/length.ts";
console.log(twice(2) + 1);
//@ Units/length.ts
export function twice(n: number): number { return n * 2; }
//= 5

//# as it works within one project
import * as a from "./a.ts";
const all = a;
console.log(all.n);
//@ a.ts
export const n = 1;
//= 1

//# cross-library assertions cannot claim a narrower object type
import { First, Second, Box, type OtherBox } from "Parts/part.ts";
class Local { a = 4; }
function read(value: First | string): void { const result = value as Second; }
function fromImport(value: First | string): void { const result = value as Local; }
function toImport(value: Local | string): void { const result = value as Second; }
function otherBox(value: Box<number> | string): void { const result = value as OtherBox<number>; }
function otherArguments(value: Box<number> | string): void { const result = value as Box<string>; }
console.log(new First().a, new Second().a, new Box<number>().a);
//@ Parts/part.ts
export class First { a = 2; }
export class Second { a = 3; }
export class Box<T> { a = 3; }
export class OtherBox<T> { a = 3; }
//! Asserting a narrower object type is not in Caldril at level 4. Check the discriminant before using the narrower type.
//! Asserting a narrower object type is not in Caldril at level 4. Check the discriminant before using the narrower type.
//! Asserting a narrower object type is not in Caldril at level 4. Check the discriminant before using the narrower type.
//! Asserting a narrower object type is not in Caldril at level 4. Check the discriminant before using the narrower type.
//! Asserting a narrower object type is not in Caldril at level 4. Check the discriminant before using the narrower type.

//# level 3 project export, checked assertions use imported class ancestry
import { First } from "Parts/part.ts";
class Derived extends First { b = 5; }
function down(value: First | string): number { return (value as Derived).b; }
function up(value: Derived | string): number { return (value as First).a; }
console.log(down(new Derived()), up(new Derived()));
//@ Parts/part.ts
export class First { a = 2; }
export class Second { a = 3; }
export class Box<T> { a = 3; }
export class OtherBox<T> { a = 3; }
//= 5 2

//# `"Units/length.ts"` or `"Units/length"` is `length.ts`
import { metre } from "Units/length.ts";
import { metre as again } from "Units/length";
console.log(metre, again);
//@ Units/length.ts
export const metre = 1;
//= 1 1

//# import type, a library publishes its import types
import { area, type Named } from "Shapes/area.ts";
import { twice } from "Uses/use.ts";
const named: Named = { at: { x: 2, y: 3 }, rest: [] };
const p: import("Shapes/shapes.ts").Point = named.at;
console.log(area(p, new Map<string, import("Shapes/shapes.ts").Point>()), twice(p), named.rest.length);
//@ Shapes/area.ts
export interface Named { at: import("./shapes.ts").Point; rest: import("./shapes.ts").Box<import("./shapes.ts").Point>[] }
export function area(p: import("./shapes.ts").Point, all: Map<string, import("./shapes.ts").Point>): import("./shapes.ts").Metre { return p.x * p.y + all.size; }
//@ Shapes/shapes.ts
export interface Point { x: number; y: number }
export class Box<T> { constructor(readonly item: T) {} }
export type Metre = number;
export const origin = { x: 0, y: 0 };
//@ Uses/use.ts
export function twice(p: import("Shapes/shapes.ts").Point): number { return 2 * p.x; }
//= 6 4 0

//# alone project export, a constants value is read across projects
import { plain, fixedKey, typed, words, item, some } from "Parts/part.ts";
class Keys { [plain] = 1; [fixedKey] = 2; [typed] = 3; }
const keys = new Keys();
console.log(keys.a, keys.b, keys.c, some);
console.log(JSON.stringify(item));
console.log("ab cd".match(words)?.length ?? 0);
//@ Parts/part.ts
export const plain = "a";
export const fixedKey = "b" as const;
export const typed: "c" = "c";
export const copy = plain;
export const words = /[a-z]+/g, first = new RegExp("a", "i"), none = /b/;
const id = 7;
export const item: { name: string; "a * / */ b": number; id: number } = { id, name: "x", "a * / */ b": 1 };
export const some = item.id > 1 ? "x" : "y";
//= 1 2 3 x
//= {"id":7,"name":"x","a * / */ b":1}
//= 2

//# A library declares every top-level declaration its exports reach, including declarations named by an exported type.
import { make } from "Lib/a.ts";
const h = make();
console.log(h.n, h.more.d);
//@ Lib/a.ts
interface Hidden { n: number; more: Deeper; }
class Deeper { d = 2; }
export function make(): Hidden { return { n: 1, more: new Deeper() }; }
//= 1 2

//# level 3 infers omitted types for results, parameters, bindings, fields and accessors
import { result, parameter, binding, C } from "Lib/a.ts";
const c = new C();
const all: [number, number, number, number, number] = [result(1), parameter(), binding[0], c.field, c.accessor];
console.log(...all);
//@ Lib/a.ts
export function result(n: number) { return n + 1; }
export function parameter(n = 3) { return n; }
export const binding = [4];
export class C {
    field = 5;
    get accessor() { return 6; }
}
//= 2 3 4 5 6

//# a library's interface or type literal is the same shape as the importer's own use of it (one program-wide identity)
import { origin, sum } from "Lib/a.ts";
interface Mine { x: number; y: number; }
const mine: Mine = { x: 1, y: 1 }, theirs: Mine = origin();
console.log(theirs.x, sum(mine));
//@ Lib/a.ts
export interface Point { x: number; y: number; }
export function sum(p: Point): number { return p.x + p.y; }
export function origin(): Point { return { x: 1, y: 0 }; }
//= 1 2

//# its enums are their members' values
import { E, S } from "Lib/a.ts";
console.log(E.A, S.B);
//@ Lib/a.ts
export enum E { A = 1 }
export enum S { B = "b" }
//= 1 b

//# a member that a union with another project's class has beside the base it is held as
import { C } from "Lib/lib.ts";
class L extends C { l = 2; }
const f = (n: number): C | L => n > 0 ? new C() : new L();
console.log(f(1).b);
//@ Lib/lib.ts
export class C { b = 1; }
//= 1

//# a method that each class of a union declares, and their base in another project does not
import { type Length, Angle } from "Core/core.ts";
function show(q: Length | Angle): string { return q.label(); }
console.log(show(new Angle(1)));
//@ Core/core.ts
export class Quantity { constructor(readonly value: number) {} }
export class Length extends Quantity { label(): string { return "mm"; } }
export class Angle extends Quantity { secret(): string { return "secret"; } label(): string { return "turn"; } }
//= turn

//# a wider writable library parameter does not take a narrower array at level 4
import { count } from "Parts/parts.ts";
const widths: number[] = [40, 25];
console.log(count(widths));
//@ Parts/parts.ts
export class Dim { constructor(readonly value: number) {} }
export type Scalar = number | Dim;
export function count(terms: Scalar[]): number { return terms.length; }
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is 'number[]' and the destination is 'Scalar[]'. Expose a readonly view or copy the fields.

//# project export, a union of a number and another projects class crosses as the library holds it
import { Dim, type Scalar, toValue, sum, div, half, Part } from "Parts/parts.ts";
class Wide extends Dim {}
class Bracket extends Part {
    build(): Dim {
        const width = this.mm("width", 40);
        const depth = this.mm("depth", new Dim(25), "inner");
        const lip = this.mm("lip", new Wide(5));
        return this.fits(width) && this.fits(lip) ? sum(width, depth, lip, 2) : sum();
    }
}
function show(s: Scalar | undefined): string {
    if (s === undefined) return "none";
    if (typeof s === "number") return `n${s}`;
    return s instanceof Wide ? `wide${s.value}` : `dim${s.value}`;
}
const part = new Bracket();
const total = part.build();
const halves: Scalar[] = [half(8), half(total)];
const byName = new Map<string, Scalar>([["one", 1], ["total", total]]);
const kinds = new Set<Scalar>([1, total, 1, total]);
console.log(total.value, div(total, 4).value, div(6, new Dim(3)).value, total.plus(1).value);
console.log(`${show(part.last)} ${part.dims.map(d => show(d)).join(" ")} ${halves.map(h => show(h)).join(" ")} ${show(byName.get("total"))}`);
console.log(toValue(3), sum().value, sum(...halves).value, kinds.size, part.last === part.dims[2]);
//@ Parts/parts.ts
export class Dim {
    constructor(readonly value: number) {}
    plus(b: Scalar): Dim { return new Dim(this.value + toValue(b)); }
}
export type Scalar = number | Dim;
export function toValue(a: Scalar): number { return typeof a === "number" ? a : a.value; }
export function sum(...terms: Scalar[]): Dim { let total = 0; for (const term of terms) total += toValue(term); return new Dim(total); }
export function div(a: Scalar, b: Scalar): Dim { return new Dim(toValue(a) / toValue(b)); }
export function half(a: Scalar): Scalar { return typeof a === "number" ? a / 2 : new Dim(a.value / 2); }
export class Part {
    readonly dims: Scalar[] = [];
    last?: Scalar;
    protected mm(name: string, value: Scalar, note?: string): Dim {
        this.dims.push(value);
        this.last = value;
        return new Dim(toValue(value));
    }
    fits(value: Scalar): boolean { return toValue(value) <= 100; }
}
//= 72 18 2 73
//= wide5 n40 dim25 wide5 n4 dim36 dim72
//= 3 0 40 2 true

//# (`type Scalar = number | Dim`, with `Dim` a library class)
import { Dim, value } from "Lib/dim.ts";
type Mine = number | Dim;
const s: Mine = new Dim(7);
console.log(value(3), value(s));
//@ Lib/dim.ts
export class Dim { constructor(readonly mm: number) { } }
export type Scalar = number | Dim;
export function value(s: Scalar): number { return typeof s === "number" ? s : s.mm; }
//= 3 7

//# level 4 A linked first element read needs a bound inside the library
// spec: CMP-HIL-005(2,6), CMP-HIL-006(1)
import { bound, Box, count, Dim, first, Holder, inMap, inSet, make, maybe, value, type Scalar } from "Lib/dim.ts";
const holder = new Holder();
holder.field = new Dim(4);
const box: Box<Scalar> = new Box<Scalar>(new Dim(5));
const list: Scalar[] = [new Dim(7), 1];
console.log(value(make(3)), count(1, new Dim(2)), maybe(), value(holder.field), value(box.item), value(bound), value(first(list)),
    value(inMap(new Map<string, Scalar>([["a", new Dim(8)]]))), inSet(new Set<Scalar>([new Dim(9)])));
//@ Lib/dim.ts
export class Dim { constructor(readonly mm: number) { } }
export type Scalar = number | Dim;
export function value(s: Scalar): number { return typeof s === "number" ? s : s.mm; }
export function count(...all: Scalar[]): number { return all.length; }
export function maybe(s?: Scalar): number { return s === undefined ? 0 : value(s); }
export function make(n: number): Scalar { return new Dim(n); }
export class Holder { field: Scalar = 0; }
export const bound: Scalar = new Dim(6);
export function first(all: readonly Scalar[]): Scalar { return all[0]; }
export function inMap(m: ReadonlyMap<string, Scalar>): Scalar { return m.get("a") ?? 0; }
export function inSet(s: ReadonlySet<Scalar>): number { for (const x of s) return value(x); return 0; }
export class Box<T> { constructor(readonly item: T) { } }
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.

//# level 3 Parameters (rest and optional ones included), results, fields, bindings, locals, array elements, `Map` and `Set` values and generic arguments all …
// spec: CMP-HIL-005(2,6), CMP-HIL-006(1)
import { bound, Box, count, Dim, first, Holder, inMap, inSet, make, maybe, value, type Scalar } from "Lib/dim.ts";
const holder = new Holder();
holder.field = new Dim(4);
const box: Box<Scalar> = new Box<Scalar>(new Dim(5));
const list: Scalar[] = [new Dim(7), 1];
console.log(value(make(3)), count(1, new Dim(2)), maybe(), value(holder.field), value(box.item), value(bound), value(first(list)),
    value(inMap(new Map<string, Scalar>([["a", new Dim(8)]]))), inSet(new Set<Scalar>([new Dim(9)])));
//@ Lib/dim.ts
export class Dim { constructor(readonly mm: number) { } }
export type Scalar = number | Dim;
export function value(s: Scalar): number { return typeof s === "number" ? s : s.mm; }
export function count(...all: Scalar[]): number { return all.length; }
export function maybe(s?: Scalar): number { return s === undefined ? 0 : value(s); }
export function make(n: number): Scalar { return new Dim(n); }
export class Holder { field: Scalar = 0; }
export const bound: Scalar = new Dim(6);
export function first(all: readonly Scalar[]): Scalar { return all[0]; }
export function inMap(m: ReadonlyMap<string, Scalar>): Scalar { return m.get("a") ?? 0; }
export function inSet(s: ReadonlySet<Scalar>): number { for (const x of s) return value(x); return 0; }
export class Box<T> { constructor(readonly item: T) { } }
//= 3 2 0 4 5 6 7 8 9

//# Read a bounded scalar result and a field initialized by its library
// spec: CMP-HIL-005(2,6), CMP-HIL-006(1)
import { bound, Box, count, Dim, first, Holder, inMap, inSet, make, maybe, value, type Scalar } from "Lib/dim.ts";
const holder = new Holder();
const box: Box<Scalar> = new Box<Scalar>(new Dim(5));
const list: Scalar[] = [new Dim(7), 1];
console.log(value(make(3)), count(1, new Dim(2)), maybe(), value(holder.field), value(box.item), value(bound), value(first(list)),
    value(inMap(new Map<string, Scalar>([["a", new Dim(8)]]))), inSet(new Set<Scalar>([new Dim(9)])));
//@ Lib/dim.ts
export class Dim { constructor(readonly mm: number) { } }
export type Scalar = number | Dim;
export function value(s: Scalar): number { return typeof s === "number" ? s : s.mm; }
export function count(...all: Scalar[]): number { return all.length; }
export function maybe(s?: Scalar): number { return s === undefined ? 0 : value(s); }
export function make(n: number): Scalar { return new Dim(n); }
export class Holder { field: Scalar = new Dim(4); }
export const bound: Scalar = new Dim(6);
export function first(all: readonly Scalar[]): Scalar { return all.at(0) ?? 0; }
export function inMap(m: ReadonlyMap<string, Scalar>): Scalar { return m.get("a") ?? 0; }
export function inSet(s: ReadonlySet<Scalar>): number { for (const x of s) return value(x); return 0; }
export class Box<T> { constructor(readonly item: T) { } }
//= 3 2 0 4 5 6 7 8 9

//# a field of a union of two unrelated classes of another project
import { pick } from "Lib/a.ts";
console.log(pick().size);
//@ Lib/a.ts
export class A { size = 1; }
export class B { size = 2; }
export function pick(): A | B { return new B(); }
//= 2

//# level 3 a compound assignment through a union of a library's classes
import { A, B, pick, count } from "Lib/a.ts";
class L { n = 100; t = "l"; big = 1n; other = true; }
function bump(u: A | B | L): number { u.n += 2; u.n++; --u.n; u.t += "!"; u.big *= 3n; return u.n; }
const a = new A(), b = new B(), l = new L();
console.log(bump(a), bump(b), bump(l), a.n, b.n, l.n, a.t, b.t, l.t, a.big, b.big);
const old = pick(1).n++, next = ++pick(1).n, sum = (pick(1).n += 10);
console.log(old, next, sum, count());
const both = (u: A | B): string | undefined => { u.note ??= "first"; u.note += "?"; if (u.note !== undefined) u.note += "."; return u.note; };
console.log(both(a), both(b), both(b));
function order(u: A | B): number { u.n = 1; u.n += (u.n = 50, 5); return u.n; }
console.log(order(a), order(b));
function maybe(u: A | B | null): void { if (u) u.n -= 1; }
maybe(a); maybe(null); console.log(a.n);
//@ Lib/a.ts
export class A { n = 1; t = "a"; big = 1n; note?: string; }
export class B { pad = "x"; note?: string; n = 10; big = 2n; t: string = "b"; }
let calls = 0;
let held: (A | B)[] | null = null;
export function pick(i: number): A | B { calls++; held ??= [new A(), new B()]; return held[i]; }
export function count(): number { return calls; }
//= 3 12 102 3 12 102 a! b! l! 3n 6n
//= 10 12 22 3
//= first?. first?. first?.?.
//= 6 6
//= 5

//# a compound assignment through a union that one member's field does not hold
import { A, B } from "Lib/a.ts";
export function f(u: A | B): void { u.n += "x"; }
f(new A()); f(new B());
//@ Lib/a.ts
export class A { n: number = 1; }
export class B { n: number | string = "b"; }
//! union-write

//# a method with different parameters called through a union
import { A, B, C, type P, type Q } from "Lib/a.ts";
class L { m(x: number | null): string { return "L" + x; } one(): string { return "L"; } }
const n = (): number => { console.log("once"); return 7; };
const f = (u: A | B): string => u.m(n());
const g = (u: A | B | L): string => u.m(3);
const h = (u: A | B): string => u.one("x", 5) + u.one("y");
const k = (u: A | L): string => u.one("z", 1);
const s = (u: A | B): string => u.shape({ x: 1, y: 2 });
const p = { x: 3, y: 4 }, q = (u: A | B): string => u.shape(p);
for (const u of [new A(), new B()]) { console.log(f(u), g(u), h(u), s(u), q(u)); u.say("hi"); console.log(u.id({ x: 9 }) === null); }
console.log(g(new L()), k(new L()), k(new A()));
const same: P & Q = { x: 1, y: 2 };
console.log(new A().keep(same) === new B().keep(same));
const cb = (u: A | B): number => u.run(v => v + 1);
console.log(cb(new A()), cb(new B()));
//@ Lib/a.ts
export interface P { x: number; } export interface Q { y: number; }
export class A {
    m(x: number | string): string { return "A" + x; }
    one(x: string, y = 1): string { return x + y; }
    shape(p: P): string { return "A" + p.x; }
    say(x: string): void { console.log("A", x); }
    id(p: P | null): P | null { return null; }
    keep(p: P): object { return p; }
    run(f: (n: number) => number): number { return f(1); }
}
export class B {
    m(x: number | boolean, z?: string): string { return typeof x + (z ?? "none"); }
    one(x: string | number): string { return "B" + x; }
    shape(q: Q): string { return "B" + q.y; }
    say(x: string | number): void { console.log("B", x); }
    id(p: P): P | null { return null; }
    keep(q: Q): object { return q; }
    run(f: (n: number) => number, more = 1): number { return f(more + 1); }
}
export class C { }
//= once
//= A7 A3 x5y1 A1 A3
//= A hi
//= true
//= once
//= numbernone numbernone BxBy B2 B4
//= B hi
//= true
//= L3 L z1
//= true
//= 2 3

//# a union method is callable with a never argument
import { A, B } from "Lib/a.ts";
const f = (u: A | B, x: never): void => { u.m(x); };
console.log(new A().m(1), new B().m("b"), typeof f);
//@ Lib/a.ts
export class A { m(x: number): number { return x; } }
export class B { m(x: string): string { return x; } }
//= 1 b function

//# an increment of a getter through a union
import { A, B } from "Lib/a.ts";
const f = (u: A | B): number => { u.n++; return u.n; };
console.log(f(new A()), f(new B()));
//@ Lib/a.ts
export class A { get n(): number { return 1; } set n(x: number) { console.log("set", x); } }
export class B { n = 2; }
//= set 2
//= 1 3

//# a write of a readonly field through a union
import { A, B } from "Lib/a.ts";
const f = (u: A | B): void => { u.n += 1; };
f(new A()); f(new B());
//@ Lib/a.ts
export class A { readonly n: number = 1; }
export class B { n = 2; }
//! TS2540

//# so a value crosses as it is
import { keep } from "Lib/a.ts";
const p = { x: 1 };
const back = keep(p);
console.log(back === p, p.x);
//@ Lib/a.ts
export interface P { x: number; }
export let kept: P | undefined;
export function keep(p: P): P { kept = p; p.x = 2; return p; }
//= true 2

//# The importer's object literals and its classes that are assignable to the shape are viewed as it
import { read } from "Lib/a.ts";
class Mine { x = 2; more = 3; }
console.log(read({ x: 1 }), read(new Mine()));
//@ Lib/a.ts
export interface P { x: number; }
export function read(p: P): number { return p.x; }
//= 1 2

//# level 3 an exported function has generic overloads
import { f, first, get, tag, text, wrap } from "Lib/a.ts";
interface Item { n: number }
const item: Item = { n: 3 };
console.log(f(1), f("a", "b").join(), f(item) === item, f(item, { n: 4 }).map(i => i.n).join(), f([1, 2]).length, f([1], [2]).length);
const a: number | undefined = first([4, 5]), b: string = first([], "none"), c: number = first([6], 7);
console.log(a, b, c, first<string>([]) === undefined);
console.log(get("abc"), get(["x", "y"], 1), get([true, false], 0));
console.log(tag(1), tag("s"), tag(item, "k").key, tag(item, "k").value.n);
console.log(text(5), text("t", 2));
function through<U>(x: U, y: U): U[] { return [f(x), ...f(x, y)]; }
console.log(through(1, 2).join(), through(item, item).length, wrap(2)(), wrap("w", s => s + "!")());
//@ Lib/a.ts
export function f<T>(x: T): T;
export function f<T>(x: T, y: T): T[];
export function f<T>(x: T, y?: T): T | T[] { return y === undefined ? x : [x, y]; }
export function first<T>(xs: T[]): T | undefined;
export function first<T>(xs: T[], otherwise: T): T;
export function first<T>(xs: T[], otherwise?: T): T | undefined { return xs.length > 0 ? xs[0] : otherwise; }
export function get(x: string): string;
export function get<T>(xs: T[], at: number): T;
export function get<T>(x: string | T[], at?: number): string | T { return typeof x === "string" ? x + "?" : x[at ?? 0]; }
export interface Tagged<T, K> { value: T; key: K }
export function tag(x: number): string;
export function tag(x: string): string;
export function tag<T, K>(x: T, key: K): Tagged<T, K>;
export function tag<T, K>(x: T, key?: K): string | Tagged<T, K> { return key === undefined ? typeof x : { value: x, key }; }
export function text(x: number): string;
export function text(x: string, times: number): string;
export function text<T extends string | number>(x: T, times: number = 1): string { return `${x}`.repeat(times); }
export function wrap<T>(x: T): () => T;
export function wrap<T>(x: T, change: (x: T) => T): () => T;
export function wrap<T>(x: T, change?: (x: T) => T): () => T { return () => change === undefined ? x : change(x); }
//= 1 a,b true 3,4 2 2
//= 4 none 6 true
//= abc? y true
//= number string k 3
//= 5 tt
//= 1,1,2 3 2 w!

//# level 4 An overload promises a narrower callback than the implementation returns
// spec: CMP-HIL-004(4)
import { compose } from "Lib/a.ts";
console.log(compose((n: number) => n + 1, (n: number) => String(n))(2).length);
//@ Lib/a.ts
export function compose<A, B, C>(f: (x: A) => B, g: (x: B) => C): (x: A) => C;
export function compose<A, B, C>(f: (x: A) => B, g?: (x: B) => C): (x: A) => B | C {
    return x => g === undefined ? f(x) : g(f(x));
}
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.

//# level 3 exported generic overloads share one implementation
import { compose } from "Lib/a.ts";
const inc = (n: number) => n + 1, show = (n: number) => `<${n}>`, size = (s: string) => s.length;
console.log(compose(inc)(1), compose(inc, show)(1), compose(inc, show, size)(10));
//@ Lib/a.ts
export function compose<A, B>(f: (x: A) => B): (x: A) => B;
export function compose<A, B, C>(f: (x: A) => B, g: (x: B) => C): (x: A) => C;
export function compose<A, B, C, D>(f: (x: A) => B, g: (x: B) => C, h: (x: C) => D): (x: A) => D;
export function compose<A, B, C, D>(f: (x: A) => B, g?: (x: B) => C, h?: (x: C) => D): (x: A) => B | C | D {
    if (g === undefined) return x => f(x);
    if (h === undefined) return x => g(f(x));
    return x => h(g(f(x)));
}
//= 2 <2> 4

//# level 4 A generic overload cannot promise an array when its implementation also returns an element
// spec: CMP-HIL-004(4)
import pick from "Lib/lib.ts";
console.log(pick("a", "b").join());
//@ Lib/lib.ts
export default function pick<T>(x: T): T;
export default function pick<T>(x: T, y: T): T[];
export default function pick<T>(x: T, y?: T): T | T[] { return y === undefined ? x : [x, y]; }
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.

//# level 3 exported generic overloads with a default export, a rest, a default value and a class
import pick, { cons, dflt, later, rest } from "Lib/lib.ts";
console.log(pick(1), pick("a", "b").join(), pick(true));
console.log(rest(1, 2), rest("-", 1, 2), dflt("x"), dflt("x", 3), dflt("x", 3, "q"), dflt(1, undefined));
console.log(cons(1, cons(2)).next?.v, cons("a").next === null);
async function go(): Promise<void> { console.log(await later(4), await later("k", "m")); }
void go();
//@ Lib/lib.ts
export default function pick<T>(x: T): T;
export default function pick<T>(x: T, y: T): T[];
export default function pick<T>(x: T, y?: T): T | T[] { return y === undefined ? x : [x, y]; }
export async function later<T>(x: T): Promise<T>;
export async function later<T>(x: T, y: T): Promise<T>;
export async function later<T>(x: T, y?: T): Promise<T> { await Promise.resolve(1); return y === undefined ? x : y; }
export function rest<T extends number>(...xs: T[]): number;
export function rest<T>(sep: string, ...xs: T[]): string;
export function rest(...xs: unknown[]): number | string { return typeof xs[0] === "string" ? xs.length + "s" : xs.length; }
export function dflt<T>(x: T, n?: number): number;
export function dflt<T>(x: T, n: number, s: string): string;
export function dflt<T>(x: T, n: number = 7, s?: string): number | string { return s === undefined ? n : s + n; }
export class Cell<T> { constructor(readonly v: T, readonly next: Cell<T> | null) {} }
export function cons<T>(v: T): Cell<T>;
export function cons<T>(v: T, next: Cell<T>): Cell<T>;
export function cons<T>(v: T, next?: Cell<T>): Cell<T> { return new Cell(v, next ?? null); }
//= 1 a,b true
//= 2 3s 7 3 q3 7
//= 2 true
//= 4 m

//# level 3 an exported async function has overloads, and an unnamed default one
import same, { later } from "Lib/lib.ts";
async function go(): Promise<void> { console.log(await later(4), await later(1, 2), same(1) + 1, same("s") + "t"); }
void go();
//@ Lib/lib.ts
export async function later(x: number): Promise<number>;
export async function later(x: number, y: number): Promise<number>;
export async function later(x: number, y?: number): Promise<number> { await Promise.resolve(1); return y ?? x; }
export default function (x: number): number;
export default function (x: string): string;
export default function (x: number | string): number | string { return x; }
//= 4 2 2 st

//# level 4 An exported generic overload has no result proof when the implementation gives unknown
// spec: CMP-HIL-004(4)
import { same } from "Lib/a.ts";
console.log(same(1, 2) + 1);
//@ Lib/a.ts
export function same(x: string): string;
export function same<T>(x: T, y: T): T;
export function same(...xs: unknown[]): unknown { return xs[0]; }
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.

//# level 3 alone an exported overload is tested for the type it promises
import { pick } from "Lib/a.ts";
const x: "a" | "b" = pick(1, 2);
//@ Lib/a.ts
export function pick(x: string): string;
export function pick<T>(x: T, y: T): "a" | "b";
export function pick(x: unknown, y?: unknown): string { return "zzz"; }
//^ trap TypeMismatch: main.ts:2:22: OverloadHolds for "a" | "b"

//# level 4 An exported generic overload joins two alternatives inside a promise
// spec: CMP-HIL-004(4)
import { later } from "Lib/a.ts";
console.log(await later(1), (await later(2, 3)).join());
//@ Lib/a.ts
export async function later<T>(x: T): Promise<T>;
export async function later<T>(x: T, n: number): Promise<T[]>;
export async function later<T>(x: T, n?: number): Promise<T | T[]> { await Promise.resolve(1); return n === undefined ? x : [x, x]; }
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.

//# level 4 An exported generic overload is narrower than the implementation's number or array
// spec: CMP-HIL-004(4)
import { f } from "Lib/a.ts";
console.log(f([1, 2]).join(), f(1) + 1);
//@ Lib/a.ts
export function f<T>(x: T[]): T[];
export function f(x: number): number;
export function f(x: number | unknown[]): number | unknown[] { return x; }
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.

//# level 3 Each exported overload exposes its declared parameter and result types.
import { f } from "Lib/a.ts";
const n: number = f(1), s: string = f("a");
console.log(n, s);
//@ Lib/a.ts
export function f(x: number): number;
export function f(x: string): string;
export function f(x: number | string): number | string { return typeof x === "number" ? x + 1 : x + "!"; }
//= 2 a!

//# The overloads of a static method are one method, as those of an instance method are
import { C } from "Lib/a.ts";
console.log(C.f(1), C.f("a"), new C().g(1), new C().g("b"));
//@ Lib/a.ts
export class C {
    static f(x: number): number;
    static f(x: string): string;
    static f(x: number | string): number | string { return typeof x === "number" ? x + 1 : x + "!"; }
    g(x: number): number;
    g(x: string): string;
    g(x: number | string): number | string { return typeof x === "number" ? x + 2 : x + "?"; }
}
//= 2 a! 3 b?

//# project export, an optional call of another projects method keeps its result
import { Row, find } from "Core/core.ts";
const rows = [new Row("hub", 10)];
const hub = find(rows, "hub");
const none = find(rows, "none");
console.log(`${hub?.value()} ${none?.value()} ${(hub?.value() ?? 0) + 1} ${hub?.pick(7)} ${hub?.pick(true)}`);
//@ Core/core.ts
export class Row {
    constructor(readonly name: string, private readonly v: number) {}
    value(): number { return this.v; }
    pick<T>(x: T): T { return x; }
}
export function find(rows: Row[], name: string): Row | undefined { return rows.find(row => row.name === name); }
//= 10 undefined 11 7 true

//# Functions and generic functions
import { f, first, id } from "Lib/a.ts";
console.log(f(1), id("a"), first({ n: 1 }));
//@ Lib/a.ts
export function f(n: number): number { return n + 1; }
export function id<T>(x: T): T { return x; }
export function first<T extends { n: number }>(x: T): number { return x.n; }
//= 2 a 1

//# classes and generic classes: construction, fields (readonly ones read only), methods (an override in the library takes over), static methods
import { Box, C } from "Lib/a.ts";
const c = new C(1);
const before = c.n;
c.n = 5;
console.log(before, c.n, C.make().name(), C.nine(), new Box("x").get());
//@ Lib/a.ts
export class C { n: number; constructor(n: number) { this.n = n; } name(): string { return "base"; } static make(): C { return new D(); } static nine(): number { return 9; } }
class D extends C { constructor() { super(0); } override name(): string { return "derived"; } }
export class Box<T> { constructor(public item: T) { } get(): T { return this.item; } }
//= 1 5 derived 9 x

//# The importer uses the same value as the defining project, including for construction and equality.
import { C, given } from "Lib/a.ts";
const Made: new (n: number) => C = C;
console.log(Made === given(), new Made(4).n);
//@ Lib/a.ts
export class C { constructor(readonly n: number) { } }
export function given(): new (n: number) => C { return C; }
//= true 4

//# is constructed by name
class C {
    sum: number;
    constructor(n: number);
    constructor(n: number, more: number);
    constructor(n: number, more?: number) { this.sum = n + (more ?? 0); }
}
console.log(new C(1).sum, new C(1, 2).sum);
//= 1 3

//# a static member of a library's class is read through an element of an array
import { C } from "Lib/a.ts";
const all: (typeof C)[] = [C];
console.log(all[0].n);
//@ Lib/a.ts
export class C { static n = 3; }
//= 3

//# class presence, another projects error knows whether it was given a cause
import { Failure, has, make } from "Lib/base.ts";
class Mine extends Failure {}
console.log("cause" in make(true), "cause" in make(false), has(new Mine("m", { cause: undefined })), has(new Mine("m")));
const written = make(false);
written.cause = undefined;
console.log("cause" in written, has(written));
//@ Lib/base.ts
export class Failure extends Error {}
export function make(given: boolean): Failure { return given ? new Failure("m", { cause: undefined }) : new Failure("m"); }
export function has(e: Error): boolean { return "cause" in e; }
//= true false true false
//= true true

//# The constructors of `Error`, `RangeError`, `TypeError` and `SyntaxError` take an optional `ErrorOptions` with `cause?: unknown`.
const all = [new Error("a", { cause: 1 }), new RangeError("b", { cause: 2 }), new TypeError("c", { cause: 3 }), new SyntaxError("d", { cause: 4 })];
console.log(all.map(e => String(e.cause)).join(" "), new Error("a").cause === undefined);
//= 1 2 3 4 true

//# `SuppressedError` takes `error: unknown`, `suppressed: unknown` and an optional message.
const e = new SuppressedError(1, "two", "m");
console.log(String(e.error), String(e.suppressed), e.message, new SuppressedError(1, 2).message === "");
//= 1 two m true

//# level 4 An inherited toString does not allow implicit object interpolation
// spec: CMP-HIL-006(1,3)
import { A } from "L/a.ts"; class B extends A { y: number = 1; } class C<T> extends A { constructor(readonly y: T) { super(); } } console.log(`${new A()}`, `${new B()}`, `${new C(1)}`);
//@ L/a.ts
export class A { toString(...x: number[]): string { return "A" + x.length; } }
//! Implicitly converting an object to text or a number is not in Caldril at level 4. Read a field or call a conversion method explicitly.
//! Implicitly converting an object to text or a number is not in Caldril at level 4. Read a field or call a conversion method explicitly.
//! Implicitly converting an object to text or a number is not in Caldril at level 4. Read a field or call a conversion method explicitly.

//# Explicit toString calls on a linked class and both derived classes
// spec: CMP-HIL-006(1,3)
import { A } from "L/a.ts"; class B extends A { y: number = 1; } class C<T> extends A { constructor(readonly y: T) { super(); } } console.log(new A().toString(), new B().toString(), new C(1).toString());
//@ L/a.ts
export class A { toString(...x: number[]): string { return "A" + x.length; } }
//= A0 A0 A0

//# level 3 moved value, an imported class stands where its base does
import { B, C, F, run } from "Lib/lib.ts";
class L extends B { l = 3; }
class F1 extends F {
    override get(): C { return new C(); }
    override opt(): C { return new C(); }
    override take(x: B): string { return "1" + x.b; }
}
class F2 extends F { override get(): L { return new L(); } override opt(): L | null { return new L(); } }
const fs: F[] = [new F1(), new F2()];
for (const f of fs) console.log(run(f), f.get().b);
const c = new C(), b = c as B, n: C | null = [c, null][0];
console.log(b === c, (b as C).c, (new L() as B).b, (n as B | null) === c);
//@ Lib/lib.ts
export class B { b = 1; }
export class C extends B { c = 2; }
export abstract class F {
    abstract get(): B;
    opt(): B | null { return null; }
    take(x: C): string { return "F" + x.c; }
}
export function run(f: F): string { const o = f.opt(); return f.get().b + (o === null ? "none" : "b" + o.b) + f.take(new C()); }
//= 1b111 1
//= 1b1F2 1
//= true 2 1 true

//# moved value, an imported generic base keeps its closed members
import { Base, type Options } from "Lib/lib.ts";
class D extends Base<number | null> { extra = 5; override describe(o: Options) { return super.describe({ name: o.name + "!" }); } }
const d = new D({ name: "o", done: r => console.log("done", r.name) }, 3, e => console.log("note", e));
console.log(d.go(), d.extra, d.options.name, d.describe({ name: "q" })?.name);
d.state = 4;
console.log(d.go(), new D({ name: "" }, null).go());
//@ Lib/lib.ts
export interface Options { name: string; done?: (r: Options) => void }
export class Base<T> {
    state: number | string = "new";
    constructor(public options: Options, private first: T, private note: ((e: string | number) => void) | null = null) { }
    describe(o: Options): Options | undefined { return o.name === "" ? undefined : o; }
    go(): T { this.note?.(this.state); this.options.done?.(this.options); return this.first; }
}
//= note new
//= done o
//= 3 5 o q!
//= note 4
//= done o
//= 3 null

//# A class may extend a TypeScript library class … Inherited fields keep their storage, and virtual and abstract members keep their slots.
import { Base } from "Lib/a.ts";
class Mine extends Base { name(): string { return "mine"; } override size(): number { return 3; } }
console.log(new Mine().describe());
//@ Lib/a.ts
export abstract class Base {
    n = 1;
    abstract name(): string;
    size(): number { return 0; }
    describe(): string { this.n++; return `${this.n} ${this.name()} ${this.size()}`; }
}
//= 2 mine 3

//# including a generic base instantiated at its own type parameters
import { Box } from "Lib/a.ts";
class Two<T> extends Box<T> { count = 2; }
class Text extends Box<string> { }
console.log(new Two(1).get() + 1, new Text("a").get());
//@ Lib/a.ts
export class Box<T> { constructor(public item: T) { } get(): T { return this.item; } }
//= 2 a

//# alone A field the imported constructor might read through an override is checked during construction.
import { Base } from "Lib/a.ts";
class Mine extends Base { word = "x"; override m(): void { console.log(this.word); } }
new Mine();
//@ Lib/a.ts
export class Base { constructor() { this.m(); } m(): void { } }
//^ trap NullDeref: main.ts:2:72: FirstValue of word

//# a class extends an imported generic class with a field that joins its type parameter with undefined
import { Box } from "Lib/a.ts";
class Mine extends Box<number> { read(): number { return this.item ?? 0; } }
const m = new Mine();
m.put(1);
console.log(m.read());
//@ Lib/a.ts
export class Box<T> { item: T | undefined; put(x: T): void { this.item = x; } }
//= 1

//# project export, library generic fields share their stamped storage
import { Box } from "Boxes/box.ts";
const count = new Box<number>(1.5);
count.value += 2;
const text = new Box<string>("first");
text.value = "second";
console.log(count.read(), text.value, text.read());
//@ Boxes/box.ts
export class Box<T> {
    value: T;
    constructor(x: T) { this.value = x; }
    read(): T { return this.value; }
}
//= 3.5 second second

//# level 3 A field is read and written at its declared type on the instantiated receiver.
import { Box } from "Lib/a.ts";
const b = new Box(1), s = new Box("a");
const before = b.item;
b.item = 2;
s.all = [s.item];
console.log(before, b.item, s.all[0]);
//@ Lib/a.ts
export class Box<T> { all: T[] = []; constructor(public item: T) { } }
//= 1 2 a

//# project export, inherited static writes and setters belong to the subclass
import { Part, Sub } from "Parts/part.ts";
Sub.count = 7;
console.log(Sub.own(), Part.own());
Sub.total = 9; console.log(Sub.own(), Sub.total, Part.twice());
//@ Parts/part.ts
export class Part {
    static count = 2;
    static get total(): number { return Part.count; }
    static set total(n: number) { this.count = n; }
    static twice(): number { return Part.total * 2; }
    static own(): number { return this.count; }
}
export class Sub extends Part {}
//= 7 2
//= 9 2 4

//# A closed or generic class publishes a reader for each public or protected static field and a writer for each writable one.
import { C, G } from "Lib/a.ts";
class Mine extends C { static peek(): number { return C.hidden; } }
const before = C.n;
C.n = 5;
const read = C.read();
G.g = 7;
console.log(before, read, Mine.peek(), G.g, G.g);
//@ Lib/a.ts
export class C { static n = 1; protected static hidden = 2; static read(): number { return C.n; } }
export class G<T> { static g = 3; constructor(public item: T) { } }
//= 1 5 2 7 7

//# preserving reference identity
import { C } from "Lib/a.ts";
C.list.push(2);
console.log(C.list === C.get(), C.get().length);
//@ Lib/a.ts
export class C { static list: number[] = [1]; static get(): number[] { return C.list; } }
//= true 2

//# project export, a local subclass acquires a static field on assignment
import { C } from "Lib/a.ts";
class Mine extends C { }
Mine.n = 4; console.log(Mine.n, C.n);
//@ Lib/a.ts
export class C { static n = 1; }
//= 4 1

//# level 3 an early static field read reports the linked library and the read site
import { C } from "Lib/a.ts";
console.log(C.n.length);
//@ Lib/a.ts
export class C { static n: number[] = [first()]; }
function first(): number { return C.n.length; }
//^ trap NullDeref: Lib_0/a.ts:2:35: FirstValue of Lib_0/a.ts/C.n

//# A '@receiver none', '@classAlias' or '@inert' tag in a source file
//@ Lib/part.ts
/** @inert */
export const f = (): number => 1;
//! compiler-written-tag

//# A '@receiver none', '@classAlias' or '@inert' tag in a source file
//@ Lib/part.ts
export class Part {
    static x = 1;
    /** @receiver none */
    static own(): number { return this.x; }
}
//! compiler-written-tag

//# project export, library accessors keep their dispatch and static state
import { Dim } from "Parts/part.ts";
class Length extends Dim {
    override get value(): number { return super.value; }
    override set value(v: number) { super.value = v; }
}
const len = new Length();
len.value = 3;
const dim: Dim = len;
dim.value += 1;
Dim.total = dim.value;
console.log(len.value, Dim.total);
//@ Parts/part.ts
export class Dim {
    private n = 1;
    get value(): number { return this.n; }
    set value(v: number) { this.n = v * 2; }
    private static count = 0;
    static get total(): number { return Dim.count; }
    static set total(v: number) { Dim.count = v; }
}
//= 14 14

//# project export, library methods stamp their own arguments
import { Box, last } from "Parts/part.ts";
console.log(Box.make(0).echo<string>("first") + " " + last().choose(3, 7));
//@ Parts/part.ts
export class Box<T> {
    echo<U>(item: U): U { return item; }
    static make<V>(item: V): Box<V> { return new Box<V>(); }
}
export class Pick {
    choose<U>(first: U, last: U): U { return first; }
}
class Last extends Pick {
    override choose<U>(first: U, last: U): U { return last; }
}
export function last(): Pick { return new Last(); }
//= first 7

//# Reads call the library getter, writes call its setter, and a compound update calls both on the same receiver.
import { C, calls } from "Lib/a.ts";
const c = new C();
const read = c.n;
c.n = read + 5;
c.n++;
console.log(calls.join(" "));
//@ Lib/a.ts
export const calls: string[] = [];
export class C { private kept = 0; get n(): number { calls.push("get"); return this.kept; } set n(v: number) { this.kept = v; calls.push("set " + v); } }
//= get set 5 get set 6

//# An instance accessor keeps its virtual slot on an importer-defined subclass.
import { C } from "Lib/a.ts";
class Mine extends C { override get n(): number { return 9; } }
console.log(new Mine().read());
//@ Lib/a.ts
export class C { get n(): number { return 1; } read(): number { return this.n; } }
//= 9

//# an inherited generic method joins a list of numbers
import { example } from "Lib/lib.ts";
console.log(example);
//@ Lib/lib.ts
class Items<T> { line(xs: T[]): string { return xs.join(); } }
export class Derived<T> extends Items<T> {}
export const example: string = new Derived<number>().line([1]);
//= 1

//# an exported generic joins through a local helper
import { label } from "Lib/lib.ts";
console.log(label);
//@ Lib/lib.ts
function text<T>(xs: T[]): string { return xs.join(); }
export function show<U>(xs: U[]): string { return text(xs); }
export const label: string = show([2, 3]);
//= 2,3

//# The compiler accepts primitive or callable bounds, unions of these and the absent value.
import { calls, either, maybe, text } from "Lib/a.ts";
const f = (): void => { };
const some: (string | undefined)[] = ["a", undefined, "a"];
console.log(text(["a", "a"]), either([1, 2, 1]), calls([f, f]), maybe(some));
//@ Lib/a.ts
export function text<K extends string>(xs: K[]): number { return new Set(xs).size; }
export function either<K extends string | number | boolean>(xs: K[]): number { return new Set(xs).size; }
export function calls<K extends () => void>(xs: K[]): number { return new Set(xs).size; }
export function maybe<K extends string | undefined>(xs: K[]): number { return new Map(xs.map((x): [K, number] => [x, 1])).size; }
//= 1 2 1 2

//# an inferred type that has a readonly method
import { twice, value } from "Lib/value.ts";
const held: { readonly nested: { readonly n: 1; method(): number } } = value;
console.log(value.nested.method(), value.nested.n, held.nested.method(), twice(4).run(2), twice(4).tag);
//@ Lib/value.ts
export const value = { nested: { method() { return 7; }, n: 1 } } as const;
export function twice(n: number) { return { run(by: number) { return n * by; }, tag: "t" } as const; }
//= 7 1 7 8 t

//# a readonly method stays readonly in another project
import { value } from "Lib/value.ts";
value.method = () => 8;
//@ Lib/value.ts
export const value = { method() { return 7; } } as const;
//! TS2540

//# level 4 the tag of a readonly method is the compiler's
interface P { /** @readonlyMethod */ m(): void; }
function f(p: P): void { p.m(); }
f({ m() {} });
//! compiler-written-tag

//# viewed as a shape exactly when it or a base names that shape in its `implements` clause
import { C, D, type P } from "Lib/a.ts";
const c: P = new C(), d: P = new D();
console.log(c.x, d.x);
//@ Lib/a.ts
export interface P { x: number; }
export class C implements P { x = 1; }
export class D extends C { }
//= 1 1

//# module fixture, type only cycle
import { add } from './a.ts'; import { make } from './b.ts'; console.log(add(make({ x: 1 })));
//@ a.ts
import type { B } from './b.ts'; export interface A { x: number } const local = 3; export function add(b: B): number { return b.y + local; }
//@ b.ts
import type { A } from './a.ts'; export interface B { y: number } const local = 5; export function make(a: A): B { return { y: a.x + local }; }
//= 9

//# alone project, immutable reads and transitive factories leave sibling files unordered
import { row } from './row.ts'; import './log.ts'; console.log(row.n);
//@ log.ts
console.log('loading');
//@ make.ts
export function make(n: number): { n: number } { return { n }; }
//@ row.ts
import { make } from './make.ts'; export const four = 4; const factory = make; function next() { return factory(four + 1); } next(); export const row = next();
//= loading
//= 5

//# alone Each project a project references initializes before it
import { b } from "Two/b.ts";
if (b === 2) console.log("main");
//@ One/a.ts
console.log("one");
export const a = 1;
//@ Two/b.ts
import { a } from "One/a.ts";
console.log("two");
export const b = a + 1;
//= one
//= two
//= main

//# alone a type-only reference that reaches the code orders too
import { read } from "Two/b.ts";
import { A } from "One/a.ts";
if (read(new A()) === 1) console.log("main");
//@ One/a.ts
console.log("one");
export class A { n = 1; }
//@ Two/b.ts
import type { A } from "One/a.ts";
console.log("two");
export function read(a: A): number { return a.n; }
//= one
//= two
//= main

//# level 3 cross as parameters, results, fields and bindings of exported declarations, nested in other supported types too, whenever `V` itself crosses (a …
import { bound, count, Dim, Holder, make, nested, type Value } from "Lib/a.ts";
const mine: Record<string, Value> = { x: new Dim() };
function text(v: Value): string { return v instanceof Dim ? `${v.mm}` : `${v}`; }
console.log(count(mine), [make()["a"], new Holder().field["a"], bound["a"], nested[0]["a"], nested[0]["b"]].map(text).join(" "));
//@ Lib/a.ts
export class Dim { mm = 5; }
export type Value = string | number | Dim;
export interface Open { [key: string]: Value }
export function count(d: Record<string, Value>): number { return Object.keys(d).length; }
export function make(): Open { return { a: 2 }; }
export class Holder { field: { [key: string]: Value } = { a: 3 }; }
export const bound: Record<string, Value> = { a: 4 };
export const nested: Record<string, Value>[] = [{ a: new Dim(), b: "b" }];
//= 1 2 3 4 5 b

//# level 3 so a dictionary crosses as it is
import { add } from "Lib/a.ts";
const d: Record<string, number> = {};
console.log(add(d) === d, d["n"]);
//@ Lib/a.ts
export function add(d: Record<string, number>): Record<string, number> { d["n"] = 1; return d; }
//= true 1

//# moved value, an imported class with functions in its fields is extended
import { Source, Emitter } from "Lib/lib.ts";
class S extends Source {
    count = 0;
    override pick(f: Parameters<Source["pick"]>[0]) { this.count++; return super.pick(f); }
    four(): number { return this.twice(2)(); }
}
const s = new S(e => e.k === "a" ? "n" + e.n : e.s, n => () => n * 2);
s.onItem = x => x.i > 0 ? x : null;
const onItem = s.onItem;
s.write("w" + onItem({ i: 3 })?.i + (onItem({ i: 0 }) === null));
console.log(s.send({ k: "a", n: 1 }), s.send({ k: "b", s: "z" }), s.count, s.four());
class E extends Emitter<number | null> { sent = 0; override emit(x: number | null): void { this.sent++; super.emit(x); } }
const e = new E(), off = e.on(x => console.log("got", x));
e.log = v => v.k; const log = e.log;
e.emit(5); e.emit(null); off(); e.emit(6);
console.log(e.sent, log({ k: "a", n: 1 }));
//@ Lib/lib.ts
export interface Item { i: number }
export type Ev = { k: "a"; n: number } | { k: "b"; s: string };
export class Source {
    onItem: ((x: Item) => Item | null) | null = null;
    write: (line: string) => void = line => console.log(line);
    #secret: (e: Ev) => string;
    constructor(secret: (e: Ev) => string, protected readonly twice: (n: number) => () => number) { this.#secret = secret; }
    pick(f: (e: Ev) => string): (e: Ev) => string { return f; }
    send(e: Ev): string { return this.pick(this.#secret)(e); }
}
export class Emitter<T> {
    handlers: ((x: T) => void)[] = [];
    log: ((e: Ev) => string) | undefined;
    on(h: (x: T) => void): () => void { this.handlers.push(h); return () => { this.handlers = []; }; }
    emit(x: T): void { for (const h of this.handlers) h(x); }
}
//= w3true
//= n1 z 2 4
//= got 5
//= got null
//= 3 a

//# Either can create a promise that the other awaits, including through functions, class methods and interface callbacks.
import { C, make, read } from "Lib/a.ts";
async function two(): Promise<number> { return 2; }
console.log(await make(), await new C().run(two()), await read({ async next() { return 3; } }));
//@ Lib/a.ts
export async function make(): Promise<number> { await Promise.resolve(); return 1; }
export class C { async run(p: Promise<number>): Promise<number> { return await p; } }
export interface Source { next(): Promise<number>; }
export async function read(s: Source): Promise<number> { return await s.next(); }
//= 1 2 3

//# Await preserves the result's identity and propagates faults across the boundary.
import { bad, fail, give, kept } from "Lib/a.ts";
const same = await give() === kept;
try { await fail(); } catch (e) { console.log(same, e === bad); }
//@ Lib/a.ts
export const kept = { n: 1 };
export const bad = new Error("bad");
export async function give(): Promise<{ n: number }> { return kept; }
export async function fail(): Promise<void> { throw bad; }
//= true true

//# level 3 an exported function returns a generator, which its importer resumes, iterates and spreads
import { ask, count, names } from "Lib/g.ts";
let sum = 0;
for (const n of count(3)) sum += n;
const [first, ...rest] = count(4);
console.log(sum, first, rest.join(), [...names()].map(n => n.name).join(), Array.from(count(2)).join());
const g = ask();
console.log(g.next().value, g.next("Ann").value, g.next(5).value);
const h = count(9);
console.log(h.next().done, h.return().done, h.next().done);
//@ Lib/g.ts
export function* count(to: number): Generator<number, void, unknown> { for (let i = 0; i < to; i++) yield i; }
export function* names(): Generator<{ name: string }> { yield { name: "a" }; yield { name: "b" }; }
export function* ask(): Generator<string, number, string | number> {
    const name = yield "name?";
    const age = yield `age of ${name}?`;
    return typeof age === "number" ? age + 1 : 0;
}
//= 3 0 1,2,3 a,b 0,1
//= name? age of Ann? 6
//= false true true

//# level 3 leaving a loop finishes a library's generator, and throw enters it
import { log, steps } from "Lib/g.ts";
for (const n of steps()) if (n === 2) break;
const g = steps();
g.next();
console.log(g.throw(new Error("in")).value, g.next().done, log.join());
try { const f = steps(); f.next(); f.next(); f.throw(new Error("out")); } catch (e) { console.log((e as Error).message, log.length); }
//@ Lib/g.ts
export const log: string[] = [];
export function* steps(): Generator<number, void, unknown> {
    try {
        try { yield 1; } catch (e) { log.push((e as Error).message); yield 10; return; }
        yield 2;
    } finally { log.push("end"); }
}
//= 10 true end,in,end
//= out 4

//# generators of two projects delegate to one another and enter an Iterable of either
import { all, letters, type Named, named, total } from "Lib/g.ts";
function* mine(): Generator<number, void, unknown> { yield 1; yield 2; }
function* both(): Generator<string | number, string, unknown> { const end = yield* letters(); yield* mine(); return end; }
const seen: (string | number)[] = [];
const b = both();
for (let r = b.next(); ; r = b.next()) { if (r.done === true) { seen.push(r.value ?? "none"); break; } seen.push(r.value); }
console.log(seen.join(), total(mine()), total([4, 5]), total(new Set([1, 6])));
function join(xs: Iterable<string>): string { let s = ""; for (const x of xs) s += x; return s; }
function wide(xs: Iterable<string | number>): string { let s = ""; for (const x of xs) s += x; return s; }
function texts(xs: Iterable<{ readonly name: string }>): string { let s = ""; for (const x of xs) s += x.name; return s; }
console.log(join(letters()), wide(letters()), texts(named()), new Map(all(letters())).get("b"));
const it = letters()[Symbol.iterator]();
console.log(it.next().value, [...it].join());
const held: Iterable<string> = letters();
const cursor = held[Symbol.iterator](), step = cursor.next();
console.log(step.done, step.value, cursor.next().value, cursor.next().done);
//@ Lib/g.ts
export interface Named { name: string }
export function* letters(): Generator<string, string, unknown> { yield "a"; yield "b"; return "end"; }
export function* named(): Generator<Named> { yield { name: "x" }; yield { name: "y" }; }
export function* all(xs: Iterable<string>): Generator<[string, number]> { let i = 0; for (const x of xs) yield [x, i++]; }
export function total(xs: Iterable<number>): number { let t = 0; for (const x of xs) t += x; return t; }
//= a,b,1,2,end 3 9 7
//= ab ab xy 1
//= a b
//= false a b true

//# alone a generator crosses as a parameter, a field, an element and a method's result
import { Bag, drain, held, made, type Source } from "Lib/g.ts";
class Mine extends Bag { override *items(): Generator<string> { yield "m"; yield* super.items(); } }
function* two(): Generator<number, void, unknown> { yield 7; yield 8; }
console.log(drain(two()).join(), [...new Bag().items()].join(), [...new Mine().items()].join(), new Mine().all().join());
const source: Source = { open: two };
console.log(drain(source.open()).join(), made.map(g => [...g].join()).join("|"), [...held.g].join());
held.g = two();
console.log([...held.g].join());
//@ Lib/g.ts
export class Bag {
    *items(): Generator<string> { yield "a"; }
    all(): string[] { return [...this.items()]; }
}
function* one(): Generator<number, void, unknown> { yield 1; }
export interface Source { open: () => Generator<number, void, unknown> }
export const made: Generator<number, void, unknown>[] = [one(), one()];
export const held: { g: Generator<number, void, unknown> } = { g: one() };
export function drain(g: Generator<number, void, unknown>): number[] { return [...g]; }
//= 7,8 a m,a m,a
//= 7,8 1|1 1
//= 7,8

//# an exported function returns an async generator
import { collect, log, ticks } from "Lib/g.ts";
async function* mine(): AsyncGenerator<number, void, unknown> { yield 5; yield* ticks(2); }
for await (const n of ticks(3)) { log.push("got " + n); if (n === 1) break; }
console.log(log.join());
const g = ticks(9), [a, b] = await Promise.all([g.next(), g.next()]);
console.log(a.value, b.value, (await g.return()).done, (await g.next()).done);
console.log((await collect(mine())).join(), (await collect(ticks(2))).join());
async function join(xs: AsyncIterable<number | string>): Promise<string> { let s = ""; for await (const x of xs) s += x; return s; }
console.log(await join(ticks(3)));
const f = ticks(3);
await f.next();
try { await f.throw(new Error("no")); } catch (e) { if (!(e instanceof Error)) throw e; console.log(e.message, log.length); }
//@ Lib/g.ts
export const log: string[] = [];
export async function* ticks(to: number): AsyncGenerator<number, void, unknown> {
    try { for (let i = 0; i < to; i++) { await Promise.resolve(); yield i; } } finally { log.push("end"); }
}
export async function collect(xs: AsyncIterable<number>): Promise<number[]> { const all: number[] = []; for await (const x of xs) all.push(x); return all; }
//= got 0,got 1,end
//= 0 1 true true
//= 5,0,1 0,1
//= 012
//= no 8

//# an exported generator whose type is inferred
import { pairs } from "Lib/g.ts";
for (const [k, v] of pairs()) console.log(k, v + 1);
//@ Lib/g.ts
export function* pairs() { yield ["a", 1] as [string, number]; yield ["b", 2] as [string, number]; }
//= a 2
//= b 3

//# level 3 an inferred type names what another file of the library declares and does not export
import { all, Holder, box, plain, result, tone } from "Lib/lib.ts";
import { named } from "Lib/other.ts";
result.next = { n: 5, get: () => "g" };
console.log(result.n, result.next.n, result.next.get(), all(3).map(h => h.n).join(), new Holder().last.n);
console.log(box.value.n, box.twice(), plain.tag, tone, named.n, result === named);
//@ Lib/lib.ts
import { boxed, make, shade, visible } from "./factory.ts";
export const result = make();
export function all(n: number) { return [make(), { ...make(), n }]; }
export class Holder { last = make(); }
export const box = boxed(), plain = visible(), tone = shade();
//@ Lib/factory.ts
interface Hidden extends Base { get: () => string; next?: Hidden }
interface Base { n: number }
class Box<T> { constructor(public value: T, private k: number) {} twice(): number { return this.k * 2; } }
enum Shade { Dark = "dark" }
export interface Visible { tag: string }
const one: Hidden = { n: 1, get: () => "one" };
export function make(): Hidden { return one; }
export function boxed(): Box<Hidden> { return new Box(one, 4); }
export function visible(): Visible { return { tag: "v" }; }
export function shade(): Shade { return Shade.Dark; }
//@ Lib/other.ts
import { make } from "./factory.ts";
export const named = make();
//= 1 5 g 1,3 1
//= 1 8 v dark 1 true

//# an inferred type names a type of the library's own library
import { part, hidden } from "Mid/mid.ts";
console.log(part.n, hidden.m);
//@ Low/low.ts
export interface Part { n: number }
export function make(): Part { return { n: 1 }; }
//@ Low/again.ts
import { secret } from "./secret.ts";
export const made = secret();
//@ Low/secret.ts
interface Secret { m: number }
export function secret(): Secret { return { m: 2 }; }
//@ Mid/mid.ts
import { make } from "Low/low.ts";
import { made } from "Low/again.ts";
export const part = make(), hidden = made;
//= 1 2

//# an inferred type that names a class of a function's own
//@ Lib/lib.ts
function make() { class Hidden { n = 1; } return new Hidden(); }
export const result = make();
//! published-inferred-type

//# an inherited accessor of a generic class, read through another project's class by a pattern
import { B } from "first/a.ts"; const b = new B(); const { size: other } = b; console.log(other);
//@ first/a.ts
export class A<T> { get size(): number { return 1; } set size(v: number) { } } export class B extends A<number> { }
//= 1

//# an inherited accessor of a generic class, written through another project's class
import { B } from "first/a.ts"; const b = new B(); b.size = 2;
console.log(b.size);
//@ first/a.ts
export class A<T> { private n = 1; get size(): number { return this.n; } set size(v: number) { this.n = v; } } export class B extends A<number> { }
//= 2

//# moved value, a function in an imported field is called
import { A, Box, D } from "Lib/lib.ts";
const a = new A();
console.log(a.f(1), new A().f(2), a.f?.(3), a.g?.(), a.k?.(), a.h("h"), A.s(4), A.t());
console.log(a.o(1), a.o(1, 2), a.r(), a.r(1, 2), new D().cb(4));
if (a.g) console.log(a.g());
a.k = () => 3;
console.log(a.k());
console.log(new Box<number>(x => x + 1).cb(2), new Box<string | null>(x => x === null ? "none" : null).cb(null));
//@ Lib/lib.ts
export class A {
    f = (x: number): number => x + 1;
    readonly g: (() => string) | undefined = () => "g";
    k?: () => number;
    static s = (x: number): number => x * 2;
    get h(): (x: string) => string { return x => x + "!"; }
    static get t(): () => string { return () => "t"; }
    o: (x: number, y?: number) => number = (x, y = 10) => x + y;
    r = (...xs: number[]): number => xs.length;
}
export class B { cb = (x: number): number => -x; }
export class D extends B { }
export class Box<T> { constructor(public cb: (x: T) => T) { } }
//= 2 3 4 g undefined h! 8 t
//= 11 3 0 2 -4
//= g
//= 3
//= 3 none

//# project export, inferred object export has an exact type across projects
import { part } from "Parts/part.ts";
part.n = 2;
console.log(part.n);
//@ Parts/part.ts
export const part = { n: 1 };
//= 2

//# level 2 Refused for accessing an object through `any` or `unknown` — A public type position that reaches the profile's `JsonValue` or `JsonObject` crosses a project boundary as it is
import { all, named, parse, size, text } from "Lib/a.ts";
console.log(text(parse('{"a":[1]}')), size({ a: 1 }), named["a"] === true, all.length);
//@ Lib/a.ts
export function parse(s: string): JsonValue { return JSON.parse(s); }
export function text(v: JsonValue): string { return JSON.stringify(v); }
export function size(o: JsonObject): number { return Object.keys(o).length; }
export const all: JsonValue[] = [1, null];
export const named: Record<string, JsonValue> = { a: true };
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.

//# a library's generic function over a mapped type of its own type parameter gives the same object
import { pass } from "Lib/a.ts";
const f = { a: true }; console.log(pass<{ a: number }>(f) === f);
//@ Lib/a.ts
export type Flags<T> = { [K in keyof T]: boolean };
export function pass<T>(f: Flags<T>): Flags<T> { return f; }
//= true

//# an export whose type is a mapped type at a type argument is used from another project
import { flags, make, all, Holder, named, type Flags, type Options, type Draft, type Getters, type Named, type Loose } from "Lib/a.ts";
interface Mine { x: number; y: string; }
console.log(flags({ a: true, b: false }), make().a, all.b);
const f: Flags<Options> = make(); f.a = false; console.log(flags(f), f.b);
const own: Flags<Mine> = { x: true, y: false }; console.log(own.x, own.y);
const h = new Holder(f); h.held.b = true; console.log(f.b, h.held === f);
const d: Draft<Mine> = { x: 1 }; d.y = "s"; console.log(d.x, d.y, "y" in d);
const g: Getters<Mine> = { x: () => 4, y: () => "q" }; console.log(g.x() + 1, g.y());
const n: Named<Mine> = { get_x: 3, get_y: "w" }; console.log(n.get_x, n.get_y, named({ get_a: 1, get_b: "z" }));
const l: Loose<Options> = { a: null, b: "k" }; console.log(l.a, l.b);
console.log([make(), f].map(o => o.a).join(), JSON.stringify(all));
//@ Lib/a.ts
export type Flags<T> = { [K in keyof T]: boolean };
export type Draft<T> = { [K in keyof T]?: T[K] };
export type Loose<T> = { readonly [K in keyof T]: T[K] | null };
export type Getters<T> = { [K in keyof T]: () => T[K] };
export type Named<T> = { [K in keyof T as `get_${string & K}`]: T[K] };
export interface Options { a: number; b: string; }
export const all: Flags<Options> = { a: true, b: true };
export function flags(f: Flags<Options>): boolean { return f.a; }
export function make(): Flags<Options> { return { a: true, b: false }; }
export function named(o: Named<Options>): string { return o.get_a + o.get_b; }
export class Holder { constructor(readonly held: Flags<Options>) { } }
//= true true true
//= false false
//= true false
//= true true
//= 1 s true
//= 5 q
//= 3 w 1z
//= null k
//= true,false {"a":true,"b":true}

//# a library's mapped type over a type parameter of the program
import { type Flags } from "Lib/a.ts";
function first<T extends { a: number }>(f: Flags<T>): boolean { return f.a; }
console.log(first<{ a: number }>({ a: true }));
//@ Lib/a.ts
export type Flags<T> = { [K in keyof T]: boolean };
//= true

//# project export, a mapped type at a closed object is read in the importer
import { flags, ro, Api, Flags } from "Lib/a.ts";
console.log(flags({ a: true, b: false }), ro.a, ro.b, new Api().held.b);
const f: Flags<{ z: string }> = { z: true };
console.log(f.z);
//@ Lib/a.ts
export type Flags<T> = { [K in keyof T]: boolean };
export type Maybe<T> = { readonly [K in keyof T]?: T[K] | null };
export interface Options { a: number; b?: string }
export function flags(f: Flags<Options>): boolean { return f.a; }
export const ro: Maybe<Options> = { a: null };
export class Api { held: Flags<Options> = { a: true, b: false }; }
//= true null undefined false
//= true

//# a class enters a structural view through a map
import { type Options } from "Classes/held.ts";
import { Held } from "Classes/held.ts";
const h = new Held();
const all = new Map<string, Options>(); all.set('a', h);
console.log(all.get("a")?.text(2));
//@ Classes/held.ts
export interface Options { x?: number; readonly label: string; text(width: number): string }
export function show(o: Options): string { return `${"x" in o} ${o.label} ${o.text(2)}`; }
export class Held { x?: number; readonly label: string = "h"; text(width: number): string { return `${width}`; } }
//= 2

//# a class enters a structural view through a conditional
import { type Options } from "Classes/held.ts";
import { Held } from "Classes/held.ts";
const h = new Held();
const o: Options = h.label === 'h' ? h : { label: 'l', text: () => '' };
console.log(o.text(2));
//@ Classes/held.ts
export interface Options { x?: number; readonly label: string; text(width: number): string }
export function show(o: Options): string { return `${"x" in o} ${o.label} ${o.text(2)}`; }
export class Held { x?: number; readonly label: string = "h"; text(width: number): string { return `${width}`; } }
//= 2

//# level 4 a runtime Error gives no information about an undeclared optional tag
interface Message { message: string; readonly tag?: string; } const m: Message = new Error('text'); console.log(m.message);
//! Assuming an undeclared optional member has the requested type is not in Caldril at level 4. The source type is 'Error' and the destination is 'Message'. Declare the optional member in the source type.

//# a linked class satisfies a local structural interface
import { Square } from "Shapes/shape.ts";
interface Sided { side: number; }
const sided: Sided = new Square(3);
console.log(sided.side);
//@ Shapes/shape.ts
export interface Shape { area(): number; }
export class Square implements Shape {
    side: number;
    constructor(side: number) { this.side = side; }
    area(): number { return this.side * this.side; }
}
//= 3

//# a class and a string share a union with a structural arm
import { type Options } from "Classes/held.ts";
import { Held } from "Classes/held.ts";
const h = new Held();
const o: Options | string = h;
console.log(o.text(2));
//@ Classes/held.ts
export interface Options { x?: number; readonly label: string; text(width: number): string }
export function show(o: Options): string { return `${"x" in o} ${o.label} ${o.text(2)}`; }
export class Held { x?: number; readonly label: string = "h"; text(width: number): string { return `${width}`; } }
//= 2

//# an optional structural view retains its method
import { type Options } from "Classes/held.ts";
import { Held } from "Classes/held.ts";
const h = new Held();
const o: Options | undefined = h;
console.log(o.text(2));
//@ Classes/held.ts
export interface Options { x?: number; readonly label: string; text(width: number): string }
export function show(o: Options): string { return `${"x" in o} ${o.label} ${o.text(2)}`; }
export class Held { x?: number; readonly label: string = "h"; text(width: number): string { return `${width}`; } }
//= 2

//# an enum member without a finite constant value cannot be described to another project
//@ Lib/a.ts
export enum E { A = 1 / 0 }
//! published-enum-member-value

//# a class extends an imported generic class whose constructor joins its type parameter with undefined
import { Base } from "Core/core.ts"; class Child extends Base<number> {}
console.log(new Child(3).shown, new Child(undefined).shown);
//@ Core/core.ts
export class Base<T> { readonly shown: string; constructor(s: T | undefined) { this.shown = s === undefined ? "none" : "one"; } }
//= one none

//# a class extends an imported generic class with a method that takes a callback over its type parameter
import { Base } from "Core/core.ts"; class Child extends Base<number> {}
new Child(4).each((x, s) => { console.log(x + s.x); });
//@ Core/core.ts
export interface S { x: number; } export class Base<T> { constructor(private readonly item: T) { } each(f: (x: T, s: S) => void): void { f(this.item, { x: 1 }); } }
//= 5

//# a method inherited from a generic class through another project's generic class
import { B } from "L/l.ts"; console.log(new B<number>().m());
//@ L/l.ts
export class A<K> { k: K | undefined; m(): number { return 1; } } export class B<K> extends A<K> { }
//= 1

//# a method inherited from a closed class through another project's generic class
import { B } from "L/l.ts"; console.log(new B<number>().m());
//@ L/l.ts
export class A { m(): number { return 1; } } export class B<K> extends A { k: K | undefined; }
//= 1

//# level 4 Check the library index before constructing the optional view
// spec: CMP-HIL-005(2,6), CMP-HIL-006(1)
import { Box, Pair, Named, Text, Loud, total, show, type Holds, type Labelled, type Both, type Maybe } from "Lib/a.ts";
const h: Holds<number> = new Box(1);
h.item += 2; h.set(h.get() * 10);
console.log(h.item, h.get(), total([h, new Box(5)]));
const s: Holds<string> = new Box("a"), list: Holds<string>[] = [s, new Box("b")];
s.set("z"); console.log(list.map(x => x.get()).join());
const l: Labelled = new Pair(1, "x"), b: Both<number, string> = new Pair(2, "y");
console.log(l.label(3), b.first + 1, b.second.length, show(new Pair(true, null)));
const n: Holds<number | null> = new Box<number | null>(null); console.log(n.get()); n.set(4); console.log(n.item);
const o: Holds<{ x: number }> = new Box({ x: 5 }); console.log(o.item.x, o.get().x);
const xs: Holds<number[]> = new Box([1, 2]); xs.get().push(3); console.log(xs.item.join());
const t: Holds<string> = new Text("t"); console.log(t.get());
const loud: Holds<boolean> = new Loud(false); console.log(loud.get(), loud.item);
class Mine extends Box<number> { override get(): number { return this.item * 100; } }
const m: Holds<number> = new Mine(2); console.log(m.get(), m.item);
const u: Holds<number> | null = h.item > 0 ? new Box(8) : null; console.log(u?.get());
const q: Maybe<number> = new Named(5); console.log(q.value, q.all.length, q.pick?.(1), q.note);
q.value = undefined; console.log(q.value);
const f = <T>(x: T): Holds<T> => new Box(x); console.log(f(3).get(), f("k").item);
class Kept { constructor(readonly n: number) { } }
const k: Holds<Kept> = new Box(new Kept(6)); console.log(k.get().n, k instanceof Box);
//@ Lib/a.ts
export interface Holds<T> { item: T; get(): T; set(x: T): void; }
export interface Labelled { label(n: number): string; }
export interface Both<A, B> extends Labelled { readonly first: A; second: B; }
export interface Maybe<T> { value?: T; readonly all: readonly T[]; pick?(i: number): T; readonly note?: string; }
export class Box<T> implements Holds<T> { constructor(public item: T) { } get(): T { return this.item; } set(x: T): void { this.item = x; } }
export class Text extends Box<string> { }
export class Loud<T> extends Box<T> { }
export class Pair<A, B> implements Labelled, Both<A, B> { constructor(readonly first: A, public second: B) { } label(n: number): string { return "pair" + n; } }
export class Named<T> implements Maybe<T> { value?: T; all: T[]; constructor(v: T) { this.value = v; this.all = [v]; } pick(i: number): T { return this.all[i - 1]; } }
export function total(xs: Holds<number>[]): number { let n = 0; for (const x of xs) n += x.get(); return n; }
export function show(x: Labelled): string { return x.label(0); }
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.

//# level 3 The linked generic class omits a member the optional view would expose
// spec: CMP-HIL-006(1,12)
import { Box, Pair, Named, Text, Loud, total, show, type Holds, type Labelled, type Both, type Maybe } from "Lib/a.ts";
const h: Holds<number> = new Box(1);
h.item += 2; h.set(h.get() * 10);
console.log(h.item, h.get(), total([h, new Box(5)]));
const s: Holds<string> = new Box("a"), list: Holds<string>[] = [s, new Box("b")];
s.set("z"); console.log(list.map(x => x.get()).join());
const l: Labelled = new Pair(1, "x"), b: Both<number, string> = new Pair(2, "y");
console.log(l.label(3), b.first + 1, b.second.length, show(new Pair(true, null)));
const n: Holds<number | null> = new Box<number | null>(null); console.log(n.get()); n.set(4); console.log(n.item);
const o: Holds<{ x: number }> = new Box({ x: 5 }); console.log(o.item.x, o.get().x);
const xs: Holds<number[]> = new Box([1, 2]); xs.get().push(3); console.log(xs.item.join());
const t: Holds<string> = new Text("t"); console.log(t.get());
const loud: Holds<boolean> = new Loud(false); console.log(loud.get(), loud.item);
class Mine extends Box<number> { override get(): number { return this.item * 100; } }
const m: Holds<number> = new Mine(2); console.log(m.get(), m.item);
const u: Holds<number> | null = h.item > 0 ? new Box(8) : null; console.log(u?.get());
const q: Maybe<number> = new Named(5); console.log(q.value, q.all.length, q.pick?.(1), q.note);
q.value = undefined; console.log(q.value);
const f = <T>(x: T): Holds<T> => new Box(x); console.log(f(3).get(), f("k").item);
class Kept { constructor(readonly n: number) { } }
const k: Holds<Kept> = new Box(new Kept(6)); console.log(k.get().n, k instanceof Box);
//@ Lib/a.ts
export interface Holds<T> { item: T; get(): T; set(x: T): void; }
export interface Labelled { label(n: number): string; }
export interface Both<A, B> extends Labelled { readonly first: A; second: B; }
export interface Maybe<T> { value?: T; readonly all: readonly T[]; pick?(i: number): T; readonly note?: string; }
export class Box<T> implements Holds<T> { constructor(public item: T) { } get(): T { return this.item; } set(x: T): void { this.item = x; } }
export class Text extends Box<string> { }
export class Loud<T> extends Box<T> { }
export class Pair<A, B> implements Labelled, Both<A, B> { constructor(readonly first: A, public second: B) { } label(n: number): string { return "pair" + n; } }
export class Named<T> implements Maybe<T> { value?: T; all: T[]; constructor(v: T) { this.value = v; this.all = [v]; } pick(i: number): T { return this.all[i - 1]; } }
export function total(xs: Holds<number>[]): number { let n = 0; for (const x of xs) n += x.get(); return n; }
export function show(x: Labelled): string { return x.label(0); }
//= 30 30 35
//= z,b
//= pair3 3 1 pair0
//= null
//= 4
//= 5 5
//= 1,2,3
//= t
//= false false
//= 200 2
//= 8
//= 5 1 5 undefined
//= undefined
//= 3 k
//= 6 true

//# level 3 Use the linked generic class with its optional field declared
// spec: CMP-HIL-006(1,12)
import { Box, Pair, Named, Text, Loud, total, show, type Holds, type Labelled, type Both, type Maybe } from "Lib/a.ts";
const h: Holds<number> = new Box(1);
h.item += 2; h.set(h.get() * 10);
console.log(h.item, h.get(), total([h, new Box(5)]));
const s: Holds<string> = new Box("a"), list: Holds<string>[] = [s, new Box("b")];
s.set("z"); console.log(list.map(x => x.get()).join());
const l: Labelled = new Pair(1, "x"), b: Both<number, string> = new Pair(2, "y");
console.log(l.label(3), b.first + 1, b.second.length, show(new Pair(true, null)));
const n: Holds<number | null> = new Box<number | null>(null); console.log(n.get()); n.set(4); console.log(n.item);
const o: Holds<{ x: number }> = new Box({ x: 5 }); console.log(o.item.x, o.get().x);
const xs: Holds<number[]> = new Box([1, 2]); xs.get().push(3); console.log(xs.item.join());
const t: Holds<string> = new Text("t"); console.log(t.get());
const loud: Holds<boolean> = new Loud(false); console.log(loud.get(), loud.item);
class Mine extends Box<number> { override get(): number { return this.item * 100; } }
const m: Holds<number> = new Mine(2); console.log(m.get(), m.item);
const u: Holds<number> | null = h.item > 0 ? new Box(8) : null; console.log(u?.get());
const q: Maybe<number> = new Named(5); console.log(q.value, q.all.length, q.pick?.(1), q.note);
q.value = undefined; console.log(q.value);
const f = <T>(x: T): Holds<T> => new Box(x); console.log(f(3).get(), f("k").item);
class Kept { constructor(readonly n: number) { } }
const k: Holds<Kept> = new Box(new Kept(6)); console.log(k.get().n, k instanceof Box);
//@ Lib/a.ts
export interface Holds<T> { item: T; get(): T; set(x: T): void; }
export interface Labelled { label(n: number): string; }
export interface Both<A, B> extends Labelled { readonly first: A; second: B; }
export interface Maybe<T> { value?: T; readonly all: readonly T[]; pick?(i: number): T; readonly note?: string; }
export class Box<T> implements Holds<T> { constructor(public item: T) { } get(): T { return this.item; } set(x: T): void { this.item = x; } }
export class Text extends Box<string> { }
export class Loud<T> extends Box<T> { }
export class Pair<A, B> implements Labelled, Both<A, B> { constructor(readonly first: A, public second: B) { } label(n: number): string { return "pair" + n; } }
export class Named<T> implements Maybe<T> { readonly note?: string; value?: T; all: T[]; constructor(v: T) { this.value = v; this.all = [v]; } pick(i: number): T { return this.all[i - 1]; } }
export function total(xs: Holds<number>[]): number { let n = 0; for (const x of xs) n += x.get(); return n; }
export function show(x: Labelled): string { return x.label(0); }
//= 30 30 35
//= z,b
//= pair3 3 1 pair0
//= null
//= 4
//= 5 5
//= 1,2,3
//= t
//= false false
//= 200 2
//= 8
//= 5 1 5 undefined
//= undefined
//= 3 k
//= 6 true

//# a generic library class satisfies an additional local interface
import { Box, type Holds } from "Lib/a.ts";
interface Other { item: number; }
const h: Other = new Box(1);
console.log(h.item);
//@ Lib/a.ts
export interface Holds<T> { item: T; }
export class Box<T> implements Holds<T> { constructor(public item: T) { } }
//= 1

//# an interface with a generic method that a library's generic class names
import { Box, type Maps } from "Lib/a.ts";
const h: Maps<number> = new Box(1);
console.log(h.map(x => x + 1));
//@ Lib/a.ts
export interface Maps<T> { map<U>(f: (x: T) => U): U; }
export class Box<T> implements Maps<T> { constructor(public item: T) { } map<U>(f: (x: T) => U): U { return f(this.item); } }
//= 2

//# the linked program can form an interface view of a generic class
import { Box, type Holds } from "Lib/a.ts";
const h: Holds = new Box(1);
console.log(h.item);
//@ Lib/a.ts
export interface Holds { item: number; }
export class Box<T> { constructor(public item: T) { } }
//= 1

//# a static method of a library's class is read as a value
// spec: CMP-HIL-014(1)
import { C, D, Box, apply, same, kept } from "Lib/a.ts";
const twice = C.twice, f: (x: number) => number = C.twice, own = () => C.own();
console.log(twice(2), f(3), apply(C.twice, 5), [1, 2].map(C.next).join(), own());
console.log(C.twice === f, same(C.twice), D.twice === C.twice, kept() === C["twice"]);
const { twice: taken } = C, table = { go: C.twice, k: Box.half };
console.log(taken(6), taken === C.twice, table.go(7), table.k(9));
C.note("a"); const note = C.note; note("c");
class Mine extends C { static mine(): (x: number) => number { return this.twice; } }
console.log(Mine.twice(4), Mine.mine()(1), Mine.twice === twice, (C.twice)(1));
const maybe: ((x: number) => number) | null = f(1) > 0 ? C.twice : null; console.log(maybe?.(8));
//@ Lib/a.ts
export class C {
    static n = 7;
    static twice(x: number): number { return x * 2; }
    static next(x: number): number { return x + 1; }
    static own(): number { return this.n; }
    static note(s: string): void { console.log(s); }
}
export class D extends C { }
export class Box<T> { constructor(public item: T) { } static half(x: number): number { return x / 2; } }
export function apply(f: (x: number) => number, x: number): number { return f(x); }
export function same(f: (x: number) => number): boolean { return f === C.twice; }
export function kept(): (x: number) => number { return C.twice; }
//= 4 6 10 2,3 7
//= true true true true
//= 12 true 14 4.5
//= a
//= c
//= 8 2 true 2
//= 16

//# a static generic method that ignores its receiver can be called as a value
import { C } from "Lib/a.ts";
const f = C.f;
console.log(f(1));
//@ Lib/a.ts
export class C { static f<T>(x: T): T { return x; } }
//= 1

//# level 3 a pattern takes a static method that has a default
import { C } from "Lib/a.ts";
const { f } = C;
console.log(f(1), f(1, 4), f === C.f);
//@ Lib/a.ts
export class C { static f(x: number, y = 1): number { return x + y; } }
//= 2 5 true

//# a library's object goes as a member that the program's type has readonly with a wider interface
import { make, bump, type Narrow, type Wide } from "Lib/a.ts";
interface Holder { held: Narrow; more: Narrow | null; }
interface View { readonly held: Wide; readonly more: Wide | null; }
class Kept { constructor(readonly held: Narrow, readonly more: Narrow | null) { } }
const made = make(), h: Holder = { held: made, more: null }, v: View = h, k: View = new Kept(make(), made);
bump(made);
console.log(v.held.a, v.more === null, v.held === made, k.held.a, k.more?.a);
h.held = { a: 9, b: "own" }; h.more = made; console.log(v.held.a, v.more?.a);
//@ Lib/a.ts
export interface Wide { a: number; }
export interface Narrow extends Wide { b: string; }
class Made implements Narrow { a = 1; b = "b"; }
export function make(): Narrow { return new Made(); }
export function bump(n: Narrow): void { n.a++; }
//= 2 true true 1 2
//= 9 2

//# a linked class supports a wider readonly view through a record
import { make, type Narrow } from "Lib/a.ts";
interface Wide { readonly a: number; }
interface View { readonly held: Wide; }
const own: View = { held: { a: 3, b: "own" } as Narrow }; const h: { held: Narrow } = { held: make() }, v: View = h;
console.log(v.held.a + own.held.a);
//@ Lib/a.ts
export interface Narrow { a: number; b: string; }
class Made implements Narrow { a = 1; b = "b"; }
export function make(): Narrow { return new Made(); }
//= 4

//# a method inherited from an instantiation through another project's closed class
import { Text } from "Lib/a.ts";
console.log(new Text("a").get());
//@ Lib/a.ts
export class Box<T> { constructor(public item: T) { } get(): T { return this.item; } }
export class Text extends Box<string> { }
//= a

//# a library constraint names the required class even when the argument is inferred
import { read } from "Library/tag.ts";
class Other { n = 7; }
console.log(read(new Other()));
//@ Library/tag.ts
export class Tag { n = 1; }
export function read<T extends Tag>(t: T): number { return t.n; }
//! Using a plain object as a class instance is not in Caldril at level 4. The source type is 'Other' and the destination is 'Tag'. Construct an instance with new.

//# A field that a symbol names is one member in a library's class and in a class that overrides it
import { a, b, Base, Middle } from "Library/keyed.ts";
class Sub extends Middle { override [b]: string = "sub"; both(): string { return this[b] + this[a]; } }
const s = new Sub();
console.log(s.first(), s.second(), s.middle(), s.both(), s[a], s[b]);
const base: Base = s; base[a] = 3; s[b] = "z";
console.log(s.first(), s.second(), s.both(), new Middle()[a]);
class Plain extends Base { bump(): void { this[a]++; } }
const p = new Plain(); p.bump(); console.log(p[a], p.first());
//@ Library/keyed.ts
export const a: unique symbol = Symbol("key");
export const b: unique symbol = Symbol("key");
export class Base { [a]: number = 1; [b]: string = "b"; first(): number { return this[a]; } second(): string { return this[b]; } }
export class Middle extends Base { override [a]: number = 20; middle(): number { return this[a]; } }
//= 20 sub 20 sub20 20 sub
//= 3 z z3 20
//= 2 2

//# alone A method that a symbol names is overridden across libraries
import { key, other, Base } from "Library/called.ts";
const mine: unique symbol = Symbol("mine");
class Sub extends Base { [mine](): number { return 7; } override [key](): number { return 2; } override [Symbol.dispose](): void { console.log("sub"); } }
const s = new Sub(); const b: Base = s;
console.log(s.call(), s[key](), s[other](), s[mine](), b[key](), b[other]());
s.end();
//@ Library/called.ts
export const other: unique symbol = Symbol("other");
export const key: unique symbol = Symbol("key");
export class Base {
  [other](): number { return 10; }
  [key](): number { return 1; }
  [Symbol.dispose](): void { console.log("base"); }
  call(): number { return this[key](); }
  end(): void { this[Symbol.dispose](); }
}
//= 2 2 10 7 2 10
//= sub

//# `in` asks a library's object whether its class implements an optional method
import { A } from "Library/optional.ts";
class B extends A { override m(): number { return 2; } } class C extends A { }
const a: A = new A(); const b: A = new B(); const c: A = new C();
console.log("m" in a, "m" in b, "m" in c);
//@ Library/optional.ts
export class A { m?(): number; }
//= false true false

//# A library's class with overloaded constructors is constructed by each overload
import { O, G, H } from "Lib/library.ts";
console.log(new O(1).v, new O("a", 2).v);
console.log(new G<number>().v, new G("q", 4).v, new G(5, 6).v);
console.log(new H({ x: 1 }).v, new H({ y: "s" }).v);
//@ Lib/library.ts
export class O { v: string; constructor(a: number); constructor(a: string, b: number); constructor(a: number | string, b?: number) { this.v = typeof a + String(a) + (b ?? "-"); } }
export class G<T> { v: string; constructor(); constructor(a: T, n: number); constructor(a?: T, n?: number) { this.v = a === undefined ? "none" : String(n); } }
export class H { v: string; constructor(o: { x: number }); constructor(o: { y: string }); constructor(o: { x: number } | { y: string }) { this.v = "x" in o ? "x" + o.x : "y" + o.y; } }
//= number1- stringa2
//= none 4 6
//= x1 ys

//# An exported class that has a base class or type parameters may override a method that has type parameters of its own
import { A, B, make } from "Lib/lib.ts";
const xs: A[] = [new A(), new B(), make()];
for (const x of xs) console.log(x.m(3), x.m("s"), x.twice([1]).length);
const b: B = new B(); console.log(b.m(true));
//@ Lib/lib.ts
export class A { m<T>(x: T): T { console.log("A.m"); return x; } twice<T>(x: T): T { return this.m(this.m(x)); } }
export class B extends A { override m<T>(x: T): T { console.log("B.m"); return super.m(x); } }
class C extends B { override m<T>(x: T): T { console.log("C.m"); return x; } }
export function make(): B { return new C(); }
//= A.m
//= A.m
//= A.m
//= A.m
//= 3 s 1
//= B.m
//= A.m
//= B.m
//= A.m
//= B.m
//= A.m
//= B.m
//= A.m
//= 3 s 1
//= C.m
//= C.m
//= C.m
//= C.m
//= 3 s 1
//= B.m
//= A.m
//= true

//# level 4 A linked generic array result has no guaranteed first item
// spec: CMP-HIL-005(2,6), CMP-HIL-006(1)
import { A, B, make } from "Lib/lib.ts";
console.log(new A(1).m("x").length, new B<number>(2).m("x").length, make("k").m(4).length);
const b: A<string> = new B("q"); console.log(b.pair("q", 5)[0]! + 1);
//@ Lib/lib.ts
export class A<K> { constructor(readonly k: K) {} m<T>(x: T): T[] { return [x]; } pair<T>(k: K, x: T): T[] { return this.k === k ? [x] : []; } }
export class B<K> extends A<K> { override m<T>(x: T): T[] { return [x, x]; } override pair<T>(k: K, x: T): T[] { console.log("B.pair"); return super.pair(k, x); } }
class C extends A<string> { override m<T>(x: T): T[] { return [x, x, x]; } }
export function make(k: string): A<string> { return new C(k); }
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.

//# level 3 in a generic class, by a generic class and by a closed one
// spec: CMP-HIL-005(2,6), CMP-HIL-006(1)
import { A, B, make } from "Lib/lib.ts";
console.log(new A(1).m("x").length, new B<number>(2).m("x").length, make("k").m(4).length);
const b: A<string> = new B("q"); console.log(b.pair("q", 5)[0]! + 1);
//@ Lib/lib.ts
export class A<K> { constructor(readonly k: K) {} m<T>(x: T): T[] { return [x]; } pair<T>(k: K, x: T): T[] { return this.k === k ? [x] : []; } }
export class B<K> extends A<K> { override m<T>(x: T): T[] { return [x, x]; } override pair<T>(k: K, x: T): T[] { console.log("B.pair"); return super.pair(k, x); } }
class C extends A<string> { override m<T>(x: T): T[] { return [x, x, x]; } }
export function make(k: string): A<string> { return new C(k); }
//= 1 2 3
//= B.pair
//= 6

//# Check the first pair element returned through the generic base
// spec: CMP-HIL-005(2,6), CMP-HIL-006(1)
import { A, B, make } from "Lib/lib.ts";
console.log(new A(1).m("x").length, new B<number>(2).m("x").length, make("k").m(4).length);
const b: A<string> = new B("q"); console.log((b.pair("q", 5).at(0) ?? 0) + 1);
//@ Lib/lib.ts
export class A<K> { constructor(readonly k: K) {} m<T>(x: T): T[] { return [x]; } pair<T>(k: K, x: T): T[] { return this.k === k ? [x] : []; } }
export class B<K> extends A<K> { override m<T>(x: T): T[] { return [x, x]; } override pair<T>(k: K, x: T): T[] { console.log("B.pair"); return super.pair(k, x); } }
class C extends A<string> { override m<T>(x: T): T[] { return [x, x, x]; } }
export function make(k: string): A<string> { return new C(k); }
//= 1 2 3
//= B.pair
//= 6

//# below an unexported base class, abstract, with two type parameters and with no result
import { type A, B, type S, Sq } from "Lib/lib.ts";
const s: S = new Sq(); console.log(s.map(3, n => "v" + n)); s.each([1, 2], x => console.log(x));
const a: A = new B(); console.log(a.m(3), a.z);
//@ Lib/lib.ts
class Z { z: number = 1; }
export class A extends Z { m<T>(x: T): T { return x; } }
export class B extends A { override m<T>(x: T): T { console.log("B"); return x; } }
export abstract class S { abstract map<T, U>(x: T, f: (x: T) => U): U; each<T>(xs: T[], f: (x: T) => void): void { for (const x of xs) f(x); } }
export class Sq extends S { map<T, U>(x: T, f: (x: T) => U): U { return f(x); } override each<T>(xs: T[], f: (x: T) => void): void { for (const x of xs) { f(x); f(x); } } }
//= v3
//= 1
//= 1
//= 2
//= 2
//= B
//= 3 1

//# with a default, a constraint, an absent result and a promise
import { type A, B } from "Lib/lib.ts";
const a: A = new B(); console.log(a.d(3), a.d(3, 4), a.name({ name: "n" }), a.opt(3) ?? "none", a.opt("a") ?? "none");
console.log(await a.later(5) + 1);
//@ Lib/lib.ts
class Z { z: number = 1; }
export class A extends Z { d<T>(x: T, n: number = 2): string { return "A" + n; } name<T extends { name: string }>(x: T): string { return x.name; } opt<T>(x: T): T | undefined { return x; } async later<T>(x: T): Promise<T> { return x; } }
export class B extends A { override d<T>(x: T, n: number = 7): string { return "B" + n; } override name<T extends { name: string }>(x: T): string { return "B" + x.name; } override opt<T>(x: T): T | undefined { return undefined; } override async later<T>(x: T): Promise<T> { console.log("B"); return x; } }
//= B7 B4 Bn none none
//= B
//= 6

//# A generic method read by its library can be overridden by a client
import { f, B } from "Lib/lib.ts";
console.log(f(new B()));
//@ Lib/lib.ts
export class A<K> { k: K | undefined; m<T>(x: T): T { console.log("A"); return x; } }
export class B extends A<number> { override m<T>(x: T): T { console.log("B"); return x; } }
export function f(a: A<number>): string { const g = a.m; return g("x") + g(1); }
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.

//# level 3 A detached generic override without a receiver still runs in its library
import { f, B } from "Lib/lib.ts";
console.log(f(new B()));
//@ Lib/lib.ts
export class A<K> { k: K | undefined; m<T>(x: T): T { console.log("A"); return x; } }
export class B extends A<number> { override m<T>(x: T): T { console.log("B"); return x; } }
export function f(a: A<number>): string { const g = a.m; return g("x") + g(1); }
//= B
//= B
//= x1

//# A generic arrow dispatches on the actual receiver in the library
import { f, B } from "Lib/lib.ts";
console.log(f(new B()));
//@ Lib/lib.ts
export class A<K> { k: K | undefined; m<T>(x: T): T { console.log("A"); return x; } }
export class B extends A<number> { override m<T>(x: T): T { console.log("B"); return x; } }
export function f(a: A<number>): string { const g = <T>(x: T) => a.m(x); return g("x") + g(1); }
//= B
//= B
//= x1

//# through an interface of the library
import { B, viaShape, type S } from "Lib/lib.ts";
console.log(viaShape(new B(), 2)); const s: S = new B(); console.log(s.m("a").length);
//@ Lib/lib.ts
export interface S { m<T>(x: T): T[]; }
class Z { z = 1; }
export class A extends Z implements S { m<T>(x: T): T[] { return [x]; } n<T>(x: T): number { return this.m("t").length + this.m(x).length; } }
export class B extends A { override m<T>(x: T): T[] { return [x, x]; } }
export function viaShape(s: S, n: number): number { return s.m(n).length + new B().n(true); }
//= 6
//= 2

//# with overloads
import { type A, B } from "Lib/lib.ts";
const a: A = new B(); console.log(a.m(3), a.m("x", 2));
//@ Lib/lib.ts
class Z { z = 1; }
export class A extends Z { m<T>(x: T): string; m<T>(x: T, n: number): string; m<T>(x: T, n = 0): string { return "A" + n; } }
export class B extends A { override m<T>(x: T, n = 0): string { return "B" + n; } }
//= B0 B2

//# called by a generic function of the importer and through an optional call
import { type A, B } from "Lib/lib.ts";
function g<U>(a: A, u: U): U { return a.m(u); }
const a: A | undefined = [new B()].pop(); console.log(g(new B(), "u"), a?.m(3), a?.run(() => 4)); a?.run(() => {});
//@ Lib/lib.ts
class Z { z = 1; }
export class A extends Z { m<T>(x: T): T { return x; } run<T>(f: () => T): T { return f(); } }
export class B extends A { override m<T>(x: T): T { console.log("B"); return x; } override run<T>(f: () => T): T { console.log("run"); return super.run(f); } }
//= B
//= B
//= run
//= u 3 4
//= run

//# in a generic class over a class that is not exported
import { P, type Q, mk } from "Lib/lib.ts";
const p: P<number> = new P<number>([1]); console.log(p.conv(x => x + 1).length); const q: Q = mk(); console.log(q.conv(x => x + 1).length, q.conv(x => "s").at(0));
//@ Lib/lib.ts
class Base<E> { constructor(readonly es: E[]) {} conv<R>(f: (e: E) => R): R[] { return this.es.map(f); } }
export class P<E> extends Base<E> { override conv<R>(f: (e: E) => R): R[] { return [...super.conv(f), ...super.conv(f)]; } }
export class Q extends P<number> { override conv<R>(f: (e: number) => R): R[] { return this.es.slice(1).map(f); } }
export function mk(): Q { return new Q([1, 2, 3]); }
//= 2
//= 2 s

//# an exported method with seventeen type parameters dispatches to its override
import { A, B } from "Lib/lib.ts";
const base: A = new B(); console.log(base.m("ok"));
//@ Lib/lib.ts
class Z { z: number = 1; }
export class A extends Z { m<T, U, V, W, X, A, B, C, D, E, F, G, H, I, J, K, L>(x: T): T { return x; } }
export class B extends A { override m<T, U, V, W, X, A, B, C, D, E, F, G, H, I, J, K, L>(x: T): T { return x; } }
//= ok

//# a generic override joins items through its base
import { A, B } from "Lib/lib.ts";
const a: A = new B(); console.log(a.m([3, 4]));
//@ Lib/lib.ts
class Z { z = 1; }
export class A extends Z { m<T>(x: T[]): string { return ""; } }
export class B extends A { override m<T>(x: T[]): string { return x.join(); } }
//= 3,4

//# A class may extend a library's class that has a method with type parameters of its own
import { A } from "Lib/lib.ts";
class Mine extends A { own(): number { return this.m(1) + this.k; } }
const x = new Mine(); console.log(x.own(), x.m("s"), x.each([1, 2])); const a: A = x; console.log(a.m(true), x instanceof A);
//@ Lib/lib.ts
export class A { k = 4; m<T>(x: T): T { return x; } each<T>(xs: T[]): number { return xs.length + this.plain(); } plain(): number { return 1; } }
//= 5 s 3
//= true true

//# a class whose method the library overrides
import { A, B, call } from "Lib/lib.ts";
class Mine extends A { override plain(): number { return 7; } }
class Mine2 extends B { }
console.log(new Mine().m(1), new Mine2().m("s"), call(new Mine()), call(new Mine2()));
//@ Lib/lib.ts
class Z { z = 1; }
export class A extends Z { m<T>(x: T): T { console.log("A"); return x; } plain(): number { return 1; } }
export class B extends A { override m<T>(x: T): T { console.log("B"); return x; } }
export function call(a: A): number { return a.m(a.plain()); }
//= A
//= B
//= A
//= B
//= 1 s 7 1

//# a class whose override the library does not export
import { A, make } from "Lib/lib.ts";
class Mine extends A { x = 2; }
console.log(new Mine().m(1), make().m(2)); const a: A = new Mine(); console.log(a.m(3));
//@ Lib/lib.ts
export class A { m<T>(x: T): T { console.log("A"); return x; } }
class B extends A { override m<T>(x: T): T { console.log("B"); return x; } }
export function make(): A { return new B(); }
//= A
//= B
//= 1 2
//= A
//= 3

//# level 3 a generic class
import { G } from "Lib/lib.ts";
class Mine extends G<number> { sum(): number { return this.es.length + this.conv(x => x + 1)[0]!; } }
class Open<T> extends G<T> { }
console.log(new Mine([1, 2]).sum(), new Mine([5]).conv(x => "v" + x)[0], new Open(["o"]).conv(x => x + "!")[0]);
//@ Lib/lib.ts
export class G<E> { constructor(readonly es: E[]) {} conv<R>(f: (e: E) => R): R[] { return this.es.map(f); } }
//= 4 v5 o!

//# through a library between, and with 'super'
import { Mid, use } from "Mid/mid.ts";
class Leaf extends Mid<string> { both(): string { return (super.wrap("s").at(0) ?? "_") + this.wrap(3).length; } }
class Low extends Leaf { override plain(): number { return 9; } again(): number { return super.wrap(true).length; } }
const l = new Low("k"); console.log(l.both(), l.again(), use(l), l.k, l.id([1]).length);
//@ Lib/lib.ts
export class Base { wrap<T>(x: T): T[] { return [x]; } plain(): number { return 1; } }
class Hidden extends Base { override wrap<T>(x: T): T[] { return [x, x]; } }
export function hidden(): Base { return new Hidden(); }
//@ Mid/mid.ts
import { Base } from "Lib/lib.ts";
export class Mid<K> extends Base { constructor(readonly k: K) { super(); } id<T>(x: T): T { return x; } }
export function use(b: Base): number { return b.wrap(1).length + b.plain(); }
//= s1 1 10 k 1

//# level 3 called through an optional chain, a type parameter and overloads
import { Base } from "Lib/lib.ts";
class Mine extends Base { }
function g<M extends Mine>(m: M): number { return m.wrap(1).length; }
const m: Mine | undefined = [new Mine()].pop();
console.log(m?.wrap(2)[0], g(new Mine()), m!.o(1), m!.o(1, 5));
//@ Lib/lib.ts
export class Base { wrap<T>(x: T): T[] { return [x]; } o<T>(x: T): string; o<T>(x: T, n: number): string; o<T>(x: T, n = 2): string { return "o" + n; } }
//= 2 1 o2 o5

//# beside a method of its own with type parameters, overridden in the program
import { Base } from "Lib/lib.ts";
class Mine extends Base { other<T>(x: T): T { return x; } }
class Under extends Mine { override other<T>(x: T): T { console.log("U"); return super.other(x); } }
const m: Mine = new Under(); console.log(m.other(1), m.wrap(1).length);
//@ Lib/lib.ts
export class Base { wrap<T>(x: T): T[] { return [x]; } }
//= U
//= 1 1

//# a program implements a library's abstract method that has type parameters of its own, and the library calls it
import { Expr, Num, type Visitor, show, twice } from "Lib/lib.ts";
class Neg extends Expr { constructor(readonly of: Expr) { super(); } override accept<R>(v: Visitor<R>): R { return v.other("-" + show(this.of)); } }
class Loud extends Neg { override accept<R>(v: Visitor<R>): R { console.log("loud"); return super.accept(v); } }
const depth: Visitor<number> = { num: () => 1, other: s => s.length };
console.log(show(new Neg(new Num(4))), new Neg(new Num(4)).accept(depth), twice(new Loud(new Num(5))).join());
const e: Expr = new Loud(new Num(1)); console.log(e.accept(depth), new Num(3).accept(depth));
//@ Lib/lib.ts
export interface Visitor<R> { num(n: number): R; other(s: string): R }
export abstract class Expr { abstract accept<R>(v: Visitor<R>): R; text(): string { return this.accept<string>({ num: n => `${n}`, other: s => `(${s})` }); } }
export class Num extends Expr { constructor(readonly n: number) { super(); } override accept<R>(v: Visitor<R>): R { return v.num(this.n); } }
export function show(e: Expr): string { return e.text(); }
export function twice(e: Expr): string[] { return [e.text(), e.text()]; }
//= loud
//= loud
//= (-4) 2 (-5),(-5)
//= loud
//= 2 1

//# level 3 an abstract method that no class of the library writes, in a class without a base and in a generic one
import { Store, Source, use, sum } from "Lib/lib.ts";
class Memory extends Store { private readonly of = new Map<string, unknown>(); override put<T>(k: string, x: T): T { this.of.set(k, x); return x; } get size(): number { return this.of.size; } }
class Nums extends Source<number> { override map<R>(f: (x: number) => R): R[] { return [1, 2].map(f); } }
class Items<K> extends Source<K> { constructor(readonly ks: K[]) { super(); } override map<R>(f: (x: K) => R): R[] { return this.ks.map(f); } }
const m = new Memory(); console.log(use(m), m.size, sum(new Nums()), sum(new Items([5, 6])), new Items(["a"]).map(x => x + "!")[0], new Items(["a"]).count());
//@ Lib/lib.ts
export abstract class Store { abstract put<T>(k: string, x: T): T; }
export abstract class Source<E> { abstract map<R>(f: (x: E) => R): R[]; count(): number { return this.map(x => [x]).length; } }
export function use(s: Store): string { return s.put("a", "x") + s.put("b", 3) + (s.put("c", [1])[0]! + 1); }
export function sum(s: Source<number>): number { return s.map(x => x * 2).reduce((a, b) => a + b, 0); }
//= x32 3 6 22 a! 1

//# an override of a method that the library overrides itself, and one through a library between
import { A, B, call } from "Lib/lib.ts";
import { Mid, run } from "Mid/mid.ts";
class Mine extends B { override m<T>(x: T): T { console.log("Mine"); return super.m(x); } }
class Low extends Mid { override m<T>(x: T): T { console.log("Low"); return x; } }
class Under extends Low { }
console.log(call(new Mine()), call(new Low()), run(new Under()), new Mine().m("s"));
//@ Lib/lib.ts
export class A { m<T>(x: T): T { console.log("A"); return x; } }
export class B extends A { override m<T>(x: T): T { console.log("B"); return x; } }
export function call(a: A): number { return a.m(1); }
//@ Mid/mid.ts
import { A, call } from "Lib/lib.ts";
export class Mid extends A { override m<T>(x: T): T { console.log("Mid"); return super.m(x); } }
export function run(m: Mid): number { return call(m) + m.m(2); }
//= Mine
//= B
//= Low
//= Low
//= Low
//= Mine
//= B
//= 1 1 3 s

//# an override accepts a wider argument and gives a narrower result
import { A } from "Lib/lib.ts";
class Mine extends A { override m<T>(x: T, n: string | number): number { return typeof n === "number" ? n : 0; } }
console.log(new Mine().m("", 1));
//@ Lib/lib.ts
export abstract class A { abstract m<T>(x: T, n: number): number | string; }
//= 1

//# an instance of a program's class that inherits such a method is viewed as an object type that has it
import { Base, G, Shown } from "Lib/lib.ts";
interface W { wrap<T>(x: T): T[]; }
interface Maps { map<R>(f: (x: number) => R): R[]; readonly of: number[]; }
class Mine extends Base { x = 1; }
class Low extends Mine { y = 2; }
class Doubled extends Base { override wrap<T>(x: T): T[] { return [x, x, x]; } }
class Nums extends G<number> { }
const w: W = new Mine(); const wrap = <T>(x: T) => w.wrap(x);
console.log(w.wrap(2).at(0), w.wrap("s").length, wrap(true).at(0));
const ws: W[] = [new Low(), new Doubled()]; for (const v of ws) console.log(v.wrap(1).length);
const m: Maps = new Nums([1, 2, 3]); console.log(m.map(x => `<${x}>`).join(), m.map(x => x + 1).length, m.of.length);
class Loud extends Shown { } const l: W = new Loud(); console.log(l.wrap(4).at(0));
function seen(x: Mine): number { const v: W = x; return v.wrap(0).length; }
class Four extends Mine { override wrap<T>(x: T): T[] { return [...super.wrap(x), x, x, x]; } }
console.log(seen(new Four()), seen(new Low()));
//@ Lib/lib.ts
export class Base { wrap<T>(x: T): T[] { return [x]; } }
class Hidden extends Base { override wrap<T>(x: T): T[] { return [x, x]; } }
export function hidden(): Base { return new Hidden(); }
export class G<E> { constructor(readonly of: E[]) {} map<R>(f: (x: E) => R): R[] { return this.of.map(x => f(x)); } }
export class Shown { wrap<T>(x: T): T[] { console.log("shown"); return [x]; } }
//= 2 1 true
//= 1
//= 3
//= <1>,<2>,<3> 3 3
//= shown
//= 4
//= 4 1

//# a generic subclass can provide its inherited method through an interface
import { Base } from "Lib/lib.ts";
interface W { wrap<T>(x: T): T[]; }
class Mine<K> extends Base { k?: K; }
const w: W = new Mine<string>(); console.log(w.wrap(2).at(0));
//@ Lib/lib.ts
export class Base { wrap<T>(x: T): T[] { return [x]; } }
//= 2

//# An exported generic function may use values of an unconstrained type parameter as keys of a `Map` or elements of a `Set`
import { count, distinct, Index } from "Lib/keys.ts";
class P { constructor(readonly n: number) {} }
const p = new P(1);
const by = count([NaN, NaN, 0, -0]);
console.log(by.size, by.get(NaN), by.get(0));
console.log(distinct(["a", "b", "a" + ""]).length, distinct([p, new P(1), p]).length, distinct([null, undefined, null, 1, "1", true]).length);
console.log(distinct<bigint>([1n, 2n - 1n]).length, distinct([[1], [1]]).length);
const index = new Index<string | number, P>(); index.put(1, p).put("1", new P(2));
console.log(index.at(1)?.n, index.at("1")?.n, index.at("x")?.n);
//@ Lib/keys.ts
function present<T>(key: T): boolean { return new Set<T>([key]).has(key); }
export function count<K>(keys: readonly K[]): Map<K, number> { const by = new Map<K, number>(); for (const key of keys) by.set(key, (by.get(key) ?? 0) + 1); return by; }
export function distinct<T>(xs: readonly T[]): T[] { const seen = new Set<T>(); return xs.filter(x => { if (seen.has(x)) return false; seen.add(x); return present(x); }); }
export class Index<K, V> { private readonly rows = new Map<K, V>(); put(key: K, value: V): this { this.rows.set(key, value); return this; } at(key: K): V | undefined { return this.rows.get(key); } }
//= 2 2 2
//= 2 2 5
//= 1 2
//= 1 2 undefined

//# with a stored generic function, a method and another collection as the value
import { groups, Keys } from "Lib/keys.ts";
const g = groups([1, 2, 3], x => x === 2 ? null : x % 2);
console.log(g.size, g.get(1)?.join(), g.get(null)?.join());
const own = <T>(x: T): boolean => Keys.one(x).has(x);
console.log(own("a"), own(NaN), [...new Keys().both(1, 2)].join());
//@ Lib/keys.ts
export function groups<T, K>(xs: readonly T[], key: (x: T) => K): Map<K, T[]> { const by = new Map<K, T[]>(); for (const x of xs) { const k = key(x); const row = by.get(k); if (row === undefined) by.set(k, [x]); else row.push(x); } return by; }
export class Keys { static one<T>(x: T): Set<T> { return new Set([x]); } both<T>(a: T, b: T): Set<T> { return new Set([a, b]); } }
//= 2 1,3 2
//= true true 1,2

//# level 3 An exported generic function takes an array of a narrower element type than its constraint names
import { first, count, both, twice, same, sum } from "Lib/lib.ts";
const ns = [1, 2]; const ss: readonly string[] = ["a"]; const mixed: (string | number)[] = ["m", 5];
console.log(first(ns), first(ss), first(mixed), count(ns), count(["x"] as const), twice(ns).length);
console.log(both(ns, ss), same(ns) === ns, sum(ns), sum([1, "2"]), first<number[]>([7]));
//@ Lib/lib.ts
type Row = readonly (string | number)[];
export function first<T extends Row>(xs: T): T[number] { return xs[0]!; }
export function count<T extends Row>(xs: T): number { let n = 0; for (const x of xs) n += typeof x === "number" ? 10 : 1; return n; }
export function both<T extends Row, U extends Row>(a: T, b: U): string { return `${first(a)}|${b[0]!}|${b.length}`; }
export function twice<T extends Row>(xs: T): (string | number)[] { return [...xs, ...xs]; }
export function same<T extends Row>(xs: T): T { return xs.length > 0 ? xs : xs; }
export function sum<T extends Row>(xs: T): number { return xs.map(x => Number(x)).reduce((a, b) => a + b, 0); }
//= 1 a m 20 1 4
//= 1|a|1 true 3 3 7

//# of objects and of classes that the program declares
import { total, speak, any } from "Lib/lib.ts";
class Dog { constructor(readonly name: string) {} }
class P { a = 3; b = 1; }
console.log(total([{ a: 1, b: "x" }, { a: 2, b: "y" }]), total([new P()]), any([1, 2]), any(["q"]), any([undefined, 1]));
console.log(speak([new Dog("rex")]));
//@ Lib/lib.ts
export function total<T extends readonly { a: number }[]>(xs: T): number { let n = 0; for (const x of xs) n += x.a; return n; }
export function speak<T extends readonly { readonly name: string }[]>(xs: T): string { return xs.map(x => x.name).join(); }
export function any<T extends readonly unknown[]>(xs: T): string { return typeof xs[0]; }
//= 3 3 number string undefined
//= rex

//# of a library's own classes
import { Animal, Cat, names } from "Lib/lib.ts";
console.log(names([new Cat("c"), new Cat("d")]), names([new Animal("a"), new Cat("e")]));
//@ Lib/lib.ts
export class Animal { constructor(readonly name: string) {} }
export class Cat extends Animal {}
export function names<T extends readonly Animal[]>(xs: T): string { return xs.map(x => x.name).join(); }
//= c,d a,e

//# handed on by a generic function of the importer
import { first } from "Lib/lib.ts";
function outer<T extends readonly (string | number)[]>(xs: T): T[number] | undefined { return first(xs); }
function deep<T extends readonly number[]>(xs: T): T[number] | undefined { return outer(xs); }
console.log(outer([3]), outer(["z"]), deep([4]));
//@ Lib/lib.ts
export function first<T extends readonly (string | number)[]>(xs: T): T[number] | undefined { return xs[0]; }
//= 3 z 4

//# through another library
import { via } from "Mid/mid.ts";
console.log(via([3]), via(["z"]));
//@ Lib/lib.ts
export function first<T extends readonly (string | number)[]>(xs: T): T[number] | undefined { return xs[0]; }
//@ Mid/mid.ts
import { first } from "Lib/lib.ts";
export function via<T extends readonly (string | number)[]>(xs: T): T[number] | undefined { return first(xs); }
//= 3 z

//# level 3 in functions that call each other, and with an absent array
import { len, a } from "Lib/lib.ts";
console.log(len([1, 2, 3], 2), len(undefined, 1), a([1]), a(["k"]));
//@ Lib/lib.ts
type Row = readonly (string | number)[];
export function len<T extends Row>(xs: T | undefined, n: number): number { return n === 0 ? xs?.length ?? 0 : len(xs, n - 1) + (xs ? xs.length : 0); }
export function a<T extends Row>(xs: T): string { return xs.length > 5 ? "" : b(xs); }
export function b<T extends Row>(xs: T): string { return xs.length > 5 ? a(xs) : String(xs[0]); }
//= 9 0 1 k

//# level 3 beside a library function that is also held as a value, and with a default parameter
import { f, use, o } from "Lib/lib.ts";
console.log(use(), f(["a"]), o(["b"]));
//@ Lib/lib.ts
type Texts = readonly string[];
export function f<T extends Texts>(xs: T): string { return xs[0]!; }
const h: <T extends Texts>(xs: T) => string = f;
export function use(): string { return h(["v"]); }
export function o<T extends Texts>(xs: T, n = 0): string { return xs[n]!; }
//= v a b

//# level 3 an element used as its constraint says, in the library and in the program
import { word, plus, first, item } from "Lib/lib.ts";
console.log(word(["a", 1]), plus([1]), `${first([1])}`, item([{ n: 1, m: 2 }]).m, item([{ n: 1 }]).n);
//@ Lib/lib.ts
type Row = readonly (string | number)[];
export function first<T extends Row>(xs: T): T[number] { return xs[0]!; }
export function item<T extends readonly { n: number }[]>(xs: T): T[number] { return xs[0]!; }
export function word<T extends Row>(xs: T): string { const f = first(xs); return `${f}!` + (f === "a"); }
export function plus<T extends readonly number[]>(xs: T): number { const y: T[number] = first(xs); const z: number = y; return z + item([{ n: z }]).n + y * 2; }
//= a!true 4 1 2 1

//# level 3 a library stores the elements of the array it is given, at each caller's element type
import { keep, last, copy, ends, groupBy, spots } from "Lib/lib.ts";
class P { n = 1; m = 2; }
console.log(keep([3, 4, 5], x => x !== 3)[0]! + 1, keep(["a", 1], x => x === 1).length, last([new P()])!.m, copy([1, 2])[1]! + 1, ends(["a", "b", "c"]).join(""));
console.log(groupBy([1, 2, 3], x => x === 2 ? "even" : "odd").get("odd")!.map(x => x + 1).join(), spots([5]).get("0")! + 1);
//@ Lib/lib.ts
export type Row = readonly (number | string)[];
export function keep<T extends Row>(xs: T, f: (x: T[number]) => boolean): T[number][] { const out: T[number][] = []; for (const x of xs) if (f(x)) out.push(x); return out; }
export function last<T extends readonly { n: number }[]>(xs: T): T[number] | undefined { let l: T[number] | undefined; for (const x of xs) l = x; return l; }
export function copy<T extends Row>(xs: T): T[number][] { return [...xs]; }
export function ends<T extends Row>(xs: T): T[number][] { const a = xs[0]!; const b = xs[xs.length - 1]!; return a === b ? [a] : [a, b]; }
export function groupBy<T extends Row>(xs: T, key: (x: T[number]) => string): Map<string, T[number][]> {
  const m = new Map<string, T[number][]>();
  for (const x of xs) { const k = key(x); const g = m.get(k); if (g) g.push(x); else m.set(k, [x]); }
  return m;
}
export function spots<T extends Row>(xs: T): Map<string, T[number]> { const m = new Map<string, T[number]>(); xs.forEach((x, i) => m.set(`${i}`, x)); return m; }
//= 5 1 2 3 ac
//= 2,4 6

//# level 4 A generic result array does not prove the indices or non-null assertions
// spec: CMP-HIL-005(2,6), CMP-HIL-006(1)
import { shuffle, uniq, chunk, tail, Tool } from "Lib/lib.ts";
class Mine extends Tool { pick<T>(x: T): T { return shuffle([x])[0]!; } }
console.log(shuffle([1, 2])[0]! + 1, shuffle(["a", "bc"])[0]!.length, uniq([1, 1, 2]).map(x => x + 1).join(), chunk([1, 2, 3], 2)[1]![0]! + 1, tail([{ n: 5 }])!.n, tail<string[]>([]) ?? "none", new Mine().run(4) + 1);
//@ Lib/lib.ts
export type U = readonly unknown[];
export abstract class Tool { abstract pick<T>(x: T): T; run(n: number): number { return this.pick(n); } }
export function shuffle<T extends U>(xs: T): T[number][] { const out: T[number][] = []; for (const x of xs) out.unshift(x); return out; }
export function uniq<T extends U>(xs: T): T[number][] { return [...new Set<T[number]>(xs)]; }
export function chunk<T extends U>(xs: T, n: number): T[number][][] {
  const out: T[number][][] = []; let row: T[number][] = [];
  for (const x of xs) { row.push(x); if (row.length === n) { out.push(row); row = []; } }
  if (row.length > 0) out.push(row);
  return out;
}
export function tail<T extends U>(xs: T): T[number] | undefined { return xs.at(-1); }
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.
//! The non-null assertion operator `!` is not in Caldril at level 4. Test for null and undefined first.
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.
//! The non-null assertion operator `!` is not in Caldril at level 4. Test for null and undefined first.

//# level 3 a library stores the elements of an array of anything
// spec: CMP-HIL-005(2,6), CMP-HIL-006(1)
import { shuffle, uniq, chunk, tail, Tool } from "Lib/lib.ts";
class Mine extends Tool { pick<T>(x: T): T { return shuffle([x])[0]!; } }
console.log(shuffle([1, 2])[0]! + 1, shuffle(["a", "bc"])[0]!.length, uniq([1, 1, 2]).map(x => x + 1).join(), chunk([1, 2, 3], 2)[1]![0]! + 1, tail([{ n: 5 }])!.n, tail<string[]>([]) ?? "none", new Mine().run(4) + 1);
//@ Lib/lib.ts
export type U = readonly unknown[];
export abstract class Tool { abstract pick<T>(x: T): T; run(n: number): number { return this.pick(n); } }
export function shuffle<T extends U>(xs: T): T[number][] { const out: T[number][] = []; for (const x of xs) out.unshift(x); return out; }
export function uniq<T extends U>(xs: T): T[number][] { return [...new Set<T[number]>(xs)]; }
export function chunk<T extends U>(xs: T, n: number): T[number][][] {
  const out: T[number][][] = []; let row: T[number][] = [];
  for (const x of xs) { row.push(x); if (row.length === n) { out.push(row); row = []; } }
  if (row.length > 0) out.push(row);
  return out;
}
export function tail<T extends U>(xs: T): T[number] | undefined { return xs.at(-1); }
//= 3 2 2,3 4 5 none 5

//# Read the elements of generic library arrays with at and handle missing values
// spec: CMP-HIL-005(2,6), CMP-HIL-006(1)
import { shuffle, uniq, chunk, tail } from "Lib/lib.ts";
console.log((shuffle([1, 2]).at(0) ?? 0) + 1, shuffle(["a", "bc"]).at(0)?.length, uniq([1, 1, 2]).map(x => x + 1).join(), (chunk([1, 2, 3], 2).at(1)?.at(0) ?? 0) + 1, tail([{ n: 5 }])?.n, tail<string[]>([]) ?? "none");
//@ Lib/lib.ts
export type U = readonly unknown[];
export abstract class Tool { abstract pick<T>(x: T): T; run(n: number): number { return this.pick(n); } }
export function shuffle<T extends U>(xs: T): T[number][] { const out: T[number][] = []; for (const x of xs) out.unshift(x); return out; }
export function uniq<T extends U>(xs: T): T[number][] { return [...new Set<T[number]>(xs)]; }
export function chunk<T extends U>(xs: T, n: number): T[number][][] {
  const out: T[number][][] = []; let row: T[number][] = [];
  for (const x of xs) { row.push(x); if (row.length === n) { out.push(row); row = []; } }
  if (row.length > 0) out.push(row);
  return out;
}
export function tail<T extends U>(xs: T): T[number] | undefined { return xs.at(-1); }
//= 3 2 2,3 4 5 none

//# level 3 a static method of a library takes each caller's array too
import { Arrays, More, Of } from "Lib/lib.ts";
class Mine extends Arrays {}
console.log(Arrays.keep([3, 4], x => x !== 3)[0]! + 1, Arrays.first(["a"])!.length, Of.first([1])! + 1, More.first([2])! + 1, Mine.first([7])! + 1);
console.log(Arrays.copy([1, 2]).map(x => x + 1).join(), Arrays.via([4])! + 1, More.size([1]), Arrays.size(["a", 1]));
//@ Lib/lib.ts
type Row = readonly (number | string)[];
export class Arrays {
  static keep<T extends Row>(xs: T, f: (x: T[number]) => boolean): T[number][] { const out: T[number][] = []; for (const x of xs) if (f(x)) out.push(x); return out; }
  static first<T extends Row>(xs: T): T[number] | undefined { return xs[0]; }
  static copy<T extends readonly unknown[]>(xs: T): T[number][] { return [...xs]; }
  static via<T extends Row>(xs: T): T[number] | undefined { return lone(xs); }
  static size<T extends Row>(xs: T): string { return `a${xs[0]!}`; }
}
export class More extends Arrays { static override size<T extends Row>(xs: T): string { return `b${xs[0]!}`; } }
export class Of<K> { k?: K; static first<T extends Row>(xs: T): T[number] | undefined { return xs[0]; } }
function lone<T extends Row>(xs: T): T[number] | undefined { return Arrays.first(xs); }
//= 5 1 2 3 8
//= 2,3 5 b1 aa

//# level 3 within one program the elements go in tuples and unions with other types
type Row = readonly (number | string)[];
function one<T extends Row>(xs: T): [T[number], number] { return [xs[0]!, 1]; }
function pairs<T extends Row>(xs: T): [T[number], number][] { return xs.map((x, i): [T[number], number] => [x, i]); }
function beside<T extends Row>(xs: T): (T[number] | boolean)[] { const r: (T[number] | boolean)[] = [true]; for (const x of xs) r.push(x); return r; }
function text<T extends Row>(xs: T): string { let s = ""; for (const [x, i] of pairs(xs)) s += `${x}:${i};`; return s; }
console.log(one([4])[0] + 1, one(["a"])[0].length, pairs([1, 2])[1]![0] + 1, pairs([1, "a"]).length, beside([5])[1], text([7, 8]), text(["k", 1]));
//= 5 1 3 2 5 7:0;8:1; k:0;1:1;

//# a library counts elements in a Map, and gives what a program's override makes to its own static method
import { Table, S, count, type Row } from "Lib/lib.ts";
class Impl extends Table<Row> { override conv<R>(f: (x: Row) => R): R[] { return [f({ id: 9 }), ...super.conv(f)]; } }
const t = new Impl(); t.rows.push({ id: 9 }, { id: 3 });
console.log(S.ids(t).map(x => x + 1).join(), S.uniq(["a", "a"]).length, (count([1, 2, 1]).get(1) ?? 0) + 1);
//@ Lib/lib.ts
export interface Row { id: number }
export class Table<E extends Row> { rows: E[] = []; conv<R>(f: (x: E) => R): R[] { return this.rows.map(f); } }
export class Sub extends Table<Row> { override conv<R>(f: (x: Row) => R): R[] { return super.conv(f); } }
export class S {
  static uniq<T extends readonly unknown[]>(xs: T): T[number][] { const s = new Set<T[number]>(); for (const x of xs) s.add(x); return [...s]; }
  static ids(t: Table<Row>): number[] { return S.uniq(t.conv(x => x.id)); }
}
export function count<T extends readonly (string | number)[]>(xs: T): Map<T[number], number> { const m = new Map<T[number], number>(); for (const x of xs) m.set(x, (m.get(x) ?? 0) + 1); return m; }
//= 10,4 1 3

//# level 4 a value that is not known to come out of the array does not become one of its elements
function other(): number | string { return "q"; }
function keep<T extends readonly (number | string)[]>(xs: T): T[number][] { const out: T[number][] = []; const y = other(); out.push(y); return out; }
console.log(keep([1]).length);
//! writable-field-views

//# level 4 nor does a loop's variable that is given another value
function other(): number | string { return "q"; }
function keep<T extends readonly (number | string)[]>(xs: T): Map<string, T[number]> { const m = new Map<string, T[number]>(); for (let x of xs) { if (x === 1) x = other(); m.set("a", x); } return m; }
console.log(keep([1]).size);
//! writable-field-views

//# The generic result includes a position for a missing item.
function at<T extends readonly unknown[]>(xs: T): T[number][] { const out: T[number][] = []; const y = xs.at(3); out.push(y); return out; }
console.log(at([1]).length);
//= 1

//# level 3 An interface that has a string index signature and named members can be exported
import { type Sizes, total, make, Box } from "Lib/lib.ts";
const s: Sizes = { size: 3, a: 1 };
s["b"] = 5; s.size += 1;
console.log(total(s), s.size, s["size"], Object.keys(s).join());
const m = make(); m.size = 9; m["q"] = 1; console.log(m.size, m["k"], total(m), m["q"], new Box(m).of.size);
const plain: Record<string, number> = m; console.log(plain["size"], plain === m); console.log(JSON.stringify(s));
//@ Lib/lib.ts
export interface Sizes { [key: string]: number; size: number }
export function total(s: Sizes): number { let n = s.size * 100; for (const k of Object.keys(s)) n += s[k]!; return n; }
export function make(): Sizes { return { k: 2, size: 7 }; }
export class Box { constructor(readonly of: Sizes) {} }
//= 410 4 4 size,a,b
//= 9 2 912 1 9
//= 9 true
//= {"size":4,"a":1,"b":5}

//# level 3 as a type alias, generic, with members that are functions or objects, and inside another type
import { type Handlers, type Named, type Rows, get, run, widest } from "Lib/lib.ts";
const n: Named<number> = { first: 1, other: 2 }; console.log(get(n, "other"), get(n, "first"), n.first + 1);
const h: Handlers = { go: () => 1, x: () => 2 }; console.log(run(h), run({ go: () => 5, x: h.go }));
const rows: Rows[] = [{ main: { w: 1 }, side: { w: 7 } }]; console.log(widest(rows), rows[0]!.main.w);
//@ Lib/lib.ts
export interface Named<T> { [key: string]: T; first: T }
export function get<T>(n: Named<T>, k: string): T | undefined { return n[k]; }
export type Handlers = { [key: string]: () => number; go: () => number };
export function run(m: Handlers): number { return m.go() + m["x"]!(); }
export interface Rows { [key: string]: { w: number }; main: { w: number } }
export function widest(rows: Rows[]): number { let w = 0; for (const row of rows) for (const side of Object.values(row)) w = Math.max(w, side.w); return w; }
//= 2 1 2
//= 3 6
//= 7 1

//# level 3 extended by an interface of another library
import { type Mid, g } from "Mid/mid.ts";
const m: Mid = { size: 1, extra: 2, z: 3 }; console.log(g(m));
//@ Lib/lib.ts
export interface Sizes { [key: string]: number; size: number }
export function total(s: Sizes): number { return s.size + s["z"]!; }
//@ Mid/mid.ts
import { type Sizes, total } from "Lib/lib.ts";
export interface Mid extends Sizes { extra: number }
export function g(m: Mid): number { return total(m) + m.extra; }
//= 6

//# a dictionary without the named member is not one
import { total } from "Lib/lib.ts";
const o: Record<string, number> = { a: 1 }; console.log(total(o));
//@ Lib/lib.ts
export interface Sizes { [key: string]: number; size: number }
export function total(s: Sizes): number { return s.size; }
//! TS2741

//# overrides with type parameters of their own give object types that name the class's
import { A, B, C, all } from "Lib/lib.ts";
for (const x of [new A(1), new B(2), new C(3)]) { const p = x.pair("s"); const q = x.pair(7); console.log(p.a, p.b.join(), q.a, q.b.join()); }
const s: A<string> = new B("k"); console.log(s.pair(true).a.length, s.pair(true).b.length, all(new B(2)));
//@ Lib/lib.ts
export interface Pair<K, T> { a: K; b: T[] }
export class A<K> { constructor(readonly k: K) {} pair<T>(x: T): Pair<K, T> { return { a: this.k, b: [x] }; } }
export class B<K> extends A<K> { override pair<T>(x: T): Pair<K, T> { return { a: this.k, b: [x, x] }; } }
export class C extends A<number> { override pair<T>(x: T): Pair<number, T> { return { a: this.k + 1, b: [] }; } }
export function all(a: A<number>): string { const p = a.pair("s"); return p.a + p.b.join(); }
//= 1 s 1 7
//= 2 s,s 2 7,7
//= 4  4 
//= 1 2 2s,s

//# an exported override writes an object type without the type parameter that the method above writes it with
import { A, B, C, all } from "Lib/lib.ts";
console.log(all(new A(1)), all(new B(1)), all(new C(1)), new C(1).pair("x").a);
//@ Lib/lib.ts
export class A<K> { constructor(readonly k: K) {} pair<T>(x: T): { a: K; b: T[] } { return { a: this.k, b: [x] }; } }
export class B<K> extends A<K> { override pair<T>(x: T): { a: K; b: T[] } { return { a: this.k, b: [x, x] }; } }
export class C extends A<number> { override pair<T>(x: T): { a: number; b: T[] } { return { a: this.k + 1, b: [] }; } }
export function all(a: A<number>): string { const p = a.pair("s"); return p.a + p.b.join(); }
//= 1s 1s,s 2 2

//# level 3 the elements go into collections, arrays, variables and callbacks of the element type
import { a, b, c, d, e, g } from "Lib/lib.ts";
const m: (number | string)[] = [3, "a", 3]; console.log(a(m).size, b(m).length, c(m), d(m), e(m).length, g(m));
//@ Lib/lib.ts
type R = readonly (string | number)[];
export function a<T extends R>(xs: T): Set<T[number]> { return new Set<T[number]>(xs); }
export function b<T extends R>(xs: T): T[number][] { return [...xs]; }
export function c<T extends R>(xs: T): string { return xs.map(x => `${x}`).join() + xs.indexOf("a") + xs.slice(1).length; }
export function d<T extends R>(xs: T): string { let r: T[number] = xs[0]!; for (const x of xs) r = x; return String(r); }
export function e<T extends R>(xs: T): T[number][] { return xs.filter(x => x !== "a"); }
export function g<T extends R>(xs: T): string { const [f, ...rest] = xs; return `${f}${rest.length}${xs.at(-1)}${xs.find(x => x === "a")}`; }
//= 2 3 3,a,312 3 2 323a

//# elements of the loop's variable, kept as elements of the array's type
import { keep, pairs } from "Lib/lib.ts";
const mixed: (number | { id: number })[] = [3, { id: 1 }]; console.log(keep(mixed, x => typeof x === "number").length);
const names: (string | number)[] = [1, "a"]; console.log(pairs(names).length);
//@ Lib/lib.ts
export function keep<T extends readonly (number | { id: number })[]>(xs: T, f: (x: T[number]) => boolean): T[number][] { const out: T[number][] = []; for (const x of xs) if (f(x)) out.push(x); return out; }
export function pairs<T extends readonly (string | number)[]>(xs: T): [T[number], number][] { return xs.map((x, i): [T[number], number] => [x, i]); }
//= 1
//= 2

//# a generic function can read a narrower array through its readonly constraint
import { pairs } from "Lib/lib.ts";
console.log(pairs([3, 4, 5]).length);
//@ Lib/lib.ts
export function pairs<T extends readonly (string | number)[]>(xs: T): [T[number], number][] { return xs.map((x, i): [T[number], number] => [x, i]); }
//= 3

//# level 3 a collection of any type parameter in a field, and as a base class's type argument
import { C, D } from "Lib/lib.ts";
const c = new C<string>(); c.f = [new Set(["a", "a"])]; console.log(c.f[0]!.size, c.f[0]!.has("a"));
const d = new D<number>(); d.t = new Set([NaN, NaN, 1]); console.log(d.t.size, d.t.has(NaN));
//@ Lib/lib.ts
export class B<T> { t?: T; }
export class C<V> { f?: Set<V>[]; }
export class D<V> extends B<Set<V>> { }
//= 1 true
//= 2 true

//# a program overrides so beside a library that has the same object type
import { one } from "Lib/lib.ts";
class A<K> { constructor(readonly k: K) {} pair<T>(x: T): { a: K } { return { a: this.k }; } }
class C extends A<number> { override pair<T>(x: T): { a: number } { return { a: this.k + 1 }; } }
for (const x of [new A(1), new C(3)]) console.log(x.pair("").a, one().a);
//@ Lib/lib.ts
export function one(): { a: number } { return { a: 1 }; }
//= 1 1
//= 4 1

//# with a generic interface it does
import { one } from "Lib/lib.ts";
interface P<K> { a: K }
class A<K> { constructor(readonly k: K) {} pair<T>(x: T): P<K> { return { a: this.k }; } }
class C extends A<number> { override pair<T>(x: T): P<number> { return { a: this.k + 1 }; } }
for (const x of [new A(1), new C(3)]) console.log(x.pair("").a, one().a);
//@ Lib/lib.ts
export function one(): { a: number } { return { a: 1 }; }
//= 1 1
//= 4 1

//# inherited static methods select the constructor of the receiver
// spec: CMP-HIL-014(1)
import { Base, Lib, viaLib, own } from "Lib/a.ts";
class Derived extends Base { constructor(n: number) { super(n * 2); } }
class Deeper extends Lib { }
console.log(Derived.create(3).n, Derived.create(3) instanceof Derived, Base.create(3).n, Base.create(3) instanceof Derived);
console.log(Derived.sample instanceof Derived, Base.sample instanceof Derived, Derived.isBase(), Base.isBase());
console.log(Lib.create(1) instanceof Lib, Lib.create(1).n, Deeper.create(1) instanceof Deeper, (Deeper).create(1).n, viaLib(), own());
const make = Derived.factory(); console.log(make(1) instanceof Derived, new (Base.kind())(4) instanceof Derived);
Derived.held = 5; console.log(Base.last(), Derived["create"](1).n, Derived.pick(true), Derived.pick("a"));
Derived.held += 1; console.log(Derived.last(), Derived.last("x"));
console.log(Base.create === Base.create, Base.create(1) instanceof Derived);
//@ Lib/a.ts
let last = "";
export class Base {
    constructor(readonly n: number) { }
    static create(n: number): Base { return new this(n); }
    static get sample(): Base { return (() => new this(4))(); }
    static isBase(): boolean { return this === Base; }
    static kind(): new (n: number) => Base { return this; }
    static factory(): (n: number) => Base { return n => new this(n); }
    static get held(): number { return new this(1).n; }
    static set held(n: number) { last += new this(n).n + ";"; }
    static last(end = "."): string { return last + new this(0).n + end; }
    static pick(x: boolean): number; static pick(x: string): string;
    static pick(x: boolean | string): number | string { return typeof x === "string" ? x + new this(1).n : new this(2).n; }
}
export class Lib extends Base { constructor(n: number) { super(n + 100); } }
export function viaLib(): number { return Lib.create(5).n; }
export function own(): boolean { return Base.create(1) instanceof Lib; }
//= 6 true 3 false
//= true false false true
//= true 101 true 101 105 false
//= true false
//= 10;0. 2 4 a2
//= 10;6;0. 10;6;0x
//= true false

//# a library's static member that looks members up through this, reached through a subclass
import { C } from "Lib/a.ts";
class D extends C { static override n = 2; }
console.log(D.own());
//@ Lib/a.ts
export class C { static n = 1; static own(): number { return this.n; } }
//= 2

//# a subclass whose constructor the library's static member cannot call
import { C } from "Lib/a.ts";
class D extends C { constructor(readonly a: string, readonly b: string) { super(1); } }
class E extends C { private constructor() { super(1); } }
D.make(); E.make();
//@ Lib/a.ts
export class C { constructor(readonly n: number) { } static make(): C { return new this(1); } }
//! inherited-static-constructor
//! inherited-static-constructor

//# project export, a static constructor reached through super receives the derived class
import { C } from "Lib/a.ts";
class D extends C { static more(): C { return super.other(); } }
console.log(D.more() instanceof D);
//@ Lib/a.ts
export class C { static other(): C { return new this(); } }
//= true

//# project export, generic static methods receive the calling subclass
import { C, G } from "Lib/a.ts";
class E extends C { }
console.log(E.of(1), E.make() instanceof E);
class F extends G<number> { }
console.log(F.make() instanceof F);
//@ Lib/a.ts
export class C { static make(): C { return new this(); } static of<T>(x: T): T { const c = new this(); return x; } }
export class G<T> { static make(): G<number> { return new this<number>(); } }
//= 1 true
//= true

//# a library's own subclass reaches an inherited static member that uses this
import { made } from "Lib/a.ts";
console.log(made());
//@ Lib/a.ts
class A { static make(): A { return new this(); } static self(): new () => A { return this; } }
class B extends A { }
export function made(): string { return [B.make() instanceof B, A.make() instanceof B, new (B.self())() instanceof B].join(); }
//= true,false,true

//# alone an inherited async static member of a library makes the subclass
import { C } from "Lib/a.ts";
class D extends C { }
await D.later().then(d => console.log(d instanceof D));
//@ Lib/a.ts
export class C { static async later(): Promise<C> { await Promise.resolve(1); return new this(); } }
//= true

//# level 3 project export, a generic function over a constrained array reads and passes on another projects array
import { first, same } from "Lib/a.ts";
const xs: number[] = [3, 4];
console.log(first(xs), same(xs) === xs);
//@ Lib/a.ts
export function first<T extends readonly number[]>(xs: T): number { return xs[0]; }
export function same<T extends readonly (string | number)[]>(xs: T): T { return xs; }
//= 3 true

//# project export, a union of two libraries classes without a common base reads, calls and writes the class the value has
import { A, B } from "Lib/a.ts";
let calls = 0;
function next(): number { return ++calls; }
function show(v: A | B): string { v.size = v.size * 10; return `${v.size} ${v.name} ${v.text(1)} ${v.call(next())}`; }
console.log(show(new A()));
console.log(show(new B()));
console.log(calls);
//@ Lib/a.ts
export class A { size = 1; get name(): string { return "a"; } text(x: number): string { return `A${x}`; } call: (x: number) => number = x => x + 1; }
export class B { size = 2; get name(): string { return "b"; } text(x: number): string { return `B${x}`; } call: (x: number) => number = x => x + 2; }
//= 10 a A1 2
//= 20 b B1 4
//= 2

//# project export, a class extends a derived instantiation of two projects and shares its overridden field
import type { Box } from "One/a.ts";
import { Count } from "Two/b.ts";
class Mine extends Count { override count = 5; }
const mine = new Mine(3);
const boxes: Box<number>[] = [mine];
mine.count += 1;
console.log(boxes[0].item, mine.read());
//@ One/a.ts
export class Box<T> { constructor(public item: T) { } }
//@ Two/b.ts
import { Box } from "One/a.ts";
export class Count extends Box<number> { count = 1; read(): number { return this.count; } }
//= 3 6

//# project export, an unexported override of a generic method is reached through the exported base
import { make } from "Lib/a.ts";
console.log(make().name(1));
//@ Lib/a.ts
export class Root { same<T>(x: T): T { return x; } name<T>(x: T): string { return "root"; } }
class Under extends Root { override name<T>(x: T): string { return "under"; } }
export function make(): Root { return new Under(); }
//= under

//# project export, private members may join a type parameter in an array and name an unexported class
import { Bin } from "Lib/a.ts";
console.log(new Bin<string>().add("x"));
//@ Lib/a.ts
class Hidden { size = 4; }
export class Bin<T> { private items: (T | undefined)[] = []; private hidden = new Hidden(); add(x: T): number { this.items.push(x, undefined); return this.items.length + this.hidden.size; } }
//= 6

//# level 3 A function of another project with optional or default parameters is stored as a type that leaves them out
import { scale, join, sum, none, held, which } from "Lib/lib.ts";
const f: (n: number) => number = scale;
const g: (n: number, by: number) => number = scale;
const run = (call: (text: string) => string): string => call("a");
const calls = new Map<string, () => number | string>([["none", none]]);
let kept: { m: (n: number) => number | string } = { m: scale };
console.log(f(4), g(4, 5), run(join), kept.m(6), calls.get("none")!());
console.log(f === scale, f === kept.m, g === scale);
console.log(held(f), held(scale), held((n) => n), which(f), which((n) => n));
const w: (a: number) => number = sum;
try { w(3); } catch (e) { console.log((e as Error).message); }
//@ Lib/lib.ts
export function scale(n: number, by = 2): number { return n * by; }
export function join(a: string, b?: string, c = "c"): string { return `${a}${b}${c}`; }
export function sum(a: number, more?: number): never { throw new Error(`${a}${more}`); }
export function none(x?: number): number { return x ?? 7; }
export function held(f: (n: number) => number): boolean { return f === scale; }
export function which(f: (n: number) => number): string { switch (f) { case scale: return "scale"; default: return "other"; } }
//= 8 20 aundefinedc 12 7
//= true true true
//= true true false scale other
//= 3undefined

//# Another project's functions that return its classes and promises are stored at wider types
import { box, load, Box, same, type Base, type Sized } from "Lib/lib.ts";
const a: () => Sized = box;
const b: () => Base<number> = box;
const c: () => Promise<number | null> = load;
const d: () => Promise<Sized> = async () => box();
console.log(a().size, b().get(), await c(), (await d()).size, b() instanceof Box, same(b));
//@ Lib/lib.ts
export class Base<T> { constructor(protected v: T) {} get(): T { return this.v; } }
export interface Sized { size: number }
export class Box extends Base<number> implements Sized { size = 2; }
export function box(): Box { return new Box(7); }
export async function load(): Promise<number> { return 5; }
export function same(f: () => Base<number>): boolean { return f === box; }
//= 2 7 5 2 true true

//# level 3 A function that never returns is a function of any result type
import { stop } from "Lib/lib.ts";
function fail(text: string): never { throw new Error(text); }
class A { static no(): never { throw new Error("s"); } }
const said = (call: () => unknown): string => { try { return `${call()}`; } catch (e) { return (e as Error).message; } };
const a: (text: string) => number = fail;
const b: (text: string) => { n: number } | null = fail;
const c: (() => string) | string = stop;
const d: () => boolean = A.no;
const found = <T>(value: T | undefined, other: () => T): T => value ?? other();
const calls = new Map<string, () => bigint>([["k", stop]]);
console.log(said(() => a("1")), said(() => b("2")), said(c), said(d), said(calls.get("k")!), a === fail);
console.log(found<number>(3, stop), said(() => found<string>(undefined, stop)));
//@ Lib/lib.ts
export function stop(): never { throw new Error("stop"); }
//= 1 2 stop s stop true
//= 3 stop

//# level 4 Imported generic overloads use the result proof in the signature's own type parameters
// spec: CMP-HIL-004(4), CMP-HIL-006(1)
import { Base, Twice, wrap } from "Lib/lib.ts";
const b = new Base("k"), t = new Twice(5), w: Base<number> = t;
console.log(wrap(b, 1).join(), wrap(t, "x").join(), wrap(t, "x", 2).join());
console.log(wrap(w, true).length, wrap(w, "a", 3).length);
class Mine extends Twice<string> { own(): number { return this.put(1).length; } }
console.log(new Mine("m").own(), wrap(new Mine("m"), 3).join());
//@ Lib/lib.ts
export class Base<K> { constructor(readonly k: K) {} put<T>(x: T): T[] { return [x]; } }
export class Twice<K> extends Base<K> { override put<T>(x: T): T[] { return [...super.put(x), x]; } }
export function wrap<K, T>(c: Base<K>, x: T): T[];
export function wrap<K, T>(c: Base<K>, x: T, times: number): T[];
export function wrap<K, T>(c: Base<K>, x: T, times: number = 1): T[] { const r: T[] = []; for (let i = 0; i < times; i++) r.push(...c.put(x)); return r; }
//= 1 x,x x,x,x,x
//= 2 6
//= 2 3,3

//# level 4 A generic overload with the same result name and different input order has no proof
// spec: CMP-HIL-004(4)
import { choose } from "Lib/lib.ts";
console.log(choose(1, "a") + 1);
//@ Lib/lib.ts
export function choose<A, B>(a: A, b: B): A;
export function choose<A, B>(a: B, b: A): A { return b; }
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.

//# level 3 generic overloads over a class whose generic method a class below overrides
// spec: CMP-HIL-004(4), CMP-HIL-006(1)
import { Base, Twice, wrap } from "Lib/lib.ts";
const b = new Base("k"), t = new Twice(5), w: Base<number> = t;
console.log(wrap(b, 1).join(), wrap(t, "x").join(), wrap(t, "x", 2).join());
console.log(wrap(w, true).length, wrap(w, "a", 3).length);
class Mine extends Twice<string> { own(): number { return this.put(1).length; } }
console.log(new Mine("m").own(), wrap(new Mine("m"), 3).join());
//@ Lib/lib.ts
export class Base<K> { constructor(readonly k: K) {} put<T>(x: T): T[] { return [x]; } }
export class Twice<K> extends Base<K> { override put<T>(x: T): T[] { return [...super.put(x), x]; } }
export function wrap<K, T>(c: Base<K>, x: T): T[];
export function wrap<K, T>(c: Base<K>, x: T, times: number): T[];
export function wrap<K, T>(c: Base<K>, x: T, times: number = 1): T[] { const r: T[] = []; for (let i = 0; i < times; i++) r.push(...c.put(x)); return r; }
//= 1 x,x x,x,x,x
//= 2 6
//= 2 3,3

//# Pass a repeat count to a generic wrapper with a parameter default
// spec: CMP-HIL-004(4)
import { Base, Twice, wrap } from "Lib/lib.ts";
const b = new Base("k"), t = new Twice(5), w: Base<number> = t;
console.log(wrap(b, 1).join(), wrap(t, "x").join(), wrap(t, "x", 2).join());
console.log(wrap(w, true).length, wrap(w, "a", 3).length);
class Mine extends Twice<string> { own(): number { return this.put(1).length; } }
console.log(new Mine("m").own(), wrap(new Mine("m"), 3).join());
//@ Lib/lib.ts
export class Base<K> { constructor(readonly k: K) {} put<T>(x: T): T[] { return [x]; } }
export class Twice<K> extends Base<K> { override put<T>(x: T): T[] { return [...super.put(x), x]; } }
export function wrap<K, T>(c: Base<K>, x: T, times: number = 1): T[] { const r: T[] = []; for (let i = 0; i < times; i++) r.push(...c.put(x)); return r; }
//= 1 x,x x,x,x,x
//= 2 6
//= 2 3,3

//# level 3 generic overloads that need the equality of T, and that take arrays of a narrower element type
import { distinct, pick } from "Lib/lib.ts";
const mixed: (string | number)[] = ["a", 1];
console.log(distinct([1, 1, 2]), distinct(["a", "b"], ["b"]), pick(mixed), pick(mixed, 1));
//@ Lib/lib.ts
export function distinct<T>(xs: T[]): number;
export function distinct<T>(xs: T[], ys: T[]): number;
export function distinct<T>(xs: T[], ys: T[] = []): number { return new Set([...xs, ...ys]).size; }
export function pick<T extends readonly (string | number)[]>(xs: T): string;
export function pick<T extends readonly (string | number)[]>(xs: T, at: number): string;
export function pick<T extends readonly (string | number)[]>(xs: T, at: number = 0): string { return `${xs[at]}`; }
//= 2 2 a 1

//# level 3 a class with a generator method below an overridden generic method, and a private generator
import { Bag, Sum } from "Lib/lib.ts";
class Mine extends Bag { override *items(): Generator<string> { yield* super.items(); yield this.put("q")[1]!; } }
console.log([...new Mine().items()].join(), [...new Bag().items()].join(), new Bag().put(1).length, new Sum().of());
//@ Lib/lib.ts
export class Base { put<T>(x: T): T[] { return [x]; } }
export class Pairs extends Base { override put<T>(x: T): T[] { return [x, x]; } }
export class Bag extends Pairs { *items(): Generator<string> { yield "a"; } }
export class Sum { private *each(): Generator<number> { yield 1; yield 2; } of(): number { let n = 0; for (const x of this.each()) n += x; return n; } }
//= a,q a 2 3

//# level 3 an exported generator function with type parameters
import { each, pairs } from "Lib/lib.ts";
function twice<U>(u: U): U[] { return [...each([u, u])]; }
for (const x of each([1, 2])) console.log(x + 1);
console.log(twice(true).length, [...each([{ a: 1 }])][0]!.a);
const p = pairs(["x", "y"]); p.next("q"); p.next("w"); console.log(p.next("e").value);
//@ Lib/lib.ts
export function* each<T>(xs: T[]): Generator<T, void, unknown> { for (const x of xs) yield x; }
export function* pairs<T>(xs: T[]): Generator<[number, T], T | undefined, string> { let i = 0; let got = ""; for (const x of xs) got += yield [i++, x]; console.log(got); return xs[0]; }
//= 2
//= 3
//= 2 1
//= we
//= x

//# level 3 an inferred type that names a dictionary with a named member, which the library does not export
import { env, held } from "Lib/lib.ts";
env["x"] = 4;
console.log(env.size, env["x"], held.sizes.size, held.get("x"), held.get("no"));
//@ Lib/lib.ts
import { make } from "./made.ts";
export const env = make();
export const held = { sizes: env, get(k: string) { return Object.hasOwn(env, k) ? env[k] : undefined; } } as const;
//@ Lib/made.ts
interface Sizes { [key: string]: number; size: number }
export function make(): Sizes { return { size: 2 }; }
//= 2 4 2 4 undefined

//# a subclass takes the interfaces of its nearest library base, a generic class over a plain one
import { G, G2, type I, type Q, call } from "Lib/lib.ts";
class H extends G<string> { override m(): string { return "H" + super.m(); } }
class N extends G<string> { }
class M extends G2<number> { }
class K<T> extends G<T> { k = 1; }
class L<T> extends G2<T> { override m(): string { return "L" + super.m(); } }
class L1 extends L<number> { }
function of(q: Q): string { return call(q) + q.m(); }
console.log(of(new H("a")), of(new N("a")), of(new M(1)), of(new G(1)));
const i: I = new H("a");
console.log(i.m(), new H("a").b, new K(1).m(), new L(1).m(), new L1(1).m());
//@ Lib/lib.ts
export interface I { m(): string }
export function call(i: I): string { return i.m(); }
export class P { b = 1; }
export class Q extends P implements I { c = 2; m(): string { return "Q"; } }
export class G<T> extends Q implements I { constructor(public t: T) { super(); } override m(): string { return "G"; } }
export class G2<T> extends G<T> { override m(): string { return "2" + super.m(); } }
//= HGHG GG 2G2G GG
//= HG 1 G L2G L2G

//# level 3 a spread of a library's instance has the fields in the order in which its classes create them
import { G, Q } from "Lib/lib.ts";
class H extends G<string> { h = 1; }
console.log(Object.keys({ ...new Q(1, "z"), more: 1 }).join());
console.log(Object.keys({ ...new G(1), more: 1 }).join(), Object.keys({ ...new H("a") }).join());
//@ Lib/lib.ts
export class P { b = 1; private p = 1; constructor(public a: number, readonly z: string) {} o?: string; c = this.p; ["w"] = 2; }
export class Q extends P { override c = 3; d = 5; override readonly z = "q"; }
export class B { x = 1; }
export class G<T> extends B { constructor(public t: T) { super(); } y = 1; }
//= a,z,b,p,o,c,w,d,more
//= x,t,y,more x,t,y,h

//# a spread of a library's instance has the fields in the order in which its classes create them
import { G, Q } from "Lib/lib.ts";
class H extends G<string> { h = 1; }
console.log(Object.keys({ ...new Q(1, "z"), more: 1 }).join());
console.log(Object.keys({ ...new G(1), more: 1 }).join(), Object.keys({ ...new H("a") }).join());
//@ Lib/lib.ts
export class P { b = 1; private p = 1; constructor(public a: number, readonly z: string) {} o?: string; c = this.p; ["w"] = 2; }
export class Q extends P { override c = 3; d = 5; override readonly z = "q"; }
export class B { x = 1; }
export class G<T> extends B { constructor(public t: T) { super(); } y = 1; }
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 3 a spread includes the final value of an overridden field
import { type P, made } from "Lib/lib.ts";
function f(p: P): { b: number; c?: number } { return { ...p }; }
console.log(f(made()).c);
//@ Lib/lib.ts
export class P { b = 1; }
export class Q extends P { c = 1; }
export class R extends Q { override c = 2; }
export function made(): P { return new R(); }
//= 2

//# level 3 a spread includes the field inherited by an otherwise empty subclass
import { type P, made } from "Lib/lib.ts";
function f(p: P): { b: number; c?: number } { return { ...p }; }
console.log(f(made()).c);
//@ Lib/lib.ts
export class P { b = 1; }
export class Q extends P { c = 1; }
export class R extends Q { m(): number { return 1; } }
export function made(): P { return new R(); }
//= 1

//# level 3 exported generic overloads whose implementation runs once for each overload
import { conv, keep, one, tail } from "Lib/lib.ts";
console.log(one(1), one("s", 2), conv(3) + 1, conv("a").length);
console.log(keep([1, 2]).join(), keep("z"), keep([true], 1).length, tail("n", 1, 2), tail(1, "b"));
//@ Lib/lib.ts
export function one<T>(x: T): T;
export function one<T, U>(x: T, y: U): U;
export function one<T, U>(x: T, y?: U): T | U { return y === undefined ? x : y; }
export function conv(x: number): number;
export function conv<T extends string>(x: T): T;
export function conv<T extends string | number>(x: T): T { return x; }
export function keep<T>(xs: T[]): T[];
export function keep(x: string): string;
export function keep<T>(xs: T[], n: number): T[];
export function keep<T>(xs: T[] | string, n?: number): T[] | string { return typeof xs === "string" ? xs + "!" : n === undefined ? xs : [...xs, ...xs]; }
export function tail(x: string, ...ns: number[]): number;
export function tail<T>(x: number, y: T): T;
export function tail<T>(x: string | number, ...ys: (T | number)[]): T | number { return ys.length === 2 ? ys.length : ys[0]!; }
//= 1 2 4 1
//= 1,2 z! 2 2 b

//# level 4 A literal result promised by an overload has no proof in a string implementation
// spec: CMP-HIL-004(4)
import { half } from "Lib/lib.ts";
const x: "a" | "b" = half("zz");
//@ Lib/lib.ts
export function half(x: string): "a" | "b";
export function half<T>(x: T[]): T[];
export function half<T>(x: T[] | string): T[] | string { return x; }
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.

//# level 3 alone the result of an exported overload with a body of its own is tested for the type it promises
import { half } from "Lib/lib.ts";
const x: "a" | "b" = half("zz");
//@ Lib/lib.ts
export function half(x: string): "a" | "b";
export function half<T>(x: T[]): T[];
export function half<T>(x: T[] | string): T[] | string { return x; }
//^ trap TypeMismatch: main.ts:2:22: OverloadHolds for "a" | "b"

//# level 4 An exported async function has unproved string and array overloads
// spec: CMP-HIL-004(4)
import { later } from "Lib/lib.ts";
console.log(await later("s"), (await later([1, 2])).join());
//@ Lib/lib.ts
export async function later(x: string): Promise<string>;
export async function later<T>(x: T[]): Promise<T[]>;
export async function later<T>(x: T[] | string): Promise<T[] | string> { return x; }
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.

//# a library's overload with a default, taken as a value at each of its signatures
import { step } from "Lib/lib.ts";
const by: (a: number) => number = step; const text: (a: string, b?: number) => string = step;
console.log(by(2), text("s"), text("s", 4));
//@ Lib/lib.ts
export function step(a: number): number;
export function step(a: string, b?: number): string;
export function step(a: number | string, b = 3): number | string { return typeof a === "number" ? a + b : a + b; }
//= 5 s3 s4

//# an overloaded function of a library is one value for each function type, in every project
import { step, mine, is, isOk } from "Lib/lib.ts";
import * as lib from "Lib/lib.ts";
import { theirs } from "Mid/mid.ts";
const by: (a: number) => number = step; const text: (a: string, b?: number) => string = step;
console.log(by === mine, by === theirs, by === step, lib.step === by, is(text), is(step));
console.log(["x", "y"].map(step).join(), ["1", "2"].filter(isOk).length);
const m = new Map<(a: string) => string, number>(); m.set(step, 1); console.log(m.get(step));
//@ Lib/lib.ts
export function step(a: number): number;
export function step(a: string, b?: number): string;
export function step(a: number | string, b = 3): number | string { return typeof a === "number" ? a + b : a + b; }
export function isOk(a: string): boolean;
export function isOk(a: number): boolean;
export function isOk(a: number | string): boolean { return a === 1 || a === "1"; }
export const mine: (a: number) => number = step;
export function is(f: (a: string, b?: number) => string): boolean { return f === step; }
//@ Mid/mid.ts
import { step } from "Lib/lib.ts";
export const theirs: (a: number) => number = step;
//= true true true true true true
//= x0,y1 1
//= 1

//# level 3 an overloaded function of a library where no function type is expected
import { step, take, A, B } from "Lib/lib.ts";
const every = step, again = step; const taken = take; const o = { step };
console.log(every(1), every("q"), every("q", 1), every === again, o.step(3), taken(new A()) + 1, taken(new B()).length);
//@ Lib/lib.ts
export class A { a = 1; }
export class B { b = 1; }
export function step(a: number): number;
export function step(a: string, b?: number): string;
export function step(a: number | string, b = 3): number | string { return typeof a === "number" ? a + b : a + b; }
export function take(a: A): number;
export function take(a: B): string;
export function take(a: A | B): number | string { return a instanceof A ? 1 : "b"; }
//= 4 q3 q1 true 6 2 1

//# level 3 alone a library's overload that promises a narrower result, called and as a value
import { load } from "Lib/lib.ts";
const f: (a: string) => Promise<string> = load;
const s = await f("abc");
console.log((await load(s.length)) + 1);
//@ Lib/lib.ts
export function load(a: number): Promise<number>;
export function load(a: string): Promise<string>;
export async function load(a: number | string): Promise<number | string> { return a; }
//= 4

//# comparing a library's overloaded function with a value of no one function type
import { step } from "Lib/lib.ts";
const u: unknown = 1;
console.log(u === step);
//@ Lib/lib.ts
export function step(a: number): number;
export function step(a: string): string;
export function step(a: number | string): number | string { return a; }
//= false

//# level 3 a library's overload with a rest parameter as a value
import { last } from "Lib/lib.ts";
const f: (a: number, b: number) => number = last;
console.log(f(1, 2));
//@ Lib/lib.ts
export function last(...a: number[]): number;
export function last(a: string): string;
export function last(...a: (number | string)[]): number | string { return a[a.length - 1]!; }
//= 2

//# level 3 project export, public and protected members, parameters and results of a generic class join its type parameter with another type
import { Slots } from "Lib/a.ts";
const s = new Slots<number>();
s.items.push(undefined);
s.put(0, 4);
console.log(s.take(0), s.take(0), s.all().length);
console.log(s.fill([1, undefined, 3]).items.map(x => String(x)).join());
class More<U> extends Slots<U> { lastAt(): number { return this.last?.[1] ?? -1; } }
const m = new More<string>();
m.items.push(undefined);
m.put(0, "z");
console.log(m.lastAt(), m.all()[0]);
function made<V>(v: V): Slots<V> { return new Slots<V>().fill([v, undefined]); }
console.log(made(true).items[0], made("a").all().length);
//@ Lib/a.ts
export class Slots<T> {
    items: (T | undefined)[] = [];
    protected last: [T, number] | undefined;
    put(at: number, x: T): void { this.items[at] = x; this.last = [x, at]; }
    take(at: number): T | undefined { const x = this.items[at]; this.items[at] = undefined; return x; }
    all(): readonly (T | undefined)[] { return this.items; }
    fill(xs: (T | undefined)[]): this { this.items = xs; return this; }
}
//= 4 undefined 1
//= 1,undefined,3
//= 0 z
//= true 2

//# project export, generic, static and overridden methods join type parameters
import { Base, Row } from "Lib/a.ts";
const y = new Row<number>([1, undefined]).zip("u");
console.log((y.at(0)?.[0] ?? 0) + 1, y.at(1)?.[0], y.at(0)?.[1]);
const z = new Row<string>(["a", undefined]).pick(x => x === undefined ? null : x.length);
console.log((z.at(0) ?? 0) + 1, z.at(1));
class List<V> extends Base<V> { constructor(private xs: (V | undefined)[]) { super(); } protected items(): (V | undefined)[] { return this.xs; } }
class Names extends Base<string> { protected items(): (string | undefined)[] { return ["a", undefined]; } }
const n: Base<string> = new Names();
console.log(new List<number>([1, undefined, 3]).count(), n.count(), n.keep("k", "v"), Base.of("q").at(0), Base.of(3).at(1));
//@ Lib/a.ts
export class Row<T> {
    constructor(readonly items: (T | undefined)[]) {}
    zip<U>(u: U): [T | undefined, U][] { return this.items.map((x): [T | undefined, U] => [x, u]); }
    pick<U>(f: (x: T | undefined) => U | null): (U | null)[] { return this.items.map(f); }
}
export abstract class Base<T> {
    protected abstract items(): (T | undefined)[];
    count(): number { let n = 0; for (const x of this.items()) if (x !== undefined) n++; return n; }
    static of<U>(x: U): (U | null)[] { return [x, null]; }
    private hidden: Map<string, T | null> = new Map<string, T | null>();
    keep(k: string, x: T): number { this.hidden.set(k, x); return this.hidden.size; }
}
//= 2 undefined u
//= 2 null
//= 2 1 1 q null

//# project export, a source file cannot write the tag that lists a definition's extra type parameters
//@ Lib/a.ts
/** @parameters __rillParameters0 */
export function f<T>(q: T): T[] { return [q]; }
//! compiler-written-tag

//# level 3 project export, a library reads its type parameter's values through their constraint, whatever else the program's objects have
import { Held, first, get } from "Lib/a.ts";
class P { z = true; id = 5; }
class Mine extends Held<P> {}
class Named<U extends { id: number; name: string }> extends Held<U> { names(): string { return this.items.map(x => x?.name ?? "-").join(); } }
console.log(new Mine().add(new P()).sum(), new Held<{ q: string; id: number }>().add({ q: "", id: 3 }).sum());
const n = new Named<{ a: number; id: number; name: string }>().add({ a: 1, id: 7, name: "n" });
console.log(n.sum(), first([{ a: "s", id: 2 }])[0]?.a);
const o = { x: false, id: 1, s: "a" };
const keys: ("id" | "s")[] = ["s", "id"];
for (const k of keys) console.log(get(o, k));
//@ Lib/a.ts
export class Held<T extends { id: number }> {
    items: (T | null)[] = [];
    add(x: T): this { this.items.push(x, null); return this; }
    sum(): number { let t = 0; for (const x of this.items) t += x?.id ?? 0; return t; }
}
export function first<T extends { id: number }>(xs: T[]): (T | undefined)[] { return xs[0].id > 1 ? [xs[0]] : [undefined]; }
export function get<E extends { id: number; s: string }, K extends keyof E>(e: E, k: K): E[K] { return e[k]; }
//= 5 3
//= 7 s
//= a
//= 1

//# level 3 project export, generic containers beside a dictionary, a conditional and an object rest
import { Index, choose, last } from "Lib/a.ts";
const { log, ...rest } = { log: 1, a: 2 };
const i = new Index<number>().set("b", 1).set("a", null);
console.log(i.keys(), i.get("b"), i.get("a"), i.log.length, Object.keys(rest).join(), log);
const g = new Index<{ v: string }>().set("q", { v: "w" });
const q = g.get("q");
if (q) console.log(q.v, g.log[0]?.v);
console.log(choose(true, 1, "b")[0], choose(false, 1, "b")[0], last<string>([])[0], last([4])[0]);
//@ Lib/a.ts
export class Index<T> {
    private readonly rows: Record<string, T | null> = {};
    readonly log: (T | undefined)[] = [];
    set(k: string, x: T | null): this { this.rows[k] = x; this.log.push(x ?? undefined); return this; }
    keys(): string { return Object.keys(this.rows).join(); }
    get(k: string): T | null { return this.rows[k]; }
}
export function choose<A, B>(yes: boolean, a: A, b: B): (A | B)[] { const r = yes ? a : b; return [r]; }
export function last<T>(xs: readonly T[]): (T | undefined)[] { return [xs.at(-1)]; }
//= b,a 1 null 2 a 1
//= w w
//= 1 b undefined 4

//# level 3 a library function that takes a selected member's type, its array's element type and a union
import { column, joined, viewed, passed, sized, type Table } from "Lib/lib.ts";
interface P { id: number; name: string }
const mixed: (string | number)[] = ["a", 1], ns: number[] = [4, 5];
console.log(column<P, "name", number[]>("name", "n", ns).join(), column<P, "id", (string | number)[]>("id", 7, mixed)[0] + 1);
const held = joined(ns, true);
held.push(undefined);
console.log(held.length, held[0], joined(mixed, "z").length);
console.log(viewed<P, "id", { a: number; b: number }[]>("id", 1, [{ a: 2, b: 3 }, { a: 4, b: 5 }]), passed<P, "name", number[]>("name", "v", ns).join());
function here<E, K extends keyof E, T extends readonly (string | number)[]>(k: K, v: E[K], xs: T): E[K][] { return column<E, K, T>(k, v, xs); }
console.log(here<P, "id", number[]>("id", 1, ns).length, here<P, "name", string[]>("name", "s", ["x", "y", "z"]).length);
const t: Table<P> = { id: [1], name: ["a", "b"] };
console.log(sized(t, ns), sized<P, string[]>(t, ["q"]));
//@ Lib/lib.ts
export type Table<E> = { [Q in keyof E]: E[Q][] };
export function column<E, K extends keyof E, T extends readonly (string | number)[]>(k: K, v: E[K], xs: T): E[K][] { const r: E[K][] = []; const first: T[number] = xs[0]!; for (const x of xs) if (`${x}` !== "" && `${first}` !== "") r.push(v); return r; }
export function joined<T extends readonly (string | number)[], U>(xs: T, u: U): (U | undefined)[] { const r: (U | undefined)[] = [u]; for (const x of xs) if (`${x}` !== "") r.push(undefined); return r; }
export function viewed<E, K extends keyof E, T extends readonly { a: number }[]>(k: K, v: E[K], xs: T): number { const held: E[K][] = [v]; let n = held.length; for (const x of xs) n += x.a; return n; }
export function passed<E, K extends keyof E, T extends readonly (string | number)[]>(k: K, v: E[K], xs: T): E[K][] { return column<E, K, T>(k, v, xs); }
export function sized<E, T extends readonly (string | number)[]>(t: Table<E>, xs: T): number { const u: Table<E> = t; let n = 0; for (const x of xs) n += `${x}`.length; return n; }
//= n,n 8
//= 4 true 3
//= 7 v,v
//= 2 3
//= 2 1

//# a library's own use, at one type argument, of an exported class that publishes a union
import { C } from "Lib/lib.ts";
const c = new C<string>("s", ["a", undefined]);
console.log(C.made(), C.taken(c), C.held(c), C.other(), c.last());
//@ Lib/lib.ts
export class D<T> { n: number; constructor(x: (T | undefined)[]) { this.n = x.length; } }
export class C<T> {
    private f: (T | undefined)[];
    constructor(v: T, private p: (T | undefined)[] = []) { this.f = [v]; }
    static made(): number { const { f } = new C<string>("s"); return f.length + new C<string>("s").f.length; }
    static taken(c: C<string>): number { let f: (string | undefined)[]; ({ f } = c); f.push(undefined, "z"); return f.length; }
    static held(c: C<string>): number { return c.p.length; }
    static other(): number { return new D<string>(["s", undefined]).n; }
    last(): T | undefined { return this.f[this.f.length - 1]; }
}
//= 2 3 2 2 z

//# level 2 Refused for declaring getters or setters in object literals — a library's mapped types with the keys, rest, spread and accessors of an object
import { make, flags, type Flags, type Options } from "Lib/a.ts";
const f = make(); console.log(Object.keys(f).join());
const { a, ...rest } = f; console.log(a, rest.b, Object.keys(rest).join());
const copy: Flags<Options> = { ...f, a: false }; console.log(flags(copy), flags({ get a() { return true; }, set a(v) { }, b: false }));
//@ Lib/a.ts
export type Flags<T> = { [K in keyof T]: boolean };
export interface Options { a: number; b: string; }
export function make(): Flags<Options> { return { a: true, b: false }; }
export function flags(f: Flags<Options>): boolean { return f.a; }
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# level 2 Refused for declaring getters or setters in object literals — a library's static methods as values, in an accessor, a dictionary, and a conditional
import { C } from "Lib/a.ts";
const o = { get f() { return C.twice; } }; console.log(o.f(2), o.f === C.twice);
const table: Record<string, (x: number) => number> = { t: C.twice, n: C.next };
for (const k in table) console.log(k, table[k](5));
const pick = (b: boolean) => b ? C.twice : C.next; console.log([0, 1, 2].map(pick(true)).join(), [0, 1, 2].map(pick(false)).join());
//@ Lib/a.ts
export class C { static twice(x: number): number { return x * 2; } static next(x: number): number { return x + 1; } }
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.

//# a subclass made through a library's static member is viewed as the library's interface beside its generic class
import { Leaf, Box, type Sized } from "Lib/a.ts";
class Mine extends Leaf { override size(): number { return 9; } }
const m = Mine.create(); console.log(m instanceof Mine, m.size());
const views: Sized[] = [new Box<string>("abc"), m, new Box<number>(1)]; console.log(views.map(v => v.size()).join());
//@ Lib/a.ts
export interface Sized { size(): number; }
export class Root implements Sized { size(): number { return 0; } }
export class Leaf extends Root { static create(): Leaf { return new this(); } }
export class Box<T> implements Sized { constructor(readonly item: T) { } size(): number { return 1; } }
//= true 9
//= 1,9,1

//# compound writes and calls through a union of a library's classes, whose value a conditional or an optional parameter gives
import { A, B } from "Lib/a.ts";
let c = 0;
const first = (u: A | B = new B()): A | B => u; const make: (u?: A | B) => A | B = first;
for (const u of [make(new A()), make()]) { u.n += ++c; u.n++; console.log(u.n, u.add(2)); }
const a = new A(), b = new B(); const p = (x: boolean): A | B => x ? a : b;
p(true).n *= 5; p(false).n -= 1; console.log(a.n, b.n, p(false).add(1));
//@ Lib/a.ts
export class A { n = 1; add(x: number): string { return `a${x + this.n}`; } }
export class B { n = 10; add(x: number | string): string { return `b${x}${this.n}`; } }
//= 3 a5
//= 13 b213
//= 5 9 b19

//# level 3 a library uses its exported class at one type argument, where a private member's array has another form than for a type parameter
import { C, D } from "Lib/a.ts";
console.log(C.a(), C.b(), C.c(new C<string>("q", ["r", undefined])), C.d(new C<string>("q", ["r", undefined, "t"])));
console.log(C.e(), C.g(), C.h(new C<number>(4, [5, undefined])), new D<number>([1, undefined]).x.length);
//@ Lib/a.ts
export class D<T> { n: number; constructor(readonly x: (T | undefined)[]) { this.n = x.length; } }
export class C<T> {
    private f: (T | undefined)[];
    constructor(v: T, private p: (T | undefined)[] = []) { this.f = [v]; }
    static a(): string { return new C<string>("s").f.join(); }
    static b(): string { const { f } = new C<string>("s"); f.push(undefined, "z"); return f.join(); }
    static c(c: C<string>): string { let f: (string | undefined)[]; ({ f } = c); return f.join(); }
    static d(c: C<string>): string { c.p.push("u"); return c.p.join() + c.p[1]; }
    static e(): string { return new D<string>(["s", undefined]).x.join() + new D<string>(["s", undefined]).n; }
    static g(): number { const c = new C<number>(3, [1, undefined]); c.f.push(undefined, 8); return c.f[0]! + c.f[2]! + c.p[0]!; }
    static h(c: C<number>): number { return c.p[0]! + c.f[0]!; }
}
//= s s,,z q r,,t,uundefined
//= s,2 12 9 2

//# level 3 a library's overloaded function beside a static method of its class, both as values
import { step, Tool } from "Lib/lib.ts";
const fs: ((a: number) => number)[] = [step, Tool.twice, Math.abs];
const every = step;
console.log(fs.map(f => f(-2)).join(), every("s"), fs[0] === step, [Tool.twice].includes(Tool.twice));
//@ Lib/lib.ts
export function step(a: number): number;
export function step(a: string): string;
export function step(a: number | string): number | string { return typeof a === "number" ? a + 1 : a + "!"; }
export class Tool { static twice(a: number): number { return a * 2; } }
//= -1,-4,2 s! true true

//# level 3 a library uses overloaded generic methods, static ones and overrides, in classes that it does not export
import { run, Priv } from "Lib/lib.ts";
import { Holder } from "Lib/holder.ts";
console.log(run(1), run(5), new Priv().go(), new Holder().read());
//@ Lib/lib.ts
class S<V> { constructor(protected v: V) {} get(k: string): V; get<T>(k: string, f: (v: V) => T): T; get<T>(k: string, f?: (v: V) => T): T | V { return f === undefined ? this.v : f(this.v); }
  static of(a: string): S<string>; static of<T>(a: T, b: T): S<T>; static of<T>(a: T | string, b?: T): S<T> | S<string> { return b === undefined ? new S("one") : new S(b); } }
class N extends S<number> { override get(k: string): number; override get<T>(k: string, f: (v: number) => T): T; override get<T>(k: string, f?: (v: number) => T): T | number { return f === undefined ? this.v + 1 : f(this.v + 1); } }
function pick<T>(s: S<T>): T { return s.get("a"); }
export function run(n: number): string { const s: S<number> = n > 1 ? new N(n) : new S(n); return pick(s) + s.get("q", v => "v" + v); }
export class Priv { private f(a: number): number; private f<T>(a: T[]): T; private f<T>(a: number | T[]): number | T { return typeof a === "number" ? a : a[0]!; } go(): string { return this.f(["g"]) + this.f(3); } }
//@ Lib/holder.ts
class S { get(k: string): string; get<T>(k: string, f: T): T; get<T>(k: string, f?: T): T | string { return f === undefined ? "S" + k : f; } }
export class Holder { private s = new S(); read(): number { return this.s.get("q", 1) + 1; } }
//= 1v1 6v6 g3 2

//# level 4 The implementation of an exported generic method cannot prove the result of either overload
// spec: CMP-HIL-004(4)
import { S } from "Lib/lib.ts";
const s = new S();
console.log(s.get("x"), s.get("k", 1) + 1);
//@ Lib/lib.ts
export class S { get(k: string): string; get<T>(k: string, f: T): T; get<T>(k: string, f?: T): T | string { return f === undefined ? "S" + k : f; } }
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.

//# level 3 a library's generic overloaded method gives the type that the called overload promises
import { C } from "Lib/lib.ts"; const c = new C();
const a = c.h(1); console.log(a); console.log(a + 1); console.log(typeof a, a === 1);
const s = c.h("abc"); console.log(s, s.length);
const l = c.h(2, 3); console.log(l.length, l[1]);
const t = c.h(true); console.log(t, !t);
class P { x = 5; } console.log(c.h(new P()).x);
//@ Lib/lib.ts
export class C { h<T>(a: T): T; h<T>(a: T, b: T): T[]; h<T>(a: T, b?: T): T | T[] { return b === undefined ? a : [a, b]; } }
//= 1
//= 2
//= number true
//= abc 3
//= 2 3
//= true false
//= 5

//# level 3 a library's generic overloaded static method gives the type that the called overload promises
import { C } from "Lib/lib.ts"; const c = C;
const a = c.h(1); console.log(a); console.log(a + 1); console.log(typeof a, a === 1);
const s = c.h("abc"); console.log(s, s.length);
const l = c.h(2, 3); console.log(l.length, l[1]);
const t = c.h(true); console.log(t, !t);
class P { x = 5; } console.log(c.h(new P()).x);
//@ Lib/lib.ts
export class C { static h<T>(a: T): T; static h<T>(a: T, b: T): T[]; static h<T>(a: T, b?: T): T | T[] { return b === undefined ? a : [a, b]; } }
//= 1
//= 2
//= number true
//= abc 3
//= 2 3
//= true false
//= 5

//# level 3 a library's generic overloads in a generic class and in an override
import { Reg, make } from "Lib/lib.ts";
const r = new Reg<number>().set("a", 1).set("b", 2);
console.log(r.get("a", 5, true), r.get("z", "d", true), r.get("z", 5), r.map(v => v * 2).join(), r.map(v => v + 0.5, true) + 1, r.map(v => "s" + v, true).length);
const b = make(); console.log(b.pick(4) + 1, b.pick("x", "y").join());
//@ Lib/lib.ts
export class Reg<V> {
  private readonly m = new Map<string, V>();
  set(k: string, v: V): this { this.m.set(k, v); return this; }
  get<D>(k: string, d: D, strict: boolean): V | D; get<D>(k: string, d: D): V | D | string; get<D>(k: string, d: D, strict?: boolean): V | D | string { const v = this.m.get(k); return v !== undefined ? v : strict === undefined ? "none" : d; }
  map<U>(f: (v: V) => U): U[]; map<U>(f: (v: V) => U, first: true): U; map<U>(f: (v: V) => U, first?: boolean): U | U[] { const r = [...this.m.values()].map(f); return first === true ? r[0]! : r; }
}
export class Base { pick<T>(a: T): T; pick<T>(a: T, b: T): T[]; pick<T>(a: T, b?: T): T | T[] { return b === undefined ? a : [a, b]; } }
class Over extends Base { override pick<T>(a: T): T; override pick<T>(a: T, b: T): T[]; override pick<T>(a: T, b?: T): T | T[] { return b === undefined ? a : [b, a]; } }
export function make(): Base { return new Over(); }
//= 1 d none 2,4 2.5 2
//= 5 y,x

//# level 4 A generic method's narrower overload is unproved inside another generic function
// spec: CMP-HIL-004(4)
import { C } from "Lib/lib.ts";
const c = new C();
function g<U>(u: U): U { return c.h(u); }
//@ Lib/lib.ts
export class C {
  h<T>(a: T): T; h<T>(a: T, b: T): T[]; h<T>(a: T, b?: T): T | T[] { return b === undefined ? a : [a, b]; }
}
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.

//# level 3 a library's generic overloaded method with one value for an array, called in generic code
import { C } from "Lib/lib.ts";
const c = new C(), f: (a: number) => number = c.h;
function g<U>(u: U): U { return c.h(u); }
console.log(c.many(1).join(), c.many([1, 2]).join(), g(1) + 1, g("ab").length, f(1) + 1, c.opt(1), c.opt(2, 1) + 1);
//@ Lib/lib.ts
export class C {
  h<T>(a: T): T; h<T>(a: T, b: T): T[]; h<T>(a: T, b?: T): T | T[] { return b === undefined ? a : [a, b]; }
  many<T>(a: T[]): T[]; many<T>(a: T): T[]; many<T>(a: T | T[]): T[] { return Array.isArray(a) ? a : [a]; }
  opt<T>(a: T): T | undefined; opt<T>(a: T, b: number): T; opt<T>(a: T, b?: number): T | undefined { return b === undefined ? undefined : a; }
}
//= 1 1,2 2 2 2 undefined 3

//# level 3 an interface with an index signature and named members crosses, and is one dictionary on both sides
import { H, c, sum, mk, type P } from "Lib/lib.ts";
const h = new H(); h.p.a++; h.p.x = 5; console.log(h.p.a, h.take(h.p), h.take(h.list[0]!), h.take({ a: 1, z: 2 }), c.q, c.a, JSON.stringify(c));
class K extends H { override take(p: P): number { return p.a * 10; } } console.log(new K().take(c));
const { a, ...r } = c; console.log(a, Object.keys(r).join());
const g = mk("s"); console.log(g.a, g.b, Object.keys(g).join(), sum({ a: 2, z: 1 }));
interface Own { [k: string]: number; a: number } const o: Own = h.p; o.a = 9; console.log(h.p.a);
//@ Lib/lib.ts
export interface P { [k: string]: number; a: number }
export interface G<T> { [k: string]: T; a: T }
export class H { p: P = { a: 1 }; list: P[] = [{ a: 2, z: 3 }]; take(p: P): number { return p.a + (p["z"] ?? 0); } }
export const c: P = { a: 9, q: 8 };
export function sum(p: P): number { let s = 0; for (const k of Object.keys(p)) s += p[k]!; return s; }
export function mk<T>(x: T): G<T> { return { a: x, b: x }; }
//= 2 2 5 3 8 9 {"a":9,"q":8}
//= 90
//= 9 q
//= s s a,b 3
//= 9

//# level 2 Refused for deleting a property with `delete` — a dictionary whose type a library's function only infers loses an entry in another project
import { mk, rest } from "Lib/lib.ts";
const v = mk(); delete v.b; const w = rest({ a: 1, b: 2, c: 3 }); delete w.b; console.log(Object.keys(v).join(), Object.keys(w).join());
//@ Lib/lib.ts
export function mk() { const o: { [k: string]: number } = { a: 1, b: 2 }; return o; }
export function rest(r: Record<string, number>) { const { a, ...others } = r; return others; }
//! Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.
//! Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.

//# a static member of a library's class is reached through a variable that holds the class
// spec: CMP-HIL-014(1)
import { Square, pick } from "Lib/lib.ts";
let kind: typeof Square = Square; console.log(kind.sides, kind.n(), kind.n(3), kind.name2(), kind.f(1), kind.g);
kind.sides = 6; kind.sides++; kind.sides += 2; kind.g = 1; console.log(Square.sides, kind.sides); const { sides } = kind; console.log(sides);
console.log(pick().sides); pick().sides = 4; const m = () => kind.name2(); console.log(m(), new kind() instanceof Square);
const t: { k: typeof Square | undefined }[] = [{ k: Square }, { k: undefined }]; for (const { k } of t) console.log(k?.sides, k?.n(2), k?.f(3));
class Sub extends Square { static own = 5; } const sub: typeof Sub = Sub; console.log(sub.own, sub.sides, sub.n());
//@ Lib/lib.ts
export class Square {
  static sides = 4; static f = (x: number) => x + 1; static name2(): string { return "sq" + this.sides; } static n(x = 1): string { return "s" + x; }
  static get g(): number { return this.sides + 1; } static set g(v: number) { this.sides += v; }
}
export function pick(): typeof Square { console.log("pick"); return Square; }
//= 4 s1 s3 sq4 2 5
//= 10 10
//= 10
//= pick
//= 10
//= pick
//= sq4 true
//= 4 s2 4
//= undefined undefined undefined
//= 5 4 s1

//# project export, a quoted static field on a class and its alias
import { Square } from "Lib/lib.ts"; let kind: typeof Square = Square; console.log(Square["sides"], kind["sides"]);
//@ Lib/lib.ts
export class Square { static sides = 4; }
//= 4 4

//# level 3 a library's static method and function with a default are values at a type that leaves it out
import { Money, g, own, at, N } from "Lib/lib.ts";
function row(values: number[], show: (value: number) => string): string { return values.map((value) => show(value)).join(" "); }
console.log(row([1, 2], Money.format), row([1], g), ["a", "b"].map(at).join());
const f = Money.format, h = g, short: (v: number) => string = Money.format; console.log(f(1), f(1, "x"), h(1), h(1, "x"));
console.log(short === Money.format, own === g, h === g); const z: () => number = Money.sum, y: (a: number) => number = Money.sum; console.log(z(), y(5));
const o: (v: number) => number = Money.o, s: (v: string) => string = Money.o; console.log(o(1), s("a"), ["p"].map(Money.o).join());
const u: (v: number) => number = N.g, w: (v: number) => number = N.C.s; console.log(u(1), w(4));
//@ Lib/lib.ts
export class Money {
  static unit = "$"; static format(value: number, currency: string = "$"): string { return `${currency}${value}`; } static sum(a = 1, b = 2): number { return a + b; }
  static o(v: number): number; static o(v: string, w?: number): string; static o(v: number | string, w = 1): number | string { return typeof v === "number" ? v + w : v + w; }
}
export function g(v: number, c: string = "$"): string { return c + v; } export const own: (v: number) => string = g;
export function at(v: string, i?: number): string { return v + i; }
export namespace N { export function g(v: number, c = 2): number { return v + c; } export class C { static s(v: number, c = 2): number { return v * c; } } }
//= $1 $2 $1 a0,b1
//= $1 x1 $1 x1
//= true true true
//= 3 7
//= 2 a1 p0
//= 3 8

//# an exported namespace can hold the Math object
import { N } from "Lib/lib.ts"; console.log(N.f(1.7), N.M.ceil(1.1));
//@ Lib/lib.ts
export namespace N { export const M = Math; export const f = (x: number) => M.floor(x); }
//= 1 2

//# a library's file is one object of the program, and gives the present value of each export
import * as L from "Lib/lib.ts"; import * as barrel from "./barrel.ts";
function describe(table: { readonly metre: number; readonly foot: number }): string { return `${table.foot / table.metre}`; }
const m = L; console.log(describe(L), m === L, new Set<object>([m, L]).size); m.inc();
console.log(m.n, L.n, new m.C().a, m.E.A, m.id("x"), m.add(1), m.add(1, 5), m.inc === L.inc, m.C === L.C, m.E === L.E);
const { inc, n } = m; inc(); console.log(n, m.n, new m.C() instanceof L.C, m.default());
const b = barrel; console.log(b.metre, b.again === L, b.add(2), b.own, b.E.A);
//@ barrel.ts
export { metre, add, E } from "Lib/lib.ts"; export * as again from "Lib/lib.ts"; export const own = 7;
//@ Lib/lib.ts
export const metre = 1; export const foot = 0.25;
export let n = 1; export function inc(): void { n++; } export class C { a = 1; } export enum E { A = 4 }
export function id<T>(x: T): T { return x; } export function add(a: number, b = 1): number { return a + b; } export default function f(): number { return 3; }
//= 0.25 true 1
//= 2 2 1 4 x 2 6 true true true
//= 2 3 true 3
//= 1 true 3 7 4

//# the object of a file is the one that its library holds, in every project
import * as L from "Lib/lib.ts"; import { self, mine, is } from "Lib/lib.ts"; import { theirs } from "Mid/mid.ts";
const m = L; console.log(m === self, m.self === m, self.self.a, mine() === m, is(m), theirs() === m);
//@ Lib/lib.ts
import * as me from "./lib.ts"; export * as self from "./lib.ts"; export const a = 1;
export function mine(): object { return me; } export function is(x: object): boolean { return x === me; }
//@ Mid/mid.ts
import * as L from "Lib/lib.ts"; export function theirs(): object { return L; }
//= true true 1 true true true

//# libraries and their caller share one namespace object
import { theirs } from "Mid/mid.ts";
import * as L from "Lib/lib.ts"; console.log(typeof theirs, L === theirs);
//@ Lib/lib.ts
export const a = 1;
//@ Mid/mid.ts
import * as L from "Lib/lib.ts"; export const theirs: object = L;
//= object true

//# level 4 A namespace alias retains the original overload's result check
// spec: CMP-HIL-004(4)
import * as L from "Lib/lib.ts"; const m = L; console.log(m.k, m.over(1));
//@ Lib/lib.ts
export function over(a: number): number; export function over(a: string): void; export function over(a: number | string): unknown { return a; }
export const k = 2;
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.

//# level 3 A namespace alias calls the checked overload
// spec: CMP-HIL-004(4)
import * as L from "Lib/lib.ts"; const m = L; console.log(m.k, m.over(1));
//@ Lib/lib.ts
export function over(a: number): number; export function over(a: string): void; export function over(a: number | string): unknown { return a; }
export const k = 2;
//= 2 1

//# a namespace holds the exported promise of a linked library
import * as L from "Lib/lib.ts"; const m = L; console.log(typeof m, await m.p);
//@ Lib/lib.ts
export const p = Promise.resolve(1);
//= object 1

//# level 4 A namespace function's unproved overloads are checked at both calls
// spec: CMP-HIL-004(4)
import { N } from "Lib/lib.ts";
console.log(N.last(4) + 1, N.last([5, 6]).join());
//@ Lib/lib.ts
export namespace N {
  export function last<T>(x: T[]): T[];
  export function last<T>(x: T): T;
  export function last<T>(x: T | T[]): T | T[] { return x; }
}
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.

//# level 3 a library's namespace with a generic overload, a mapped type, a nested array and an enum, called and as values
import { N } from "Lib/lib.ts";
const one: (x: number) => number = N.step;
console.log(N.last(4) + 1, N.last([5, 6]).join(), one(1), N.step("s"));
const held: N.Table<{ id: number; s: string }> = { id: [1, 2], s: ["a"] };
console.log(N.column(held).join(), N.rows.flat().join(), Object.values(N.K).join());
//@ Lib/lib.ts
export namespace N {
  export type Table<E> = { [Q in keyof E]: E[Q][] };
  export enum K { second = "b", first = "a" }
  export const rows: (number | number[])[] = [1, [2, 3]];
  export function column(t: Table<{ id: number; s: string }>): number[] { return t.id; }
  export function last<T>(x: T[]): T[];
  export function last<T>(x: T): T;
  export function last<T>(x: T | T[]): T | T[] { return x; }
  export function step(a: number): number;
  export function step(a: string): string;
  export function step(a: number | string): number | string { return typeof a === "number" ? a + 1 : a + "!"; }
}
//= 5 5,6 2 s!
//= 1,2 1,2,3 b,a

//# level 3 a library's overloaded function gets each argument that the place passes and its signatures take
import { f, each, C } from "Lib/lib.ts";
function own(x: number): number; function own(x: number, by: number): number; function own(x: number, by?: number): number { return x + (by ?? 10); }
console.log([1, 2].map(f).join(), each([1, 2], f), each([1, 2], own), [1, 2].map(new C().m).join());
//@ Lib/lib.ts
export function f(x: number): number; export function f(x: number, by: number): number; export function f(x: number, by?: number): number { return x + (by ?? 10); }
export function each(xs: number[], cb: (x: number, i: number) => number): string { return xs.map((x, i) => cb(x, i)).join(); }
export class C { static f(x: number): number; static f(x: number, by: number): number; static f(x: number, by?: number): number { return x + (by ?? 10); } m(x: number): number; m(x: number, by: number): number; m(x: number, by?: number): number { return x + (by ?? 10); } }
//= 1,3 1,3 1,3 1,3

//# each overload of a library's class constructs it
import { C } from "Lib/g.ts";
console.log(new C().text, new C(3).text, new C("a").text, new C("b", 2).text);
//@ Lib/g.ts
export class C { readonly text: string; constructor(); constructor(n: number); constructor(s: string, n?: number); constructor(v?: number | string, n?: number) { this.text = v === undefined ? "none" : typeof v + v + (n ?? "-"); } }
//= none number3- stringa- stringb2

//# a class of another project extends it: `super(…)` takes an overload, and a constructor left out takes them all
import { C } from "Lib/g.ts";
class D extends C { constructor(readonly k: number) { super("d", k); } } class E extends C {}
console.log(new D(1).text, new E(4).text, new E().text);
//@ Lib/g.ts
export class C { readonly text: string; constructor(); constructor(n: number); constructor(s: string, n?: number); constructor(v?: number | string, n?: number) { this.text = v === undefined ? "none" : typeof v + v + (n ?? "-"); } }
//= stringd1 number4- none

//# its value where a construct signature type is expected takes the overload that has most of the arguments
import { C } from "Lib/g.ts";
function f(c: new (n: number) => C): string { return new c(3).text; }
const k: new () => C = C; console.log(f(C), new k().text);
//@ Lib/g.ts
export class C { readonly text: string; constructor(); constructor(n: number); constructor(s: string, n?: number); constructor(v?: number | string, n?: number) { this.text = v === undefined ? "none" : typeof v + v + (n ?? "-"); } }
//= number3- none

//# a generic class
import { Box } from "Lib/g.ts";
console.log(new Box(1).size, new Box<number>([1, 2]).size, new Box<string>().size);
//@ Lib/g.ts
export class Box<T> { readonly size: number; constructor(); constructor(x: T); constructor(xs: T[]); constructor(x?: T | T[]) { this.size = x === undefined ? 0 : Array.isArray(x) ? x.length : 1; } }
//= 1 2 0

//# an overload takes an object, null or two numbers
import { P } from "Lib/g.ts";
console.log(new P({ x: 1, y: 2 }).sum, new P(3, 4).sum, new P(null).sum);
//@ Lib/g.ts
export interface XY { x: number; y: number }
export class P { readonly sum: number; constructor(p: XY | null); constructor(x: number, y: number); constructor(a: XY | number | null, y: number = 0) { this.sum = a === null ? 0 : typeof a === "number" ? a + y : a.x + a.y; } }
//= 3 7 0

//# its value in an array, its instance test
import { Q } from "Lib/g.ts";
const cs: (new (s: string) => Q)[] = [Q]; for (const c of cs) console.log(new c("s").kind); console.log(new Q(true) instanceof Q);
//@ Lib/g.ts
class Root { constructor(readonly kind: string) {} }
export class Q extends Root { constructor(s: string); constructor(b: boolean); constructor(v: string | boolean) { super(typeof v); } }
//= string
//= true

//# a class that inherits its overloads, a generic base, and a derived class's value at the base's type
import { D, G } from "Lib/g.ts";
class E extends D {} class H extends G<number> { constructor(n: number) { super([n, n]); } } class I extends G<string> {}
console.log(new D().text, new D(3).text, new E("x").text, new H(1).size, new I("s").size, new I().size, new I(["a", "b", "c"]).size);
const makers: (new (n: number) => D)[] = [D, E]; for (const m of makers) { const d = new m(5); console.log(d.text, d instanceof m, new E() instanceof m); }
//@ Lib/g.ts
export class C { readonly text: string; constructor(); constructor(n: number); constructor(s: string, n?: number); constructor(v?: number | string, n?: number) { this.text = v === undefined ? "none" : typeof v + v + (n ?? "-"); } }
export class D extends C { size = 1; }
export class G<T> { readonly size: number; constructor(); constructor(x: T); constructor(xs: T[]); constructor(x?: T | T[]) { this.size = x === undefined ? 0 : Array.isArray(x) ? x.length : 1; } }
//= none number3- stringx- 2 1 0 3
//= number5- true true
//= number5- true true

//# arrays, functions and objects through a value, a `new` and a `super(…)`
import { C, type XY } from "Lib/g.ts";
const a: new (xs: (number | string)[]) => C = C; const b: new (p: XY) => C = C; const c: new (f: (n: number) => string) => C = C; const d: new (p: { x: number; y: number; z: string }, extra: string) => C = C;
console.log(new a([1, 2]).text, new b({ x: 1, y: 2 }).text, new c(n => `f${n}`).text, new d({ x: 5, y: 6, z: "z" }, "e").text, new C(n => "g" + n).text, new C([7]).text);
class K extends C { constructor() { super(n => "k" + n); } } class L extends C {}
console.log(new K().text, new L([1, "a"]).text, new L({ x: 8, y: 9 }).text, new L(n => "l" + n).text);
//@ Lib/g.ts
export interface XY { x: number; y: number }
export class C { readonly text: string; constructor(xs: (number | string)[]); constructor(p: XY); constructor(f: (n: number) => string);
 constructor(v: (number | string)[] | XY | ((n: number) => string)) { this.text = typeof v === "function" ? v(1) : Array.isArray(v) ? v.map(x => typeof x).join() : `${v.x + v.y}`; } }
//= number,number 3 f1 11 g1 number
//= k1 number,string 17 l1

//# one overload over an implementation that takes more
import { D, E } from "Lib/g.ts";
class F extends D {} class G extends D { constructor() { super(4); } }
const k: new (n: number) => D = D; console.log(new k(1).n, new D(2).n, new F(3).n, new G().n, E.g(1), new E().h("a"));
//@ Lib/g.ts
export class D { readonly n: number; constructor(n: number); constructor(n: number | string, m?: number) { this.n = Number(n) + (m ?? 0); } }
export class E { static g(n: number): number; static g(n: number | string, m?: number): number { return Number(n) + (m ?? 0); } h(s: string): string; h(s: string | number): string { return `h${s}`; } }
//= 1 2 3 4 1 ha

//# an argument that only the implementation reads has no overload to pass it
// spec: CMP-HIL-014(10)
import { D } from "Lib/g.ts";
const k: new (n: number, m: number) => D = D; console.log(new k(1, 2).n);
//@ Lib/g.ts
export class D { readonly n: number; constructor(); constructor(n: number); constructor(n?: number, m?: number) { this.n = (n ?? 0) + (m ?? 0); } }
//! overloaded-constructor-value

//# a library's generic class supplies a specialized constructor value
import { Box } from "Lib/lib.ts";
const k: new (x: number) => Box<number> = Box;
console.log(new k(4).x);
//@ Lib/lib.ts
export class Box<T> { constructor(readonly x: T) {} }
//= 4

//# the implementation's own parameters are not declared
import { D } from "Lib/lib.ts";
console.log(new D(1, 2).n);
//@ Lib/lib.ts
export class D { readonly n: number; constructor(); constructor(n: number); constructor(n?: number, m?: number) { this.n = (n ?? 0) + (m ?? 0); } }
//! TS2554

//# a library's overloaded class where the constructor gives an object type
import { Point } from "Lib/g.ts";
const t: new (s: string) => { readonly x: number } = Point; console.log(new t("abc").x);
//@ Lib/g.ts
export class Point { x: number; constructor(s: string); constructor(n: number); constructor(v: string | number) { this.x = typeof v === "number" ? v : v.length; } }
//= 3

//# level 2 Refused for a `for...in` loop — a schema whose types and parsers are a library's
import { type Parser, type Schema, text, count } from "Lib/a.ts";
function fromQuery<T>(spec: Schema<T>, query: Record<string, string | undefined>): T { const out: Partial<T> = {}; for (const k in spec) out[k] = spec[k].parse(query[k]); return out as T; }
const flag: Parser<boolean> = { parse: raw => raw === "1" };
const q = fromQuery({ name: text, page: count, on: flag }, { name: "ann", page: "3", on: "1" }); console.log(q.name, q.page + 1, q.on);
//@ Lib/a.ts
export type Parser<T> = { readonly parse: (raw: string | undefined) => T };
export type Schema<T> = { readonly [K in keyof T]: Parser<T[K]> };
export const text: Parser<string> = { parse: raw => raw ?? "" };
export const count: Parser<number> = { parse: raw => Number(raw ?? "0") };
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 2 Refused for a `for...in` loop — a library's function makes an object from the program's schema, in an isolate too
import { make } from "Lib/a.ts";
const made = make({ a: () => 1, b: () => "x" });
console.log(made, runIsolated(() => { const own = make({ c: () => "in" }); return own.c; }));
//@ Lib/a.ts
export type Schema<T> = { readonly [K in keyof T]: () => T[K] };
export function make<T>(spec: Schema<T>): T { const out: Partial<T> = {}; for (const k in spec) out[k] = spec[k](); return out as T; }
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 3 a library's class with several constructor signatures is made and extended through each of them
import { P, G, R, A } from "Lib/lib.ts";
console.log(new P(1, 2).t, new P("3,4").t, new P([1, 2]).t, new P([1], { a: 7 }).t);
class D extends P { constructor(n: number) { super(n, n + 1); } } class E extends P { constructor() { super([1, 2, 3], { a: 2 }); } }
console.log(new D(4).t, new E().t, new E() instanceof P);
console.log(new G<number>().items.length, new G("a").items.join(), new G(1, 2).items.join()); class H extends G<number> { constructor(x: number) { super(x, x); } }
console.log(new H(3).items.join(), new R((x) => "a" + x).t, new R(5, (x) => "b" + x).t);
class B extends A { constructor() { super("s"); } } class C extends A { constructor(n: number) { super(n, "t"); } } console.log(new B().t, new C(1).t);
//@ Lib/lib.ts
export class P {
  readonly t: string; constructor(x: number, y: number); constructor(s: string); constructor(xs: number[], o?: { a: number });
  constructor(f: number | string | number[], y: number | { a: number } = 0) { this.t = typeof f + (Array.isArray(f) ? f.length : f) + (typeof y === "number" ? y : "o" + y.a); }
}
export class G<T> {
  items: T[]; constructor(); constructor(one: T); constructor(first: T, second: T);
  constructor(a?: T, b?: T) { this.items = []; if (a !== undefined) this.items.push(a); if (b !== undefined) this.items.push(b); }
}
export class R {
  t: string; constructor(cb: (x: number) => string); constructor(n: number, cb: (x: number) => string);
  constructor(a: number | ((x: number) => string), b?: (x: number) => string) { this.t = typeof a === "number" ? b!(a) : a(0); }
}
export abstract class A {
  t: string; protected constructor(s: string); protected constructor(n: number, s?: string); protected constructor(a: number | string, s?: string) { this.t = `${a} ${s}`; }
}
//= number12 string3,40 object20 object1o7
//= number45 object3o2 true
//= 0 a 1,2
//= 3,3 a0 b5
//= s undefined 1 t

//# a class without a constructor takes all the constructor signatures of its library base
import { P } from "Lib/lib.ts"; class D extends P { k = 1; } console.log(new D(1).t, new D("a").t, new D("b").k);
//@ Lib/lib.ts
export class P { readonly t: string; constructor(x: number); constructor(s: string); constructor(f: number | string) { this.t = `${f}`; } }
//= 1 a 1

//# alone the iterator hook of a library's object needs its receiver when it reads this
import { W, V, A, k } from "Lib/lib.ts";
const w: W = new W(), s = w[Symbol.iterator];
try { console.log([...s()]); } catch (e) { if (!(e instanceof TypeError)) throw e; console.log("detached iterator"); }
console.log(typeof s, s().next().value, [...w[Symbol.iterator]()].join()); const v: W = new V(), f = v[Symbol.iterator]; console.log(f().next().value);
class O extends W { override *[Symbol.iterator](): Generator<string> { yield "o"; } } const o: W = new O(), g = o[Symbol.iterator]; for (const x of g()) console.log(x);
const a = new A(), h = a[Symbol.iterator]; console.log([...h()].join(), [...h(5)].join(), [...a].join()); const m = a[k];
try { console.log(m()); } catch (e) { if (!(e instanceof TypeError)) throw e; console.log("detached method"); }
console.log(a[k](), a[k](2, 3));
const n = a[Symbol.asyncIterator]; for await (const x of n()) console.log(x); for await (const x of a) console.log(x);
//@ Lib/lib.ts
export class W { t = "z"; *[Symbol.iterator](): Generator<string> { yield "a"; yield this.t; } } export class V extends W { override *[Symbol.iterator](): Generator<string> { yield "v"; } }
export const k = Symbol("k");
export class A {
  b = 1; [k](from = 1, to?: number): number { return from + (to ?? 10) + this.b; } *[Symbol.iterator](from = 1): Generator<number> { yield from; yield 2; }
  async *[Symbol.asyncIterator](n = 1, s?: string): AsyncGenerator<string> { yield n + (s ?? "-"); }
}
//= detached iterator
//= function a a,z
//= v
//= o
//= 1,2 5,2 1,2
//= detached method
//= 12 6
//= 1-
//= 1-

//# the object of a library's file holds an overloaded function
import * as L from "Lib/lib.ts";
function use(tools: typeof L): string { const s = tools.show; return s(3) + s(true) + tools.show(4); }
const { show: f = L.show } = L, m = L; const g: (value: number) => string = m.show, h: (value: number) => string = L.show;
console.log(use(L), use({ show: () => "other" }), f(false), ((v: typeof L) => v.show === L.show)(L), g === h, g === m.show);
//@ Lib/lib.ts
export function show(value: number): string;
export function show(value: boolean): string;
export function show(value: number | boolean): string { return `<${value}>`; }
//= <3><true><4> otherotherother <false> true true true

//# `{ f }` of a library's name follows the rules of `{ f: f }`
import { pair, C, f, k } from "Lib/lib.ts";
const good = { f, k, pair }; const held = { C };
console.log(held.C === C, new held.C("x") instanceof C);
//@ Lib/lib.ts
export function pair<A, B>(a: A, b: B): [A, B] { return [a, b]; } export function f(a = 1): number { return a; } export const k = 5;
export class C { constructor(x: number); constructor(x: string); constructor(x: number | string) { } }
//= true true

//# level 3 alone a library's async overload gives a value that it does not promise
import { pick } from "Lib/g.ts";
console.log(await pick(1));
//@ Lib/g.ts
export async function pick(a: string): Promise<"x">;
export async function pick(a: number): Promise<"y">;
export async function pick(a: string | number): Promise<string> { return a === "x" ? "x" : "z"; }
//^ trap TypeMismatch: This value is not of type '"y"', which is what it is read as here.

//# project export, a class whose implements clause names an interface that it cannot be viewed as is still published
import { apply, Named, Bare, Narrow, Call } from "Lib/a.ts";
console.log(new Bare().name, new Narrow().after, new Call().run(), apply(new Named()));
//@ Lib/a.ts
export interface Plug { name: string; after?: number }
export class Bare implements Plug { name = "b"; }
export class Narrow implements Plug { name = "w"; after = 3; }
export interface Runs { run?: () => number }
export class Call implements Runs { run(): number { return 1; } }
export class Named implements Plug { name = "n"; after?: number = 4; }
export function apply(p: Plug): string { return p.name + (p.after ?? "_"); }
//= b 3 1 n4

//# a shared class cannot acquire an undeclared writable optional member
import { apply, Bare } from "Lib/a.ts";
console.log(apply(new Bare()));
//@ Lib/a.ts
export interface Plug { name: string; after?: number }
export class Bare implements Plug { name = "b"; }
export function apply(p: Plug): string { return p.name + (p.after ?? "_"); }
//! Keeping a narrowed object type while another reference can change it is not in Caldril at level 4. The source type is 'Bare' and the destination is 'Plug' at 'after'. Use a readonly view with stable member types.

//# project export, an override of a method over another library's generic class of a union or a collection
import { Box } from "One/a.ts";
import { Base } from "Two/b.ts";
class Mine extends Base<number> {
    protected build(): Box<Box<number | string>> { return new Box(new Box<number | string>(4)); }
    override count(boxes: Box<Map<string, number>>): number { return super.count(boxes) + 10; }
}
const mine = new Mine();
mine.held = new Box<Record<string, number>>({ a: 1 });
const held = mine.held;
console.log(mine.run(), mine.count(new Box(new Map<string, number>([["a", 1]]))), Object.keys(held.item).length);
//@ One/a.ts
export class Box<T> { item: T; constructor(item: T) { this.item = item; } }
//@ Two/b.ts
import { type Box } from "One/a.ts";
export abstract class Base<T> {
    held: Box<Record<string, T>> | null = null;
    protected abstract build(): Box<Box<number | string>>;
    count(boxes: Box<Map<string, T>>): number { return boxes.item.size; }
    run(): number | string { return this.build().item.item; }
}
//= 4 11 1

//# project export, an override of a method that takes and returns generic functions
import { Base } from "Lib/a.ts";
class Mine extends Base {
    override build(): <T>(item: T) => T[] { return <T,>(item: T): T[] => [item, item]; }
    override take(make: <T>(item: T) => T[]): number { return super.take(make) + 5; }
}
console.log(new Mine().run(), new Base().run());
//@ Lib/a.ts
export class Base {
    build(): <T>(item: T) => T[] { return <T,>(item: T): T[] => [item]; }
    take(make: <T>(item: T) => T[]): number { return make(1).length; }
    run(): string { return this.build()("a").join("+") + this.take(this.build()); }
}
//= a+a7 a1

//# project export, a generic function over another library's class of a type parameter joined with another type
import { wrap } from "Two/b.ts";
const wrapped = wrap(4);
console.log(wrapped.get(), wrap("text").item, wrap({ size: 1 }).get()?.size);
wrapped.item = null;
console.log(wrapped.get());
//@ One/a.ts
export class Box<T> { item: T; constructor(item: T) { this.item = item; } get(): T { return this.item; } }
//@ Two/b.ts
import { Box } from "One/a.ts";
export function wrap<T>(item: T): Box<T | null> { return new Box<T | null>(item); }
//= 4 text 1
//= null

//# project export, a generic class that extends a class of its type parameter joined with another type
import { Slot } from "Lib/a.ts";
class Twice extends Slot<{ size: number }> { override put(item: { size: number }): void { super.put({ size: item.size * 2 }); } }
const slot = new Slot<number>(), twice = new Twice();
console.log(slot.get(), twice.item);
slot.put(4);
twice.put({ size: 1 });
console.log(slot.item, twice.get()?.size);
//@ Lib/a.ts
class Box<T> { item: T; constructor(item: T) { this.item = item; } get(): T { return this.item; } }
class Middle<T> extends Box<T | null> { constructor() { super(null); } }
export class Slot<T> extends Middle<T> { put(item: T): void { this.item = item; } }
//= null null
//= 4 2

//# project export, a method that returns 'this', overridden in the middle of three projects and below it
import { Sorted } from "Middle/b.ts";
class Plain extends Sorted { limit = 1; }
class Own extends Sorted { limit = 2; override where(text: string): this { this.log += "o"; return super.where(text); } }
for (const one of [new Plain(), new Own()])
    console.log(one.where("x").where("y").log, one.where("z").limit);
//@ Base/a.ts
export class Query { log = ""; where(text: string): this { this.log += text; return this; } }
//@ Middle/b.ts
import { Query } from "Base/a.ts";
export class Sorted extends Query { override where(text: string): this { this.log += "m"; return super.where(text); } }
//= mxmy 1
//= omxomy 2

//# alone project export, members whose types hold 'this', used through a class of the middle project
import { Tree } from "Base/a.ts";
import { Leaf } from "Middle/b.ts";
class Tagged<T> extends Tree { readonly tag: T; constructor(tag: T) { super(); this.tag = tag; } }
class Own extends Leaf { async twice(): Promise<number> { return (await super.later()).size * 2; } }
const leaf = new Leaf();
leaf.kids.push(new Leaf());
leaf.kids = [new Leaf(), new Leaf()];
console.log(leaf.kids.map(kid => kid.size).join(), leaf.each(node => node.size + 1), await new Own().twice(), leaf.box().item.size);
const tagged = new Tagged<number>(4);
tagged.kids.push(new Tagged<number>(5));
console.log(tagged.kids.filter(kid => kid.tag > 4).length, tagged.box().item.tag);
//@ Base/a.ts
export class Box<T> { item: T; constructor(item: T) { this.item = item; } }
export class Tree {
    kids: this[] = [];
    each(visit: (node: this) => number): number { return visit(this); }
    async later(): Promise<this> { return this; }
    box(): Box<this> { return new Box<this>(this); }
}
//@ Middle/b.ts
import { Tree } from "Base/a.ts";
export class Leaf extends Tree { size = 3; }
//= 3,3 4 6 3
//= 1 4

//# project export, a class below an override with a narrower result and a parameter of an object type
import { type Query } from "Base/a.ts";
import { Sorted } from "Middle/b.ts";
class Own extends Sorted { limit = 2; }
const query: Query = new Own();
console.log(query.where({ field: "x" }, 1).where({ field: "y" }, "z").log, query.also().log);
//@ Base/a.ts
export interface Test { field: string }
export class Query {
    log = "";
    where(test: Test, value: number | string): this { this.log += test.field + value; return this; }
    also(): Query { return this; }
}
//@ Middle/b.ts
import { Query, type Test } from "Base/a.ts";
export class Sorted extends Query {
    override where(test: Test, value: number | string): this { this.log += "m"; return super.where(test, value); }
    override also(): Sorted { this.log += "+"; return this; }
}
//= mx1myz mx1myz+

//# project export, a generic class overrides a library's method that returns 'this'
import { Query } from "Lib/a.ts";
class Typed<T> extends Query { item: T | null = null; override where(text: string): this { return super.where(text + "!"); } }
const query: Query = new Typed<number>();
console.log(new Typed<number>().where("a").item, query.where("a").where("b").log);
//@ Lib/a.ts
export class Query { log = ""; where(text: string): this { this.log += text; return this; } }
//= null a!b!

//# a setter override accepts the structural equivalent of a library parameter
import { Holder } from "Lib/a.ts";
class Own extends Holder<string> {
    override get held(): { item: string } { return super.held; }
    override set held(value: { item: string }) { super.held = { item: value.item + "!" }; }
}
const h: Holder<string> = new Own({ item: "a" });
h.held = { item: "b" }; console.log(h.held.item);
//@ Lib/a.ts
export interface Item<T> { item: T }
export class Holder<T> {
    protected inner: Item<T>;
    constructor(inner: Item<T>) { this.inner = inner; }
    get held(): Item<T> { return this.inner; }
    set held(value: Item<T>) { this.inner = value; }
}
//= b!

//# alone project export, members with symbol keys overridden across projects
import { type Entry, KEY, Item, keyOf, LABEL } from "Lib/a.ts";
import { Middle } from "Mid/b.ts";
class Own extends Middle {
    override [KEY] = "own";
    override [LABEL](entry: Entry): string { return "o" + entry.size; }
    override [Symbol.iterator](): Iterator<number> { let done = false; return { next: () => { if (done) return { done: true, value: undefined }; done = true; return { done: false, value: 9 }; } }; }
}
class Late extends Item { constructor() { super(); this[KEY] = "late"; } }
for (const item of [new Item(), new Middle(), new Own(), new Late()])
    console.log(keyOf(item), item[KEY], item.text(), [...item].join());
//@ Lib/a.ts
export const KEY: unique symbol = Symbol("key");
export const LABEL: unique symbol = Symbol("label");
export interface Keyed { [KEY]: string }
export interface Entry { size: number }
export class Item implements Keyed {
    [KEY] = "item";
    [LABEL](entry: Entry): string { return "i" + entry.size; }
    [Symbol.iterator](): Iterator<number> { let at = 0; return { next: () => at < 2 ? { done: false, value: at++ } : { done: true, value: undefined } }; }
    text(): string { return this[KEY] + this[LABEL]({ size: 3 }); }
}
export function keyOf(item: Keyed): string { return item[KEY]; }
//@ Mid/b.ts
import { type Entry, Item, KEY, LABEL } from "Lib/a.ts";
export class Middle extends Item { override [KEY] = "middle"; override [LABEL](entry: Entry): string { return "m" + entry.size; } }
//= item item itemi3 0,1
//= middle middle middlem3 0,1
//= own own owno3 9
//= late late latei3 0,1

//# project export, super calls a static method with the current receiver
import { Kind } from "Lib/a.ts";
class Own extends Kind { static override id = 5; static override label(): string { return super.label() + "!"; } }
console.log(Own.label());
//@ Lib/a.ts
export class Kind { static id = 1; static label(): string { return "k" + this.id; } }
//= k5!

//# project export, a derived class kept in a collection of a library's constructors
import { Shape, made } from "Lib/a.ts";
class Round extends Shape { }
made.set("round", Round);
const make = made.get("round");
if (make !== undefined) { const round = new make(3); console.log(round.size, round instanceof Round); }
//@ Lib/a.ts
export class Shape { size: number; constructor(size: number) { this.size = size; } }
export type Maker = new (size: number) => Shape;
export const made = new Map<string, Maker>();
//= 3 true

//# alone project export, an object that a library views as a narrower object type, also through a type parameter and another project
import { Store } from "Lib/a.ts";
import { Checked, known, labelled, named, total, type User } from "Mid/b.ts";
class Admin implements User { id = 7; name = "admin"; readonly label?: string; level = 3; }
class Users extends Store<User> { }
class Admins extends Store<Admin> { }
class Second extends Admin { override id = 8; }
for (const user of [new Admin(), { id: 2, name: "two", label: undefined }])
    console.log(known(user), total([user, user]), named(user, given => given.name + "!"), labelled(user), new Users().put(user));
console.log(new Admins().put(new Second()), new Checked<Second>().put(new Second()));
//@ Lib/a.ts
export class Store<T extends { id: number }> { items: T[] = []; put(item: T): number { this.items.push(item); return item.id; } }
export function sum<T extends { readonly id: number }>(items: readonly T[]): number { let all = 0; for (const item of items) all += item.id; return all; }
//@ Mid/b.ts
import { Store, sum } from "Lib/a.ts";
export interface User { id: number; name: string; readonly label?: string }
export class Checked<U extends User> extends Store<U> { override put(user: U): number { return user.name === "" ? 0 : super.put(user); } }
export function known(user: User): number { const held: { id: number } = user; return held.id; }
export function total(users: readonly User[]): number { return sum(users); }
export function named(user: User, text: (given: { name: string }) => string): string { return text(user); }
export function labelled(user: User): string { const held: { readonly name: string | number; readonly label?: string } = user; return held.label ?? `${held.name}`; }
//= 7 14 admin! admin 7
//= 2 4 two! two 2
//= 8 8

//# a library view cannot assume the type of a hidden label
import { labelled } from "Lib/lib.ts";
const value = { name: "two", label: 2 };
console.log(labelled(value));
//@ Lib/lib.ts
export interface User { id?: number; name: string }
export function labelled(user: User): string { const held: { readonly name: string | number; readonly label?: string } = user; return held.label ?? "none"; }
//! Keeping a narrowed object type while another reference can change it

//# project export, an object that a library made as an argument of its constrained generic function and class
import { idOf, made, Kept, type Part } from "Lib/a.ts";
console.log(idOf(made(0)), idOf(made(4)), new Kept<Part>().put(made(5)));
//@ Lib/a.ts
export interface Part { id: number; name: string }
class Known implements Part { id = 6; name = "known"; }
export function made(id: number): Part { return id === 0 ? new Known() : { id, name: "made" }; }
export function idOf<T extends { id: number }>(part: T): number { return part.id; }
export class Kept<T extends { id: number }> { put(part: T): number { return part.id * 2; } }
//= 6 4 10

//# project export, an instance of a library's class as its base over a type parameter joined with another type
import type { Box } from "One/a.ts";
import { Gaps, Nested, Slot } from "Two/b.ts";
const item = (box: Box<number | null>): number | null => box.get();
const slot = new Slot<number>();
const box: Box<number | null> = slot;
slot.item = 3;
console.log(item(slot), box.item, box instanceof Slot);
const inner = (box: Box<Box<string | null>>): string | null => box.item.item;
const count = (box: Box<(number | undefined)[]>): number => box.get().length;
console.log(inner(new Nested("in")), count(new Gaps(1)));
//@ One/a.ts
export class Box<T> { item: T; constructor(item: T) { this.item = item; } get(): T { return this.item; } }
//@ Two/b.ts
import { Box } from "One/a.ts";
export class Slot<T> extends Box<T | null> { constructor() { super(null); } }
export class Nested<T> extends Box<Box<T | null>> { constructor(item: T) { super(new Box<T | null>(item)); } }
export class Gaps<T> extends Box<(T | undefined)[]> { constructor(item: T) { super([item, undefined]); } }
//= 3 3 true
//= in 2

//# alone a library's generic class that iterates over itself, async too
import { Bag, Num, Dict, Two } from "Lib/lib.ts";
const b = new Bag(["p", "q"]); for (const x of b) console.log(x);
console.log([...b].join(), [...new Bag([1, 2])].length, [...new Num("t")].map(x => x + 1).join());
const d = new Dict(["a", "b"], [1, 2]); for (const [k, v] of d) console.log(k, v + 1);
for await (const v of d) console.log(v);
function all<T>(b: Bag<T>): T[] { return [...b]; }
console.log(all(b).join(), all(new Bag([{ n: 1 }])).at(0)?.n, new Map([...d]).get("b"));
class Own extends Bag<string> {} class Gen<U> extends Bag<U[]> {}
for (const x of new Own(["o"])) console.log(x);
for (const x of new Gen([[1], [2, 3]])) console.log(x.length);
const [first = "", ...others] = b; console.log(first, others.join(), [...new Two("p")].join());
//@ Lib/lib.ts
export class Bag<T> { constructor(private readonly xs: T[]) {} *[Symbol.iterator](): Generator<T> { yield* this.xs; } }
export class Num<T> extends Bag<number> { constructor(readonly t: T) { super([1, 2]); } }
export class Dict<K, V> {
  constructor(private readonly ks: K[], private readonly vs: V[]) {}
  *[Symbol.iterator](): Generator<[K, V]> {
    const values = this.vs.values();
    for (const k of this.ks) { const step = values.next(); if (step.done) break; yield [k, step.value]; }
  }
  async *[Symbol.asyncIterator](): AsyncGenerator<V> { yield* this.vs; }
}
export class It implements Iterator<number> { private n = 0; next(): IteratorResult<number> { return this.n < 2 ? { value: this.n++, done: false } : { value: undefined, done: true }; } }
export class Two<T> { constructor(readonly x: T) {} [Symbol.iterator](): It { return new It(); } }
//= p
//= q
//= p,q 2 2,3
//= a 2
//= b 3
//= 1
//= 2
//= p,q 1 2
//= o
//= 1
//= 2
//= p q 0,1

//# alone project export, a library's Iterable in for await and as one of a wider type, and the program's in the library
import { joined, made, Pair, sum } from "Lib/a.ts";
class Upto { [Symbol.iterator](): Iterator<number> { let at = 0; return { next: () => at < 2 ? { done: false, value: ++at } : { done: true, value: undefined } }; } }
for await (const item of made()) console.log(item);
const wide: Iterable<number | string> = made();
console.log([...wide].join(), joined(new Pair()), await sum(new Upto()), await sum([4]));
//@ Lib/a.ts
export class Pair { *[Symbol.iterator](): Generator<string> { yield "a"; yield "b"; } }
export function made(): Iterable<number> { return new Set([1, 2]); }
export function joined(items: Iterable<number | string>): string { return [...items].join("+"); }
export async function sum(items: Iterable<number>): Promise<number> { let all = 0; for await (const item of items) all += item; return all; }
//= 1
//= 2
//= 1,2 a+b 3 4

//# An object that a library makes as `Span & (A | B)` is a Span in the program, as one of an interface that extends Span is.
import { name, type Span, type Token } from "Lib/tokens.ts";
class Fault extends Error { constructor(message: string, readonly at: Span) { super(message); } }
const length = (span: Span): number => span.end - span.start;
const token: Token = name("abc", 4);
console.log(length(token));
if (token.kind === "name") console.log(token.text, new Fault("x", token).at.start);
//@ Lib/tokens.ts
export interface Span { readonly start: number; readonly end: number; }
export type Token = Span & ({ readonly kind: "name"; readonly text: string } | { readonly kind: "end" });
export function name(text: string, start: number): Token { return { kind: "name", text, start, end: start + text.length }; }
//= 3
//= abc 4

//# project export, overrides in a library's generic classes that are stored otherwise, and in the program's below two of them
import { Reader, List, Length } from "Lib/readers.ts";
class One<T> extends Reader<T[]> { constructor(readonly item: Reader<T>) { super(); } override read(text: string): T[] | undefined { const read = this.item.read(text); return read === undefined ? undefined : [read]; } }
class Ending extends List<number> { override read(text: string): number[] | undefined { return super.read(text)?.concat(5); } }
class Rest<T> extends List<T> { override read(text: string): T[] | undefined { return super.read(text)?.slice(1); } }
const readers: Reader<number[]>[] = [new List(new Length()), new One(new Length()), new Ending(new Length()), new Rest(new Length())];
for (const reader of readers)
    console.log(reader.read("abc")?.join(), reader.twice("ab").map(read => read?.join("+")).join());
//@ Lib/readers.ts
export abstract class Reader<T> { abstract read(text: string): T | undefined; twice(text: string): (T | undefined)[] { return [this.read(text), this.read(text)]; } }
export class List<T> extends Reader<T[]> { constructor(readonly item: Reader<T>) { super(); } override read(text: string): T[] | undefined { const read = this.item.read(text); return read === undefined ? undefined : [read, read]; } }
export class Length extends Reader<number> { override read(text: string): number | undefined { return text === "" ? undefined : text.length; } }
//= 3,3 2+2,2+2
//= 3 2,2
//= 3,3,5 2+2+5,2+2+5
//= 3 2,2

//# project export, a promise and a generator of a union whose object types name the type parameter
import { attempt, each, Runner, type Outcome } from "Lib/outcome.ts";
const show = (outcome: Outcome<string> | Outcome<number>): string => outcome.ok ? `${outcome.value}` : outcome.error;
async function twice<U>(run: () => Promise<U>): Promise<Outcome<U>> { await attempt(run); return attempt(run); }
const runner = new Runner("k");
console.log(show(await attempt(async () => "x")), show(await attempt<number>(async () => { throw new Error("no"); })), show(await twice(async () => 2)));
console.log(show(await runner.run(1)), show(await runner.own()));
for await (const outcome of each([3, 4])) if (outcome.ok) console.log(outcome.value + 1);
//@ Lib/outcome.ts
export type Outcome<T> = { ok: true; value: T } | { ok: false; error: string };
export async function attempt<T>(run: () => Promise<T>): Promise<Outcome<T>> {
    try { return { ok: true, value: await run() }; } catch (error) { return { ok: false, error: error instanceof Error ? error.message : "?" }; }
}
export async function* each<T>(items: readonly T[]): AsyncGenerator<Outcome<T>> { for (const value of items) yield { ok: true, value }; }
export class Runner<K> {
    constructor(readonly key: K) {}
    async run<T>(value: T): Promise<Outcome<T>> { return { ok: true, value }; }
    async own(): Promise<Outcome<K>> { return { ok: true, value: this.key }; }
}
//= x no 2
//= 1 k
//= 4
//= 5

//# level 2 Refused for a `for...in` loop — a library goes through the members of the program's object by name, makes one, and calls what each member holds
import { fromQuery, names, type Parser } from "Lib/a.ts";
const n: Parser<number> = { parse: raw => Number(raw) };
const s: Parser<string> = { parse: raw => raw };
const page = fromQuery({ page: n, sort: s }, { page: "3", sort: "up" });
console.log(page.page + 1, page.sort, names({ page: n, sort: s }).join());
const other = fromQuery({ on: s }, { on: "yes" });
console.log(other.on, Object.keys(other).join());
//@ Lib/a.ts
export interface Parser<T> { readonly parse: (raw: string) => T }
export type Spec<T> = { readonly [K in keyof T]: Parser<T[K]> };
export function fromQuery<T>(spec: Spec<T>, given: Record<string, string>): T {
  const out: Partial<T> = {};
  for (const name in spec) out[name] = spec[name].parse(given[name] ?? "");
  return out as T;
}
export function names<T>(spec: Spec<T>): string[] { const all: string[] = []; for (const name in spec) all.push(name); return all; }
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.

//# level 2 Refused for a `for...in` loop — a library's own generic code passes the program's object on to another library's
import { twice } from "B/b.ts";
import type { Box } from "A/a.ts";
const a: Box<number> = { value: 1 }; const b: Box<string> = { value: "x" };
const made = twice({ a, b });
console.log(made.length, made[0]?.a, made[1]?.b, JSON.stringify(0));
//@ A/a.ts
export interface Box<T> { readonly value: T }
export type Boxes<T> = { readonly [K in keyof T]: Box<T[K]> };
export function open<T>(boxes: Boxes<T>): T { const out: Partial<T> = {}; for (const k in boxes) out[k] = boxes[k].value; return out as T; }
//@ B/b.ts
import { open, type Boxes } from "A/a.ts";
const own = (): { z: number } => open({ z: { value: 5 } });
export function twice<T>(boxes: Boxes<T>): T[] { return own().z === 5 ? [open(boxes), open(boxes)] : []; }
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# a class that is not exported overrides an exported generic class's method that gives a union
import { one, type Source } from "Lib/a.ts";
const from: Source<string> = one("a");
const got = from.next(true); const none = from.next(false);
console.log(got.ok ? got.value : got.why, none.ok ? none.value : none.why);
//@ Lib/a.ts
export type Got<T> = { readonly ok: true; readonly value: T } | { readonly ok: false; readonly why: string };
export abstract class Source<T> { abstract next(more: boolean): Got<T>; }
class One<T> extends Source<T> { constructor(private readonly item: T) { super(); }
  next(more: boolean): Got<T> { return more ? { ok: true, value: this.item } : { ok: false, why: "end" }; } }
export function one<const V extends string | number>(item: V): Source<V> { return new One(item); }
//= a end

//# level 2 Refused for a `for...in` loop — a library reads the members of a mapped type that has no exported name
import { all } from "Lib/a.ts";
console.log(all<{ a: number; b: string | undefined; c: boolean }>({ a: () => 1, b: () => undefined, c: () => false }));
//@ Lib/a.ts
export function all<T>(m: { readonly [K in keyof T]: () => T[K] }): number { let n = 0; for (const k in m) if (m[k]() !== undefined) n++; return n; }
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.

//# level 2 Refused for a `for...in` loop — the library that makes a program's objects from schemas gives them to another library's generic class
import { make, type Reads } from "Lib/a.ts";
import { Shelf } from "Two/b.ts";
const reads: Reads<{ name: string; note: string | undefined }> = { name: () => "ann", note: () => undefined };
const one: { name: string; note?: string } = make(reads);
one.note = "n";
const shelf = new Shelf([make(reads), make(reads)]);
console.log(one, shelf.last()?.name, make({ size: () => 3 }).size);
shelf.each(item => console.log(item.name, item.note === undefined));
//@ Lib/a.ts
export type Reads<T> = { readonly [K in keyof T]: () => T[K] };
export function make<T>(reads: Reads<T>): T { const out: Partial<T> = {}; for (const k in reads) out[k] = reads[k](); return out as T; }
//@ Two/b.ts
export class Shelf<T> { constructor(private readonly items: T[]) {} last(): T | undefined { return this.items.at(-1); } each(run: (item: T) => void): void { this.items.forEach(item => run(item)); } }
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 3 a library copies the object of another project with a spread
import { withId, outer, same, Store, all, tagged, update } from "Lib/copies.ts";
import { row } from "Lib/copies.ts";
const a = withId({ size: 3, more: { deep: [1] } }), b = outer({ size: 4 }), c = same({ n: 1, name: "x" });
console.log(a.size, a.id, a, b, c);
const s = new Store({ size: 1, name: "n" }), n = s.next(4);
console.log(n.size, n.name, n.id, n, s.copy() === s.copy());
const o: { size?: number; id: number; z?: string } = { id: 1 }; o.z = "z"; o.size = 2;
const none: { q?: number } = {};
console.log(withId(o), "q" in withId(none));
function twice<U extends object>(u: U) { return withId(u); }
console.log(twice({ a: 1 }), twice({ b: "x" }), withId(withId({ c: true })));
type U = { kind: "a"; x: number } | { kind: "b"; y: string };
const us: U[] = [{ kind: "a", x: 1 }, { kind: "b", y: "s" }];
for (const u of us) console.log(withId(u));
const p = { n: 1 };
console.log(update(p, v => { v.n = 5; return "t"; }), p, tagged({ a: 1 }, ["x"]));
console.log(withId(row()), all([row()]), all([{ a: 1 }, { a: 2 }]));
//@ Lib/copies.ts
export function withId<T extends object>(value: T): T & { id: number } { return { ...value, id: 7 }; }
function inner<T extends object>(value: T, kind: string): T & { kind: string; id: number } { return { kind, ...value, id: 8 }; }
export function outer<T extends object>(value: T): T & { kind: string; id: number } { return inner(value, "k"); }
export function same<T extends { n: number }>(value: T): T { return { ...value, n: value.n + 1 }; }
export class Store<T extends { size: number }> {
    constructor(private readonly value: T) {}
    next(id: number) { return { ...this.value, id }; }
    copy(): T { return { ...this.value }; }
}
export function tagged<T extends object>(value: T, tags: string[]): T & { tags: string[] } { return { ...value, tags }; }
export interface Row { id: number; name: string }
export function row(): Row { return { id: 1, name: "r" }; }
export function all<T extends object>(values: readonly T[]): (T & { id: number })[] { return values.map((value, i) => ({ ...value, id: i })); }
export function update<T extends object>(value: T, change: (value: T) => string): T & { text: string } { return { ...value, text: change(value) }; }
//= 3 7 { size: 3, more: { deep: [1] }, id: 7 } { kind: "k", size: 4, id: 8 } { n: 2, name: "x" }
//= 1 n 4 { size: 1, name: "n", id: 4 } false
//= { id: 7, z: "z", size: 2 } false
//= { a: 1, id: 7 } { b: "x", id: 7 } { c: true, id: 7 }
//= { kind: "a", x: 1, id: 7 }
//= { kind: "b", y: "s", id: 7 }
//= { n: 1, text: "t" } { n: 5 } { a: 1, tags: ["x"] }
//= { id: 7, name: "r" } [{ id: 0, name: "r" }] [{ a: 1, id: 0 }, { a: 2, id: 1 }]

//# level 4 a library's spread cannot copy what is no plain object, or say what it writes beside it
import { same, held, withId } from "Lib/copies.ts";
class P { n = 1; }
same(new P());
held({ a: 1 });
withId({ id: "x", a: 1 });
//@ Lib/copies.ts
export function same<T extends object>(value: T): T { return { ...value }; }
export function withId<T extends object>(value: T): T & { id: number } { return { ...value, id: 7 }; }
export function held<T extends object>(value: T): T & { in: { x: number } } { return { ...value, in: { x: 1 } }; }
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# A type guard of a library given to the methods of an array
import { isC, type Shape } from "Library/lib.ts";
const l: Shape[] = [{ t: "c", r: 1 }, { t: "s", w: 2 }];
console.log(l.filter(isC).map(x => x.r), l.find(isC)?.r, l.every(isC), l.some(isC), l.findLast(isC)?.r);
//@ Library/lib.ts
export type Shape = { t: "c"; r: number } | { t: "s"; w: number };
export const isC = (s: Shape): s is Extract<Shape, { t: "c" }> => s.t === "c";
//= [1] 1 false true 1

//# A type guard of a library with an optional second parameter, which filter gives the index
import { isC, type Shape, type C } from "Library/lib.ts";
const l: Shape[] = [{ t: "c", r: 1 }, { t: "s", w: 2 }];
console.log(l.filter(isC).map(x => x.r));
//@ Library/lib.ts
export interface C { t: "c"; r: number } export interface S { t: "s"; w: number }
export type Shape = C | S;
export function isC(s: Shape, least?: number): s is C { return s.t === "c" && s.r >= (least ?? 0); }
//= [1]

//# level 3 A type guard of a library given to a generic function of the program
import { isC, type Shape } from "Library/lib.ts";
const l: Shape[] = [{ t: "c", r: 1 }, { t: "s", w: 2 }];
function partition<T, S extends T>(xs: readonly T[], test: (x: T) => x is S): [S[], T[]] { const a: S[] = [], b: T[] = []; for (const x of xs) if (test(x)) a.push(x); else b.push(x); return [a, b]; }
const [cs, others] = partition(l, isC); console.log(cs[0].r, others.length);
//@ Library/lib.ts
export type Shape = { t: "c"; r: number } | { t: "s"; w: number };
export const isC = (s: Shape): s is Extract<Shape, { t: "c" }> => s.t === "c";
//= 1 1

//# Functions of a library given to map, sort, filter, reduce and Array.from
import { label, byName, big, add, type P } from "Library/lib.ts";
const l: P[] = [{ name: "b", n: 2 }, { name: "a", n: 1 }];
console.log(l.map(label), l.toSorted(byName).map(p => p.name), l.filter(big).length, l.reduce(add, 0)); l.sort(byName); console.log(l[0].name, l.flatMap(p => [label(p)]), new Map(l.map(p => [p.name, p])).size, Array.from(l, label));
//@ Library/lib.ts
export interface P { name: string; n: number }
export const label = (p: P): string => `${p.name}${p.n}`; export function byName(a: P, b: P): number { return a.name < b.name ? -1 : 1; }
export const big = (p: P): boolean => p.n > 1; export const add = (s: number, p: P): number => s + p.n;
//= ["b2", "a1"] ["a", "b"] 1 3
//= a ["a1", "b2"] 2 ["a1", "b2"]

//# Type guards of a library for null, a class and a primitive
import { isDefined, isStr, isDog, Dog, Animal, notNull } from "Library/lib.ts";
const l: (number | undefined)[] = [1, undefined]; console.log(l.filter(isDefined), l.filter(notNull)); const m: (string | number)[] = ["a", 1]; console.log(m.filter(isStr), m.find(isStr));
const z: Animal[] = [new Dog(), new Animal()]; console.log(z.filter(isDog).map(d => d.bark()));
//@ Library/lib.ts
export const isDefined = <T>(x: T | undefined): x is T => x !== undefined; export function notNull<T>(x: T): x is NonNullable<T> { return x != null; }
export const isStr = (x: string | number): x is string => typeof x === "string"; export class Animal { n = 1; } export class Dog extends Animal { bark(): string { return "w"; } }
export const isDog = (a: Animal): a is Dog => a instanceof Dog;
//= [1] [1]
//= ["a"] a
//= ["w"]

//# level 3 A type guard of a library given values of the same type written in the program
import { isC } from "Library/lib.ts";
type Shape = { t: "c"; r: number } | { t: "s"; w: number };
const l: Shape[] = [{ t: "c", r: 1 }, { t: "s", w: 2 }]; console.log(l.filter(isC).map(x => x.r)); const s = l[0]; if (isC(s)) console.log(s.r);
//@ Library/lib.ts
export type Shape = { t: "c"; r: number } | { t: "s"; w: number };
export const isC = (s: Shape): s is Extract<Shape, { t: "c" }> => s.t === "c";
//= [1]
//= 1

//# an importer overrides a method with type parameters of its own that the library itself does not
import { Store, run, Cache, fill } from "Lib/lib.ts";
class Loud extends Store {
  seen: string[] = [];
  override put<T>(key: string, value: T): T { this.seen.push(key); return super.put(key, value); }
}
class Louder extends Loud { override put<T>(key: string, value: T): T { this.seen.push("!"); return super.put(key, value); } }
class Quiet extends Store {}
const loud = new Loud(), louder = new Louder(), quiet = new Quiet();
const stores: Store[] = [loud, louder, quiet, new Store()];
console.log(stores.map((s) => s.put("k", 2) + 1).join(), run(loud), run(louder), run(quiet), run(new Store()));
console.log(loud.seen.join(""), louder.seen.join(""), stores.map((s) => s.count).join());
class Doubled<T> extends Cache<T> { override map<U>(f: (x: T) => U): U[] { return [...super.map(f), ...super.map(f)]; } }
const d = new Doubled<number>([1, 2]);
console.log(d.map((x) => `${x}`).join(""), d.size(), fill(d), new Cache(["a"]).size());
//@ Lib/lib.ts
export class Store {
  count = 0;
  put<T>(key: string, value: T): T { this.count++; return value; }
  twice(): string { return `${this.put("a", 1) + 1}${this.put("b", "x")}`; }
}
export function run(s: Store): string { return s.twice() + s.put("c", true); }
export class Cache<T> {
  constructor(protected readonly items: T[]) {}
  map<U>(f: (x: T) => U): U[] { return this.items.map((x) => f(x)); }
  size(): number { return this.map((x) => [x]).length; }
}
export function fill(c: Cache<number>): number { return c.map((x) => x * 2).reduce((a, b) => a + b, 0); }
//= 3,3,3,3 2xtrue 2xtrue 2xtrue 2xtrue
//= kabc !k!a!b!c 4,4,4,1
//= 1212 4 12 1

//# such an override of a method that gives nothing, a promise, or an element of each caller's array
import { Bus, send } from "Lib/lib.ts";
class Mine extends Bus {
  log: string[] = [];
  override emit<E extends { readonly name: string }>(e: E): void { this.log.push(e.name); super.emit(e); }
  override async load<T>(x: T): Promise<T> { this.log.push("load"); return await super.load(x); }
  override first<T extends readonly unknown[]>(xs: T): T[number] { return xs[1]; }
  override pick<T>(a: T, b: T): T { return b; }
  protected override wrap<T>(x: T): T[] { return [x, x]; }
}
class Named { constructor(readonly name: string, readonly z: number) {} }
const m = new Mine();
send(m); m.emit(new Named("q", 1)); m.emit({ name: "w" });
console.log(m.log.join(), m.sent, m.first([1, 2]) + 1, m.go(), m.held(), new Bus().held(), m.size(), new Bus().size());
await m.later().then((x) => console.log(x, m.log.length));
//@ Lib/lib.ts
export class Bus {
  sent = 0;
  emit<E extends { readonly name: string }>(e: E): void { this.sent += e.name.length; }
  async load<T>(x: T): Promise<T> { return x; }
  first<T extends readonly unknown[]>(xs: T): T[number] { return xs[0]; }
  pick<T>(a: T, b: T): T { return a; }
  private same<T>(x: T): T { return x; }
  protected wrap<T>(x: T): T[] { return [x]; }
  size(): number { return this.wrap(this.same(1)).length; }
  held(): number { const pick = <T>(a: T, b: T) => this.pick(a, b); return pick(1, 2); }
  go(): number { return this.first([5, 6]) + 1; }
  async later(): Promise<number> { return (await this.load(4)) + 1; }
}
export function send(b: Bus): void { b.emit({ name: "lib" }); }
//= lib,q,w 5 3 7 2 1 2 1
//= 5 4

//# an overridden method of a library's generic class with five type parameters of its own
import { Joiner, LoudJoiner } from "Lib/lib.ts";
class Mine extends Joiner<string> { override join<A, B, C, D, E>(a: A, b: B, c: C, d: D, e: E): number { return -super.join(a, b, c, d, e); } }
const joiners: Joiner<string>[] = [new Joiner("-"), new LoudJoiner("+"), new Mine("")];
console.log(joiners.map((joiner) => joiner.join(1, "a", true, 2, "b")).join(" "));
//@ Lib/lib.ts
export class Joiner<S> { constructor(readonly separator: S) {} join<A, B, C, D, E>(a: A, b: B, c: C, d: D, e: E): number { return [a, b, c, d, e].length; } }
export class LoudJoiner<S> extends Joiner<S> { override join<A, B, C, D, E>(a: A, b: B, c: C, d: D, e: E): number { return super.join(a, b, c, d, e) * 10; } }
//= 5 50 -5

//# a function that gives the array out at its constraint, whose elements are read there at the wider type
import { out, names, near, count, type Named } from "Lib/lib.ts";
class Dog { constructor(readonly name: string, readonly age: number) {} }
const sizes: number[] = [4, 9];
const all = out(sizes);
sizes.push(5);
console.log(all.length, all.at(1), all === sizes, names([new Dog("a", 1), new Dog("b", 2)]), near(undefined), near([7]), count([true, undefined]));
//@ Lib/lib.ts
type Row = readonly (string | number)[];
export interface Named { readonly name: string }
export function out<T extends Row>(xs: T): Row { const y: Row = xs; return y; }
export function names<T extends readonly Named[]>(xs: T): string { const all: readonly Named[] = xs; return text(all) + text(xs); }
function text(all: readonly Named[]): string { return all.map((x) => x.name).join(""); }
export function near<T extends Row>(xs: T | undefined): string | number { if (xs === undefined) return "none"; const y: Row = xs; return y[0] ?? "none"; }
export function count<T extends readonly (boolean | undefined)[]>(xs: T): string { const y: readonly unknown[] = xs; return y.map((x) => `${x}`).join(); }
//= 3 9 true abab none 7 true,undefined

//# a union of arrays as the type argument holds elements of either type
import { first, copy, twice, Holder, names, type Named } from "Lib/lib.ts";
function pick(words: boolean): number[] | string[] { return words ? ["b", "a"] : [3, 1, 3]; }
class Dog { constructor(readonly name: string) {} }
class Cat { constructor(readonly name: string, readonly lives: number) {} }
function pets(dogs: boolean): Dog[] | Cat[] { if (dogs) return [new Dog("d")]; return [new Cat("c", 9)]; }
const p = pick(false);
const c = copy(p);
c.push("z");
const h = new Holder(p);
console.log(first(p), first(pick(true)), c.join(), twice(pick(true)), h.items === p, h.has(3), h.has("a"), names(pets(true)) + names(pets(false)));
//@ Lib/lib.ts
type Row = readonly (string | number)[];
export interface Named { readonly name: string }
export function first<T extends Row>(xs: T): T[number] | undefined { return xs[0]; }
export function copy<T extends Row>(xs: T): T[number][] { return [...xs]; }
export function twice<T extends Row>(xs: T): string { return one(xs) + one(xs); }
function one<T extends Row>(xs: T): string { let s = ""; for (const x of xs) s += `${x}`; return s; }
export class Holder<T extends Row> { constructor(readonly items: T) {} has(x: string | number): boolean { return this.items.includes(x); } }
export function names<T extends readonly Named[]>(xs: T): string { return xs.map((x) => x.name).join(); }
//= 3 b 3,1,3,z baba true true false dc

//# level 3 an instance method, a class and an exported arrow of a library take each caller's array
import { A, B, Box, last, names, type Last, type Named } from "Lib/lib.ts";
class Dog { constructor(readonly name: string, readonly age: number) {} }
const dogs: Dog[] = [new Dog("a", 7), new Dog("b", 8)];
const mine: Last = last;
function use(f: Last): number { return f(dogs).age; }
const sizes: number[] = [4, 9];
const as: A[] = [new A(), new B()];
console.log(as.map((a) => a.first(sizes) + 1).join(), new Box(sizes).first() + 1, new Box(["a"]).all()[0], mine(dogs).age, use(last), names(dogs));
//@ Lib/lib.ts
type Row = readonly (number | string)[];
export interface Named { readonly name: string }
export type Last = <T extends readonly Named[]>(items: T) => T[number];
export class A { first<T extends Row>(xs: T): T[number] { return xs[0]!; } }
export class B extends A { override first<T extends Row>(xs: T): T[number] { return xs[1]!; } }
export class Box<T extends Row> { constructor(readonly items: T) {} first(): T[number] { return this.items[0]!; } all(): Row { return this.items; } }
export const last = <T extends readonly Named[]>(items: T): T[number] => items[items.length - 1]!;
export const names = <T extends readonly Named[]>(items: T): string => { const all: readonly Named[] = items; return all.map((x) => x.name).join(""); };
//= 5,10 5 a 8 8 ab

//# level 3 each overload of a library's function takes each caller's array
import { at, all, pick, type Named } from "Lib/lib.ts";
class Dog { constructor(readonly name: string, readonly age: number) {} }
const sizes: number[] = [4, 9];
const dogs: Dog[] = [new Dog("a", 7)];
console.log(at(sizes) + 1, at(sizes, 1) + 1, at(["x"]).length, all(dogs), all(dogs, "-"), pick(sizes) + 1, pick(sizes, 1));
//@ Lib/lib.ts
type Row = readonly (string | number)[];
export interface Named { readonly name: string }
export function at<T extends Row>(items: T): T[number];
export function at<T extends Row>(items: T, index: number): T[number];
export function at<T extends Row>(items: T, index: number = 0): T[number] { return items[index]!; }
export function all<T extends readonly Named[]>(items: T): string;
export function all<T extends readonly Named[]>(items: T, end: string): string;
export function all<T extends readonly Named[]>(items: T, end: string = ""): string { const view: readonly Named[] = items; return view.map((x) => x.name + end).join(); }
export function pick<T extends Row>(items: T): T[number];
export function pick<T extends Row>(items: T, index: number): string;
export function pick(items: Row, index?: number): string | number { return index === undefined ? items[0]! : `${items[index]}`; }
//= 5 10 1 a a- 5 9

//# level 3 a method that takes an array of its type parameter is one with an interface's, an object literal's and a library's
import { run, Reader, type Reads } from "Lib/lib.ts";
class A implements Reads { first<T extends readonly (number | string)[]>(xs: T): T[number] { return xs[1]!; } }
const literal: Reads = { first<T extends readonly (number | string)[]>(xs: T): T[number] { return xs[0]!; } };
const a: Reads = new A();
console.log(run(a), run(literal), run(new Reader()), a.first([1, 5]) + 1);
interface Ids { ids<T extends readonly { id: number }[]>(items: T): number[] }
const ids: Ids[] = [{ ids<T extends readonly { id: number }[]>(items: T): number[] { return items.map((x) => x.id); } }];
console.log(ids.map((p) => p.ids([{ id: 1, z: "a" }]).join()).join());
//@ Lib/lib.ts
export interface Reads { first<T extends readonly (number | string)[]>(xs: T): T[number] }
export class Reader implements Reads { first<T extends readonly (number | string)[]>(xs: T): T[number] { return xs[2]!; } }
export function run(r: Reads): number { const xs: number[] = [10, 20, 30]; return r.first(xs) + 1; }
//= 21 11 31 6
//= 1

//# level 3 alone a library's generator functions and generator methods with type parameters
import { chunks, each, Tree, pairs, firstOf, numbered } from "Lib/lib.ts";
console.log([...chunks([1, 2, 3], 2)].map(c => c.length).join(), [...each(["a", "b"])].join());
for (const c of chunks("abc".split(""), 2)) console.log(c.join("+"));
console.log([...new Tree(2, new Tree(1), new Tree(3)).walk()].join(), [...new Tree("b", new Tree("a"))].join());
console.log([...pairs([1, "a"], [true])].map(([a, b]) => `${a}${b}`).join());
console.log([...firstOf([[1, 2], [3]])].join(), [...firstOf([["a"], ["b", "c"]])].join());
const it = numbered([{ id: 1, name: "x" }, { id: 2, name: "y" }]);
for (const { name, id } of it) console.log(id, name);
class Mine<T> extends Tree<T> { override *walk(): Generator<T, void, unknown> { yield this.value; yield* super.walk(); } }
const t: Tree<number> = new Mine(5);
console.log([...t.walk()].join(), [...t].join());
//@ Lib/lib.ts
export function* chunks<T>(xs: readonly T[], size: number): Generator<T[], void, unknown> { for (let i = 0; i < xs.length; i += size) yield xs.slice(i, i + size); }
export function* each<T>(xs: T[]): Generator<T> { for (const x of xs) yield x; }
export class Tree<T> {
  constructor(readonly value: T, readonly left: Tree<T> | null = null, readonly right: Tree<T> | null = null) {}
  *walk(): Generator<T, void, unknown> { if (this.left) yield* this.left.walk(); yield this.value; if (this.right) yield* this.right.walk(); }
  [Symbol.iterator](): Generator<T, void, unknown> { return this.walk(); }
}
export function* pairs<A, B>(a: A[], b: B[]): Generator<[A, B]> { for (const x of a) for (const y of b) yield [x, y]; }
export function* firstOf<T extends readonly unknown[]>(xs: readonly T[]): Generator<T[number]> { for (const x of xs) yield x[0]!; }
export function* numbered<T extends { id: number }>(xs: readonly T[]): Generator<T> { for (const x of xs) if (x.id > 0) yield x; }
//= 2,1 a,b
//= a+b
//= c
//= 1,2,3 a,b
//= 1true,atrue
//= 1,3 a,b
//= 1 x
//= 2 y
//= 5,5 5,5

//# alone a library's async generator over a T that is plain, or in the field of an object
import { one, boxed } from "Lib/lib.ts";
for await (const x of one(1)) console.log(x + 1);
for await (const x of boxed(["a"])) console.log(x.value.length);
//@ Lib/lib.ts
export async function* one<T extends string | number>(x: T): AsyncGenerator<T, void, unknown> { yield x; }
export async function* boxed<T>(xs: T[]): AsyncGenerator<{ value: T }, void, unknown> { for (const value of xs) yield { value }; }
//= 2
//= 1

//# level 3 what a library's generic generator is sent and returns, and an override that delegates to it
import { sent, Queue } from "Lib/lib.ts";
const s = sent(1, (x: string) => x.length);
console.log(s.next().value, s.next("abc").value, s.next("ab").done);
class Mine extends Queue<number> { override *drain(): Generator<number, number, unknown> { yield 0; return yield* super.drain(); } }
const q: Queue<number> = new Mine([4]);
const d = q.drain();
console.log(d.next().value, d.next().value, d.next().value);
//@ Lib/lib.ts
export class Queue<T> { constructor(private items: T[]) {} *drain(): Generator<T, number, unknown> { let n = 0; while (this.items.length > 0) { yield this.items.shift()!; n++; } return n; } }
export function* sent<T, N>(first: T, f: (x: N) => T): Generator<T, void, N> { const n = yield first; yield f(n); }
//= 1 3 true
//= 0 4 1

//# a library's generic generator held in a const
import { each } from "Lib/lib.ts";
const f = each;
console.log([...f([1, 2])].join(), [...f(["a"])].join());
//@ Lib/lib.ts
export function* each<T>(xs: T[]): Generator<T> { for (const x of xs) yield x; }
//= 1,2 a

//# a library's generator methods with type parameters of their own, and its generic generators that it keeps
import { Tools, readers, same } from "Lib/lib.ts";
console.log([...new Tools().twice("a")].join(), [...Tools.of(1, 2)].join(), [...readers([1, 2])].map(f => f()).join());
class Own extends Tools { override *twice<T>(x: T): Generator<T> { yield* super.twice(x); yield x; } }
const t: Tools = new Own();
console.log([...t.twice(3)].join(), same([1, 2]), same(["b"]));
//@ Lib/lib.ts
export class Tools {
  *twice<T>(x: T): Generator<T> { yield x; yield x; }
  static *of<T>(...xs: T[]): Generator<T> { for (const x of xs) yield x; }
}
export function* readers<T>(xs: T[]): Generator<() => T, void, unknown> { for (const x of xs) yield () => x; }
export function same<T>(xs: T[]): number { let n = 0; for (const x of inner(xs)) n++; return n; }
function* inner<T>(xs: T[]): Generator<T> { try { for (const x of xs) yield x; } finally { console.log("done"); } }
//= a,a 1,2 1,2
//= done
//= done
//= 3,3,3 2 1

//# level 3 a library's generator gives the elements of a T that is an array
import { rows, Rows } from "Lib/lib.ts";
for (const x of rows([[1, 2], [3]])) console.log(x + 1);
for (const x of rows([["a"]])) console.log(x.length);
console.log([...new Rows().all([1.5, 2])].map(x => x * 2).join());
//@ Lib/lib.ts
export function* rows<T extends readonly unknown[]>(xs: readonly T[]): Generator<T[number], void, unknown> { for (const x of xs) { for (const y of x) yield y; } }
export class Rows { *all<T extends readonly unknown[]>(xs: T): Generator<T[number]> { let i = 0; while (i < xs.length) yield xs[i++]!; } }
//= 2
//= 3
//= 4
//= 1
//= 3,4

//# level 3 alone classes over a library's generic iterable, its own cursor class, and an instance as an Iterable<T>
import { Tree, Plain, Bag, PairBag } from "Lib/lib.ts";
class Mine<T> extends Tree<T> {}
class Closed extends Tree<number> { constructor() { super([7]); } }
class P extends Plain {}
console.log([...new P()].join(), [...new Plain()].join());
console.log([...new Closed()].join());
console.log([...new Mine(["m"])].join());
for (const x of new Bag([1, 2, 3])) { if (x === 2) break; console.log(x); }
const [first] = new Bag(["a", "b"]);
console.log(first, [...new PairBag([1, 2])].join());
const it: Iterable<string> = new Tree(["z"]);
console.log([...it].join());
//@ Lib/lib.ts
export class Tree<T> { constructor(readonly xs: T[]) {} *[Symbol.iterator](): Generator<T, void, unknown> { yield* this.xs; } }
export class Plain { *[Symbol.iterator](): Generator<number, void, unknown> { yield 1; yield 2; } }
export class Cursor<T> implements Iterator<T> {
  private i = 0;
  constructor(private readonly xs: T[]) {}
  next(): IteratorResult<T> { return this.i < this.xs.length ? { done: false, value: this.xs[this.i++]! } : { done: true, value: undefined }; }
  return(): IteratorResult<T> { console.log("closed"); return { done: true, value: undefined }; }
}
export class Bag<T> { constructor(private readonly xs: T[]) {} [Symbol.iterator](): Cursor<T> { return new Cursor(this.xs); } }
export class PairBag<T> extends Bag<T> { size(): number { return 2; } }
//= 1,2 1,2
//= 7
//= m
//= 1
//= closed
//= closed
//= a 1,2
//= z

//# alone a library's generic class with a disposal
import { Resource } from "Lib/lib.ts";
{ using r = new Resource(4); console.log(r.value + 1); }
//@ Lib/lib.ts
export class Resource<T> { constructor(readonly value: T) {} [Symbol.dispose](): void { console.log("disposed"); } }
//= 5
//= disposed

//# super in a closure of a generic class over a library's generic class
import { Tree } from "Lib/lib.ts";
class Mine<T> extends Tree<T> {
  override get(n: T): T[] { const f = () => super.get(n); return [n, ...f()]; }
  override get first(): T { const f = () => super.first; return f(); }
}
const t: Tree<string> = new Mine("v");
console.log(t.get("a").join(), t.first);
//@ Lib/lib.ts
export class Tree<T> { constructor(readonly value: T) {} get(n: T): T[] { return [n, this.value]; } get first(): T { return this.value; } }
//= a,a,v v

//# alone a library's generators over the rows of a T
import { rows, all } from "Lib/lib.ts";
for (const x of rows([[1, 2], [3]])) console.log(x + 1);
for (const x of rows([["a"]])) console.log(x.length);
for await (const x of all([[true]])) console.log(x ? "t" : "f");
//@ Lib/lib.ts
export function* rows<T extends readonly unknown[]>(xs: readonly T[]): Generator<T[number], void, unknown> { for (const x of xs) for (const y of x) yield y; }
export async function* all<T extends readonly (number | boolean)[]>(xs: readonly T[]): AsyncGenerator<T[number], void, unknown> { for (const x of xs) for (const y of x) yield y; }
//= 2
//= 3
//= 4
//= 1
//= t

//# alone a library's iterables where an Iterable<T> is taken, and in for await
import { Plain, Tree } from "Lib/lib.ts";
function sum(it: Iterable<number>): number { let n = 0; for (const x of it) n += x; return n; }
console.log(sum(new Plain()), sum(new Tree([4])), new Set(new Tree([4, 4])).size, Array.from(new Tree(["q"])).join());
for await (const x of new Tree([5])) console.log(x);
//@ Lib/lib.ts
export class Tree<T> { constructor(readonly xs: T[]) {} *[Symbol.iterator](): Generator<T, void, unknown> { yield* this.xs; } }
export class Plain { *[Symbol.iterator](): Generator<number, void, unknown> { yield 1; yield 2; } }
//= 3 4 1 q
//= 5

//# alone a library's async generator over any T, and one that is stored
import { one } from "Lib/lib.ts";
const f = one;
for await (const x of one("a")) console.log(x.length);
for await (const x of f({ n: 2 })) console.log(x.n);
//@ Lib/lib.ts
export async function* one<T>(x: T): AsyncGenerator<T, void, unknown> { yield x; }
//= 1
//= 2

//# a library async generator awaits the promise given for its type parameter
import { one } from "Lib/lib.ts";
for await (const x of one(Promise.resolve(1))) console.log(x);
//@ Lib/lib.ts
export async function* one<T>(x: T): AsyncGenerator<T, void, unknown> { yield x; }
//= 1

//# a library filters by a class of the program, by its base and by its own
import { ofType, is, Base, count } from "Lib/lib.ts";
class Circle { constructor(readonly radius: number) {} }
class Big extends Circle { big = true; }
class Square { constructor(readonly side: number) {} }
class Mine extends Base { constructor() { super(2); } }
const shapes: object[] = [new Circle(1), new Square(2), new Big(3), new Mine(), new Base(1)];
console.log(ofType(shapes, Circle).map((circle) => circle.radius).join(" "), ofType(shapes, Big).length, ofType(shapes, Square).at(0)?.side);
console.log(is(shapes.at(2), Circle), is(shapes.at(1), Circle), is("x", Square), is(undefined, Square), ofType(shapes, Base).length, count(shapes));
let kinds: (new (n: number) => Circle)[] = [Circle, Big];
for (const k of kinds) console.log(ofType(shapes, k).length);
//@ Lib/lib.ts
export class Base { constructor(readonly n: number) {} }
export function ofType<T>(items: readonly object[], kind: new (size: number) => T): T[] {
  const found: T[] = [];
  for (const item of items) if (item instanceof kind) found.push(item);
  return found;
}
export function is<T>(x: unknown, kind: new (size: number) => T): boolean { return x instanceof kind; }
export function count(xs: readonly object[]): number { return ofType(xs, Base).length; }
//= 1 3 1 2
//= true false false false 2 2
//= 2
//= 1

//# a library filters by a class of another library
import { circles, Circle, kind } from "Mid/mid.ts";
import { ofType } from "Lib/lib.ts";
const all: object[] = [new Circle(4), new Circle(5)];
console.log(circles(all), ofType(all, Circle).length, ofType(all, kind()).length);
//@ Lib/lib.ts
export function ofType<T>(items: readonly object[], kind: new (size: number) => T): T[] {
  const found: T[] = [];
  for (const item of items) if (item instanceof kind) found.push(item);
  return found;
}
//@ Mid/mid.ts
import { ofType } from "Lib/lib.ts";
export class Circle { constructor(readonly radius: number) {} }
export function circles(xs: readonly object[]): number { return ofType(xs, Circle).reduce((sum, c) => sum + c.radius, 0); }
class Hidden extends Circle {}
export function kind(): new (n: number) => Circle { return Hidden; }
//= 9 2 0

//# a library filters by constructors held as one type
import { first } from "Lib/lib.ts";
import type { Kind } from "Lib/lib.ts";
interface Named { readonly name: string }
class Dog implements Named { readonly name = "d"; constructor(readonly age: number) {} }
class Cat { readonly name = "c"; constructor(readonly age: number) {} }
const kinds: Kind<Named>[] = [Dog, Cat];
const xs: object[] = [new Cat(3), new Dog(1)];
console.log(kinds.map((k) => first(xs, k)?.name).join(), first(xs, Dog)?.age, first([], Dog));
//@ Lib/lib.ts
export type Kind<T> = new (age: number) => T;
export function first<T>(xs: readonly object[], kind: Kind<T>): T | undefined {
  for (const x of xs) if (x instanceof kind) return x;
  return undefined;
}
//= d,c 1 undefined

//# Call inherited library factories through the class and callbacks
// spec: CMP-HIL-014(9)
import { Model } from "Lib/lib.ts";
class User extends Model { override name(): string { return "user"; } }
class Admin extends User { override name(): string { return "admin"; } }
const makers: (() => Model)[] = [() => User.create(), () => Admin.create(), () => Model.create()];
console.log(User.create().name(), Model.create().name(), makers.map(make => make().name()).join());
console.log(User.create() instanceof User, [1, 2].map(n => User.sized(n)).map(m => m.size).join());
console.log(User["create"]().name(), (User.create)().name());
//@ Lib/lib.ts
export class Model {
  size = 0;
  name(): string { return "model"; }
  static create(): Model { return new this(); }
  static sized(n: number): Model { const m = new this(); m.size = n; return m; }
}
//= user model user,admin,model
//= true 1,2
//= user user

//# level 4 Refuse detaching library factories that use this through a subclass
// spec: CMP-HIL-006(1)
import { Model } from "Lib/lib.ts";
class User extends Model { override name(): string { return "user"; } }
class Admin extends User { override name(): string { return "admin"; } }
const create = User.create;
const makers: (() => Model)[] = [User.create, Admin.create, Model.create];
console.log(create().name(), Model.create().name(), makers.map(make => make().name()).join());
console.log(User.create === create, create() instanceof User, [1, 2].map(User.sized).map(m => m.size).join());
const later = User["create"];
console.log(later().name(), (User.create)().name());
//@ Lib/lib.ts
export class Model {
  size = 0;
  name(): string { return "model"; }
  static create(): Model { return new this(); }
  static sized(n: number): Model { const m = new this(); m.size = n; return m; }
}
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.

//# level 3 a library's static method that uses `this`, held through a subclass
// spec: CMP-HIL-014(1)
import { Model } from "Lib/lib.ts";
class User extends Model { override name(): string { return "user"; } }
class Admin extends User { override name(): string { return "admin"; } }
const create = User.create;
try { create(); } catch (e) { console.log(e instanceof TypeError); }
const makers: (() => Model)[] = [() => User.create(), () => Admin.create(), () => Model.create()];
console.log(User.create().name(), Model.create().name(), makers.map(make => make().name()).join());
console.log(User.create === create, User.create() instanceof User, [1, 2].map(n => User.sized(n)).map(m => m.size).join());
const later = User["create"];
console.log(later === create, User["create"]().name(), (User.create)().name());
//@ Lib/lib.ts
export class Model {
  size = 0;
  name(): string { return "model"; }
  static create(): Model { return new this(); }
  static sized(n: number): Model { const m = new this(); m.size = n; return m; }
}
//= true
//= user model user,admin,model
//= true true 1,2
//= true user user

//# level 4 a static factory that uses this needs its receiver
import { Model } from "Lib/lib.ts";
class User extends Model {}
const f = User.sized;
//@ Lib/lib.ts
export class Model { size = 0; static sized(n: number = 1): Model { const m = new this(); m.size = n; return m; } }
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.

//# a subclass whose constructor takes more is refused
import { Model } from "Lib/lib.ts";
class User extends Model { constructor(n: number) { super(); } }
User.create();
//@ Lib/lib.ts
export class Model { static create(): Model { return new this(); } }
//! inherited-static-constructor

//# detaching an inherited static factory loses the receiver
import { Model } from "Lib/lib.ts";
class User extends Model { constructor(n: number) { super(); } }
const f = User.create;
//@ Lib/lib.ts
export class Model { static create(): Model { return new this(); } }
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.

//# A library's generic classes as its interface with generic methods
import { Box, Two, type Chain, make } from "Lib/lib.ts";
const c: Chain<number> = new Box(4);
const d = c.then((n) => `v${n}`);
console.log(d.at(0), (c.pair("k").at(0)?.[1] ?? 0) + 1, c.size());
const e: Chain<string> = new Two("q");
console.log(e.pair(1).length, e.then((s) => s + s));
console.log(make(3).then((n) => n + 1));
class Own extends Box<boolean> { override size(): number { return 9; } }
const o: Chain<boolean> = new Own(true);
console.log(o.size(), o.then((b) => !b), (o.pair(3).at(0)?.[0] ?? 0) + 1, o.pair("p").at(0)?.[1]);
//@ Lib/lib.ts
export interface Chain<T> { then<U>(f: (v: T) => U): U[]; pair<B>(b: B): [B, T][]; get(): T; size(): number }
export class Box<T> implements Chain<T> {
  constructor(protected v: T) {}
  then<U>(f: (v: T) => U): U[] { return [f(this.v)]; }
  pair<B>(b: B): [B, T][] { return [[b, this.v]]; }
  get(): T { return this.v; }
  size(): number { return 1; }
}
export class Two<T> extends Box<T> { override pair<B>(b: B): [B, T][] { return [[b, this.v], [b, this.v]]; } }
export function make<T>(v: T): Chain<T> { return new Box(v); }
//= v4 5 1
//= 2 ["qq"]
//= [4]
//= 9 [false] 4 true

//# A library's generic class behind another library, as the first one's interface
import { bag } from "Mid/mid.ts";
import { type Mappable } from "Lib/lib.ts";
const m: Mappable<string> = bag("ab");
console.log((m.map((s) => s.length).at(0) ?? 0) + 1);
const all: Mappable<number>[] = [bag(1), bag(2)];
console.log(all.map((one) => one.map((n) => `${n},${n}`).at(0)).join("|"));
//@ Lib/lib.ts
export interface Mappable<T> { map<U>(change: (item: T) => U): U[] }
export class Bag<T> implements Mappable<T> {
  constructor(private items: T[]) {}
  map<U>(change: (item: T) => U): U[] { return this.items.map((item) => change(item)); }
}
//@ Mid/mid.ts
import { Bag } from "Lib/lib.ts";
export function bag<T>(v: T): Bag<T> { return new Bag([v]); }
//= 3
//= 1,1|2,2

//# a local interface exposes the generic method of a linked class
import { Bag } from "Lib/lib.ts";
interface Mappable<T> { map<U>(change: (item: T) => U): U[] }
const m: Mappable<number> = new Bag([1, 2]);
console.log(m.map(x => x + 1).join());
//@ Lib/lib.ts
export class Bag<T> { constructor(private items: T[]) {} map<U>(change: (item: T) => U): U[] { return this.items.map((item) => change(item)); } }
//= 2,3

//# A literal over a library's generic class for an own interface with a generic method
import { Bag } from "Lib/lib.ts";
interface Mappable<T> { map<U>(change: (item: T) => U): U[] }
const bag = new Bag([1, 2]);
const m: Mappable<number> = { map<U>(change: (item: number) => U): U[] { return bag.map(change); } };
console.log(m.map((n) => `n${n}`).join(" "));
//@ Lib/lib.ts
export class Bag<T> { constructor(private items: T[]) {} map<U>(change: (item: T) => U): U[] { return this.items.map((item) => change(item)); } }
//= n1 n2

//# an inherited generic method dispatches through the library interface
import { Box, type M } from "Lib/lib.ts";
class Own<T> extends Box<T> {}
const m: M<number> = new Own(1);
console.log(m.map(x => x + 1));
//@ Lib/lib.ts
export interface M<T> { map<U>(f: (x: T) => U): U }
export class Box<T> implements M<T> { constructor(public item: T) {} map<U>(f: (x: T) => U): U { return f(this.item); } }
//= 2

//# An override of a listed generic method is called through the library's interface, there and here
import { Box, type M, use } from "Lib/lib.ts";
class Own extends Box<number> { override map<U>(f: (x: number) => U): U { return f(this.item * 10); } }
const m: M<number> = new Own(1);
console.log(m.map((x) => x + 1), use(new Own(2)), use(new Box(2)), use(m));
//@ Lib/lib.ts
export interface M<T> { map<U>(f: (x: T) => U): U }
export class Box<T> implements M<T> { constructor(public item: T) {} map<U>(f: (x: T) => U): U { return f(this.item); } }
export function use(m: M<number>): string { return m.map((x) => `u${x}`); }
//= 11 u20 u2 u10

//# linked class constructors keep their identities in a typed tuple
import { is } from "Lib/lib.ts";
interface Named { readonly name: string }
class Dog implements Named { readonly name = "d"; constructor(readonly age: number) {} }
class Cat { readonly name = "c"; constructor(readonly age: number) {} }
type Pair = [new (age: number) => Named, new (age: number) => Named];
const all: Pair = [Dog, Cat];
class In { readonly name = "i"; constructor(readonly age: number) {} }
function local() { const l: Pair = [Dog, In]; return [new In(1) instanceof l[1], new In(1) instanceof l[0], new Cat(1) instanceof l[1]]; }
console.log(all.map(k => is(new Cat(1), k)).join(), local().join());
console.log(all[1] === Cat, new Cat(1) instanceof all[1], new Dog(1) instanceof all[1]);
//@ Lib/lib.ts
export function is(x: object, kind: new (age: number) => { readonly name: string }): boolean { return x instanceof kind; }
//= false,true true,false,false
//= true true false

//# alone a class that is held at a type of other objects is still the class for `instanceof`, there and here
import { is } from "Lib/lib.ts";
interface Named { readonly name: string }
class Dog implements Named { readonly name = "d"; constructor(readonly age: number) {} }
class Cat { readonly name = "c"; constructor(readonly age: number) {} }
const all: (new (age: number) => Named)[] = [Dog, Cat];
function local() { class In { readonly name = "i"; constructor(readonly age: number) {} } const l: (new (age: number) => Named)[] = [Dog, In]; return [new In(1) instanceof l[1]!, new In(1) instanceof l[0]!, new Cat(1) instanceof l[1]!]; }
console.log(all.map(k => is(new Cat(1), k)).join(), local().join());
console.log(all[1] === Cat, new Cat(1) instanceof all[1]!, new Dog(1) instanceof all[1]!);
//@ Lib/lib.ts
export function is(x: object, kind: new (age: number) => { readonly name: string }): boolean { return x instanceof kind; }
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.

//# map passes the index to the original callback across a library boundary.
import { keep, kept } from "Lib/lib.ts";
const add = (x: number, y?: number): number => x + (y ?? 100);
const g: (x: number) => number = add; console.log(keep(g)); console.log([1, 2].map(kept()).join());
//@ Lib/lib.ts
let held: (x: number) => number = x => x;
export function keep(f: (x: number) => number): number { held = f; return 1; }
export function kept(): (x: number) => number { return held; }
//= 1
//= 1,3

//# a callback retains its optional index parameter through a linked object
import { keep, kept } from "Lib/lib.ts";
const add = (x: number, y?: number): number => x + (y ?? 100);
const g: (x: number) => number = add; keep({ cb: g }); console.log([1, 2].map(kept()).join());
//@ Lib/lib.ts
interface Box { cb: (x: number) => number }
let held: Box = { cb: x => x };
export function keep(box: Box): void { held = box; }
export function kept(): (x: number) => number { return held.cb; }
//= 1,3

//# level 3 map passes the index to the original callback across a library boundary.
import { keep } from "Lib/a.ts"; import { kept } from "Lib/b.ts";
const add = (x: number, y?: number): number => x + (y ?? 100);
const g: (x: number) => number = add; keep(g); console.log([1, 2].map(kept()).join());
//@ Lib/store.ts
export const store: { f: ((x: number) => number) | null } = { f: null };
//@ Lib/a.ts
import { store } from "./store.ts";
export function keep(f: (x: number) => number): void { store.f = f; }
//@ Lib/b.ts
import { store } from "./store.ts";
export function kept(): (x: number) => number { return store.f!; }
//= 1,3

//# a callback retains its optional index parameter through a linked constructor
import { Keeper } from "Lib/lib.ts";
const add = (x: number, y?: number): number => x + (y ?? 100);
const g: (x: number) => number = add; console.log([1, 2].map(new Keeper(g).kept()).join());
//@ Lib/lib.ts
export class Keeper { constructor(private readonly f: (x: number) => number) {} kept(): (x: number) => number { return this.f; } }
//= 1,3

//# map passes the index to the original callback across a library boundary.
import { keep } from "Lib/lib.ts";
const add = (x: number, y?: number): number => x + (y ?? 100);
const g: (x: number) => number = add; console.log([1, 2].map(keep(() => g)).join());
//@ Lib/lib.ts
export function keep(make: () => (x: number) => number): (x: number) => number { return make(); }
//= 1,3

//# a function that another project hands out is called with what an array method passes, where none was stored without a parameter
import { keep, kept } from "Lib/lib.ts";
const g = (x: number): number => x + 100; console.log(keep(g)); console.log([1, 2].map(kept()).join());
//@ Lib/lib.ts
let held: (x: number) => number = x => x;
export function keep(f: (x: number) => number): number { held = f; return 1; }
export function kept(): (x: number) => number { return held; }
//= 1
//= 101,102

//# level 2 Refused for exposing a class accessor as a data property — project export, parameter properties of a library's class come first, and a copy says which accessor it lacks
import { A, G, copied, hasM, type S } from "Lib/a.ts";
class B extends A { y = 2; constructor(public q: number) { super("s"); } }
const b = new B(5); const { x, ...r } = b;
console.log(Object.keys(b).join(), { ...b }, r, { ...new A("a") }, new A("a"), new G("t"));
class P implements S { v = 1; get m(): number { return 2; } }
const s: S = new P(); const c = { ...s };
console.log("m" in copied, hasM(c), hasM(s), hasM(copied), hasM({ v: 1, m: 2 }));
//@ Lib/a.ts
export class A { x = 1; constructor(public k: string, readonly z = 4) {} }
export class G<T> { a = 1; b = 2; constructor(public t: T) {} }
export interface S { v: number; readonly m: number }
class M implements S { v = 1; get m(): number { return 2; } }
const s: S = new M();
export const copied: S = { ...s };
export function hasM(o: S): boolean { return "m" in o; }
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'M' and the destination is 'S' at 'm'. Declare the accessor in the exposed type.

//# a library reads a member of a mapped type by a key of the type parameter
import { size } from "Lib/lib.ts";
type Row = { a: number; b: string };
console.log(size<Row, "a">({ a: [1, 2], b: [] }, "a"), size<Row, "b">({ a: [1, 2], b: [] }, "b"));
//@ Lib/lib.ts
type Table<E> = { [P in keyof E]: E[P][] };
export function size<E, K extends keyof E>(t: Table<E>, k: K): number { return t[k].length; }
//= 2 0

//# level 4 A library cannot rely on a disposal predicate or assert a record layout on unknown
// spec: CMP-HIL-004(4), CMP-HIL-006(1)
//@ Lib/lib.ts
export interface Disposable { dispose(): void }
function isDisposable(value: unknown): value is Disposable { return typeof value === "object" && value !== null && "dispose" in value && typeof value.dispose === "function"; }
export class Scope { readonly #all: Disposable[] = []; keep<T>(v: T): boolean { if (isDisposable(v)) { this.#all.push(v); return true; } return false; } end(): void { for (const d of this.#all) d.dispose(); } }
export function k(v: unknown): unknown { return (v as { k?: unknown } | null)?.k; }
//! Relying on a user-defined type predicate is not in Caldril at level 4. Use an inline typeof or discriminant check.
//! Accessing an object through `any` or `unknown` is not in Caldril at level 4. Check the fields and construct a typed object.

//# level 3 a library asks an object of the program for a member
import { Scope, has, k } from "Lib/lib.ts";
import { made } from "Mid/mid.ts";
class R { dispose(): void { console.log("r"); } }
class Sub extends Scope { dispose(): void {} }
const s = new Scope();
console.log(s.keep({ dispose(): void { console.log("d"); } }), s.keep(new R()), s.keep({ a: 1 }), s.keep({}), s.keep(3)); s.end();
console.log(has({ dispose: 1 }), has(new Sub()), has(new Scope()), has(made()), has([1]), has(null));
console.log(k({ k: 1 }), k(null), k({}), k({ m: 2 }), k(4));
//@ Lib/lib.ts
export interface Disposable { dispose(): void }
function isDisposable(value: unknown): value is Disposable { return typeof value === "object" && value !== null && "dispose" in value && typeof value.dispose === "function"; }
export class Scope { readonly #all: Disposable[] = []; keep<T>(v: T): boolean { if (isDisposable(v)) { this.#all.push(v); return true; } return false; } end(): void { for (const d of this.#all) d.dispose(); } }
export function has(v: unknown): boolean { return typeof v === "object" && v !== null && "dispose" in v; }
export function k(v: unknown): unknown { return typeof v === "object" && v !== null && "k" in v ? v.k : undefined; }
//@ Mid/mid.ts
import { has } from "Lib/lib.ts";
export function made(): unknown { return { dispose: has({}) }; }
//= true true false false false
//= d
//= r
//= true true false true false false
//= 1 undefined undefined undefined undefined

//# Membership tests see fields on linked objects.
import { make } from "Lib/lib.ts";
const v: unknown = make(); console.log(typeof v === "object" && v !== null && "k" in v);
//@ Lib/lib.ts
export function make(): unknown { return { k: 1 }; }
//= true

//# level 4 A member name alone cannot prove the method and fields promised by a predicate
// spec: CMP-HIL-004(4)
//@ Lib/lib.ts
interface Disposable { dispose(): void | Promise<void> }
interface Problem { readonly status: number; readonly title: string; readonly tags?: readonly string[] }
function isDisposable(v: unknown): v is Disposable { return typeof v === "object" && v !== null && "dispose" in v; }
function isProblem(v: unknown): v is Problem { return typeof v === "object" && v !== null && "status" in v && typeof v.status === "number"; }
export async function end<T>(v: T): Promise<void> { if (isDisposable(v)) await v.dispose(); else console.log("none"); }
export function describe<T>(v: T): string { return isProblem(v) ? v.status + v.title + (v.tags ?? []).join() : "none"; }
//! Relying on a user-defined type predicate is not in Caldril at level 4. Use an inline typeof or discriminant check.
//! Relying on a user-defined type predicate is not in Caldril at level 4. Use an inline typeof or discriminant check.

//# level 3 what a library's type guard says of an object of the program
import { describe, end } from "Lib/lib.ts";
class R { n = 1; dispose(): void { console.log("r"); } }
class P { async dispose(): Promise<void> { console.log("p"); } }
class Issue { constructor(readonly status: number, readonly title: string, readonly more = [1]) {} }
await end(new R()); await end(new P()); await end({ b: 1, dispose(): void { console.log("o"); } }); await end({ b: 1 });
console.log(describe(new Issue(1, "t")), describe({ status: 2, title: "u", tags: ["x", "y"], z: 1 }), describe({ status: "2", title: "u" }), describe({}));
//@ Lib/lib.ts
interface Disposable { dispose(): void | Promise<void> }
interface Problem { readonly status: number; readonly title: string; readonly tags?: readonly string[] }
function isDisposable(v: unknown): v is Disposable { return typeof v === "object" && v !== null && "dispose" in v; }
function isProblem(v: unknown): v is Problem { return typeof v === "object" && v !== null && "status" in v && typeof v.status === "number"; }
export async function end<T>(v: T): Promise<void> { if (isDisposable(v)) await v.dispose(); else console.log("none"); }
export function describe<T>(v: T): string { return isProblem(v) ? v.status + v.title + (v.tags ?? []).join() : "none"; }
//= r
//= p
//= o
//= none
//= 1t 2ux,y none none

//# level 3 A library's types and functions of values that may be promises, with the program's functions
import { type Base, type Layer, Chain, log, define, first, runLayer, withUser } from "Lib/layers.ts";
const withDb = define(() => ({ db: "main" }));
const both = <A extends object, B extends object>(a: Layer<A>, b: Layer<B>): Layer<A & B> => async c => ({ ...(await a(c)), ...(await b(c)) });
const made = await both(withUser, withDb)({ path: "/x" }); console.log(made.user, made.db);
console.log(await runLayer(withUser, a => a.user, { path: "/" }), await runLayer(define(async (c: Base) => ({ at: c.path })), async a => a.at, { path: "/q" }));
console.log(await first([withDb, async () => ({ db: "other" })], { path: "/" }).then(r => r.db));
const chain = new Chain().use(log).use(async c => c.path === "/no" ? { kind: "problem", status: 403 } : { kind: "next" });
console.log(await chain.go({ path: "/" }), await chain.go({ path: "/no" }));
//@ Lib/layers.ts
export type Base = { readonly path: string };
export type Layer<A extends object> = (c: Base) => A | Promise<A>;
export function define<A extends object>(l: Layer<A>): Layer<A> { return l; }
export const withUser: Layer<{ user: string }> = async () => ({ user: "ann" });
export async function runLayer<A extends object>(l: Layer<A>, h: (a: A) => string | Promise<string>, c: Base): Promise<string> { return h(await l(c)); }
export async function first<A extends object>(ls: Layer<A>[], c: Base): Promise<A> { return ls[0]!(c); }
export class Chain {
  private readonly steps: Step[] = [];
  use(...steps: Step[]): this { this.steps.push(...steps); return this; }
  async go(c: Base): Promise<string> { let n = 0; for (const s of this.steps) { const r = await s(c); if (r.kind === "problem") return `problem ${n} ${r.status}`; n++; } return `ok ${n}`; }
}
export type Step = (c: Base) => { kind: "problem"; status: number } | { kind: "next" } | Promise<{ kind: "problem"; status: number } | { kind: "next" }>;
export const log: Step = () => ({ kind: "next" });
//= ann main
//= ann /q
//= main
//= ok 2 problem 1 403

//# level 3 A program's generic code copies the objects of a library, at the types that it is given for them
import { a, b, first, plain, withDb, withUser, prob, type Layer } from "Lib/l.ts";
const copy = <T extends object>(x: T): T => ({ ...x });
const join = { ...a, ...b }; const reverse = { ...b, ...a };
const id = <T extends object>(x: T, id: number): T & { id: number } => ({ ...x, id });
const set = <T extends object>(x: T & { x: number }): T & { x: number } => ({ ...x, x: 5 });
console.log(copy(a), copy(b), copy(plain()), id(a, 5), join, reverse, set(a), copy({ p: 1 }));
console.log(copy(first), Object.keys(copy(first)).join(), "o" in copy(b), copy(b).o);
const c = copy(a); c.x = 9; console.log(a.x, c.x);
const snap = <T extends object>(x: T, f: () => number): T & { t: number } => ({ ...x, t: f() });
console.log(snap(a, () => { a.x = 6; return 1; }).x, a.x);
const both = <A extends object, B extends object, C extends object>(a: Layer<A>, b: Layer<B>, merge: (x: A, y: B) => C): Layer<C> => async c => {
  const x = await a(c); if (x.kind === "problem") return x;
  const y = await b(c); if (y.kind === "problem") return y;
  return { kind: "ok", adds: merge(x.adds, y.adds) };
};
for (const p of ["", "q"]) { const r = await both(withUser, both(withDb, prob, (x, y) => ({ ...x, ...y })), (x, y) => ({ ...x, ...y }))({ p }); console.log(r.kind === "ok" ? `${r.adds.user} ${r.adds.db} ${r.adds.n}` : r.status); }
//@ Lib/l.ts
export const a = { x: 1, y: "s" };
export const b: { o?: number; z: number[] } = { z: [1] };
export function plain() { return { deep: { d: 1 }, t: true }; }
export const first: { p: number; q?: string } = (() => { const r: { p: number; q?: string } = { q: "q", p: 1 }; return r; })();
export type Ok<A> = { kind: "ok"; adds: A }; export type Problem = { kind: "problem"; status: number };
export type Layer<A extends object> = (c: { p: string }) => Ok<A> | Problem | Promise<Ok<A> | Problem>;
export const withUser: Layer<{ user: string }> = async () => ({ kind: "ok", adds: { user: "ann" } });
export const withDb: Layer<{ db: string }> = () => ({ kind: "ok", adds: { db: "main" } });
export const prob: Layer<{ n: number }> = c => c.p === "q" ? { kind: "problem", status: 403 } : { kind: "ok", adds: { n: 1 } };
//= { x: 1, y: "s" } { z: [1] } { deep: { d: 1 }, t: true } { x: 1, y: "s", id: 5 } { x: 1, y: "s", z: [1] } { z: [1], x: 1, y: "s" } { x: 5, y: "s" } { p: 1 }
//= { q: "q", p: 1 } q,p false undefined
//= 1 9
//= 1 6
//= ann main 1
//= 403

//# A program's generic code copies the objects of a library, at the types that it is given for them
import { a, b, first, plain, withDb, withUser, prob, type Layer } from "Lib/l.ts";
const copy = <T extends object>(x: T): T => ({ ...x });
const join = <A extends object, B extends object>(a: A, b: B): A & B => ({ ...a, ...b });
const id = <T extends object>(x: T, id: number): T & { id: number } => ({ ...x, id });
const set = <T extends object>(x: T & { x: number }): T & { x: number } => ({ ...x, x: 5 });
console.log(copy(a), copy(b), copy(plain()), id(a, 5), join(a, b), join(b, a), set(a), copy({ p: 1 }));
console.log(copy(first), Object.keys(copy(first)).join(), "o" in copy(b), copy(b).o);
const c = copy(a); c.x = 9; console.log(a.x, c.x);
const snap = <T extends object>(x: T, f: () => number): T & { t: number } => ({ ...x, t: f() });
console.log(snap(a, () => { a.x = 6; return 1; }).x, a.x);
const both = <A extends object, B extends object>(a: Layer<A>, b: Layer<B>): Layer<A & B> => async c => {
  const x = await a(c); if (x.kind === "problem") return x;
  const y = await b(c); if (y.kind === "problem") return y;
  return { kind: "ok", adds: { ...x.adds, ...y.adds } };
};
for (const p of ["", "q"]) { const r = await both(withUser, both(withDb, prob))({ p }); console.log(r.kind === "ok" ? `${r.adds.user} ${r.adds.db} ${r.adds.n}` : r.status); }
//@ Lib/l.ts
export const a = { x: 1, y: "s" };
export const b: { o?: number; z: number[] } = { z: [1] };
export function plain() { return { deep: { d: 1 }, t: true }; }
export const first: { p: number; q?: string } = (() => { const r: { p: number; q?: string } = { q: "q", p: 1 }; return r; })();
export type Ok<A> = { kind: "ok"; adds: A }; export type Problem = { kind: "problem"; status: number };
export type Layer<A extends object> = (c: { p: string }) => Ok<A> | Problem | Promise<Ok<A> | Problem>;
export const withUser: Layer<{ user: string }> = async () => ({ kind: "ok", adds: { user: "ann" } });
export const withDb: Layer<{ db: string }> = () => ({ kind: "ok", adds: { db: "main" } });
export const prob: Layer<{ n: number }> = c => c.p === "q" ? { kind: "problem", status: 403 } : { kind: "ok", adds: { n: 1 } };
//! Assuming a spread of open types satisfies their intersection is not in Caldril at level 4. Name the combined fields explicitly and resolve overlapping keys.
//! Assuming a spread of open types satisfies their intersection is not in Caldril at level 4. Name the combined fields explicitly and resolve overlapping keys.

//# level 3 Generic spread copies all own keys from a linked object.
import { wide } from "Lib/l.ts";
const copy = <T extends object>(x: T): T => ({ ...x });
const result = copy(wide); console.log(result.x, Object.keys(result).join());
//@ Lib/l.ts
const a = { x: 1, y: "s" };
export const wide: { x: number } = a;
//= 1 x,y

//# level 3 generic code can copy the fields of a linked class
import { C } from "Lib/l.ts";
const copy = <T extends object>(x: T): T => ({ ...x });
const x = new C(); const y = copy(x);
console.log(y.n, y !== x);
//@ Lib/l.ts
export class C { n = 1; }
//= 1 true

//# level 2 Refused for a `for...in` loop — a library selects members by a key, goes through them, replaces one and copies the object, all of another project's objects
import { Store, replaced, stamped, both, listed } from "Lib/both.ts";
const s = new Store<{ a: number; b: string }>({ a: [1, 2], b: ["x"] });
console.log(s.size("a"), s.size("b"), s.total());
const o = { id: 1, name: "n" };
console.log(replaced(o, "id", 5), both(o, "name", "m"), listed(o), replaced(stamped(o, 3), "at", 4), o);
//@ Lib/both.ts
export type Table<E> = { [P in keyof E]: E[P][] };
export class Store<E> {
    constructor(public t: Table<E>) {}
    size<K extends keyof E>(k: K): number { return this.t[k].length; }
    total(): number { let n = 0; for (const k in this.t) n += this.t[k].length; return n; }
}
export function replaced<T extends object, K extends keyof T>(value: T, key: K, next: T[K]): T { return { ...value, [key]: next }; }
export function stamped<T extends object>(value: T, at: number): T & { at: number } { return { ...value, at }; }
export function both<T extends object, K extends keyof T>(value: T, key: K, next: T[K]): T & { at: number } { return stamped(replaced(value, key, next), 1); }
export function listed<T extends object>(value: T): string { return Object.keys(value).join(); }
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.

//# an override in a library adds an optional parameter to a method with type parameters of its own
import { A, D, E, mk } from "Lib/lib.ts";
for (const x of [new A(), new D(), new E(), mk()] as A[]) console.log(x.sel("s", 1), x.sel(2, 3));
const d: D = new E();
console.log(d.sel("q"), d.sel("q", 2));
//@ Lib/lib.ts
export class A { sel<M>(a: M, b: number): M | null { return b > 2 ? null : a; } }
export class D extends A { override sel<M>(a: M, b?: number): M { return a; } }
export class E extends D { override sel<M>(a: M, b?: number): M { console.log("E", b); return super.sel(a, b); } }
class H extends A { override sel<M>(a: M, b?: number): M { return a; } }
export const mk = (): A => new H();
//= s null
//= s 2
//= E 1
//= E 3
//= s 2
//= s 2
//= E undefined
//= E 2
//= q q

//# a type argument that is a union of arrays is read as an array of what they hold
import { first } from "Lib/lib.ts";
function pick(words: boolean): number[] | string[] { return words ? ["a", "b"] : [1, 2]; }
console.log(first(pick(true)), first(pick(false)));
//@ Lib/lib.ts
export function first<T extends readonly (string | number)[]>(xs: T): T[number] | undefined { return xs[0]; }
//= a 1

//# Call an inherited library method through the derived class
// spec: CMP-HIL-014(9)
import { C } from "Lib/a.ts";
class Client extends C { static override n = 2; }
console.log(Client.f());
//@ Lib/a.ts
export class C { static n = 1; static f(): number { return this.n; } }
//= 2

//# level 4 Refuse detaching an inherited static method that reads this
// spec: CMP-HIL-006(1)
import { D } from "Lib/a.ts";
const f = D.f;
console.log(f());
//@ Lib/a.ts
export class C { static n = 1; static f(): number { return this.n; } }
export class D extends C { }
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.

//# level 3 an inherited static method that uses this is read as a value through a subclass
// spec: CMP-HIL-014(1)
import { D } from "Lib/a.ts";
const f = D.f;
try { console.log(f()); } catch (e) { console.log(e instanceof TypeError); }
console.log(D.f());
//@ Lib/a.ts
export class C { static n = 1; static f(): number { return this.n; } }
export class D extends C { }
//= true
//= 1

//# level 2 Refused for exposing a class accessor as a data property — project a copy of an object seen as an interface lacks the accessors of a class of another project
import { mk, copy, rest, type V } from "Lib/lib.ts";
class H implements V { get a(): number { return 7; } b = 2; }
const v = mk(); const { b, ...r } = v;
console.log({ ...v }, "a" in { ...v }, r, "a" in v);
console.log(copy(new H()), copy({ a: 1, b: 3 }), rest(new H()), "a" in copy(new H()));
//@ Lib/lib.ts
export interface V { readonly a: number; b: number; }
class G<T> implements V { #t: T; constructor(t: T) { this.#t = t; } get a(): number { return this.#t === undefined ? 0 : 7; } b = 2; }
export function mk(): V { return new G("t"); }
export function copy(v: V): V { return { ...v }; }
export function rest(v: V): Omit<V, "b"> { const { b, ...r } = v; return r; }
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'G<string>' and the destination is 'V' at 'a'. Declare the accessor in the exposed type.

//# level 3 project an object rest of an instance of a library's class
import { A, G, P, mk } from "Lib/lib.ts";
const { x, ...r } = new A("s"); const { b, ...none } = new G(); const { u, ...p } = new P<string>("w");
console.log(x, r, b, none, u, p);
let y = 0, z: { k: string; z: number; }; ({ x: y, ...z } = mk());
const f = ({ x, ...o }: A) => o;
console.log(y, z, f(mk()));
//@ Lib/lib.ts
export class A { x = 1; constructor(public k: string, readonly z = 4) {} }
export class G { get a(): number { return 7; } b = 2; d?: number = 5; }
class D extends A {}
export function mk(): A { return new D("d"); }
export class P<T> { u = 1; constructor(public t: T) {} }
//= 1 { k: "s", z: 4 } 2 { d: 5 } 1 { t: "w" }
//= 1 { k: "d", z: 4 } { k: "d", z: 4 }

//# level 3 a copy includes the extra field of the actual subclass
import { mk } from "Lib/lib.ts";
console.log({ ...mk() });
//@ Lib/lib.ts
export class A { x = 1; }
class D extends A { more = true; }
export function mk(): A { return new D(); }
//= { x: 1, more: true }

//# level 3 project a copy of a library's instance has an abstract field where the class that implements it makes it
import { C, D, E } from "Lib/lib.ts";
const { c, ...r } = new C(); console.log(r); console.log({ ...new D(1, 2) }, { ...new E() });
const c2 = new C(); const m = { z: 1, ...c2, c: 5 }; console.log(m); for (const k of Object.keys({ ...new C() })) console.log(k);
class F extends C { q = 3; } console.log({ ...new F() });
//@ Lib/lib.ts
abstract class A { abstract a: number; abstract b: number; c = 1; }
export class C extends A { b = 1; a = 2; }
export class D extends A { x = 1; constructor(public a: number, public b: number) { super(); } }
abstract class M extends A { b = 9; d = 1; }
export class E extends M { a = 2; }
//= { b: 1, a: 2 }
//= { c: 1, a: 1, b: 2, x: 1 } { c: 1, b: 9, d: 1, a: 2 }
//= { z: 1, c: 5, b: 1, a: 2 }
//= c
//= b
//= a
//= { c: 1, b: 1, a: 2, q: 3 }

//# project a copy of a library's instance has an abstract field where the class that implements it makes it
import { C, D, E } from "Lib/lib.ts";
const { c, ...r } = new C(); console.log(r); console.log({ ...new D(1, 2) }, { ...new E() });
const c2 = new C(); const m = { z: 1, ...c2, c: 5 }; console.log(m); for (const k in { ...new C() }) console.log(k);
class F extends C { q = 3; } console.log({ ...new F() });
//@ Lib/lib.ts
abstract class A { abstract a: number; abstract b: number; c = 1; }
export class C extends A { b = 1; a = 2; }
export class D extends A { x = 1; constructor(public a: number, public b: number) { super(); } }
abstract class M extends A { b = 9; d = 1; }
export class E extends M { a = 2; }
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! A `for...in` loop is not in Caldril at level 4. Iterate over Object.keys with for of.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 3 project the object says it where its type is the library's abstract class
import { A, mk, ac, one } from "Lib/lib.ts";
const x: A = mk(); console.log({ ...x }); const { c, ...r } = x; console.log(r); const m2 = { z: 0, ...one(), c: 8 }; console.log(m2); for (const k of Object.keys(r)) console.log(k); console.log("a" in { ...ac() }, { ...ac() });
abstract class L extends A { abstract z: number; } class M extends L { z = 1; b = 2; a = 3; } const l: L = new M(); console.log({ ...l }, Object.keys(l));
//@ Lib/lib.ts
export abstract class A { abstract a: number; abstract b: number; c = 1; }
class C extends A { b = 1; a = 2; }
class D extends A { b = 1; a = 7; }
export function mk(): A { return new C(); } export function one(): A { return new C(); } export function ac(): A { return new D(); }
//= { c: 1, b: 1, a: 2 }
//= { b: 1, a: 2 }
//= { z: 0, c: 8, b: 1, a: 2 }
//= b
//= a
//= true { c: 1, b: 1, a: 7 }
//= { c: 1, z: 1, b: 2, a: 3 } ["c", "z", "b", "a"]

//# project the object says it where its type is the library's abstract class
import { A, mk, ac, one } from "Lib/lib.ts";
const x: A = mk(); console.log({ ...x }); const { c, ...r } = x; console.log(r); const m2 = { z: 0, ...one(), c: 8 }; console.log(m2); for (const k of Object.keys(r)) console.log(k); console.log("a" in { ...ac() }, { ...ac() });
abstract class L extends A { abstract z: number; } class M extends L { z = 1; b = 2; a = 3; } const l: L = new M(); console.log({ ...l }, Object.keys(l));
//@ Lib/lib.ts
export abstract class A { abstract a: number; abstract b: number; c = 1; }
class C extends A { b = 1; a = 2; }
class D extends A { b = 1; a = 7; }
export function mk(): A { return new C(); } export function one(): A { return new C(); } export function ac(): A { return new D(); }
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# a library's static member that uses this is reached through this
import { C } from "Lib/a.ts";
class D extends C { static again(): C { return this.make(); } }
console.log(D.again() instanceof D);
//@ Lib/a.ts
export class C { static make(): C { return new this(); } }
//= true

//# project export, a static accessor of a library reads a member of the class it is reached through
import { Model } from "Lib/lib.ts";
class User extends Model { static override table = "users"; }
class Admin extends User {}
console.log(User.source, "|", Model.source, "|", Admin.source);
User.table = "people";
console.log(User.source, Admin.source, Model.table);
//@ Lib/lib.ts
export class Model { static table = "none"; static get source(): string { return `from ${this.table}`; } }
//= from users | from none | from users
//= from people from people none

//# project export, static members of a library that call others, construct, and use `this` in a function
// spec: CMP-HIL-014(1)
import { Model, Base } from "Lib/lib.ts";
class User extends Model {
  static override readonly table = "users";
  static override key(n: number): string { return "u" + n; }
  static override get size(): number { return 7; }
}
const u = User.create(3);
console.log(u instanceof User, User.describe([1, 2]), User.twice(4));
console.log(Model.describe([1]), Model.twice(4), Model.create(1) instanceof User);
class Leaf extends Base { static override label = "leaf"; }
console.log(Leaf.hello(), Leaf.loop(3));
const f = (items: number[]) => User.describe(items);
console.log(f([5]));
//@ Lib/lib.ts
export class Model {
  static readonly table: string = "none";
  private static count = 0;
  constructor(readonly id: number) {}
  static key(n: number): string { return "k" + n; }
  static get size(): number { return 1; }
  static create(id: number): Model { console.log("create", this.table, this.key(id)); return new this(id); }
  static describe(items: number[]): string { return items.map(x => this.table + "." + this.key(x)).join() + this.size + this.count; }
  static twice(n: number): string { return this.describe([n]) + this.describe([n + 1]); }
}
export abstract class Base {
  static label = "base";
  static hello(): string { return "hello " + this.label + this.loop(1); }
  static loop(n: number): string { return n === 0 ? this.label : "-" + this.loop(n - 1); }
}
//= create users u3
//= true users.u1,users.u270 users.u470users.u570
//= create none k1
//= none.k110 none.k410none.k510 false
//= hello leaf-leaf ---leaf
//= users.u570

//# project export, the statics that a library reads through `this` have the subclass's types
import { Model } from "Lib/lib.ts";
class Item extends Model {
  static override title = "item";
  static override parts: string[] = ["a", "b"];
  protected static override secret(): string { return "mine"; }
  static override make = (n: number) => n * 100;
}
console.log(Item.text(), Model.text(), Item.level, Model.level);
//@ Lib/lib.ts
export class Model {
  static title: string | undefined = undefined;
  static parts: string[] = [];
  static make: (n: number) => number = n => n + 1;
  protected static secret(): string { return "theirs"; }
  static text(): string { return (this.title ?? "no title") + this.parts.length + this.secret() + this.make(1) + (this.title !== undefined ? this.title.length : "-"); }
  static get level(): number { let n = 0; for (const p of this.parts) n += p.length; return n; }
}
//= item2mine1004 no title0theirs2- 2 0

//# project export, a library's class between the static accessor and the program
import { User } from "Mid/mid.ts";
import { Model } from "Lib/lib.ts";
class Own extends User { static override table = "own"; }
console.log(User.source, Own.source, Model.source, Own.both());
//@ Lib/lib.ts
export class Model { static table = "none"; static get source(): string { return `from ${this.table}`; } }
//@ Mid/mid.ts
import { Model } from "Lib/lib.ts";
export class User extends Model { static override table = "users"; static both(): string { return this.source + this.table; } }
//= from users from own from none from ownown

//# project export, a generic and an abstract class reach a library's static accessor
import { Model } from "Lib/lib.ts";
class Box<T> extends Model { static override table = "box"; v?: T; }
abstract class Abs extends Model { static override table = "abs"; }
console.log(Box.source, Abs.source);
//@ Lib/lib.ts
export class Model { static table = "none"; static get source(): string { return `from ${this.table}`; } }
//= from box from abs

//# project export, a library reads a subclass's instance through `this`
import { Model, Shape } from "Lib/lib.ts";
class Round extends Shape { override name(): string { return "round"; } }
class User extends Model { static override shape: Round = new Round(); static override make(): Round { return new Round(); } }
console.log(User.text(), Model.text());
//@ Lib/lib.ts
export class Shape { name(): string { return "shape"; } }
export class Model { static shape: Shape = new Shape(); static make(): Shape { return new Shape(); } static text(): string { return this.shape.name() + this.make().name(); } }
//= roundround shapeshape

//# project export, a static method updates its receiver field
import { Model } from "Lib/lib.ts";
class User extends Model {}
console.log(User.next(), User.next(), Model.count, Model.next(), User.count);
//@ Lib/lib.ts
export class Model { static count = 0; static next(): number { return ++this.count; } }
//= 1 2 0 1 2

//# project export refusal, a library's static method reads its private `#` member through `this`
import { Model } from "Lib/lib.ts";
class User extends Model {}
console.log(User.next());
//@ Lib/lib.ts
export class Model { static #count = 0; static next(): number { return this.#count; } }
//! static-receiver-rebinding

//# project export, a static accessor in a library reads subclass overrides
import { Model } from "Lib/lib.ts";
class A extends Model { static a = "a"; static override get table(): string { return this.a; } }
class B extends A { static override a = "b"; }
console.log(A.source, B.source);
//@ Lib/lib.ts
export class Model { static get table(): string { return "none"; } static get source(): string { return `from ${this.table}`; } }
//= from a from b

//# project export, a program's static members reach a library's through their own `this`
import { Model } from "Lib/lib.ts";
class User extends Model {
  static override table = "users";
  static both(): string { return this.source + "/" + this.find(1) + this.table; }
  static made(): Model { return this.create(); }
}
class Admin extends User { static override table = "admins"; }
console.log(User.both(), Admin.both());
console.log(User.made() instanceof Admin, Admin.made() instanceof Admin);
//@ Lib/lib.ts
export class Model {
  static table = "none";
  static get source(): string { return `from ${this.table}`; }
  static find(id: number, also = "x"): string { return this.table + id + also; }
  static create(): Model { return new this(); }
}
//= from users/users1xusers from admins/admins1xadmins
//= false true

//# project export, an override that takes `{ key: number }` where the library's method takes `{ key: K }`
import { Table, NumberTable } from "Lib/lib.ts";
const table: Table<number> = new NumberTable();
console.log(table.put({ key: 4 }, "x"), new Table<string>().put({ key: "k" }, 1));
//@ Lib/lib.ts
export class Table<K> { put<V>(entry: { key: K }, value: V): string { return "base"; } }
export class NumberTable extends Table<number> { override put<V>(entry: { key: number }, value: V): string { return `number ${entry.key + 1}`; } }
//= number 5 base

//# project export, the same override of a method without type parameters
import { type Table, NumberTable } from "Lib/lib.ts";
const table: Table<number> = new NumberTable(4);
console.log(table.put({ key: 2 }), table.again(), new NumberTable(1).put({ key: 4 }));
//@ Lib/lib.ts
export class Table<K> { constructor(readonly k: K) {} put(entry: { key: K }): string { return "base"; } again(): string { return this.put({ key: this.k }); } }
export class NumberTable extends Table<number> { override put(entry: { key: number }): string { return `number ${entry.key + 1}`; } }
//= number 3 number 5 number 5

//# project export, a program's class, literal and interface as the library's object type
import { type Table, NumberTable } from "Lib/lib.ts";
class E { key = 7; }
interface P { key: number }
const table: Table<number> = new NumberTable(4), e: { key: number } = { key: 1 }, p: P = { key: 2 };
console.log(table.put(new E(), 1), table.put(e, 1), table.put(p, 1), new NumberTable(1).put(p, 1), new NumberTable(1).put(new E(), 1));
//@ Lib/lib.ts
export class Table<K> { constructor(readonly k: K) {} put<V>(entry: { key: K }, value: V): string { return "base"; } }
export class NumberTable extends Table<number> { override put<V>(entry: { key: number }, value: V): string { return `number ${entry.key + 1}`; } }
//= number 8 number 2 number 3 number 3 number 8

//# project export, a program's generic code gives the object to a library's override
import { type Table, NumberTable, make } from "Lib/lib.ts";
function putAll<K>(t: Table<K>, k: K): string { return t.put({ key: k, more: () => [k] }, 1); }
console.log(putAll(new NumberTable(4), 9), putAll<number>(make(), 1));
console.log(make().put({ key: 5, more: () => [5, 6] }, 1), make().put({ key: 5 }, 1));
//@ Lib/lib.ts
export class Table<K> { constructor(readonly k: K) {} put<V>(entry: { key: K; more?: () => K[] }, value: V): string { return "base"; } }
export class NumberTable extends Table<number> { override put<V>(entry: { key: number; more?: () => number[] }, value: V): string { return `number ${entry.key + 1} ${entry.more?.().length}`; } }
export function make(): Table<number> { return new NumberTable(1); }
//= number 10 1 number 2 1
//= number 6 2 number 6 undefined

//# project export, an override that takes an array of the object type
import { type Table, NumberTable } from "Lib/lib.ts";
const t: Table<number> = new NumberTable();
const o = { key: 1 };
console.log(t.put([{ key: 2 }, { key: 3 }], 1));
//@ Lib/lib.ts
export class Table<K> { put<V>(e: { key: K }[], v: V): number { return 0; } }
export class NumberTable extends Table<number> { override put<V>(e: { key: number }[], v: V): number { let n = 0; for (const x of e) n += x.key; return n; } }
//= 5

//# project export, an override that gives an array of the object type
import { type Table, NumberTable } from "Lib/lib.ts";
const t: Table<number> = new NumberTable();
const o = { key: 1 };
console.log(t.put(4, 1).map(x => x.key).join());
//@ Lib/lib.ts
export class Table<K> { put<V>(k: K, v: V): { key: K }[] { return [{ key: k }]; } }
export class NumberTable extends Table<number> { override put<V>(k: number, v: V): { key: number }[] { return [{ key: k + 1 }, { key: 2 }]; } }
//= 5,2

//# project export, an override that takes and promises the object type
import { type Table, NumberTable } from "Lib/lib.ts";
const t: Table<number> = new NumberTable();
const o = { key: 1 };
console.log((await t.put({ key: 1 }, 1)).key);
//@ Lib/lib.ts
export class Table<K> { async put<V>(e: { key: K }, v: V): Promise<{ key: K }> { return e; } }
export class NumberTable extends Table<number> { override async put<V>(e: { key: number }, v: V): Promise<{ key: number }> { return { key: e.key + 1 }; } }
//= 2

//# project export, an object keeps its identity through a library's override
import { type Table, NumberTable } from "Lib/lib.ts";
class E { constructor(public key: number) {} }
const t: Table<number> = new NumberTable(), e = new E(3), l: { key: number } = { key: 9 };
console.log(t.put(e, 1) === e, t.put(l, 1) === l, e.key, l.key, new NumberTable().put(e, 2) === e);
//@ Lib/lib.ts
export class Table<K> { put<V>(e: { key: K }, v: V): { key: K } { return e; } }
export class NumberTable extends Table<number> { override put<V>(e: { key: number }, v: V): { key: number } { e.key++; return e; } }
//= true true 4 10 true

//# project export, an own override beside a library with the same object type
import { origin } from "Lib/lib.ts";
class Table<K> { put<V>(entry: { key: K }, value: V): string { return "base"; } }
class NumberTable extends Table<number> { override put<V>(entry: { key: number }, value: V): string { return `number ${entry.key + 1}`; } }
const table: Table<number> = new NumberTable();
console.log(table.put(origin(), "x"));
//@ Lib/lib.ts
export function origin(): { key: number } { return { key: 4 }; }
//= number 5

//# project export, the same beside a library, called from the generic class
import { origin } from "Lib/lib.ts";
class Table<K> { constructor(readonly k: K) {} put<V>(entry: { key: K }, value: V): string { return "base"; } again(): string { return this.put({ key: this.k }, 1); } }
class NumberTable extends Table<number> { override put<V>(entry: { key: number }, value: V): string { return `number ${entry.key + 1}`; } }
const table: Table<number> = new NumberTable(4);
console.log(table.put(origin(), "x"), table.put({ key: 2 }, "x"), table.again(), new NumberTable(1).put(origin(), 1));
//@ Lib/lib.ts
export function origin(): { key: number } { return { key: 4 }; }
//= number 5 number 3 number 5 number 5

//# project export, a library reads the object that a program's override gives
import { Table } from "Lib/lib.ts";
class NumberTable extends Table<number> { override put<V>(k: number, v: V): { key: number } { return { key: k + 1 }; } override plain(k: number): { key: number } { return { key: k + 2 }; } }
console.log(new NumberTable().again(4), new NumberTable().once(4));
//@ Lib/lib.ts
export class Table<K extends number | string> { put<V>(k: K, v: V): { key: K } { return { key: k }; } plain(k: K): { key: K } { return { key: k }; } again(k: K): string { return `${this.put(k, 1).key}`; } once(k: K): string { return `${this.plain(k).key}`; } }
export const some: { key: number } = { key: 1 };
//= 5 6

//# project export, the same where the library does not write the plain type
import { Table } from "Lib/lib.ts";
class NumberTable extends Table<number> { override put<V>(k: number, v: V): { key: number } { return { key: k + 1 }; } override plain(k: number): { key: number } { return { key: k + 2 }; } }
console.log(new NumberTable().again(4), new NumberTable().once(4));
//@ Lib/lib.ts
export class Table<K extends number | string> { put<V>(k: K, v: V): { key: K } { return { key: k }; } plain(k: K): { key: K } { return { key: k }; } again(k: K): string { return `${this.put(k, 1).key}`; } once(k: K): string { return `${this.plain(k).key}`; } }
//= 5 6

//# a callback in an overridden method sees the specialised class type
import { Table, NumberTable } from "Lib/lib.ts";
const t: Table<number> = new NumberTable(); console.log(t.put(e => e.key * 2).join());
//@ Lib/lib.ts
export class Table<K> { put<V>(f: (e: { key: K }) => V): V[] { return []; } }
export class NumberTable extends Table<number> { override put<V>(f: (e: { key: number }) => V): V[] { return [f({ key: 1 }), f({ key: 2 })]; } }
//= 2,4

//# a generic override reads its map through a checked lookup
import { Table, NumberTable } from "Lib/lib.ts";
const t: Table<number> = new NumberTable(); console.log(t.put(new Map([["a", { key: 5 }]]), "s"));
//@ Lib/lib.ts
export class Table<K> { put<V>(m: Map<string, { key: K }>, v: V): number { return 0; } }
export class NumberTable extends Table<number> { override put<V>(m: Map<string, { key: number }>, v: V): number { return m.get("a")?.key ?? 0; } }
//= 5

//# level 3 The derived generic method dispatches with an imported function present.
import { origin } from "Lib/lib.ts";
class Table<K> { put<V>(m: Map<string, { key: K }>, v: V): number { return 0; } }
class NumberTable extends Table<number> { override put<V>(m: Map<string, { key: number }>, v: V): number { return m.get("a")!.key; } }
const t: Table<number> = new NumberTable();
const o = { key: 1 };
console.log(t.put(new Map([["a", { key: 7 }]]), 1));
origin();
//@ Lib/lib.ts
export function origin(): { key: number } { return { key: 4 }; }
//= 7

//# a parameter takes one of several classes of a library, whose static members it reads
import { Circle, Square, sides, kinds } from "Lib/lib.ts";
function own(kind: typeof Circle | typeof Square): number { return kind.sides; }
let kind: typeof Square = Square;
console.log(own(Circle), own(Square), kind.sides, sides(Circle), sides(Square), kinds.map(k => k.sides + k.area).join());
class Own { static sides = 9; static area = 1; }
function mixed(k: typeof Circle | typeof Own): number { return k.sides; }
console.log(mixed(Circle), mixed(Own));
//@ Lib/lib.ts
export class Circle { static sides = 0; static get area(): number { return 5; } }
export class Square { static sides = 4; static area = 6; }
export function sides(kind: typeof Circle | typeof Square): number { return kind.sides; }
export const kinds: (typeof Circle | typeof Square)[] = [Circle, Square];
//= 0 4 4 0 4 5,10
//= 0 9

//# one of several classes of a program: accessors, inherited fields, absent, and evaluated once
let log = "";
class Base { static tag = "b"; }
class Circle extends Base { static get sides(): number { log += "c"; return this.n; } static n = 7; static label: string | undefined; }
class Square extends Base { static sides = 4; static label = "sq"; }
function all(kind?: typeof Circle | typeof Square): string { return `${kind?.sides} ${kind?.tag} ${kind?.label}`; }
function pick(): typeof Circle | typeof Square { log += "p"; return Circle; }
Base.tag = "t";
console.log(all(Circle), all(Square), all(), pick().sides, log);
//= 7 t undefined 4 t sq undefined undefined undefined 7 cpc

//# one of several classes is tested by a tag, in a switch, and by the type of a member
class Circle { static readonly kind = "circle"; static r: number | string = 1; }
class Square { static readonly kind = "square"; static w = 2; }
type Kind = typeof Circle | typeof Square;
function tagged(k: Kind) { return k.kind === "circle" ? k.r : k.w; }
function name(k: Kind) { switch (k) { case Circle: return "c"; case Square: return "s"; default: return "?"; } }
console.log(tagged(Circle), tagged(Square), name(Circle), name(Square));
class A { static n = 1; }
class B { static n = "x"; }
for (const k of [A, B]) { const v = k.n; console.log(typeof v === "string" ? v + "!" : v + 1); }
//= 1 2 c s
//= 2
//= x!

//# a registry of classes makes an object of the class that a key names
class Circle { static sides = 0; constructor(readonly r: number) {} area(): number { return this.r * 3; } }
class Square { static sides = 4; constructor(readonly w: number) {} area(): number { return this.w * this.w; } }
const registry = { circle: Circle, square: Square };
function make(name: keyof typeof registry, n: number) { return new registry[name](n); }
function sides(name: keyof typeof registry) { return registry[name].sides; }
console.log(make("circle", 2).area(), make("square", 3).area(), sides("square"));
//= 6 9 4

//# a list of handler classes is sorted, made, and asked for a static method
interface Handler { handle(s: string): boolean }
class Upper implements Handler { static order = 2; static create(): Upper { return new this(); } handle(s: string): boolean { console.log(s.toUpperCase()); return true; } }
class Plain implements Handler { static order = 1; static create(): Plain { return new this(); } handle(s: string): boolean { console.log(s); return false; } extra = 1; }
const kinds: (typeof Upper | typeof Plain)[] = [Upper, Plain];
for (const k of [...kinds].sort((a, b) => a.order - b.order)) { const h: Handler = new k(); console.log(h.handle("x"), k.create().handle("y")); }
//= x
//= y
//= false false
//= X
//= Y
//= true true

//# level 3 one of several classes, absent, called for its effect, evaluated once, mapped, and tested with instanceof
class Circle { static sides = 0; static made = 0; static create(n = 1): Circle { this.made++; return new this(n); } static get label(): string { return "circle" + this.sides; } constructor(readonly r: number) {} area(): number { return this.r * 3; } }
class Square { static sides = 4; static made = 0; static create(n = 1): Square { this.made++; return new this(n); } static get label(): string { return "square" + this.sides; } constructor(readonly w: number, readonly h: number = w) {} area(): number { return this.w * this.h; } }
type Kind = typeof Circle | typeof Square;
type Make = new (n: number) => { area(): number };
const kinds: Kind[] = [Circle, Square];
const byName = new Map<string, Kind>([["circle", Circle], ["square", Square]]);
{ console.log(byName.get('square')?.create(3).area(), byName.get('x')?.create(3).area(), byName.get('circle')?.label, byName.get('q')?.label, byName.get('square')?.['sides']); }
{ for (const k of kinds) { k.create(2); new k(1); k.create(); } console.log(Circle.made, Square.made); }
{ let n = 0; const next = () => { n++; return n; }; const pick = () => { n += 10; return kinds[1]; }; const s = new (pick())(next()); console.log(n, s.area()); console.log(pick().create(next()).area(), n); }
{ console.log(kinds.map(k => new k(2).area()).join(), kinds.map(k => k.create(3).area()).join(), kinds.filter(k => k.sides > 0).length, kinds.map(K => K.label).join()); }
{ const s = new Square(1); console.log(kinds.map(k => s instanceof k).join()); }
{ function mk<K extends Kind>(k: K, n: number) { return new k(n).area(); } console.log(mk(Square, 2)); }
{ const s = new kinds[1](3); console.log(s instanceof Square ? s.w : s.r, s.area()); const r: Circle | Square = kinds[0].create(); console.log('r' in r); }
//= 9 undefined circle0 undefined 4
//= 2 3
//= 11 121
//= 484 22
//= 6,4 9,9 1 circle0,square4
//= false,true
//= 4
//= 3 9
//= true

//# level 3 one of several classes where a construct signature is wanted, and what it is equal to there
class Circle { static sides = 0; static made = 0; static create(n = 1): Circle { this.made++; return new this(n); } static get label(): string { return "circle" + this.sides; } constructor(readonly r: number) {} area(): number { return this.r * 3; } }
class Square { static sides = 4; static made = 0; static create(n = 1): Square { this.made++; return new this(n); } static get label(): string { return "square" + this.sides; } constructor(readonly w: number, readonly h: number = w) {} area(): number { return this.w * this.h; } }
type Kind = typeof Circle | typeof Square;
type Make = new (n: number) => { area(): number };
const kinds: Kind[] = [Circle, Square];
const byName = new Map<string, Kind>([["circle", Circle], ["square", Square]]);
{ const makes: Make[] = []; for (const k of kinds) makes.push(k); console.log(makes.map(M => new M(2).area()).join()); const ms: Make[] = kinds.map(k => k); console.log(ms.length); }
{ const f = (b: boolean, k: Kind) => { const m: Make = b ? k : Circle; return new m(2).area(); }; console.log(f(true, Square), f(false, Square)); }
{ function mk(k: Kind): Make { return k; } const o: { make: Make; n?: Make } = { make: kinds[1], n: byName.get('circle') }; console.log(new (mk(Square))(3).area(), new o.make(2).area(), o.n && new o.n(1).area()); }
{ function mk(k: Kind): Make { return k; } console.log(mk(Square) === mk(kinds[1]), mk(Circle) === Circle, mk(Square) === Square, mk(Square) === mk(Circle)); }
{ function mk(k?: Kind): Make | undefined { return k; } console.log(mk() === undefined, mk(byName.get('zz')) === undefined, new (mk(Square)!)(2).area()); }
//= 6,4
//= 2
//= 4 6
//= 9 4 3
//= true true true false
//= true true 4

//# alone an async static method of one of several classes
class A { static async load(s: string): Promise<A> { return new this(s); } constructor(readonly a: string) {} } class B { static async load(s: string): Promise<B> { return new this(s); } constructor(readonly b: string) {} } const l: (typeof A | typeof B)[] = [A, B]; await (async () => { for (const k of l) { const v = await k.load('q'); console.log('a' in v ? v.a : v.b + '!'); } })();
//= q
//= q!

//# a static field that holds a function
class A { static f = (n: number) => n + 1; a = 1; } class B { static f = (n: number) => n * 10; b = 1; } const l: (typeof A | typeof B)[] = [A, B]; console.log(l.map(k => k.f(3)).join());
//= 4,30

//# an argument that each class holds in its own form
class A { constructor(readonly o: { a: number; b?: string }) {} show() { return this.o.a + (this.o.b ?? '-'); } } class B { constructor(readonly o: { a: number; c?: string }) {} show() { return this.o.a + (this.o.c ?? '='); } } const l: (typeof A | typeof B)[] = [A, B]; console.log(l.map(k => new k({ a: 1 }).show()).join());
//= 1-,1=

//# a function passed to one of several classes
class A { constructor(readonly f: (n: number) => number) {} show() { return this.f(1); } } class B { constructor(readonly g: (n: number) => number) {} show() { return this.g(2); } } const l: (typeof A | typeof B)[] = [A, B]; console.log(l.map(k => new k(n => n * 7).show()).join());
//= 7,14

//# one of several classes as a constructor of their abstract base
abstract class S { abstract n(): number; } class A extends S { n() { return 1; } } class B extends S { b = 2; n() { return 2; } } type Ctor = new () => S; const l: (typeof A | typeof B)[] = [A, B]; const c: Ctor[] = l.map((k): Ctor => k); console.log(c.map(k => new k().n()).join());
//= 1,2

//# the names of static members are quoted or numbers
class A { static "max-size" = 1; static 5 = "five"; static "do it"(n: number): string { return "a" + n + this["max-size"]; } }
class B { static "max-size" = 2; static 5 = "cinq"; static "do it"(n: number): string { return "b" + n + this["max-size"]; } b = 1; }
const l: (typeof A | typeof B)[] = [A, B];
console.log(l.map(k => k["max-size"] + k[5] + k["do it"](3)).join());
//= 1fivea31,2cinqb32

//# one of several classes is passed to the static method of another
class A { static tag = "a"; static with(o: typeof A | typeof B): string { return this.tag + o.tag; } } class B { static tag = "b"; static with(o: typeof A | typeof B): string { return this.tag + o.tag; } b = 1; }
const l: (typeof A | typeof B)[] = [A, B]; console.log(l.map(k => l.map(o => k.with(o)).join("")).join());
//= aaab,babb

//# one of several classes is passed where the static method wants a construct signature
interface N { n: number }
class A { n = 1; static with(m: new () => N): number { return new m().n; } } class B { n = 2; b = 1; static with(m: new () => N): number { return new m().n * 10; } }
const l: (typeof A | typeof B)[] = [A, B]; console.log(l.map(k => l.map(o => k.with(o)).join(" ")).join());
//= 1 2,10 20

//# a type parameter is one of several classes, and a class holds them by key
class A { static tag = "a"; v() { return 1; } } class B { static tag = "b"; b = 1; v() { return 2; } } class C extends A { c = 1; }
function mk<K extends typeof A | typeof B>(k: K) { return new k().v() + k.tag + (k === A); }
console.log(mk(A), mk(B));
//= 1atrue 2bfalse

//# a generic registry of classes
class A { static tag = "a"; v() { return 1; } } class B { static tag = "b"; b = 1; v() { return 2; } }
class Reg<K extends string> { private readonly m = new Map<K, typeof A | typeof B>(); add(k: K, c: typeof A | typeof B): this { this.m.set(k, c); return this; } make(k: K): A | B | undefined { const C = this.m.get(k); return C && new C(); } }
const r = new Reg<"a" | "b">().add("a", A).add("b", B); console.log(r.make("b")?.v(), r.make("a")?.v());
//= 2 1

//# one of several classes calls an optional static function, and one with a type parameter
class A { static f?: () => string; static n: { x: number } = { x: 1 }; } class B { static f: (() => string) | undefined = () => "b"; static n = { x: 2 }; b = 1; }
const l: (typeof A | typeof B)[] = [A, B]; console.log(l.map(k => k.f?.()).join("|"), l.map(k => k.n.x).join());
//= |b 1,2

//# one of several classes of a namespace, or of errors
namespace N { export class A { static t = 1; go() { return "A"; } } export class B { static t = 2; b = 1; go() { return "B"; } } }
const l = { a: N.A, b: N.B }; for (const n of ["a", "b"] as const) console.log(new l[n]().go(), l[n].t);
//= A 1
//= B 2

//# one of several error classes is thrown
class A extends Error { a = 1; } class B extends Error { b = 1; }
const l: (typeof A | typeof B)[] = [A, B]; for (const k of l) try { throw new k("m"); } catch (e) { console.log(e instanceof k, e instanceof A, e instanceof Error && e.message); }
//= true true m
//= true false m

//# level 2 Refused for defining a class inside a function — several classes that a function declares: each run has its own
interface Named { name(): string }
function make(tag: string) {
  let count = 0;
  class A { static made = 0; static of(): A { this.made++; return new this(1); } constructor(readonly n: number) { count++; } name(): string { return `A${tag}${this.n}`; } }
  class B { static made = 10; static of(): B { this.made++; return new this(2); } constructor(readonly n: number) { count += 100; } name(): string { return `B${tag}${this.n}`; } b = 1; }
  const pick = (b: boolean): typeof A | typeof B => b ? A : B;
  const list: (typeof A | typeof B)[] = [A, B];
  const kinds = new Map<string, typeof A | typeof B>([["a", A], ["b", B]]);
  const asMake = (k: typeof A | typeof B): new (n: number) => Named => k;
  for (const k of list) { const v = new k(7); console.log(v.name(), k.of().name(), k.made, v instanceof k, v instanceof A); }
  console.log(new (pick(true))(1).name(), new (pick(false))(1).name(), kinds.get("b")?.of().name(), kinds.get("b") === B, pick(true) === A);
  console.log(new (asMake(B))(5).name(), asMake(A) === A, count);
  return { list, first: list[0] };
}
const one = make("x"), two = make("y");
console.log(one.first === two.first, new one.list[1](3).name(), new two.list[1](3).name(), one.list[0].made, two.list[0].made);
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# level 2 Refused for defining a class inside a function — several classes that a generic function declares
function box<T>(x: T, b: boolean) {
  class A { static k = "a"; constructor(readonly v: T) {} get(): T { return this.v; } }
  class B { static k = "b"; constructor(readonly v: T) {} get(): T { return this.v; } b = 1; }
  const pick = (): typeof A | typeof B => b ? A : B; const K = pick();
  return [new K(x).get(), K.k] as const;
}
console.log(box(3, true)[0], box("s", false)[0], box("s", false)[1]);
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# project export, one of several classes of a library, and of a program too
import { type Kind, Circle, Square, byName, build, kindOf } from "Lib/lib.ts";
class Mine { static sides = 9; static label = "mine"; static unit(): Mine { return new this(1); } constructor(readonly m: number) {} area(): number { return this.m; } }
const all: (Kind | typeof Mine)[] = [Circle, Square, Mine];
console.log(all.map(k => k.sides + k.label + new k(2).area() + k.unit().area()).join());
console.log(byName.get("square")?.unit().area(), build(Square, 3).area(), build(kindOf("circle"), 3).area(), kindOf("circle") === Circle, new (kindOf("square"))(5).area());
const m: new (n: number) => { area(): number } = kindOf("square"); console.log(new m(6).area(), m === Square, new m(1) instanceof Square, new m(1) instanceof kindOf("circle"));
console.log(byName.get("circle")?.["label"], byName.get("no")?.label);
//@ Lib/lib.ts
export interface Shape { area(): number }
export class Circle implements Shape { static readonly sides = 0; static get label(): string { return "circle"; } static unit(): Circle { return new this(1); } constructor(readonly r: number) {} area(): number { return this.r * 3; } }
export class Square implements Shape { static readonly sides = 4; static get label(): string { return "square"; } static unit(): Square { return new this(1); } constructor(readonly w: number, readonly h: number = w) {} area(): number { return this.w * this.h; } }
export type Kind = typeof Circle | typeof Square;
export const byName = new Map<string, Kind>([["circle", Circle], ["square", Square]]);
export function build(make: new (n: number) => Shape, n: number): Shape { return new make(n); }
export function kindOf(name: "circle" | "square"): Kind { return name === "circle" ? Circle : Square; }
//= 0circle63,4square41,9mine21
//= 1 9 9 true 25
//= 36 true true false
//= circle undefined

//# project export, a library makes the handlers of a program
import { Upper, run, type Handler } from "Lib/lib.ts";
class Loud { static order = 0; extra = 1; handle(s: string): string { return s + "!"; } }
class Low { static order = 5; low = 1; handle(s: string): string { return s.toLowerCase(); } }
const list: (typeof Upper | typeof Loud | typeof Low)[] = [Upper, Loud, Low];
list.sort((a, b) => a.order - b.order);
console.log(run(list.map((k): new () => Handler => k), "Ab"));
//@ Lib/lib.ts
export interface Handler { handle(s: string): string }
export class Upper implements Handler { static order = 2; handle(s: string): string { return s.toUpperCase(); } }
export function run(kinds: readonly (new () => Handler)[], s: string): string { let out = s; for (const K of kinds) out = new K().handle(out); return out; }
//= ab!

//# unrelated constructors can use the same name for an optional static function, a number and a method
class A { static f?: () => string; }
class B { static f = 3; b = 1; }
class C { static f(n: number) { return n + 1; } c = 1; }
class D { static f(n: number) { return n + 2; } d = 1; }
const data: (typeof A | typeof B)[] = [A, B];
const methods: (typeof C | typeof D)[] = [C, D];
console.log(data.map(k => typeof k.f).join(), methods.map(k => k.f(1)).join());
//= undefined,number 2,3

//# generic and overloaded static methods of one of several classes
class A { static f(n: number): string; static f(n: string): string; static f(n: number | string): string { return "A" + n; } a = 1; }
class B { static f(n: number): string; static f(n: string): string; static f(n: number | string): string { return "B" + n; } b = 1; }
const l: (typeof A | typeof B)[] = [A, B]; for (const k of l) console.log(k.f(1), k.f("s"));
//= A1 As
//= B1 Bs

//# static methods of several classes that give different things
class A { static v(): number { return 1; } a = 1; } class B { static v(): string { return "s"; } b = 1; } class C { static v(): void { console.log("c"); } c = 1; }
const l: (typeof A | typeof B | typeof C)[] = [A, B, C]; for (const k of l) k.v(); const m: (typeof A | typeof B)[] = [A, B]; console.log(m.map(k => typeof k.v()).join(), m.map(k => k.v()));
//= c
//= number,string [1, "s"]

//# a library's class that names its interface, or takes an optional parameter, where a construct signature is wanted
import { Square, build } from "Lib/lib.ts";
console.log(build(Square, 3).area());
//@ Lib/lib.ts
export interface Shape { area(): number }
export class Square implements Shape { constructor(readonly w: number, readonly h: number = w) {} area(): number { return this.w * this.h; } }
export function build(make: new (n: number) => Shape, n: number): Shape { return new make(n); }
//= 9

//# level 2 Refused for defining a class inside a function — a function's class where a construct signature gives an interface
interface Named { name(): string }
function f() { class A { name(): string { return "a"; } } const m: new () => Named = A; return new m().name(); }
console.log(f());
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# A union of constructors retains static fields through containers.
class S { static tag = "s"; s = 1; }
class A extends S { static override tag = "a"; a = 1; }
class P { static tag = "p"; p = 1; }
type K = typeof S | typeof P;
const l: K[] = [S, P];
l.push(A);
const m = [...l, A], n = [S, P, A], c = l.concat([A]);
const e = new Map<string, K>([["a", A]]), r: Record<string, K> = { a: A };
function f(k: K): string { return k.tag; }
function g<T extends K>(k: T): string { return k.tag; }
console.log(f(A), g(A), m.length, n.length, c.length, e.get("a") === A, r.a === A);
//= a a 4 3 4 true true

//# a variable holds either class even when one has all the members of the other
class A { static k = "a"; }
class B { static k = "b"; b = 1; }
function f(b: boolean): string { const k: typeof A | typeof B = b ? A : B; return k.k; }
console.log(f(true), f(false));
//= a b

//# level 3 one of several classes is written, read by a pattern, or given a spread
class Circle { static sides = 0; static made = 0; static create(n = 1): Circle { this.made++; return new this(n); } static get label(): string { return "circle" + this.sides; } constructor(readonly r: number) {} area(): number { return this.r * 3; } }
class Square { static sides = 4; static made = 0; static create(n = 1): Square { this.made++; return new this(n); } static get label(): string { return "square" + this.sides; } constructor(readonly w: number, readonly h: number = w) {} area(): number { return this.w * this.h; } }
type Kind = typeof Circle | typeof Square;
type Make = new (n: number) => { area(): number };
const kinds: Kind[] = [Circle, Square];
const byName = new Map<string, Kind>([["circle", Circle], ["square", Square]]);
const [k] = kinds;
if (k) { k.made = 1; k["made"]++; const { sides } = k; const a: [number] = [2]; console.log(k.made, sides, new k(...a).area()); }
//= 2 0 6

//# project export, a library's generic override takes more than its base: optional, with a default, wider, one more
import { B, D, viaB, viaD, mk } from "Lib/lib.ts";
class P extends D { override sel<M>(a: M, b?: number): M { console.log("P", b); return super.sel(a, b); } }
for (const x of [new B(), new D(), new P(), mk(1), mk(2), mk(3)] as B[]) console.log(x.sel("s", 2), viaB(x));
for (const x of [new D(), new P()] as D[]) console.log(x.sel("t"), viaD(x));
//@ Lib/lib.ts
export class B { sel<M>(a: M, b: number): M | null { console.log("B", b); return a; } twice(): string { return this.sel("x", 7) + "!"; } }
export class D extends B { override sel<M>(a: M, b?: number): M { console.log("D", b); return a; } }
class Defaulted extends B { override sel<M>(a: M, b = 9): M { console.log("H", b); return a; } }
class Wider extends D { override sel<M>(a: M, b?: number | string): M { console.log("W", b); return a; } }
class Longer extends B { override sel<M>(a: M, b: number, c?: string): M { console.log("L", b, c); return a; } }
export const mk = (k: number): B => k === 1 ? new Defaulted() : k === 2 ? new Wider() : new Longer();
export function viaB(x: B): string { return x.twice(); }
export function viaD(x: D): string { return x.sel("q"); }
//= B 2
//= B 7
//= s x!
//= D 2
//= D 7
//= s x!
//= P 2
//= D 2
//= P 7
//= D 7
//= s x!
//= H 2
//= H 7
//= s x!
//= W 2
//= W 7
//= s x!
//= L 2 undefined
//= L 7 undefined
//= s x!
//= D undefined
//= D undefined
//= t q
//= P undefined
//= D undefined
//= P undefined
//= D undefined
//= t q

//# project export, such an override in generic classes, below two libraries, and with another result
import { B, D, viaB } from "Lib/lib.ts";
import { Two } from "Two/two.ts";
class R<K> extends D<K> { override sel<M>(a: M, b?: K): M[] { console.log("R"); return super.sel(a, b); } }
for (const x of [new B(1), new D(2), new Two(3), new R(4)] as B<number>[]) console.log(x.sel("s", 5).join(), viaB(x, 6), x.any("a", 1));
console.log(new D("k").sel(1).length, new R("z").sel(true, "y").length, new Two(1).sel("only").length);
//@ Lib/lib.ts
export class B<K> { constructor(readonly k: K) {} sel<M>(a: M, b: K): M[] { return [a]; } any<M>(a: M, b: number): M | number { return b; } }
export class D<K> extends B<K> { override sel<M>(a: M, b?: K): M[] { return b === undefined ? [a] : [a, a]; } override any<M>(a: M, b?: number): M { return a; } }
export function viaB<K>(x: B<K>, k: K): string { return x.sel("a", k).join("-"); }
//@ Two/two.ts
import { D } from "Lib/lib.ts";
export class Two extends D<number> { override sel<M>(a: M, b?: number): M[] { console.log("T", b); return super.sel(a); } }
//= s a 1
//= s,s a-a a
//= T 5
//= T 6
//= s a a
//= R
//= R
//= s,s a-a a
//= R
//= T undefined
//= 1 2 1

//# a generic override can accept additional optional, defaulted or rest arguments
import { B } from "Lib/lib.ts";
class D extends B { override sel<M>(a: M, b?: number): M { return a; } }
class E extends B { override sel<M>(a: M, b = 1): M { return a; } }
class F extends B { override sel<M>(a: M, ...b: number[]): M { return a; } }
const receivers: B[] = [new D(), new E(), new F()];
console.log(receivers.map(r => r.sel("ok", 2)).join());
//@ Lib/lib.ts
export class B { sel<M>(a: M, b: number): M { return a; } }
//= ok,ok,ok

//# a linked generic override can collect the last argument as a rest
import { B, D } from "Lib/lib.ts";
const base: B = new D(); console.log(base.sel("ok", 3));
//@ Lib/lib.ts
export class B { sel<M>(a: M, b: number): M { return a; } }
export class D extends B { override sel<M>(a: M, ...b: number[]): M { return a; } }
//= ok

//# an override of another project's method takes a wider object type than the library names, below a class that takes the library's
import { Numbers, type InputOptions } from "Core/core.ts";
class Mid extends Numbers { protected override describe(o: InputOptions): string { return super.describe(o); } }
class Gear extends Mid { protected override describe(o: { readonly min?: number }): string { return `${o.min}`; } }
console.log(new Gear().report());
//@ Core/core.ts
export interface InputOptions { readonly min?: number; readonly note?: string; }
export abstract class Numbers {
    protected describe(o: InputOptions): string { return `${o.min}`; }
    report(): string { return this.describe({ min: 1, note: "mm" }); }
}
//= 1

//# an override with a wider object type reads the objects that the library builds, in a pattern, a closure and where it may be absent
import { Handler, all, type Message } from "Lib/lib.ts";
class Quiet extends Handler {
  override handle({ text, from }: { readonly text: string; readonly from?: { readonly name: string } }): string { return text + (from?.name ?? "?"); }
  override both(a: { readonly text: string }, n: number, b?: { readonly id: number }): string { const f = () => a.text + n; return f() + (b === undefined ? "none" : b.id); }
}
class Mid extends Handler { override handle(m: Message): string { return "mid" + super.handle(m); } }
class Loud<T> extends Mid {
  constructor(readonly t: T) { super(); }
  override handle(m: { readonly id: number; readonly text: string }): string { return super.handle({ id: m.id, text: m.text.toUpperCase() }) + ("text" in m) + typeof this.t; }
}
console.log(new Quiet().run(), new Loud(1).run());
console.log(all([new Handler(), new Quiet(), new Loud("s")], { id: 1, text: "p" }));
//@ Lib/lib.ts
export interface Message { readonly id: number; readonly text: string; readonly from?: { readonly name: string } }
class Built implements Message { constructor(readonly id: number, readonly text: string, readonly from?: { readonly name: string }) {} }
export class Handler {
  handle(message: Message): string { return `${message.id}:${message.text}`; }
  both(a: Message, n: number, b?: Message): string { return a.text + n + (b?.text ?? "-"); }
  run(): string { return this.handle(new Built(3, "lib", { name: "N" })) + this.both({ id: 1, text: "x" }, 2, new Built(4, "b")); }
}
export function all(handlers: Handler[], m: Message): string { return handlers.map(h => h.handle(m)).join(" "); }
//= libNx24 mid3:LIBtruenumberx2b
//= 1:p p? mid1:Ptruestring

//# level 3 in such an override, the parameter is a value of other object types where the object is the program's own
import { Handler } from "Lib/lib.ts";
function show(x: { readonly text: string }): string { return x.text; }
class Keep extends Handler { last: { readonly text: string } | undefined; override handle(m: { readonly text: string }): string { this.last = m; const held: { readonly text: string }[] = [m]; return show(m) + (held[0] === m); } }
const keep = new Keep(); const handler: Handler = keep;
console.log(handler.handle({ id: 1, text: "own" }), keep.last!.text);
//@ Lib/lib.ts
export interface Message { readonly id: number; readonly text: string; readonly from?: { readonly name: string } }
class Built implements Message { constructor(readonly id: number, readonly text: string, readonly from?: { readonly name: string }) {} }
export class Handler {
  handle(message: Message): string { return `${message.id}:${message.text}`; }
  both(a: Message, n: number, b?: Message): string { return a.text + n + (b?.text ?? "-"); }
  run(): string { return this.handle(new Built(3, "lib", { name: "N" })) + this.both({ id: 1, text: "x" }, 2, new Built(4, "b")); }
}
export function all(handlers: Handler[], m: Message): string { return handlers.map(h => h.handle(m)).join(" "); }
//= owntrue own

//# a library can pass its class to an override through a compatible readonly interface
import { Handler } from "Lib/lib.ts";
function show(x: { readonly text: string }): string { return x.text; }
class Keep extends Handler { override handle(m: { readonly text: string }): string { return show(m); } }
console.log(new Keep().run());
//@ Lib/lib.ts
export interface Message { readonly id: number; readonly text: string; readonly from?: { readonly name: string } }
class Built implements Message { constructor(readonly id: number, readonly text: string, readonly from?: { readonly name: string }) {} }
export class Handler {
  handle(message: Message): string { return `${message.id}:${message.text}`; }
  both(a: Message, n: number, b?: Message): string { return a.text + n + (b?.text ?? "-"); }
  run(): string { return this.handle(new Built(3, "lib", { name: "N" })) + this.both({ id: 1, text: "x" }, 2, new Built(4, "b")); }
}
export function all(handlers: Handler[], m: Message): string { return handlers.map(h => h.handle(m)).join(" "); }
//= libx2b

//# a linked override accepts a record with fewer required fields
import { Handler } from "Lib/lib.ts";
class Quiet extends Handler { override handle(m: { readonly text: string }): string { return m.text; } }
console.log(new Quiet().handle({ text: "a" }));
const { handle } = new Quiet();
console.log(handle({ text: "a" }));
const base: Handler = new Quiet();
console.log(base.run());
//@ Lib/lib.ts
export interface Message { readonly id: number; readonly text: string; readonly from?: { readonly name: string } }
class Built implements Message { constructor(readonly id: number, readonly text: string, readonly from?: { readonly name: string }) {} }
export class Handler {
  handle(message: Message): string { return `${message.id}:${message.text}`; }
  both(a: Message, n: number, b?: Message): string { return a.text + n + (b?.text ?? "-"); }
  run(): string { return this.handle(new Built(3, "lib", { name: "N" })) + this.both({ id: 1, text: "x" }, 2, new Built(4, "b")); }
}
export function all(handlers: Handler[], m: Message): string { return handlers.map(h => h.handle(m)).join(" "); }
//= a
//= a
//= libx2b

//# level 3 a library's NonNullable<T> in an array, a map and a callback is present at each caller's type
import { groupBy, List, wrap } from "Lib/lib.ts";
console.log([...groupBy([1, undefined, 2, 3], x => x % 2 === 1 ? "odd" : "even")].map(([k, v]) => k + v.map(x => x + 1).join("+")).join());
const l = new List<number | undefined>().add(1).add(undefined).add(4);
console.log(l.present().map(x => x + 1).join(), l.map(x => x > 1 ? x * 2 : undefined).map(x => x + 1).join(), wrap([7, undefined]).map(x => x + 1).join());
//@ Lib/lib.ts
export function groupBy<T, K extends string>(xs: readonly T[], key: (x: NonNullable<T>) => K): Map<K, NonNullable<T>[]> {
  const out = new Map<K, NonNullable<T>[]>();
  for (const x of xs) { if (x === undefined || x === null) continue; const k = key(x); const at = out.get(k); if (at) at.push(x); else out.set(k, [x]); }
  return out;
}
export class List<T> { private xs: T[] = []; add(x: T): this { this.xs.push(x); return this; } present(): NonNullable<T>[] { return this.xs.filter((x): x is NonNullable<T> => x != null); } map<U>(f: (x: NonNullable<T>) => U): NonNullable<U>[] { const r: NonNullable<U>[] = []; for (const x of this.present()) { const u = f(x); if (u != null) r.push(u); } return r; } }
export function wrap<T>(xs: T[]): NonNullable<T>[] { return new List<T>().add(xs[0]!).present(); }
//= odd2+4,even3
//= 2,5 9 8

//# a field of type NonNullable<T> in a library's class, read, written and inherited
import { one, P, Q, Str } from "Lib/lib.ts";
const o = one<number | undefined>(3); console.log(o.value + 1); o.value += 4; console.log(o.value);
const p = new P<number | null>(1, 2, 3); console.log(p.v + 1, p.get() + 1);
class D extends Q<number | undefined> { sum(): number { return this.v + this.z + (this.extra ?? 100); } }
const d = new D(5, 6); console.log(d.sum(), new D(5).sum(), d.get()); d.extra = 9; console.log(d.sum()); d.extra = undefined; console.log(d.sum(), new Str().v.length);
const ps: P<number | null>[] = [p]; console.log(ps[0]!.v);
//@ Lib/lib.ts
export interface One<T> { value: NonNullable<T> }
export function one<T>(x: NonNullable<T>): One<T> { return { value: x }; }
export class P<T> { constructor(readonly v: NonNullable<T>, private readonly w: NonNullable<T>, protected z: NonNullable<T>) {} get(): NonNullable<T> { return this.w; } }
export class Q<T> extends P<T> { constructor(v: NonNullable<T>, public extra?: NonNullable<T>) { super(v, v, v); } }
export class Str extends P<string | undefined> { constructor() { super("a", "b", "c"); } }
//= 4
//= 7
//= 2 3
//= 16 110 5
//= 19
//= 110 1
//= 1

//# level 3 such a field alone, in a union and in a nested object
import { Opt, Holder } from "Lib/lib.ts";
console.log(new Opt<number | undefined>(undefined).or(3) + 1);
const h = new Holder<number | undefined>(); console.log(h.item === undefined); h.set(4); console.log((h.item ?? 0) + 1, h.list[0]!.v + 1); h.item = 8; console.log(h.item);
//@ Lib/lib.ts
export class Opt<T> { constructor(readonly inner: T) {} or(d: NonNullable<T>): NonNullable<T> { return this.inner ?? d; } }
export class Holder<T> { item: NonNullable<T> | undefined; list: { v: NonNullable<T> }[] = []; set(x: NonNullable<T>): void { this.item = x; this.list.push({ v: x }); } }
//= 4
//= true
//= 5 5
//= 8

//# such a field is written by a compound assignment
import { Cell } from "Lib/lib.ts";
const c = new Cell<number | undefined>(1); c.value = 5; c.value += 2; c.value++; console.log(c.value);
const d = new Cell<boolean | null>(true); d.value = !d.value; console.log(d.value ? "y" : "n");
//@ Lib/lib.ts
export class Cell<T> { value: NonNullable<T>; constructor(v: NonNullable<T>) { this.value = v; } }
//= 8
//= n

//# a library's generic function is a value at a function type, and one value
import { id, same } from "Lib/lib.ts";
const f: (x: number) => number = id;
const o: { h: (x: number) => number } = { h: id };
const g: (x: number) => number = same;
console.log(f(1), f === id, o.h === f, g(2), g === same, [1, 2].map(id).join());
//@ Lib/lib.ts
export function id<T>(x: T): T { return x; }
export const same = <T>(x: T): T => x;
//= 1 true true 2 true 1,2

//# it is given to filter and named with its type arguments
import { eq } from "Lib/lib.ts";
const same: (x: number) => boolean = eq;
const given = eq<number>;
console.log(same === eq, given === same, same(1), [1, 2].filter(eq).length, [1, 2].filter(eq<number>).length);
//@ Lib/lib.ts
export function eq<T>(x: T): boolean { return x === 1; }
//= true true true 1 1

//# level 3 generic functions of a library, read by name and through its module object, at types that the place gives
import { pair, first, keyOf, compose } from "Lib/lib.ts"; import * as L from "Lib/lib.ts";
console.log([[1, 2], [3]].map(first).join(), [{ id: "a", n: 1 }].map(keyOf).join());
const p: (a: number, b: string) => [number, string] = pair; console.log(p(1, "x")[1]);
const q: (a: number, b: string) => [number, string] = L.pair; console.log(q(1, "x")[1], p === q);
console.log(compose(first<number>, String)([4]), [3].reduce((a, b) => a + b, 1));
function use(f: (xs: readonly string[]) => string | undefined): string { return f(["z"]) ?? "-"; } console.log(use(first), use(L.first));
const fs = new Map<string, (x: number) => number>([["id", L.compose((x: number) => x + 1, (x: number) => x * 2)]]); console.log(fs.get("id")!(3));
//@ Lib/lib.ts
export function pair<A, B>(a: A, b: B): [A, B] { return [a, b]; }
export function first<T>(xs: readonly T[]): T | undefined { return xs[0]; }
export function keyOf<T extends { readonly id: string }>(x: T): string { return x.id; }
export const compose = <A, B, C>(f: (a: A) => B, g: (b: B) => C) => (a: A): C => g(f(a));
//= 1,3 a
//= x
//= x true
//= 4 4
//= z z
//= 8

//# the library and the program hold one value for each type of its generic function
import { id, box, mine, keep, own, get } from "Lib/lib.ts";
const f: (x: number) => number = id;
console.log(f === mine, mine === id, keep(id), own(), keep(id), get<number>() === f, get<boolean>() === id, f(3));
function mk<U>(): (x: U) => U { return id; }
console.log(mk<string>() === id, mk<string>()("k"), mk<Date>() === id);
interface P { a: number } const h: (x: P) => { v: P } = box; console.log(h({ a: 4 }).v.a, h === box, [1, 2].map(box).map(x => x.v).join());
class Bus { hs = new Set<(x: string) => string>(); on(h: (x: string) => string): this { this.hs.add(h); return this; } }
const b = new Bus().on(id).on(id).on(x => x); console.log(b.hs.size, b.hs.has(id));
//@ Lib/lib.ts
export function id<T>(x: T): T { return x; }
export const box = <T>(x: T): { v: T } => ({ v: x });
export const mine: (x: number) => number = id;
export const kept: ((x: string) => string)[] = [];
export function keep(f: (x: string) => string): boolean { const had = kept.includes(f); kept.push(f); return had; }
export function own(): boolean { return keep(id); }
export function get<U>(): (x: U) => U { return id; }
//= true true false true true true true 3
//= true k true
//= 4 true 1,2
//= 2 true

//# level 3 a library's function takes an array of a union of object types over its type parameters
import { ok, err, collect, Log } from "Lib/lib.ts"; import type { Result } from "Lib/lib.ts";
const all = collect<number, string>([ok(1), ok(2), ok(3)]);
if (all.ok) console.log(all.value.length, all.value[0] + all.value[2]);
const some = collect<number, string>([ok(1), err("bad"), err("worse")]);
if (!some.ok) console.log(some.error.join("; "));
const flags = collect<boolean, string>([ok(true), ok(false)]);
if (flags.ok) console.log(flags.value.length, flags.value[1]);
const l = new Log<number>().add(ok(4)).add({ ok: true, value: 5 }); const r = l.last(); console.log(r.ok ? r.value + 1 : r.error, l.all.length);
const rs: Result<string, number>[] = [ok("a")]; rs.push(err(7)); const c = collect(rs); console.log(c.ok ? "ok" : c.error[0]);
//@ Lib/lib.ts
export type Result<T, E = string> = { ok: true; value: T } | { ok: false; error: E };
export function ok<T>(value: T): Result<T, never> { return { ok: true, value }; }
export function err<E>(error: E): Result<never, E> { return { ok: false, error }; }
export function collect<T, E>(results: Result<T, E>[]): Result<T[], E[]> {
  const values: T[] = []; const errors: E[] = [];
  for (const result of results) { if (result.ok) values.push(result.value); else errors.push(result.error); }
  return errors.length > 0 ? err(errors) : ok(values);
}
export class Log<T> { readonly all: Result<T>[] = []; add(r: Result<T>): this { this.all.push(r); return this; } last(): Result<T> { return this.all[this.all.length - 1]; } }
//= 3 4
//= bad; worse
//= 2 false
//= 6 2
//= 7

//# a library's generic interface has a method that gives it at another type
import { Some } from "Lib/lib.ts";
import type { Option } from "Lib/lib.ts";
const o: Option<number> = new Some(1); console.log(o.map(x => "a" + x).getOrElse("b"));
//@ Lib/lib.ts
export interface Option<T> { map<U>(f: (x: T) => U): Option<U>; getOrElse(d: T): T }
export class Some<T> implements Option<T> {
  constructor(private readonly v: T) {}
  map<U>(f: (x: T) => U): Option<U> { return new Some(f(this.v)); }
  getOrElse(d: T): T { return this.v; }
}
//= a1

//# and so does an object type with a name
import { some } from "Lib/lib.ts"; import type { Opt } from "Lib/lib.ts";
const o: Opt<string> = some(3).map(x => x + 1).map(x => "n" + x); console.log(o.get());
const mine: Opt<number> = { map<U>(f: (x: number) => U): Opt<U> { return some(f(9)); }, get: () => 9 }; console.log(mine.map(String).get());
//@ Lib/lib.ts
export type Opt<T> = { map<U>(f: (x: T) => U): Opt<U>; get(): T };
export function some<T>(v: T): Opt<T> { return { map<U>(f: (x: T) => U): Opt<U> { return some(f(v)); }, get: () => v }; }
//= n4
//= 9

//# a recursively growing library type reports the unsupported expansion
import { Seq } from "Lib/lib.ts";
console.log(new Seq([1, 2]).chunk().items.length);
//@ Lib/lib.ts
export class Seq<T> {
  constructor(readonly items: readonly T[]) {}
  chunk(): Seq<T[]> { return new Seq(this.items.map(x => [x])); }
}
//! Caldril cannot yet compile a type that keeps growing.

//# level 3 which a function of the library gives
import { Seq, chunk } from "Lib/lib.ts";
console.log(chunk(chunk(new Seq([1, 2]))).first()![0][0]);
//@ Lib/lib.ts
export class Seq<T> {
  constructor(readonly items: readonly T[]) {}
  first(): T | undefined { return this.items[0]; }
}
export function chunk<T>(s: Seq<T>): Seq<T[]> { return new Seq(s.items.map(x => [x])); }
//= 1

//# a library's type parameter is constrained by an object type over another one
import { Repo, index, link } from "Lib/lib.ts";
interface User { id: number; name: string } class Item { constructor(readonly id: string, readonly n: number) {} }
const r = new Repo<number, User>().add({ id: 1, name: "a" }).add({ id: 2, name: "b" }); console.log(r.get(2)?.name, r.ids().join());
const s = new Repo<string, Item>().add(new Item("k", 4)); console.log(s.get("k")?.n, s.ids().join());
console.log(index<string, Item>([new Item("q", 1)]).get("q")?.n, index<number, User>([{ id: 3, name: "c" }]).size);
console.log(link<number, { from: number }, { a: number; b: { from: number } }>({ a: 1, b: { from: 1 } }));
//@ Lib/lib.ts
export interface Ent<I> { readonly id: I; readonly tags?: readonly string[] }
export class Repo<I extends string | number, E extends Ent<I>> { private readonly m = new Map<I, E>(); add(e: E): this { this.m.set(e.id, e); return this; } get(i: I): E | undefined { return this.m.get(i); } ids(): I[] { return [...this.m.values()].map(e => e.id); } }
export function index<I, E extends Ent<I>>(es: readonly E[]): Map<I, E> { const m = new Map<I, E>(); for (const e of es) m.set(e.id, e); return m; }
export function link<A, B extends { readonly from: A }, C extends { readonly b: B; readonly a: A }>(c: C): boolean { return c.b.from === c.a; }
//= b 1,2
//= 4 k
//= 1 1
//= true

//# A library's functions and classes take the arguments of a function of any parameters
import { count, memo, Hook, call, type Pair } from "Lib/lib.ts";
console.log(count(1, "a"), count()); const add = memo((a: number, b: number) => a + b); console.log(add(1, 2), add(3, 4));
new Hook<[string, number]>().on((s, n) => console.log(s, n)).on((s) => console.log(s)).emit("x", 1); new Hook<[]>().on(() => console.log("e")).emit();
const p: Pair = (s, n) => s.repeat(n); console.log(call(p), call((s) => s), p("q", 3));
//@ Lib/lib.ts
export function count<A extends unknown[]>(...all: A): number { return all.length; }
export function memo<A extends unknown[], R>(f: (...args: A) => R): (...args: A) => R { const seen = new Map<number, R>(); return (...args) => { const had = seen.get(args.length); if (had !== undefined) return had; const r = f(...args); seen.set(args.length, r); return r; }; }
export class Hook<A extends unknown[]> { private readonly fs: ((...args: A) => void)[] = []; on(f: (...args: A) => void): this { this.fs.push(f); return this; } emit(...args: A): void { for (const f of [...this.fs]) f(...args); } }
export type Pair = (...args: [string, number]) => string;
export const call = (f: Pair): string => f("p", 2);
//= 2 0
//= 3 3
//= x 1
//= x
//= e
//= pp p qqq

//# A library's class that writes the arguments does not take a tuple
import { Grow } from "Lib/lib.ts";
console.log(new Grow<[string]>(["a"]).more());
//@ Lib/lib.ts
export class Grow<A extends unknown[]> { constructor(readonly a: A) {} more(): number { return this.a.push(1); } }
//! profile-assignability

//# A library's event emitter: it asks the program for the empty object of listeners that it starts with
import { Emitter } from "Lib/lib.ts"; type A = { add: [id: number, name: string]; end: [] }; interface B { x: [boolean] }
const a = new Emitter<A>().on("add", (i, n) => console.log(i + 1, n)).on("end", () => console.log("end")); a.emit("add", 1, "q"); console.log(a.emit("add", 2, "r"), a.emit("end")); const b = new Emitter<{ x: [boolean]; y: [string, Date] }>(); b.on("y", (s, d) => console.log(s, d.getTime())); b.emit("y", "t", new Date(5)); console.log(b.emit("x", true));
//@ Lib/lib.ts
export type EventMap = Record<string, unknown[]>; type Listeners<E extends EventMap> = { [K in keyof E]?: ((...a: E[K]) => void)[] }; type Counts<E extends EventMap> = { [K in keyof E]?: number };
export class Emitter<E extends EventMap> { private readonly ls: Listeners<E> = {}; private readonly n: Counts<E> = {};
on<K extends keyof E>(k: K, f: (...a: E[K]) => void): this { (this.ls[k] ??= []).push(f); return this; }
emit<K extends keyof E>(k: K, ...a: E[K]): number { for (const f of this.ls[k] ?? []) f(...a); const n = (this.n[k] ?? 0) + 1; this.n[k] = n; return n; } }
//= 2 q
//= 3 r
//= end
//= 2 1
//= t 5
//= 1

//# Emitters of a library whose events are held otherwise, a subclass of one and a dictionary of events
import { Emitter } from "Lib/lib.ts"; class Player extends Emitter<{ play: [title: string]; stop: [] }> { play(t: string): void { this.emit("play", t); } } const p = new Player(); p.on("play", (t) => console.log(t.length)); p.play("abc"); const d = new Emitter<Record<string, [number]>>(); d.on("q", (n) => console.log(n)); d.emit("q", 3); d.emit("r", 3);
//@ Lib/lib.ts
export type EventMap = Record<string, unknown[]>; type Listeners<E extends EventMap> = { [K in keyof E]?: ((...a: E[K]) => void)[] }; type Counts<E extends EventMap> = { [K in keyof E]?: number };
export class Emitter<E extends EventMap> { private readonly ls: Listeners<E> = {}; private readonly n: Counts<E> = {};
on<K extends keyof E>(k: K, f: (...a: E[K]) => void): this { (this.ls[k] ??= []).push(f); return this; }
emit<K extends keyof E>(k: K, ...a: E[K]): number { for (const f of this.ls[k] ?? []) f(...a); const n = (this.n[k] ?? 0) + 1; this.n[k] = n; return n; } }
//= 3
//= 3

//# A program's generic class around a library's emitter, which passes on its own events
import { Emitter, type EventMap } from "Lib/lib.ts"; class Bus<E extends EventMap> { private readonly inner = new Emitter<E>(); readonly log: string[] = []; on<K extends keyof E>(k: K, f: (...a: E[K]) => void): this { this.inner.on(k, f); return this; } send<K extends keyof E>(k: K, ...a: E[K]): void { this.log.push(String(k)); this.inner.emit(k, ...a); } }
const b = new Bus<{ add: [number]; say: [string, number] }>().on("add", (n) => console.log(n * 2)).on("say", (s, n) => console.log(s.repeat(n))); b.send("add", 4); b.send("say", "ab", 2); console.log(b.log.join());
//@ Lib/lib.ts
export type EventMap = Record<string, unknown[]>; type Listeners<E extends EventMap> = { [K in keyof E]?: ((...a: E[K]) => void)[] }; type Counts<E extends EventMap> = { [K in keyof E]?: number };
export class Emitter<E extends EventMap> { private readonly ls: Listeners<E> = {}; private readonly n: Counts<E> = {};
on<K extends keyof E>(k: K, f: (...a: E[K]) => void): this { (this.ls[k] ??= []).push(f); return this; }
emit<K extends keyof E>(k: K, ...a: E[K]): number { for (const f of this.ls[k] ?? []) f(...a); const n = (this.n[k] ?? 0) + 1; this.n[k] = n; return n; } }
//= 8
//= abab
//= add,say

//# A program's generic subclass and function of a library's emitter
import { Emitter, type EventMap } from "Lib/lib.ts"; class Bus<E extends EventMap> extends Emitter<E> { twice<K extends keyof E>(k: K, ...a: E[K]): void { this.emit(k, ...a); this.emit(k, ...a); } } const b = new Bus<{ a: [number]; b: [string, number] }>(); b.on("a", (n) => console.log(n + 1)).on("b", (s, n) => console.log(s, n)); b.twice("a", 1); b.twice("b", "x", 2); function make<E extends EventMap>(): Emitter<E> { return new Emitter<E>(); } const m = make<{ q: [boolean] }>(); m.on("q", (v) => console.log(!v)); m.emit("q", true);
//@ Lib/lib.ts
export type EventMap = Record<string, unknown[]>; type Listeners<E extends EventMap> = { [K in keyof E]?: ((...a: E[K]) => void)[] }; type Counts<E extends EventMap> = { [K in keyof E]?: number };
export class Emitter<E extends EventMap> { private readonly ls: Listeners<E> = {}; private readonly n: Counts<E> = {};
on<K extends keyof E>(k: K, f: (...a: E[K]) => void): this { (this.ls[k] ??= []).push(f); return this; }
emit<K extends keyof E>(k: K, ...a: E[K]): number { for (const f of this.ls[k] ?? []) f(...a); const n = (this.n[k] ?? 0) + 1; this.n[k] = n; return n; } }
//= 2
//= 2
//= x 2
//= x 2
//= false

//# A program's generic class passes its own mapped type to a library, and declares none itself
import { C, type M } from "Lib/lib.ts"; class D<E extends Record<string, number>> { private readonly c: C<E>; constructor(m: M<E>) { this.c = new C<E>(m); } n<K extends keyof E>(k: K): number { return this.c.get(k); } } console.log(new D<{ a: number }>({ a: [1, 2] }).n("a"));
//@ Lib/lib.ts
export type M<E extends Record<string, number>> = { [K in keyof E]?: E[K][] }; export class C<E extends Record<string, number>> { constructor(readonly m: M<E>) {} get<K extends keyof E>(k: K): number { return this.m[k]?.length ?? 0; } }
//= 2

//# A library lists the members of the object it makes
import { Log } from "Lib/lib.ts"; console.log(new Log<{ a: number }>().keys().length);
//@ Lib/lib.ts
export type Entries<T> = { [K in keyof T]?: T[K][] }; export class Log<T extends Record<string, number>> { private readonly m: Entries<T> = {}; keys(): string[] { const r: string[] = []; for (const k of Object.keys(this.m)) r.push(k); return r; } }
//= 0
