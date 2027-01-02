//# catch-pattern: A catch binding must be a single name.
try { throw new Error("a"); } catch ({}) { console.log("caught"); }
//! TS2571

//# catch-pattern: A catch binding receives an unknown value
try { throw new Error("failed"); } catch ([first]) { console.log(first); }
//! TS2488

//# type arguments without a call give the function at that type, and the function itself
function id<T>(x: T): T { return x; }
function make<T>(n: number): T[] { return []; }
const n = id<number>;
const xs = make<string>(1), m = make<string>;
xs.push("a");
console.log(n(1), n === id<number>, id === n, [1, 2].map(id<number>).join(), xs.join(), m(1).length);
//= 1 true true 1,2 a 0

//# type arguments without a call for a generic method
class A { m<T>(x: T): T { return x; } }
const f = new A().m<number>;
console.log(f(1));
//= 1

//# a stored generic function accepts a specialization expression
function use(f: <T>(x: T) => T): void { const g = f<number>; console.log(g(4)); }
use(x => x);
//= 4

//# a key field can hold a list index
class C<T extends unknown[]> { k: keyof T | undefined; } const c = new C<string[]>(); c.k = 1; console.log(c.k);
//= 1

//# level 4 a subclass can supply a hidden optional member of another type
interface I { x: number; readonly y?: number } class C { x = 1; } class D extends C { y = "s"; } const c: C = new D(); const i: I = c; console.log(i.x);
//! Assuming an undeclared optional member has the requested type is not in Caldril at level 4. The source type is 'C' and the destination is 'I'. Declare the optional member in the source type.

//# level 4 a wider object cannot hide a member before exposing a narrower view
interface Wide { a: number; c: number }
interface Mid { c: number }
interface Narrow { c: number; readonly a?: string }
function f(m: Mid): Narrow { return m; }
const w: Wide = { a: 1, c: 2 };
const m: Mid = w;
console.log("a" in f(m));
//! Keeping a narrowed object type while another reference can change it is not in Caldril at level 4. The source type is 'Mid' and the destination is 'Narrow' at 'a'. Use a readonly view with stable member types.

//# shape-missing-member: A structural view requires every member the target object type requires
type U = {type: 'a'} | {n: number}; function tag<T extends {readonly type: string}>(x: T): string { return x.type; } function read(e: U): string { return tag<U>(e); }
//! TS2344

//# level 4 a nonpublic member cannot become an optional public member
interface V { a: number; b?: number } interface M { a: number } class C { a = 1; private b = 2; } const m: M = new C(); const v: V = m;
//! Keeping a narrowed object type while another reference can change it is not in Caldril at level 4. The source type is 'M' and the destination is 'V' at 'b'. Use a readonly view with stable member types.

//# level 3 capture creation, assigned cells are shared across closures and block functions
function make(flag: boolean): () => number {
  let count: number;
  try {
    if (flag) count = 12; else count = 4;
  } finally { console.log("finally"); }
  const first = () => () => count;
  {
    function read(): number { return count; }
    const late = read;
    count++;
    return () => first()() + late();
  }
}
function delayed(): number {
  let number: number;
  const marker = (number = 6);
  function read(): number { return marker + number; }
  return read();
}
console.log(make(true)(), make(false)(), delayed());
//= finally
//= finally
//= 26 10 12

//# declaration diagnostic, check binding default or mapped key
function f([a=1]: [number?]) {return a;} console.log(f([]));
//= 1

//# declaration diagnostic, check binding default or mapped key
let {x=()=>2}:{x:()=>number}={x:()=>1}; console.log(x());
//= 1

//# level 3 definite assignment, a read before the first write traps
interface I { x: number }
class C { x!: number; }
const i: I = new C();
console.log(i.x);
//^ trap NullDeref: main.ts:3:7: FirstValue of x

//# level 3 definite assignment, a read before the first write traps
function* g() {
  let x!: number;
  yield 1;
  yield x;
}
[...g()];
//^ trap NullDeref: main.ts:4:9: FirstValue of x

//# level 3 alone definite assignment, a written binding reads its value
let resolve!: (n: number) => void;
const p = new Promise<number>(r => { resolve = n => r(n); });
resolve(7);
void p.then(n => console.log(n));
function id<T>(v: T): T { let x!: T; const set = () => { x = v; }; set(); return x; }
let u!: string | undefined;
function setU(): void { u = undefined; }
setU();
console.log(id(1), id("a"), u);
//= 1 a undefined
//= 7

//# level 3 definite assignment, a written binding reads its value
interface Named { name: string }
class A { name!: string; #p!: number; accessor q!: number; init(): void { this.name = ""; this.#p = 0; this.q = 0; } p(): number { return this.#p; } }
class B extends A { constructor() { super(); this.init(); } }
const b = new B(), v: Named = b, { name } = b;
v.name = v.name + "x";
console.log(b.name, name === "", b.p(), b.q, { ...v }.name);
const o = new A(); o.name = "o";
const { name: on } = o, held = { a: o.name };
console.log(on, held.a);
class D extends A { override name = "d"; }
console.log(new D().name);
//= x true 0 0 x
//= o o
//= d

//# definite assignment, another projects read is checked
import { port, open, Conn } from "Unset/lib.ts";
open();
const c = new Conn();
c.id = 3;
console.log(port, c.id);
//@ Unset/lib.ts
export let port!: number;
export function open(): void { port = 80; }
export class Conn { id!: number; }
//= 80 3

//# definite assignment, another projects read is checked
import { port } from "Unset/lib.ts";
console.log(port);
//@ Unset/lib.ts
export let port!: number;
export function open(): void { port = 80; }
export class Conn { id!: number; }
//^ trap NullDeref: main.ts:2:13: 'port' is read before it is assigned (FirstValue)

//# alone destination call, a call is made at its destination
function wrap<T>(a: T): T[] { return [a]; }
function keep<T>(items: T[]): T[] { return items; }
function pair<T>(a: T, b: T): T[] { return [a, b]; }
function build<T>(n: number, f: (i: number) => T): T[] { const o: T[] = []; for (let i = 0; i < n; i++) o.push(f(i)); return o; }
function box<T>(a: T): { items: T[] } { return { items: [a] }; }
function two<A, B>(a: A, b: B): [A, B] { return [a, b]; }
function mapOf<T>(a: T): Map<string, T> { const m = new Map<string, T>(); m.set("a", a); return m; }
async function later<T>(a: T): Promise<T[]> { return [a]; }
interface P { a: number; b?: string }
class M { wrap<T>(a: T): T[] { return [a]; } }
type Mixed = (number | string)[];
function show(r: Mixed): void { r.push("x"); console.log(r.join()); }
const yes = Math.max(1, 2) > 1;
class A { n = 1; } class B extends A { k = 2; } const p = new Promise<A>(r => r(Promise.resolve(new B()))); console.log((await p).n);
//= 1

//# level 4 Require the first element of the destination array to be in bounds
// spec: CMP-HIL-005(2,6), CMP-HIL-006(1)
function wrap<T>(a: T): T[] { return [a]; }
function keep<T>(items: T[]): T[] { return items; }
function pair<T>(a: T, b: T): T[] { return [a, b]; }
function build<T>(n: number, f: (i: number) => T): T[] { const o: T[] = []; for (let i = 0; i < n; i++) o.push(f(i)); return o; }
function box<T>(a: T): { items: T[] } { return { items: [a] }; }
function two<A, B>(a: A, b: B): [A, B] { return [a, b]; }
function mapOf<T>(a: T): Map<string, T> { const m = new Map<string, T>(); m.set("a", a); return m; }
async function later<T>(a: T): Promise<T[]> { return [a]; }
interface P { a: number; b?: string }
class M { wrap<T>(a: T): T[] { return [a]; } }
type Mixed = (number | string)[];
function show(r: Mixed): void { r.push("x"); console.log(r.join()); }
const yes = Math.max(1, 2) > 1;
const r: P[] = wrap(yes ? { a: 1 } : { a: 2 }); r[0].b = 'x'; console.log(r[0].a, r[0].b);
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.

//# level 3 destination call, a call is made at its destination
// spec: CMP-HIL-005(2,6), CMP-HIL-006(1)
function wrap<T>(a: T): T[] { return [a]; }
function keep<T>(items: T[]): T[] { return items; }
function pair<T>(a: T, b: T): T[] { return [a, b]; }
function build<T>(n: number, f: (i: number) => T): T[] { const o: T[] = []; for (let i = 0; i < n; i++) o.push(f(i)); return o; }
function box<T>(a: T): { items: T[] } { return { items: [a] }; }
function two<A, B>(a: A, b: B): [A, B] { return [a, b]; }
function mapOf<T>(a: T): Map<string, T> { const m = new Map<string, T>(); m.set("a", a); return m; }
async function later<T>(a: T): Promise<T[]> { return [a]; }
interface P { a: number; b?: string }
class M { wrap<T>(a: T): T[] { return [a]; } }
type Mixed = (number | string)[];
function show(r: Mixed): void { r.push("x"); console.log(r.join()); }
const yes = Math.max(1, 2) > 1;
const r: P[] = wrap(yes ? { a: 1 } : { a: 2 }); r[0].b = 'x'; console.log(r[0].a, r[0].b);
//= 1 x

//# level 3 destination call, a call that fits is left alone
function wrap<T>(a: T): T[] { return [a]; }
function keep<T>(items: T[]): T[] { return items; }
function pair<T>(a: T, b: T): T[] { return [a, b]; }
function build<T>(n: number, f: (i: number) => T): T[] { const o: T[] = []; for (let i = 0; i < n; i++) o.push(f(i)); return o; }
function box<T>(a: T): { items: T[] } { return { items: [a] }; }
function two<A, B>(a: A, b: B): [A, B] { return [a, b]; }
function mapOf<T>(a: T): Map<string, T> { const m = new Map<string, T>(); m.set("a", a); return m; }
async function later<T>(a: T): Promise<T[]> { return [a]; }
interface P { a: number; b?: string }
class M { wrap<T>(a: T): T[] { return [a]; } }
type Mixed = (number | string)[];
function show(r: Mixed): void { r.push("x"); console.log(r.join()); }
const yes = Math.max(1, 2) > 1;
const r: number | string = keep([1])[0]; console.log(r);
//= 1

//# level 3 destination call, a call that fits is left alone
function wrap<T>(a: T): T[] { return [a]; }
function keep<T>(items: T[]): T[] { return items; }
function pair<T>(a: T, b: T): T[] { return [a, b]; }
function build<T>(n: number, f: (i: number) => T): T[] { const o: T[] = []; for (let i = 0; i < n; i++) o.push(f(i)); return o; }
function box<T>(a: T): { items: T[] } { return { items: [a] }; }
function two<A, B>(a: A, b: B): [A, B] { return [a, b]; }
function mapOf<T>(a: T): Map<string, T> { const m = new Map<string, T>(); m.set("a", a); return m; }
async function later<T>(a: T): Promise<T[]> { return [a]; }
interface P { a: number; b?: string }
class M { wrap<T>(a: T): T[] { return [a]; } }
type Mixed = (number | string)[];
function show(r: Mixed): void { r.push("x"); console.log(r.join()); }
const yes = Math.max(1, 2) > 1;
const r: number[] = pair(1, 2); console.log(r[0] + r[1]);
//= 3

//# level 3 evolving let, closure reads the last assignment and preserves identity
class Box { constructor(public value: number) {} }
function check(): void {
    let x;
    x = 3;
    console.log(x++);
    console.log(x);
    const numbers = [5];
    x = numbers;
    x.push(6);
    console.log(numbers[1]);
    const box = new Box(8);
    x = box;
    const read = () => x;
    console.log(read() === box);
    console.log(read().value);
}
check();
//= 3
//= 4
//= 6
//= true
//= 8

//# evolving let, reads follow assignments and control flow
function example(flag: boolean): void {
    let x;
    console.log(x === undefined);
    console.log((x = 3) + 1);
    if (flag) { x = "yes"; } else { x = 7; }
    if (typeof x === "string") { console.log(x + "!"); }
    else { console.log(x + 1); }
    x = false;
    console.log(x);
}
example(true);
example(false);
for (let i = 0; i < 2; i++) {
    let x;
    console.log(x === undefined);
    x = i;
    console.log(x);
}
//= true
//= 4
//= yes!
//= false
//= true
//= 4
//= 8
//= false
//= true
//= 0
//= true
//= 1

//# exercism gap, column boundaries survive separate padding
const columns = ["ab", "cd", "e", "f"];
console.log(columns.map(x => x.padEnd(2, " ")).join("|"));
const width = 4;
const chunks = columns.join("").match(new RegExp(`.{1,${width}}`, "g")) ?? [];
console.log(chunks.map(x => x.padEnd(width, ".")).join("|"));
//= ab|cd|e |f 
//= abcd|ef..

//# level 3 generic array, a library exports a function that reads its array
import { optional, omitted, local, field, rows, result, closure, mapped, renamed, forwarded, Held, hidden, numbers } from "Arrays/arrays.ts";
const a = ["a", "b"];
console.log(optional(a), optional(undefined), omitted(a), omitted(), local(a), field({ v: a }), rows([a]), result(() => a));
console.log(closure(a), mapped(a), renamed(a), forwarded(a), new Held(a).first(), hidden.size(a), numbers());
//@ Arrays/arrays.ts
type Texts = readonly string[];
export function optional<T extends Texts>(x: T | undefined) { return x?.[0] ?? "none"; }
export function omitted<T extends Texts>(x?: T) { return x ? x.length : 0; }
export function local<T extends Texts>(x: T) { const y: T = x; return y[0]; }
export function field<T extends Texts>(x: { v: T }) { return x.v[0]; }
export function rows<T extends Texts>(x: T[]) { return x[0].length; }
export function result<T extends Texts>(f: () => T) { return f()[0]; }
export function closure<T extends Texts>(x: T) { const f = () => x[0]; return f(); }
export function mapped<T extends Texts>(x: T | undefined) { return x ? x.map(e => e + "!").join() : ""; }
function first<T extends Texts>(x: T | undefined) { return x ? x[0] : ""; }
export { first as renamed };
export function forwarded<T extends Texts>(x: T) { return first(x); }
export class Held<T extends Texts> { constructor(readonly v: T) {} first() { return this.v[0]; } }
class Hidden { size<T extends Texts>(x: T | undefined) { return x ? x.length : 0; } }
export const hidden = new Hidden();
// A function the library keeps to itself reads the array as its caller holds it.
function own<T extends readonly (string | number)[]>(x: T | undefined) { return x?.[0]; }
export function numbers() { return own([7]); }
//= a none 2 0 a a 2 a
//= a a!,b! a a a 2 7

//# generic array, an array is read as the caller holds it
const t = <T extends readonly unknown[]>(x: T, n: number): number => n > 0 ? t([...x, n], n - 1) : x.length; function g() { return t([1], 0); }
console.log(t(['a'], 2), g());
//= 3 1

//# generic array, an array is read as the caller holds it
function t<T extends readonly (string | number)[]>(x: T | undefined) { return x?.slice(1).concat('z').join() + ':' + x?.filter(e => typeof e === 'number').length + ':' + x?.indexOf(3); }
console.log(t([2, 3]), t(['a']));
//= 3,z:2:1 z:0:-1

//# generic array, an array is read as the caller holds it
function t<T extends readonly { a: number }[]>(x: T | undefined) { return x?.[0].a; }
console.log(t([{ a: 1, b: 2 }]));
//= 1

//# level 3 generic array, an array is read as the caller holds it
function u(y: readonly (string | number)[]) { return y[0]; } function t<T extends readonly (string | number)[]>(x: { v?: T }) { return x.v ? u(x.v) : 0; }
console.log(t({ v: ['a'] }));
//= a

//# generic array, an array is read as the caller holds it
function t<T extends readonly (string | number)[]>(x: T | undefined) { let n = 0; for (const e of x ?? []) n++; return n + new Set(x ?? []).size + (x ?? []).length; }
console.log(t([2, 2]), t(undefined));
//= 5 0

//# held array use, a read as a list that leaves out what a function stores is refused
const a = []; a.push(2); a.push(3); const f = () => { a[0] = 'bad'; }; f(); const n: number = a[0]; console.log(n);
//! untyped-array-read

//# held array use, an array of one type goes anywhere
const a = []; a.push(2); a.push(3); function g(x: number[]): void { x.push(1); } g(a); console.log(a.length);
//= 3

//# held array use, what a read takes has type scripts type
const a = []; a.push(2); a.push(3); const s: (number | null)[] = a.filter(n => n > 2); s.push(null); a.push('x'); console.log(s.length);
//= 2

//# instance of operand, any object typed left operand is tested
import { Box, Point } from "Shapes/point.ts";
import { P } from "Shapes/facade.ts";
class Q { y = 2; }
interface Named { name: string }
function named(n: Named | string): boolean { return n instanceof Q; }
const xs: number[] = [1];
console.log(new Point() instanceof Point, new P() instanceof P, new Box(1) instanceof Box, new Point() instanceof Q, new Q() instanceof Point);
console.log(xs instanceof Q, new Map<string, number>() instanceof Point, named("a"), named({ name: "n" }));
//@ Shapes/point.ts
export class Point { x = 1; }
export class Box<T> { constructor(readonly v: T) {} }
//@ Shapes/facade.ts
import { Point } from "./point.ts";
export const P = Point;
//= true true true false false
//= false false false false

//# level 2 Refused for asserting an object type without a distinguishing tag — interface assertion, an assertion the value does not meet traps
interface I { get(): number }
interface J extends I { extra: string }
class C implements I { get(): number { return 1; } }
class D extends C implements J { extra = "e"; }
function fromClass(c: C): string { return (c as J).extra; }
function fromView(i: I): string { return (i as J).extra; }
function present(c: C | undefined): number { return (c as I).get(); }
console.log(fromClass(new D()));
present(undefined);
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 2 Refused for asserting an object type without a distinguishing tag — interface assertion, an assertion the value does not meet traps
interface I { get(): number }
interface J extends I { extra: string }
class C implements I { get(): number { return 1; } }
class D extends C implements J { extra = "e"; }
function fromClass(c: C): string { return (c as J).extra; }
function fromView(i: I): string { return (i as J).extra; }
function present(c: C | undefined): number { return (c as I).get(); }
console.log(fromClass(new D()));
fromView(new C());
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# interface assertion, an assertion views the same object
interface I<T> { get(): T }
class C<T> implements I<T> { v: T; constructor(v: T) { this.v = v; } get(): T { return this.v; } }
class D extends C<number> { constructor() { super(8); } }
function read<T>(c: C<T>): T { return (c as I<T>).get(); }
console.log((new D() as I<number>).get(), read(new C("s")), (new C(2) as I<number>).get());
//= 8 s 2

//# level 3 interface assertion, an assertion views the same object
interface I { get(): number }
class C { get(): number { return 1; } }
class D extends C { override get(): number { return 2; } }
const d: C = new D();
const absent: C | undefined = undefined;
console.log((d as I).get(), (d as I | undefined)!.get(), (absent as I | undefined) === undefined);
function present(c: C | undefined): number { return (c as I).get(); }
console.log(present(d));
//= 2 2 true
//= 2

//# level 3 linked narrowing, assertion evaluates once
export class Node { id = 1; }
export class Rule extends Node { label = "rule"; }
export function node(key: string): Node | null {
    if (key === "missing") return null;
    if (key === "base") return new Node();
    return new Rule();
}
export function nodes(): Node[] { return [new Node(), new Rule(), new Node()]; }
export function isNumber(v: string | number): v is number { return true; }
let calls = 0;
function next(): Node | null { calls++; return node("x"); }
const r = next() as Rule;
console.log(r.label, calls);
//= rule 1

//# level 3 linked narrowing, checked subclass
export class Node { id = 1; }
export class Rule extends Node { label = "rule"; }
export function node(key: string): Node | null {
    if (key === "missing") return null;
    if (key === "base") return new Node();
    return new Rule();
}
export function nodes(): Node[] { return [new Node(), new Rule(), new Node()]; }
export function isNumber(v: string | number): v is number { return true; }
const n = node("x");
if (n !== null) console.log((node('x') as Rule).label);
//= rule

//# level 3 linked narrowing, checked subclass
export class Node { id = 1; }
export class Rule extends Node { label = "rule"; }
export function node(key: string): Node | null {
    if (key === "missing") return null;
    if (key === "base") return new Node();
    return new Rule();
}
export function nodes(): Node[] { return [new Node(), new Rule(), new Node()]; }
export function isNumber(v: string | number): v is number { return true; }
const n = node("x");
if (n !== null) console.log((n as Rule).label);
//= rule

//# linked narrowing, instance tests and loops
export class Node { id = 1; }
export class Rule extends Node { label = "rule"; }
export function node(key: string): Node | null {
    if (key === "missing") return null;
    if (key === "base") return new Node();
    return new Rule();
}
export function nodes(): Node[] { return [new Node(), new Rule(), new Node()]; }
export function isNumber(v: string | number): v is number { return true; }
const n = node("x");
if (n instanceof Rule) console.log(n.label);
for (const item of nodes()) if (item instanceof Rule) console.log(item.label);
//= rule
//= rule

//# level 3 linked narrowing, nullable subclass filter
export class Node { id = 1; }
export class Rule extends Node { label = "rule"; }
export function node(key: string): Node | null {
    if (key === "missing") return null;
    if (key === "base") return new Node();
    return new Rule();
}
export function nodes(): Node[] { return [new Node(), new Rule(), new Node()]; }
export function isNumber(v: string | number): v is number { return true; }
const input: (Node | null)[] = [node("missing"), node("x"), node("base")];
const output = input.filter(n => n instanceof Rule);
console.log(output.length, output[0].label);
//= 1 rule

//# level 3 linked narrowing, subclass filter
export class Node { id = 1; }
export class Rule extends Node { label = "rule"; }
export function node(key: string): Node | null {
    if (key === "missing") return null;
    if (key === "base") return new Node();
    return new Rule();
}
export function nodes(): Node[] { return [new Node(), new Rule(), new Node()]; }
export function isNumber(v: string | number): v is number { return true; }
function isRule(n: Node): n is Rule { return n instanceof Rule; }
const input = nodes();
const output = input.filter(n => n instanceof Rule);
console.log(output.length, output[0].label, output[0] === input[1]);
//= 1 rule true

//# level 3 linked narrowing, subclass filter
export class Node { id = 1; }
export class Rule extends Node { label = "rule"; }
export function node(key: string): Node | null {
    if (key === "missing") return null;
    if (key === "base") return new Node();
    return new Rule();
}
export function nodes(): Node[] { return [new Node(), new Rule(), new Node()]; }
export function isNumber(v: string | number): v is number { return true; }
function isRule(n: Node): n is Rule { return n instanceof Rule; }
const input = nodes();
const output = input.filter((n): n is Rule => n instanceof Rule);
console.log(output.length, output[0].label, output[0] === input[1]);
//= 1 rule true

//# level 3 alone linked narrowing, wrong subclass traps
export class Node { id = 1; }
export class Rule extends Node { label = "rule"; }
export function node(key: string): Node | null {
    if (key === "missing") return null;
    if (key === "base") return new Node();
    return new Rule();
}
export function nodes(): Node[] { return [new Node(), new Rule(), new Node()]; }
export function isNumber(v: string | number): v is number { return true; }
const value = node('missing') as Rule; console.log('after');
//^ trap TypeMismatch: main.ts:10:15: expected a value of type Rule

//# mapped key remapping, collisions use the combined member type
type Joined = { [K in "a" | "b" as "value"]: K extends "a" ? number : string };
const row: Joined = { value: 1 };
console.log(row.value);
row.value = "ok";
console.log(row.value);
//= 1
//= ok

//# mapped key remapping, numeric literal keys select the same slot as their string names
type Positions = { [K in "first" | "last" as K extends "first" ? 1 | "1" : 2]: number };
function increment(v: Positions, k: 1 | 2): void { v[k] += 1; }
const v: Positions = { 1: 2, 2: 8 };
increment(v, 2);
console.log(v[1] + v["2"]);
//= 11

//# mapped key remapping, optional members and empty results keep their semantics
type Maybe = { readonly [K in "x" as "newX"]?: number };
function read(v: Maybe): number { return v.newX ?? 7; }
type Empty = { [K in "x" as never]: number };
function echo(v: Empty): Empty { return v; }
console.log(read({}));
console.log(read({ newX: 0 }));
console.log(echo(3) === 3);
//= 7
//= 0
//= true

//# profile relation detector, an iterables elements of one type are kept
class Animal { name: string = "animal"; }
class Dog extends Animal { bark(): string { return "woof"; } }
const dogs: Dog[] = [new Dog()];
const animals: Animal[] = [new Animal()];
function* one() { yield dogs; yield dogs; }
let count = [...new Set([dogs]), dogs].length + [...new Set([new Dog()]), new Animal()].length + [...new Set([1, 2]), "a"].length;
for (const each of one()) count += each.length;
console.log(count);
//= 9

//# profile relation, runs what both accept
class Food { label(): string { return "food"; } }
class Bone extends Food { override label(): string { return "bone"; } }
class Animal {
  name: string;
  constructor(name: string) { this.name = name; }
  eat(food: Food): string { return this.name + " eats " + food.label(); }
}
class Dog extends Animal {
  override eat(food: Food): string { return this.name + " chews " + food.label(); }
}
class Keeper {
  favourite: Animal = new Animal("cat");
  feed(animal: Animal, food: Food): string { return animal.eat(food); }
}
function adopt(): Animal { return new Dog("rex"); }
const keeper = new Keeper();
let pet: Animal = adopt();
console.log(keeper.feed(pet, new Bone()));
pet = new Animal("tom");
console.log(keeper.feed(pet, new Food()));
keeper.favourite = new Dog("fido");
console.log(keeper.favourite.eat(new Bone()));
const feedAll = (first: Animal, second: Animal): string => first.eat(new Food()) + ", " + second.eat(new Bone());
console.log(feedAll(new Dog("max"), pet));
//= rex chews bone
//= tom eats food
//= fido chews bone
//= max chews food, tom eats bone

//# level 3 result data, fresh entries can widen the outer array
import { emit } from "Results/result.ts";
const rec: Record<string, number> = { b: 2, a: 1 };
const entries: ([string, number] | string)[] = Object.entries(rec);
entries.push("extra");
const first = entries[0];
if (typeof first !== "string") emit([first[0], first[1], entries.length]);
//@ Results/result.ts
export class Rule { constructor(public key: string) {} }
export class NamedRule extends Rule { toString(): string { return this.key; } }
export function emit(value: JsonValue): void { console.log(JSON.stringify(value)); }
export function emitUnion(value: JsonValue | Rule): void {}
export function keys(): string[] { return ["b", "a"]; }
//= ["b",2,3]

//# result data, fresh library results widen at the json destination
import { emit, keys } from "Results/result.ts";
const ks = keys();
const rec: Record<string, number> = { b: 2, a: 1 };
emit({ result: Array.from(new Set(ks)) });
//@ Results/result.ts
export class Rule { constructor(public key: string) {} }
export class NamedRule extends Rule { toString(): string { return this.key; } }
export function emit(value: JsonValue): void { console.log(JSON.stringify(value)); }
export function emitUnion(value: JsonValue | Rule): void {}
export function keys(): string[] { return ["b", "a"]; }
//= {"result":["b","a"]}

//# level 3 result data, fresh library results widen at the json destination
import { emit, keys } from "Results/result.ts";
const ks = keys();
const rec: Record<string, number> = { b: 2, a: 1 };
emit({ result: Object.values(rec).sort((a, b) => a - b) });
//@ Results/result.ts
export class Rule { constructor(public key: string) {} }
export class NamedRule extends Rule { toString(): string { return this.key; } }
export function emit(value: JsonValue): void { console.log(JSON.stringify(value)); }
export function emitUnion(value: JsonValue | Rule): void {}
export function keys(): string[] { return ["b", "a"]; }
//= {"result":[1,2]}

//# level 4 Refuse implicit interpolation of a linked class instance
// spec: CMP-HIL-006(1,3)
import { NamedRule } from "Results/result.ts";
console.log(`${new NamedRule("y")}`);
//@ Results/result.ts
export class Rule { constructor(public key: string) {} }
export class NamedRule extends Rule { toString(): string { return this.key; } }
export function emit(value: JsonValue): void { console.log(JSON.stringify(value)); }
export function emitUnion(value: JsonValue | Rule): void {}
export function keys(): string[] { return ["b", "a"]; }
//! Implicitly converting an object to text or a number is not in Caldril at level 4. Read a field or call a conversion method explicitly.

//# level 4 Call the linked conversion explicitly alongside JSON result types
// spec: CMP-HIL-006(1,3)
import { NamedRule } from "Results/result.ts";
console.log(new NamedRule("y").toString());
//@ Results/result.ts
export class Rule { constructor(public key: string) {} }
export class NamedRule extends Rule { toString(): string { return this.key; } }
export function emit(value: JsonValue): void { console.log(JSON.stringify(value)); }
export function emitUnion(value: JsonValue | Rule): void {}
export function keys(): string[] { return ["b", "a"]; }
//= y

//# result data, narrow dictionary advice copies the values at the destination type
import { emit } from "Results/result.ts";
const rec: Record<string, number> = { x: 1, y: 2 };
emit({ rec: Object.fromEntries(Object.entries(rec).map(([key, value]): [string, JsonValue] => [key, value])), original: rec["x"] ?? null });
//@ Results/result.ts
export class Rule { constructor(public key: string) {} }
export class NamedRule extends Rule { toString(): string { return this.key; } }
export function emit(value: JsonValue): void { console.log(JSON.stringify(value)); }
export function emitUnion(value: JsonValue | Rule): void {}
export function keys(): string[] { return ["b", "a"]; }
//= {"rec":{"x":1,"y":2},"original":1}

//# level 3 result data, typed empty arrays take writes from callbacks
const rows: { id: string; n: number }[] = [];
["a", "bb"].forEach(id => rows.push({ id, n: id.length }));
console.log(rows.length, rows[1].n);
const parts: string[] = [];
["a"].forEach(function (id) { parts.unshift(id); });
[0].forEach(i => { parts[i] = "b"; });
console.log(parts.join(","));
//= 2 2
//= b

//# level 3 stale read, a place that cannot hold the value stops the program
let v: { l: number[] } | undefined = { l: [1] }; const kill = (): void => { v = undefined; }; if (v) { console.log("on"); kill(); console.log((v?.l)[0]); }
//^ trap TypeMismatch: main.ts:1:144: Unchanged for { l: number[]; }

//# level 3 stale read, a place that cannot hold the value stops the program
class C { s: string | null = null; clear() { this.s = null; } go(): string { this.s = "x"; this.clear(); console.log(this.s ?? "none"); return this.s; } } console.log(new C().go());
//^ trap TypeMismatch: main.ts:1:144: expected String

//# stale read, the right side of a logical assignment keeps what a test before it found
const o: { t: string | null } = { t: null };
const p: { s?: string; k: number | string } = { s: "a", k: "b" };
if (p.s !== undefined) o.t ??= p.s;
console.log(o.t);
o.t = null;
if (typeof p.k === "string") o.t ??= p.k;
console.log(o.t);
//= a
//= b

//# level 3 stale read, a read after a write elsewhere gives the value held
class C { s: string | null = null; tick(i: number) { if (i === 1) this.s = "late"; } go() { this.s = null; for (let i = 0; i < 3; i++) { console.log(this.s ?? "none"); this.tick(i); } } } new C().go();
//= none
//= none
//= late

//# level 3 stale read, a read after a write elsewhere gives the value held
let x: { a?: number } | undefined = undefined; const set = (): void => { x = { a: 3 }; }; const o: { a?: number; b: number } = { b: 1, ...(x ?? {}) }; set(); const p: { a?: number; b: number } = { b: 1, ...(x ?? {}) }; console.log(o.a, o.b, p.a, p.b);
//= undefined 1 3 1

//# level 3 stale read, a read after a write elsewhere gives the value held
const h: Record<string, string | null> = { a: "a" }; const set = (): void => { h["a"] = "b"; }; h["a"] = null; set(); console.log(h["a"] != null ? h["a"] : "no");
//= b

//# level 3 alone stale read, a read after a write elsewhere gives the value held
async function main() { let x: number | null = null; const f = async () => { await Promise.resolve(); x = 9; }; const p = f(); await p; console.log(x ?? -1); } await main();
//= 9

//# level 3 stale read, every operator works on the value held
type T = number | undefined;
const vs: number[] = [1, 2];
function main(): void {
let x: number | undefined = undefined;
const m = vs.map(v => { x = v; return v; });
console.log(x ?? "none");
console.log(x === undefined ? "none" : x);
if (x !== undefined) console.log(x); else console.log("none");
if (x === undefined) console.log("none"); else console.log("set");
console.log(`${x}`, typeof x, x!);
const back = (): T => x; console.log(back() ?? "none");
const y: T = x; const z = x; console.log(y ?? "none", z ?? "none");
const o = { x }; const ys: T[] = [x]; console.log(o.x ?? "none", ys[0] ?? "none");
for (const again of [0, 1]) console.log(again, x ?? "none");
function show(v: T): string { return `${v ?? "none"}`; } console.log(show(x));
}
main();
//= 2
//= 2
//= 2
//= set
//= 2 number 2
//= 2
//= 2 2
//= 2 2
//= 0 2
//= 1 2
//= 2

//# stale read, every operator works on the value held
type T = "a" | "b";
const vs: number[] = [1, 2];
let x: "a" | "b" = "a";
vs.forEach(v => { x = "b"; });
console.log(x, `${x}!`, x.length, x === "a");
switch (x) { case "a": console.log(1); break; default: console.log(2); }
const y = x; const back = (): T => x; console.log(y, back());
//= b b! 1 false
//= 2
//= b b

//# stale read, every operator works on the value held
type T = "a" | "b";
const vs: number[] = [1, 2];
let x: "a" | "b" = "a";
const s = { set(v: number): void { x = "b"; } }; s.set(2);
console.log(x, `${x}!`, x.length, x === "a");
switch (x) { case "a": console.log(1); break; default: console.log(2); }
const y = x; const back = (): T => x; console.log(y, back());
//= b b! 1 false
//= 2
//= b b

//# structural types, a constrained parameter enters what its constraint does
class C { n = 1; k = "c"; }
class E extends C { m = 3; }
interface N { n: number; }
interface P { n: number; p: string; }
function n(x: N): number { return x.n; }
function k(x: C): string { return x.k; }
function shape<T extends P>(x: T, out: N[]): T { out.push(x); return n(x) === x.n ? x : x; }
function either<T extends C | P>(x: T): N { return x; }
function derived<T extends E, U extends T>(x: U): string { return k(x) + n(x); }
const out: N[] = [];
const given = { n: 4, p: "p", more: true };
console.log(shape(given, out).more, out[0] === given, either(new C()).n, either({ n: 2, p: "" }).n, derived(new E()));
//= true true 1 2 c1

//# structural types, a guarded spread literal is typed by the object around it
interface P { f?: (n: number) => number; inner?: { z?: number }; b: string }
function made(x: boolean): P { return { b: "q", ...(x ? { f: n => n + 1, inner: { z: 1 } } : null) }; }
console.log(made(true).f?.(1), made(true).inner?.z, made(true).b, made(false).inner === undefined, made(false).b);
//= 2 1 q true q

//# level 3 structural types, a property holds a task
interface J { p: Promise<number>; }
interface K { readonly p?: Promise<number>; done: Promise<void> }
type R = { k: "a"; p: Promise<string> } | { k: "b"; n: number };
class Job { p = Promise.resolve(3); done = Promise.resolve(); }
async function add(j: J): Promise<number> { return await j.p + 1; }
async function read(r: R): Promise<string> { return r.k === "a" ? await r.p : "" + r.n; }
async function main(): Promise<void> {
    const j: J = { p: Promise.resolve(1) };
    const { p } = j;
    console.log(await add(j), await p, j.p === p, await { ...j }.p, await add(new Job()));
    j.p = Promise.resolve(5);
    const jobs: J[] = [j, { p: Promise.resolve(6) }];
    console.log((await Promise.all(jobs.map(x => x.p))).join(), await read({ k: "a", p: Promise.resolve("x") }), await read({ k: "b", n: 2 }));
    const k: K = new Job();
    await k.done;
    if (k.p !== undefined) console.log(await k.p);
    const bare: K = { done: k.done };
    console.log(bare.p === undefined);
}
await main();
//= 2 1 true 1 4
//= 5,6 x 2
//= 3
//= true

//# structural types, a spread copies only what its operand writes
interface P { a?: number; b: number }
function made(x: boolean, y: { a: number }): P { return { b: 1, ...(x ? (y.a > 0 ? { a: 5 } : null) : undefined) }; }
function show(p: P) { return (p.a ?? "-") + "," + p.b; }
console.log(show(made(true, { a: 3 })), show(made(false, { a: 3 })));
//= 5,1 -,1

//# structural types, a spread copies only what its operand writes
interface P { a?: number; b: number }
function made(x: boolean, y: { a: number }): P { return { b: 1, ...(x && ({ a: 2 } as const)) }; }
function show(p: P) { return (p.a ?? "-") + "," + p.b; }
console.log(show(made(true, { a: 3 })), show(made(false, { a: 3 })));
//= 2,1 -,1

//# structural types, an instance comes back from generic code at the calls type arguments
class B<T> { constructor(public v: T) {} get(): T { return this.v; } }
class C { v = "c"; }
class D extends B<string> {}
const wrap = <T,>(o: { v: T }) => ({ a: o }); const s: { a: { v: string } } = { a: { v: 'pq' } }; console.log(wrap(new B(4)).a.v + 1, s.a.v, wrap(new B('k')).a.v);
//= 5 pq k

//# level 3 structural types, an instance comes back from generic code at the calls type arguments
class B<T> { constructor(public v: T) {} get(): T { return this.v; } }
class C { v = "c"; }
class D extends B<string> {}
function id<T>(o: { get(): T }) { return [o]; } const s: { get(): string } = { get() { return 'pq'; } }; console.log(id(new B('k'))[0].get(), id(new B(3))[0].get(), s.get());
//= k 3 pq

//# structural types, an optional member reads as nullable
interface P { x?: number }
const p: P = {};
const v = p.x;
console.log(v === undefined);
const q: P = { x: 4 };
console.log(q.x ?? 0);
//= true
//= 4

//# structural types, classes convert to shapes with overrides and subclasses
interface Shape { area(): number; readonly name: string }
interface Named { readonly name: string }
class Circle {
  readonly name: string = "circle";
  r: number;
  constructor(r: number) { this.r = r; }
  area(): number { return 3 * this.r * this.r; }
}
class Square {
  name: string = "square";
  side: number;
  constructor(side: number) { this.side = side; }
  area(): number { return this.side * this.side; }
}
class Unit extends Square {
  constructor() { super(1); }
  override area(): number { return 100; }
}
function total(a: Shape, b: Shape): number { return a.area() + b.area(); }
function label(n: Named): string { return n.name; }
const c = new Circle(2);
const s = new Square(3);
const u = new Unit();
console.log(total(c, s));
console.log(total(s, u));
const view: Shape = u;
console.log(view.area());
console.log(label(view));
console.log(label(c));
const again: Shape = c;
console.log(again === view);
console.log(again === c);
console.log(view instanceof Unit);
console.log(view instanceof Circle);
//= 21
//= 109
//= 100
//= square
//= circle
//= false
//= true
//= true
//= false

//# structural types, extended intersected recursive and nested shapes
interface Point { x: number; y: number }
interface HasP { readonly p: Point }
interface Link { value: number; next?: Link }
interface Base { id: number }
interface Child extends Base { name: string }
type Both = Base & { tag: string };
class H { p: Point = { x: 1, y: 2 }; }
function run(): void {
  const hp: HasP = new H();
  console.log(hp.p.x + hp.p.y);
  const chain: Link = { value: 1, next: { value: 2 } };
  console.log("next" in chain);
  const { next = chain } = chain;
  console.log(next.value);
  const child: Child = { id: 7, name: "c" };
  const asBase: Base = child;
  console.log(asBase.id + " " + (asBase === child));
  const both: Both = { id: 3, tag: "t" };
  console.log(both.id + both.tag);
  const mk: () => Point = () => ({ x: 5, y: 6 });
  console.log(mk().y);
  const named: { readonly x: number } = mk();
  console.log(named.x);
  const p: Point = { x: 1, y: 1 };
  const onlyX: { readonly x: number } = p;
  console.log(onlyX === p);
  const h = new H();
  const viewOfField: Point = h.p;
  viewOfField.x = 40;
  console.log(h.p.x);
}
run();
//= 3
//= true
//= 2
//= 7 true
//= 3t
//= 6
//= 5
//= true
//= 40

//# structural types, identity holds through every view
interface Node2 { readonly id: number }
interface Visitor { visit(n: Node2): Node2; count(): number }
class Leaf { readonly id: number; constructor(id: number) { this.id = id; } }
class Holder { node: Node2; constructor(node: Node2) { this.node = node; } }
class Echo {
  seen: number = 0;
  visit(n: Node2): Node2 { this.seen += 1; return n; }
  count(): number { return this.seen; }
}
class LoudEcho extends Echo {
  override visit(n: Node2): Node2 { this.seen += 10; return n; }
}
function same(n: Node2): Node2 { return n; }
function run(): void {
  const leaf = new Leaf(1);
  const asNode: Node2 = leaf;
  const lit = { id: 2 };
  const litNode: Node2 = lit;
  console.log(asNode === leaf);
  console.log(litNode === lit);
  console.log(same(asNode) === leaf);
  const holder = new Holder(lit);
  console.log(holder.node === litNode);
  holder.node = leaf;
  console.log(holder.node === asNode);
  const boxed = { inner: asNode };
  console.log(boxed.inner === leaf);
  const capture = () => asNode;
  console.log(capture() === leaf);
  let cell: Node2 = lit;
  const read = () => cell;
  cell = leaf;
  console.log(read() === leaf);
  const echo: Visitor = new Echo();
  console.log(echo.visit(leaf) === leaf);
  console.log(echo.visit(lit) === litNode);
  console.log(echo.count());
  const loud: Visitor = new LoudEcho();
  console.log(loud.visit(asNode) === leaf);
  console.log(loud.count());
  const fn = { apply: (n: Node2) => n.id * 100 };
  console.log(fn.apply(lit));
  console.log(asNode === litNode);
}
run();
//= true
//= true
//= true
//= true
//= true
//= true
//= true
//= true
//= true
//= true
//= 2
//= true
//= 10
//= 200
//= false

//# structural types, literal method slots carry array results and closed generic arguments
interface Reader<T> { read(): T }
function use<T>(reader: Reader<T>): T { return reader.read(); }
function wrap<T>(value: T): Reader<T> { return { read() { return value; } }; }
console.log(use(wrap(12)));
const text = "hello";
const reader: Reader<string[]> = { read() { return [text]; } };
console.log(use(reader).join());
const fields = { n: 8 };
const other = { ...fields, read() { return this.n; } };
console.log(use(other));
//= 12
//= hello
//= 8

//# level 3 structural types, literal methods dispatch through views and keep their receiver
// spec: CMP-HIL-014(1)
interface Counter { n: number; next(step: number): number }
interface Next { next(step: number): number }
function make(start: number): Counter {
    let calls = 0;
    return { n: start, next(step) {
        calls++;
        this.n += step;
        const read = () => this.n;
        return read() + calls;
    } };
}
const a = make(10);
const b = make(100);
const alias: Next = a;
const bound = (step: number) => alias.next(step);
console.log(alias === a, a === b);
console.log(bound(2), b.next(3), a.next(2), a.n);
const c: Counter = { n: 7, next: function (step) { return this.n + step; } };
console.log(c.next(1));
class Owner {
    n: number = 30;
    make(): Counter { return { n: 1, next: step => this.n + step }; }
}
console.log(new Owner().make().next(5));
const inferred = { f() { return 1; } };
console.log(inferred.f());
interface Handler { handle(value: number): void }
const ignored: Handler = { ["handle"]() { console.log("called"); return 1; } };
const wide: Handler = { handle(value: string | number) { console.log(typeof value); } };
ignored.handle(4);
wide.handle(8);
//= true false
//= 13 104 16 14
//= 8
//= 35
//= 1
//= called
//= number

//# structural types, literals and interfaces run through shape interfaces
interface Point { x: number; y: number }
type Named = { readonly name: string; size?: number };
function len(p: Point): number { return p.x * p.x + p.y * p.y; }
const p: Point = { x: 3, y: 4 };
console.log(len(p));
p.x = 6;
console.log(p.x);
const q = { x: 1, y: 2 };
console.log(len(q));
const n: Named = { name: "box" };
console.log(n.name);
console.log("size" in n);
const m: Named = { name: "big", size: 10 };
console.log("size" in m);
const same: Point = p;
console.log(same === p);
//= 25
//= 6
//= 5
//= box
//= false
//= true
//= true

//# structural types, mutually assignable shapes nested patterns and function members
interface A { x: number; y: string }
interface B { y: string; x: number }
interface Pair { first: A; readonly second: { label: string } }
interface Maker { make(n: number): A; readonly scale: (n: number) => number }
class Factory {
  readonly scale: (n: number) => number;
  constructor(k: number) { this.scale = (n: number) => n * k; }
  make(n: number): A { return { x: this.scale(n), y: "made" }; }
}
function flip(a: A): B { return a; }
function back(b: B): A { return b; }
function run(): void {
  const a: A = { x: 1, y: "one" };
  const b = flip(a);
  console.log(back(b) === a);
  b.x += 41;
  console.log(a.x);
  const pair: Pair = { first: a, second: { label: "L" } };
  const { first: { x, y }, second: { label } } = pair;
  console.log(x + " " + y + " " + label);
  const maker: Maker = new Factory(3);
  const made = maker.make(5);
  console.log(made.x + " " + made.y);
  console.log(maker.scale(7));
  const counter = { n: 0 };
  for (let i = 0; i < 4; i++) { counter.n += i; }
  console.log(counter.n);
}
run();
//= true
//= 42
//= 42 one L
//= 15 made
//= 21
//= 6

//# level 4 Refuse undeclared fields in rest and a write to an unlisted optional label
// spec: CMP-HIL-006(1,12)
interface Box { width: number; height: number; label?: string; depth?: number }
interface Flat { width: number; height: number }
interface Tagged { readonly width: number; label?: string }
function area(f: Flat): number { return f.width * f.height; }
function describe(t: Tagged): string {
  const { label = "none" } = t;
  return label + " " + t.width;
}
const b: Box = { width: 2, height: 3 };
console.log(area(b));
console.log("label" in b);
console.log(describe(b));
b.label = "crate";
console.log("label" in b);
console.log(describe(b));
const { width, depth = 7, ...rest } = b;
console.log(width + depth);
console.log(rest.height);
const flat = { width: 5, height: 1 };
const t: Tagged = flat;
console.log(describe(t));
t.label = "late";
console.log(describe(t));
console.log("label" in t);
const nested = { inner: { width: 1, height: 2 }, n: 4 };
console.log(area(nested.inner) + nested.n);
nested.inner = { width: 10, height: 10 };
console.log(area(nested.inner));
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is '{ width: number; height: number; }' and the destination is 'Tagged' at 'label'. Write through the original type or make a separate copy.

//# level 3 Write a late label through an alias that declares its optional slot
// spec: CMP-HIL-006(1,12)
interface Box { width: number; height: number; label?: string; depth?: number }
interface Flat { width: number; height: number }
interface Tagged { readonly width: number; label?: string }
function area(f: Flat): number { return f.width * f.height; }
function describe(t: Tagged): string {
  const { label = "none" } = t;
  return label + " " + t.width;
}
const b: Box = { width: 2, height: 3 };
console.log(area(b));
console.log("label" in b);
console.log(describe(b));
b.label = "crate";
console.log("label" in b);
console.log(describe(b));
const { width, depth = 7, ...rest } = b;
console.log(width + depth);
console.log(rest.height);
const flat: Box = { width: 5, height: 1 };
const t: Tagged = flat;
console.log(describe(t));
t.label = "late";
console.log(describe(t));
console.log("label" in t);
const nested = { inner: { width: 1, height: 2 }, n: 4 };
console.log(area(nested.inner) + nested.n);
nested.inner = { width: 10, height: 10 };
console.log(area(nested.inner));
//= 6
//= false
//= none 2
//= true
//= crate 2
//= 9
//= 3
//= none 5
//= late 5
//= true
//= 6
//= 100

//# A field declared on the original box stays absent until written through the tagged view
// spec: CMP-HIL-006(16)
interface Box { width: number; height: number; label?: string; depth?: number }
interface Tagged { readonly width: number; label?: string }
const box: Box = { width: 5, height: 1 };
const tag: Tagged = box;
console.log("label" in tag, tag.width, box.height);
tag.label = "late";
console.log("label" in box, box.label, tag.label, "depth" in box);
//= false 5 1
//= true late late false

//# structural types, readonly members are covariant and a missing readonly optional member is absent
class A { n: number = 1; }
class B extends A { m: number = 2; }
interface HasA { readonly a: A }
interface HasB { a: B }
interface Opt { x: number; readonly tag?: string }
class K { declare readonly tag?: string; x: number = 1; }
const hb: HasB = { a: new B() };
const ha: HasA = hb;
console.log(ha.a.n);
console.log(ha.a === hb.a);
const o: Opt = new K();
console.log("tag" in o);
console.log(o.x);
//= 1
//= true
//= false
//= 1

//# alone structural types, shapes flow through switch comma labels and async
interface Named { name: string }
class Dog { name: string; constructor(n: string) { this.name = n; } }
function pick(k: number): Named {
  switch (k) {
    case 1: return new Dog("rex");
    case 2: return { name: "lit" };
    default: return { name: "anon" };
  }
}
let count = 0;
const first: Named = (count++, new Dog("seq"));
console.log(first.name + " " + count);
outer: while (count < 4) {
  count++;
  let n: Named;
  if (count % 2 === 0) { n = new Dog("even"); } else { n = { name: "odd" }; }
  if (count === 3) continue outer;
  console.log(n.name);
}
async function later(): Promise<number> { const n: Named = pick(2); return n.name.length; }
console.log(pick(1).name + " " + pick(2).name + " " + pick(3).name);
console.log(await later());
//= seq 1
//= even
//= even
//= rex lit anon
//= 3

//# level 3 structural types, spread copies static members left to right
interface Point { x: number; y: number }
interface Style { color?: string; width?: number }
class Pixel { x: number = 1; y: number = 2; on: boolean = true; }
class Log { text: string = ""; }
function first(log: Log, p: Point): Point { log.text = log.text + "a"; return p; }
function second(log: Log): Point { log.text = log.text + "b"; return { x: 7, y: 8 }; }
function show(s: Style): string {
  const { color = "none", width = 0 } = s;
  return color + "/" + width;
}
function run(): void {
  const base: Point = { x: 1, y: 2 };
  const moved = { ...base, x: 10 };
  console.log(moved.x + moved.y);
  console.log(base.x);
  const lit = { ...{ x: 3 }, ...base };
  console.log(lit.x);
  const pixel = new Pixel();
  const copy = { ...pixel, y: 20 };
  console.log(copy.x + copy.y);
  console.log(copy.on);
  const dflt: Style = { color: "red", width: 1 };
  const over: Style = { width: 5 };
  console.log(show({ ...dflt, ...over }));
  console.log(show({ ...over, ...dflt }));
  console.log(show({ ...over }));
  console.log("color" in { ...over, color: "blue" });
  const log = new Log();
  const both = { ...first(log, base), ...second(log) };
  console.log(log.text + " " + both.x);
}
run();
//= 12
//= 1
//= 1
//= 21
//= true
//= red/5
//= red/1
//= none/5
//= true
//= ab 7

//# undefined method, an optional method can be written as undefined
interface C<T> { v: T; m?(x: T, y: number): T; w?(x: T): void }
function make<T>(v: T, f: ((x: T) => T) | undefined): C<T> { return { v, m: f, w: undefined }; }
const a = make(2, x => x + 1), b = make("s", undefined), c = make("q", x => x + "!");
console.log(a.m?.(4, 0), b.m?.("z", 0), c.m?.("z", 0), a.w === undefined);
function pick(on: boolean): { m?(a: number, b: number): number | string } { return { m: on ? (a: number) => a * 2 : undefined }; }
console.log(pick(true).m?.(4, 1), pick(false).m?.(4, 1), pick(false).m === undefined);
//= 5 undefined z! true
//= 8 undefined true

//# undefined method, an optional method can be written as undefined
interface O { n: number; m?(): number }
const o: O = { n: 5, m() { return this.n; } };
console.log(o.m?.());
class K implements O { n = 1; m() { return 3; } }
class L implements O { m?: () => number; n = 1; }
const os: O[] = [new K(), new L(), { n: 2, m: undefined }, { n: 3 }, { n: 4, m: () => 6 }];
console.log(os.map(x => x.m ? x.m() : -1).join(","));
class Box { constructor(public opts: { on?(e: string): void }) {} fire(e: string) { this.opts.on?.(e); } }
new Box({ on: undefined }).fire("a"); new Box({ on: e => console.log(e) }).fire("b");
//= 5
//= 3,-1,-1,-1,6
//= b

//# A written `any` is kept, passed on, compared and tested as `unknown` is.
function pass(v: any): any { return v; }
const a: any = 1;
const b: any = pass(a);
console.log(a === b, typeof b === "number", typeof b);
//= true true number

//# level 2 Refused for accessing an object through `any` or `unknown` — Where it enters a typed place the whole type is tested, and a value that does not fit traps there.
const a: any = { x: "one" };
const p: { x: number } = a;
console.log(p.x);
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.

//# level 3 Where it enters a typed place the whole type is tested
const a: any = 1;
const n: number = a;
console.log(n + 1);
//= 2

//# a use that must know what the value is, are refused
const a: any = { x: 1 };
console.log(a.x);
//! Using a value of type `any` without narrowing it is not in Caldril at level 4. Give the value a concrete type or narrow it from unknown before use.

//# iterable parameter, an assertion enters an iterable
function f(m: Set<number> | undefined) { const it = m as Iterable<number> | undefined; return it === undefined ? 0 : [...it].length; }
console.log(f(new Set([1])), f(undefined));
for (const x of [1, 2] as Iterable<number | string>) console.log(x);
//= 1 0
//= 1
//= 2

//# structural types, a copy of a readonly collection is writable
const held: readonly number[] = [1, 2];
const copy = [...held];
copy.push(3);
const own: number[] = [4];
const view = own as readonly number[];
own.push(5);
console.log(held.join(), copy.join(), view.join());
const names: ReadonlyMap<string, number> = new Map([["a", 1]]);
const table = new Map(names);
table.set("b", 2);
const seen: ReadonlySet<string> = new Set(["x"]);
const marks = new Set(seen);
marks.add("y");
const shown = table as ReadonlyMap<string, number>;
console.log(names.size, shown.size, seen.size, marks.size);
//= 1,2 1,2,3 4,5
//= 1 2 1 2

//# level 3 on the operand evaluated once
class A { a = 1; }
class B extends A { b = 2; }
function make(): A { console.log("make"); return new B(); }
console.log((make() as B).b);
//= make
//= 2

//# level 4 an assertion cannot make a readonly array mutable
const a: readonly number[] = [1];
const b = a as number[];
b.push(2);
//! Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.

//# copy it, with `[...xs]`, `new Map(m)` or `new Set(s)`
const xs: readonly number[] = [1];
const m: ReadonlyMap<string, number> = new Map<string, number>();
const s: ReadonlySet<number> = new Set<number>();
const ys = [...xs];
const n = new Map(m);
const t = new Set(s);
ys.push(2);
n.set("a", 1);
t.add(1);
console.log(ys.length, n.size, t.size);
//= 2 1 1

//# an erased generic annotation preserves the box value
class Box<T> { constructor(public v: T) {} } const b = new Box<number>(1) as Box<any>;
console.log(b.v);
//= 1

//# as between two types that have no checked conversion
function f<T>(s: Set<T>): Set<number> { return s as Set<number>; }
//! Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.

//# level 3 exercism gap, check tag before passing the narrowed view
interface Parent { id: number }
interface A extends Parent { tag: "a" }
interface B extends Parent { tag: "b" }
function lie(p: Parent): p is A { return true; }
function use(a: A): number { return a.id; }
function narrow(p: Parent, box: {p: Parent}, items: Parent[]): number {
  return lie(items[0]) ? use(items[0]) : -1;
}
const b: B = { tag: "b", id: 0 };
console.log(narrow(b, {p: b}, [b]));
//^ trap TypeMismatch: main.ts:7:10: PredicateHolds

//# level 3 exercism gap, check tag before passing the narrowed view
interface Parent { id: number }
interface A extends Parent { tag: "a" }
interface B extends Parent { tag: "b" }
function lie(p: Parent): p is A { return true; }
function use(a: A): number { return a.id; }
function narrow(p: Parent, box: {p: Parent}, items: Parent[]): number {
  return lie(box.p) ? use(box.p) : -1;
}
const b: B = { tag: "b", id: 0 };
console.log(narrow(b, {p: b}, [b]));
//^ trap TypeMismatch: main.ts:7:10: PredicateHolds

//# level 3 The primitive carries the value.…An explicit assertion from the primitive introduces the brand.
type Metres = number & { readonly __brand: "m" };
const a = 2 as Metres;
console.log(a + 1);
//= 3

//# level 3 Fixed, required, readonly data properties distinct from the primitive's own members can serve as phantom markers.
type Id = string & { readonly __brand: "id"; readonly __table: "user" };
const id = "a" as Id;
console.log(id);
//= a

//# level 4 a primitive assertion cannot add a runtime marker
type Metres = number & { readonly __brand: "m" };
const a = 2 as Metres;
console.log(a.__brand);
//! Asserting a primitive type without a check is not in Caldril at level 4. Check the primitive with typeof first.

//# level 3 a marker may be written without readonly
type UserId = string & { __brand: "UserId" };
const id = "u1" as UserId;
const ids: UserId[] = [id];
const ages = new Map<UserId, number>([[id, 1]]);
interface User { id: UserId; boss?: UserId }
const u: User = { id };
console.log(id, id.length, id === "u1", typeof id, `${id}!`, id.toUpperCase());
console.log(ids.length, ages.get(id), u.id, u.boss === undefined);
type Brand<T, B extends string> = T & { __brand: B };
const km = 3 as Brand<number, "km">;
console.log(km * 2);
//= u1 2 true string u1! U1
//= 1 1 u1 true
//= 6

//# an optional marker lets the plain value in
type Age = number & { __age?: true };
const a: Age = 4;
function older(x: Age): Age { return x + 1; }
console.log(a + 1, older(5));
//= 5 6

//# two optional markers are two types
type A = string & { __b?: "A" };
type B = string & { __b?: "B" };
function f(b: B): void { console.log(b); }
const a: A = "x";
f(a);
//! TS2345

//# a plain value has no required marker
type U = string & { __b: "U" };
const a: U = "x";
//! TS2322

//# level 4 writing a phantom marker requires a field on the primitive
type U = string & { __b?: "U" };
const a: U = "x";
a.__b = "U";
//! = Caldril cannot yet compile a member of a String. Declare the required fields explicitly and check a discriminating property before using a narrower type.

//# level 4 destructuring a phantom marker requires a field on the primitive
type U = string & { __b?: "U" };
const { __b } = "x" as U;
console.log(__b);
//! = Caldril cannot yet compile a member of a String. Declare the required fields explicitly and check a discriminating property before using a narrower type.

//# level 4 destructuring assignment cannot read a phantom marker
type U = string & { __b?: "U" };
const u: U = "x";
let t: "U" | undefined;
({ __b: t } = u);
//! = Caldril cannot yet compile a member of a String. Declare the required fields explicitly and check a discriminating property before using a narrower type.

//# level 4 a generic read cannot materialize a phantom marker
type U = string & { __b?: "U" };
function g<T extends U>(x: T) { return x.__b; }
console.log(g("x"));
//! = Caldril cannot yet compile a member of a String. Declare the required fields explicitly and check a discriminating property before using a narrower type.

//# level 4 an optional marker cannot turn a primitive into an object
type U = string & { __b?: "U" };
const a: U = "x";
const o: { __b?: "U" } = a;
//! Using an object whose members cannot be verified against the requested type is not in Caldril at level 4. The source type is 'U' and the destination is '{ __b?: "U" | undefined; }'. Construct an object with the declared fields.

//# level 4 a string length cannot be claimed by assertion
type U = string & { length: 4 };
const a = "x" as U;
//! Asserting a primitive type without a check is not in Caldril at level 4. Check the primitive with typeof first.

//# level 4 a string method cannot be claimed by assertion
type U = string & { m(): number };
const a = "x" as U;
//! Asserting a primitive type without a check is not in Caldril at level 4. Check the primitive with typeof first.

//# level 3 type representations continued, a non null assertion on a type parameter is checked
function must<T>(x: T | undefined): NonNullable<T> { return x!; }
console.log(must<number>(1));
console.log(must<number>(undefined));
//^ trap TypeMismatch: main.ts:1:61: expected a value of type NonNullable<T>

//# level 3 Checked at run time.
const m = new Map<string, number>([["a", 1]]);
console.log(m.get("a")!);
//= 1

//# level 3 Checked at run time.
const m = new Map<string, number>();
console.log(m.get("a")!);
//^ trap TypeMismatch: main.ts:2:13: expected a value of type number

//# level 4 a non-null assertion cannot turn null into a string
const a: string = null!;
console.log(a);
//! The non-null assertion operator `!` is not in Caldril at level 4. Test for null and undefined first.

//# `x instanceof Error` where the class does not have the members of the interface
interface A { a: number; }
function f(x: A): boolean { return x instanceof Error; }
console.log(f({ a: 1 }));
//= false

//# level 3 `instanceof` an error class on an object of an interface type, which an error of the program can be
interface HasCode { readonly code: number }
class Failure extends RangeError { code = 3; }
function kind(x: HasCode | null): string {
    if (x instanceof TypeError) return "type";
    return x instanceof RangeError ? `range ${x.code} ${x.message}` : `plain ${x?.code}`;
}
function check(x: HasCode): number { if (x instanceof Error) throw x; return x.code; }
console.log(kind(new Failure("boom")), kind({ code: 1 }), kind(null), check({ code: 5 }));
try { check(new Failure("boom")); } catch (e) { console.log(e instanceof Failure, (e as Error).message); }
//= range 3 boom plain 1 plain undefined 5
//= true boom

//# `x instanceof Error` in generic code, with members of the interface and of the error
interface HasCode { readonly code: number }
class Failure extends Error { code = 3; }
function text<T extends HasCode>(x: T): string { return x instanceof Error ? x.name + x.message + x.code : `${x.code}`; }
console.log(text(new Failure("b")), text({ code: 1 }));
//= Errorb3 1

//# a failed instanceof check selects the structural fallback
interface HasCode { readonly code: number }
function text(x: HasCode): string { return x instanceof Error ? x.toString() : "none"; }
console.log(text({ code: 2 }));
//= none

//# an array is not an Error instance
const xs = [1];
console.log(xs instanceof Error);
//= false

//# level 2 Refused for exposing a class accessor as a data property — readonly member view, accessor is evaluated once per read
interface Current { readonly value: number | string; }
class Counter implements Current {
    private next = 0;
    get value(): number { this.next++; return this.next; }
}
function show(current: Current): void {
    const { value } = current;
    console.log(value, current.value);
}
show(new Counter());
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'Counter' and the destination is 'Current' at 'value'. Declare the accessor in the exposed type.

//# readonly member view, optional reads and destructuring use the view slot
interface Maybe { readonly tag: string; readonly count?: number | string; }
class Omitted implements Maybe { declare readonly count?: number | string; tag = "omitted"; }
interface Narrow { tag: string; count?: number; }
function show(m: Maybe): void {
    const { count = "default" } = m;
    console.log(m.tag, "count" in m, count);
}
const present: Narrow = { tag: "present", count: 4 };
const absent: Narrow = { tag: "absent" };
show(new Omitted());
show(present);
show(absent);
//= omitted false default
//= present true 4
//= absent false default

//# An instance of a class of this…project
class C { n = 1; }
const v: C = new C();
console.log(v instanceof C);
//= true

//# an array
class C { n = 1; }
const v = [1];
console.log(v instanceof C);
//= false

//# 'constructor' cannot be used as a parameter property name
class C{constructor(public constructor:string){}}
//! TS2398

//# 'extends' clause already seen
interface A{} interface B{} interface C extends A extends B{}
//! TS1172

//# 'let' is not allowed to be used as a name in 'let' or 'const' declarations
const let=1;
//! TS1214
//! TS2480

//# 'number' index type 'string' is not assignable to 'string' index type 'number'
interface I{[k:string]:number;[k:number]:string}
//! TS2413

//# 'private' modifier cannot be used with 'abstract' modifier
abstract class C{private abstract m():void;}
//! TS1243

//# 'protected' modifier cannot appear on a module or namespace element
protected namespace M{}
//! TS1044

//# 'protected' modifier must precede 'static' modifier
class C{static protected m(){}}
//! TS1029

//# 'public' modifier cannot appear on a type member
interface I{public x:number}
//! TS1070

//# 'public' modifier cannot appear on an index signature
interface I{public [k:string]:number}
//! TS1071

//# 'super' can only be referenced in a derived class
class C{m(){return super.x;}}
//! TS2335

//# 'type' declarations can only be declared inside a block
if(true) type X=number;
//! TS1156

//# A 'this' type is available only in a non-static member of a class or interface
class C{constructor(x:this){}}
//! TS2526

//# A computed property name in an interface must refer to an expression whose type is a literal type or a 'unique symbol' type
interface I{['a'+'b']():void}
//! TS1169

//# A destructuring declaration must have an initializer
let {};
//! TS1182

//# A get accessor must be at least as accessible as the setter
class C{private get x(){return 1;} public set x(v:number){}}
//! TS2808
//! TS2808

//# A label is not allowed here
label: export const x=1;
//! TS1184
//! TS1344
//! TS7028

//# A parameter initializer is only allowed in a function or constructor implementation
interface I{m(x:number=1):void}
//! TS2371

//# A parameter property cannot be declared using a rest parameter
class C{constructor(public ...x:string[]){}}
//! TS1317

//# A rest parameter cannot have an initializer
class C{m(...x:number[]=[]){}}
//! TS1048

//# A rest parameter must be of an array type
interface I{m(...x:number):void}
//! TS2370

//# all declarations of 'I' must have identical type parameters
interface I<T>{} interface I<U>{}
//! TS2428
//! TS2428

//# all declarations of 'U' must have identical constraints
type X<T>=T extends {a:infer U extends string,b:infer U extends number}?U:never;
//! TS2838
//! TS2838

//# an accessor cannot have type parameters
class C{get x<T>(){return 1;}}
//! TS1094

//# an index signature must have exactly one parameter
interface I{[]:number}
//! TS1096

//# an index signature parameter type cannot be a literal type or generic type
type I<T extends string>={[k:T]:string};
//! TS1337

//# an index signature parameter type must be 'string', 'number', 'symbol', or a template literal type
interface I{[k:boolean]:number}
//! TS1268

//# an interface can only extend an identifier/qualified-name with optional type arguments
class A{} interface I extends (typeof A){}
//! TS2499

//# an interface property cannot have an initializer
interface I{x:number=1}
//! TS1246

//# cannot find parameter 'y'
function f(x:string):y is string{return true;}
//! TS1225

//# class constructor may not be a generator
class C{*constructor(){}}
//! TS1368

//# class constructor may not be an accessor
class C{get constructor(){return 0;}}
//! TS1341

//# class name cannot be 'number'
class number{}
//! TS2414

//# class static side 'typeof B' incorrectly extends base class static side 'typeof A'
class A{static m(){return 1;}} class B extends A{static override m(){return 'x';}}
//! TS2417

//# duplicate identifier 'T'
interface I<T,T>{}
//! TS2300

//# duplicate index signature for type 'string'
interface I{[x:string]:number;[y:string]:number}
//! TS2374
//! TS2374

//# enum name cannot be 'number'
enum number{}
//! TS2431

//# generic type 'I<T>' requires 1 type argument(s)
interface I<T>{} interface J extends I{}
//! TS2314

//# individual declarations in merged declaration 'I' must be all exported or all local
export interface I{} interface I{}
//! TS2395
//! TS2395

//# interface 'B' incorrectly extends interface 'A'
interface A{x:number} interface B extends A{x:string}
//! TS2430

//# interface 'C' cannot simultaneously extend types 'A' and 'B'
interface A{x:string} interface B{x:number} interface C extends A,B{}
//! TS2320

//# interface declaration cannot have 'implements' clause
interface A{} interface B implements A{}
//! TS1176

//# interface name cannot be 'number'
interface number{}
//! TS2427

//# method 'm' cannot have an implementation because it is marked abstract
abstract class C{abstract m(){}}
//! TS1245

//# overload signatures must all be public, private or protected
class C{public constructor(x:number);protected constructor(x:number){}}
//! TS2385

//# parameter cannot have question mark and initializer
class C{m(x?=0){}}
//! TS1015

//# property 'message' does not exist on type 'unknown'
try{}catch({message}){}
//! TS2339

//# property 'x' cannot have an initializer because it is marked abstract
abstract class C{abstract x=1;}
//! TS1267

//# property 'x' is missing in type 'C' but required in type 'A'
interface A{x:number} interface B extends A{ } class C{} class D<T extends A>{} class E extends D<C>{}
//! TS2741

//# property 'x' of type 'string' is not assignable to 'string' index type 'number'
interface I{[k:string]:number;x:string}
//! TS2411

//# the profile's assignability relation refuses what only TypeScript accepts
class Animal { name: string = "animal"; }
class Dog extends Animal { bark(): string { return "woof"; } }
const dogs: Dog[] = [new Dog()];
const animals: Animal[] = [new Animal()];
function add<T extends Animal[]>(xs: T): void { xs.push(new Animal()); }
add(dogs);
//! profile-assignability

//# the profile's assignability relation refuses what only TypeScript accepts
function mutate(q: (number | string)[]) { q.push("bad"); }
function change(x: number | string, i: number, q: (number | string)[]) { q.push("bad"); }
function visit<T extends (number | string)[]>(p: T) { const box = { p }; }
const xs: number[] = [1, 2];
visit(xs);
//! profile-assignability

//# the profile's assignability relation refuses what only TypeScript accepts
function mutate(q: (number | string)[]) { q.push("bad"); }
function change(x: number | string, i: number, q: (number | string)[]) { q.push("bad"); }
function visit<T extends (number | string)[]>(p: T) { p.reduce((n: number, x, i, q) => { q.push('bad'); return n; }, 0); }
const xs: number[] = [1, 2];
visit(xs);
//! profile-assignability

//# type 'K' cannot be used to index type 'T'
type Bad<T, K> = T[K];
//! TS2536

//# type alias name cannot be 'undefined'
type undefined=string;
//! TS2457

//# type annotation cannot appear on a constructor declaration
class C{constructor():number{}}
//! TS1093

//# type parameters cannot appear on a constructor declaration
class C{constructor<T>(){}}
//! TS1092

//# class sweep, a read narrowed to absence sees a later write
let last: number | undefined;
[3, 7].forEach(v => { last = v; });
console.log(last);
let none: number | undefined;
console.log(none ?? 0);
//= 7
//= 0

//# class sweep, a read narrowed to absence sees a later write
class X { get f(): number | undefined { return 2; } set f(v: number | undefined) { } set(): void { this.f = 2; } }
function take(v: number | null | undefined): void { console.log(v == null ? "absent" : v + 1); }
function text(v: string | null | undefined): void { console.log(v == null ? "absent" : v); }
const x = new X();
x.f = undefined;
x.set();
const o = { p: x.f }; console.log(o.p);
//= 2

//# level 3 exercism gap, guard and instance of read only their own branch
interface Base { n: number }
interface Child extends Base { label: string }
class C { n = 1; label = "class"; }
function child(v: Base): v is Child { return v.n > 0; }
function read(v: Base): string {
  if (child(v)) return v.label;
  else return String(v.n);
}
function byClass(v: Base): string { return v instanceof C ? v.label : String(v.n); }
const item: Child = { n: 1, label: "literal" };
console.log(read(item), read({n: 0}), read(new C()), byClass(new C()), byClass(item));
//= literal 0 class class 1

//# level 3 a use that relies on a predicate…checks the current value against the narrowed type
function isNumber(v: unknown): v is number { return true; }
function f(v: unknown): void {
  if (isNumber(v)) { console.log("before"); console.log(v + 1); }
}
f("a");
//^ trap TypeMismatch: main.ts:3:7: PredicateHolds

//# level 3 A read at the declared type…needs no check.
function isSide(v: string): v is "left" | "right" { return true; }
function f(v: string): void { if (isSide(v)) { } console.log(v); }
f("up");
//= up

//# after the program's own still-valid test, needs no check
function f(v: unknown): void { if (typeof v === "number") console.log(v + 1); }
f(1);
//= 2

//# level 3 stale read, a read after a write elsewhere gives the value held
let v: { l: { n: number }[]; d: Record<string, number>; f(): void } | null = { l: [{ n: 1 }], d: { a: 2 }, f: () => { console.log("ran"); } }; const kill = (): void => { v = null; }; if (v) { console.log(v?.l[0].n); v?.f(); kill(); v?.f(); console.log(v?.l[0].n, v?.d["a"], v?.l.length); }
//= 1
//= ran
//= undefined undefined undefined

//# alone A value is stored as JsonValue only when its type is JsonValue or one of its members
function emit(v: JsonValue): void { console.log(JSON.stringify(v)); }
const ks: string[] = ["k1"];
const ns: number[] = [1];
emit({ a: { b: [1, 2], c: ks }, d: ns });
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is 'string[]' and the destination is 'JsonValue | undefined'. Expose a readonly view or copy the fields.
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is 'number[]' and the destination is 'JsonValue | undefined'. Expose a readonly view or copy the fields.

//# alone A value is stored as JsonValue only when its type is JsonValue or one of its members
function emit(v: JsonValue): void { console.log(JSON.stringify(v)); }
const xs = [1]; const ks: string[] = ["a"]; emit({ rows: xs.map(n => { return ({ ks }); }) });
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is '{ ks: string[]; }[]' and the destination is 'JsonValue | undefined' at '[]'. Expose a readonly view or copy the fields.

//# alone A value is stored as JsonValue only when its type is JsonValue or one of its members
function emit(v: JsonValue): void { console.log(JSON.stringify(v)); }
const xs = [1]; const ks: string[] = ["a"]; let value: JsonValue = null; value = { rows: [{ tags: ks }] };
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is 'string[]' and the destination is 'JsonValue | undefined'. Expose a readonly view or copy the fields.

//# A value is stored as JsonValue only when its type is JsonValue or one of its members
import { emit } from "Results/result.ts";
const rec: Record<string, number> = { x: 1, y: 2 };
emit({ rec, original: rec["x"] ?? null });
//@ Results/result.ts
export class Rule { constructor(public key: string) {} }
export class NamedRule extends Rule { toString(): string { return this.key; } }
export function emit(value: JsonValue): void { console.log(JSON.stringify(value)); }
export function emitUnion(value: JsonValue | Rule): void {}
export function keys(): string[] { return ["b", "a"]; }
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is 'Record<string, number>' and the destination is 'JsonValue | undefined'. Expose a readonly view or copy the fields.

//# alone A value is stored as JsonValue only when its type is JsonValue or one of its members
function emit(value: JsonValue): void { console.log(JSON.stringify(value)); }
const keys: string[] = ["a"]; emit({ keys: keys });
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is 'string[]' and the destination is '(() => ArrayIterator<number>) | JsonValue | undefined'. Expose a readonly view or copy the fields.

//# alone A value is stored as JsonValue only when its type is JsonValue or one of its members
function emit(value: JsonValue): void { console.log(JSON.stringify(value)); }
const rows = [{ id: "a", n: 1 }]; emit({ rows });
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is '{ id: string; n: number; }[]' and the destination is 'JsonValue | undefined'. Expose a readonly view or copy the fields.

//# A value is stored as JsonValue only when its type is JsonValue or one of its members
import { emit, keys } from "Results/result.ts";
const ks = keys();
const local: typeof ks.slice = () => ks;
emit({ result: ks.fill('c') });
//@ Results/result.ts
export class Rule { constructor(public key: string) {} }
export class NamedRule extends Rule { toString(): string { return this.key; } }
export function emit(value: JsonValue): void { console.log(JSON.stringify(value)); }
export function emitUnion(value: JsonValue | Rule): void {}
export function keys(): string[] { return ["b", "a"]; }
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is 'string[]' and the destination is 'JsonValue | undefined'. Expose a readonly view or copy the fields.

//# A value is stored as JsonValue only when its type is JsonValue or one of its members
import { emit, keys } from "Results/result.ts";
const ks = keys();
const local: typeof ks.slice = () => ks;
emit({ result: ks.copyWithin(0, 1) });
//@ Results/result.ts
export class Rule { constructor(public key: string) {} }
export class NamedRule extends Rule { toString(): string { return this.key; } }
export function emit(value: JsonValue): void { console.log(JSON.stringify(value)); }
export function emitUnion(value: JsonValue | Rule): void {}
export function keys(): string[] { return ["b", "a"]; }
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is 'string[]' and the destination is 'JsonValue | undefined'. Expose a readonly view or copy the fields.

//# A value is stored as JsonValue only when its type is JsonValue or one of its members
import { emit, emitUnion } from "Results/result.ts";
const rec: Record<string, number> = { x: 1 };
const rows: JsonValue[] = [];
emit(rows);
emit({ rec });
//@ Results/result.ts
export class Rule { constructor(public key: string) {} }
export class NamedRule extends Rule { toString(): string { return this.key; } }
export function emit(value: JsonValue): void { console.log(JSON.stringify(value)); }
export function emitUnion(value: JsonValue | Rule): void {}
export function keys(): string[] { return ["b", "a"]; }
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is 'Record<string, number>' and the destination is 'JsonValue | undefined'. Expose a readonly view or copy the fields.

//# A value is stored as JsonValue only when its type is JsonValue or one of its members
import { emit, emitUnion } from "Results/result.ts";
const rec: Record<string, number> = { x: 1 };
const rows: JsonValue[] = [];
emit(rows);
rows.push(rec);
//@ Results/result.ts
export class Rule { constructor(public key: string) {} }
export class NamedRule extends Rule { toString(): string { return this.key; } }
export function emit(value: JsonValue): void { console.log(JSON.stringify(value)); }
export function emitUnion(value: JsonValue | Rule): void {}
export function keys(): string[] { return ["b", "a"]; }
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is 'Record<string, number>' and the destination is 'JsonValue'. Expose a readonly view or copy the fields.

//# alone the profile's assignability relation refuses what only TypeScript accepts
type Scalar = string | number;
type Item = { id: string; nested: { tags: Scalar[] } };
const xs: string[] = ["x"];
const tags: string[] = ["a"];
const values: Item[] = xs.map(id => ({ id, nested: { tags: tags } }));
console.log(values[0].nested.tags[0]);
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is '{ id: string; nested: { tags: string[]; }; }[]' and the destination is 'Item[]' at '[].nested'. Expose a readonly view or copy the fields.
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.

//# writable array covariance (Dog[] used as Animal[]) is refused for writable arrays and writable tuples
const a = []; a.push(2); a.push(3); const b = 1 > 0 ? a : a; a.push('x');
//! Sharing the evolving array 'a' across incompatible element types is not in Caldril at level 4. Give the variable an explicit array type that includes every element.

//# an evolving array may change after a discarded generic return
const a = []; a.push(2); a.push(3); function g<T>(x: T): T { return x; } g(a); a.push('x');
console.log(a.join());
//= 2,3,x

//# a Set takes what an array without a written type holds before it is given another type of item
const a = []; a.push(2); a.push(3); const s = new Set(a); a.push('x');
console.log(s.size, s.has(3), a.length, [...s].map(n => n + 1).join());
//= 2 true 3 3,4

//# writable array covariance (Dog[] used as Animal[]) is refused for writable arrays and writable tuples
//@ Lib/store.ts
export function early() { const all = []; all.push(1); const first = all; all.push("two"); return first; }
//! Sharing the evolving array 'all' across incompatible element types is not in Caldril at level 4. Give the variable an explicit array type that includes every element.

//# level 3 A resolved tuple can be read through a wider view.
class Shape { }
class One extends Shape { }
async function id<T>(value: T): Promise<T> { return value; }
const task = Promise.all([id(new One()), id(new Shape())]);
const shapes: (Shape | string)[] = await task;
console.log(shapes.length, shapes[0] instanceof One);
//= 2 true

//# level 3 json store diagnostics, a shaped map destination also reaches nested fresh arrays
type Scalar = string | number;
type Item = { id: string; nested: { tags: Scalar[] } };
const xs: string[] = ["x"];
const tags: string[] = ["a"];
const values: Item[] = xs.map(id => ({ id, nested: { tags: [...tags] } }));
console.log(values[0].nested.tags[0]);
//= a

//# level 3 json store diagnostics, each map return builds nested literals and fresh calls at the json destination
function emit(v: JsonValue): void { console.log(JSON.stringify(v)); }
const xs: number[] = [1, 2];
const ks: string[] = ["a", "b"];
emit({ rows: xs.map((n) => ((({ parts: [{ tags: ((ks.slice())) }, { tags: ks.map(k => k + n) }] })))) });
emit({ rows: xs.map(function (n) {
    if (n === 1) return ({ data: { keep: ks.filter(k => k === "a"), rows: [[n, n + 1]] } });
    return (({ data: { keep: ([...ks]), rows: [[n]] } }));
}) });
//= {"rows":[{"parts":[{"tags":["a","b"]},{"tags":["a1","b1"]}]},{"parts":[{"tags":["a","b"]},{"tags":["a2","b2"]}]}]}
//= {"rows":[{"data":{"keep":["a"],"rows":[[1,2]]}},{"data":{"keep":["a","b"],"rows":[[2]]}}]}

//# level 3 json store diagnostics, unannotated map builds nested spread at the json destination
class Card { constructor(readonly key: string) {} }
function emit(v: JsonValue): void { console.log(JSON.stringify(v)); }
const xs: Card[] = [new Card("a"), new Card("b")];
const ks: string[] = ["k1", "k2"];
emit({ rows: xs.map((c, i) => ({ id: c.key, n: i, tags: [...ks] })) });
//= {"rows":[{"id":"a","n":0,"tags":["k1","k2"]},{"id":"b","n":1,"tags":["k1","k2"]}]}

//# readonly member view, nested object views keep identity and convert each read
interface Leaf { readonly value: number | string; }
interface Branch { readonly leaf: Leaf | null; }
interface Tree { readonly branch: Branch; }
const original = { branch: { leaf: { value: 8 } } };
function show(t: Tree): void {
    console.log(t.branch === original.branch, t.branch.leaf === original.branch.leaf);
    console.log(t.branch.leaf?.value ?? "missing");
}
show(original);
original.branch.leaf.value = 9;
show(original);
//= true true
//= 8
//= true true
//= 9

//# readonly member view, provider builds the slots for imported and equivalent local views
import { Box, Narrow } from "Views/provider.ts";
import type { Wide } from "Views/provider.ts";
interface Local { readonly value: { readonly count: number | string } | null; }
function show(wide: Wide, local: Local, expected: Narrow): void {
    console.log(wide.value?.count ?? 0, local.value?.count ?? 0, wide.value === expected);
}
const payload = new Narrow(6);
const box = new Box(payload);
show(box, box, payload);
//@ Views/provider.ts
export interface Value { readonly count: number | string; }
export interface Wide { readonly value: Value | null; }
export class Narrow { count: number; constructor(count: number) { this.count = count; } }
export class Box implements Wide { readonly value: Narrow; constructor(value: Narrow) { this.value = value; } }
//= 6 6 true

//# level 3 readonly member view, spread and json projection use the view slot
interface Row { readonly key: string; readonly count: number | string; }
const narrow = { key: "row", count: 2 };
const row: Row = narrow;
const copy = { ...row };
console.log(copy.key, copy.count);
console.log(JSON.stringify({ key: row.key, count: row.count }));
//= row 2
//= {"key":"row","count":2}

//# result data, fresh arrays allocate at their json destination
function emit(value: JsonValue): void { console.log(JSON.stringify(value)); }
const xs: string[] = ["a", "b"];
emit({ keys: xs.map(x => x + "!") });
emit({ kept: xs.filter(x => x !== "a") });
emit({ copy: xs.slice() });
const v: JsonValue[] = xs.map(x => x.length);
emit(v);
const nums = [1, 2, 3];
emit({ kept: nums.filter(n => n > 1), copy: nums.slice(-2, -1) });
emit({ spread: [...nums] });
emit([{ nested: nums.map(n => n * 2) }]);
const rows = [{ id: "a", n: 1 }];
emit({ rows: rows.map(r => ({ id: r.id, n: r.n })) });
//= {"keys":["a!","b!"]}
//= {"kept":["b"]}
//= {"copy":["a","b"]}
//= [1,1]
//= {"kept":[2,3],"copy":[2]}
//= {"spread":[1,2,3]}
//= [{"nested":[2,4,6]}]
//= {"rows":[{"id":"a","n":1}]}

//# result data, fresh class arrays keep their elements
class Animal { constructor(public name: string) {} }
class Dog extends Animal {}
function names(a: Animal[]): string { return a.map(x => x.name).join(","); }
const rex = new Dog("rex");
const dogs: Dog[] = [rex];
console.log(names(dogs.filter(d => d.name !== "")));
const kept: Animal[] = dogs.filter(d => d.name !== "");
const copied: Animal[] = dogs.slice();
console.log(kept[0] === rex, copied[0] === rex);
//= rex
//= true true

//# A tuple viewed through a base type retains its element.
class Animal { name = "a"; }
class Dog extends Animal { age = 1; }
const dogs: [Dog] = [new Dog()];
const animals: [Animal] = dogs;
console.log(animals[0] === dogs[0]);
//= true

//# level 3 A readonly array can widen primitive literals to their common primitive type in the same slots.
const sides: ("a" | "b")[] = ["a"];
const all: readonly string[] = sides;
console.log(all[0]);
//= a

//# level 3 An array of object shapes can also be read through a readonly array type that makes fields readonly.
const ps: { x: number }[] = [{ x: 1 }];
const view: readonly { readonly x: number }[] = ps;
console.log(view[0].x);
//= 1

//# structural use of a class type (a lookalike object or unrelated class where a class type is expected)
class A { x = 1; } const o: A = { x: 1 } satisfies { x: number };
//! Using a plain object as a class instance is not in Caldril at level 4. The source type is '{ x: number; }' and the destination is 'A'. Construct an instance with new.

//# structural use of a class type (a lookalike object or unrelated class where a class type is expected)
class A { x = 1; } const o = { a: { x: 1 } } satisfies { a: A };
//! Using a plain object as a class instance is not in Caldril at level 4. The source type is '{ x: number; }' and the destination is 'A'. Construct an instance with new.

//# level 4 an object literal with a getter cannot stand in for a class
class Cell { n = 0; } const c: Cell = { get n() { return 1; } }; console.log(c.n);
//! Declaring getters or setters in object literals is not in Caldril at level 4. Use a class getter or an explicit method.
//! Using a plain object as a class instance is not in Caldril at level 4. The source type is '{ readonly n: number; }' and the destination is 'Cell'. Construct an instance with new.

//# level 4 a function parameter requiring a class rejects an unrelated instance
class A { x: number = 1; } class B { x: number = 2; } function f(a: A): number { return a.x; } f(new B());
//! Using an object whose members cannot be verified against the requested type is not in Caldril at level 4. The source type is 'B' and the destination is 'A'. Construct an object with the declared fields.

//# level 4 a class array rejects a write of an unrelated instance
class A { x: number = 1; } class B { x: number = 2; }
const xs: A[] = [new A()]; xs[0] = new B();
//! Using an object whose members cannot be verified against the requested type is not in Caldril at level 4. The source type is 'B' and the destination is 'A'. Construct an object with the declared fields.

//# level 4 a function result requiring a class rejects an unrelated instance
class A { x: number = 1; } class B { x: number = 2; }
const k: (n: number) => A = (n) => { return new B(); };
//! Using an object whose members cannot be verified against the requested type is not in Caldril at level 4. The source type is 'B' and the destination is 'A'. Construct an object with the declared fields.

//# a closure stored as another function type tells which classes its result is of
interface Logger { write(): string }
class FileLogger implements Logger { write(): string { return "file"; } }
const instance = new FileLogger();
const factory = (): FileLogger => instance;
const viewed: () => Logger = factory;
console.log(viewed === factory, viewed() === instance, viewed().write());
//= true true file

//# Interfaces and type literals stay structural.
interface I { n: number }
class D { n = 1; }
const i: I = new D();
const t: { n: number } = new D();
console.log(i.n, t.n);
//= 1 1

//# A class may implement an interface or a type alias that resolves to a fixed structural object shape, and nothing else
type N = number; class A implements N {}
//! TS2422

//# the profile's assignability relation refuses what only TypeScript accepts
function append<T extends (number | string)[]>(xs: T): void { xs.push("bad"); }
const xs: number[] = [1];
append(xs);
//! profile-assignability

//# A class may implement an interface
interface I { n: number }
class C implements I { n = 1; }
console.log(new C().n);
//= 1

//# a type alias that resolves to a fixed structural object shape
type T = { n: number };
class C implements T { n = 1; }
console.log(new C().n);
//= 1

//# a class can implement the public members of another class
class A { n = 1; }
class C implements A { n = 1; }
const c = new C(); console.log(c.n, c instanceof A);
//= 1 false

//# a class can implement a type alias for public class members
class A { n = 1; }
type T = A;
class C implements T { n = 1; }
const c = new C(); console.log(c.n, c instanceof A);
//= 1 false

//# readonly member view, primitive into union through readonly and writable fields
interface Filter { readonly kind: string | readonly string[]; }
class ByName implements Filter { readonly kind: string = "a"; }
class ByTags implements Filter { kind: string = "b"; }
function show(f: Filter): string { return typeof f.kind === "string" ? f.kind : f.kind.join(","); }
console.log(show(new ByName()));
const tags = new ByTags();
console.log(show(tags));
tags.kind = "c";
console.log(show(tags));
//= a
//= b
//= c

//# Refused (R4): no member is added to a class at run time.
class C { a = 1; }
const v: { a: number; b?: number } = new C();
//! Assuming an undeclared optional member has the requested type is not in Caldril at level 4. The source type is 'C' and the destination is '{ a: number; b?: number | undefined; }'. Declare the optional member in the source type.

//# Declare the member in the class
class C { a = 1; b?: number; }
const v: { a: number; b?: number } = new C();
v.b = 2;
console.log(v.b);
//= 2

//# level 2 A new object of a class surely lacks a readonly optional member the class does not declare
class C { a = 1; }
const v: { a: number; readonly b?: number } = new C();
console.log(v.b ?? 0, "b" in v);
//= 0 false

//# level 2 Refused: an object that comes from elsewhere can be of a derived class that has the member
class C { a = 1; }
function f(c: C): { a: number; readonly b?: number } { return c; }
//! Assuming an undeclared optional member has the requested type is not in Caldril at level 2. The source type is 'C' and the destination is '{ a: number; readonly b?: number | undefined; }'. Declare the optional member in the source type.

//# A readonly member is never viewed as a writable one (R3)
type Outer<T> = { readonly payload: T };
type Source = { readonly kind: "a"; readonly value: string };
type Target = { kind: "a"; value: string } | { kind: "b" };
function expose(source: Outer<Source>): Outer<Target> { return source; }
//! Treating a readonly member as writable is not in Caldril at level 4. The source type is 'Outer<Source>' and the destination is 'Outer<Target>' at 'payload.kind'. Make a writable copy first.

//# A readonly member is never viewed as a writable one (R3)
interface R { readonly amount: number } interface W { amount: number } const r: R = { amount: 2 }; const get: () => W = () => r;
//! Treating a readonly member as writable is not in Caldril at level 4. The source type is 'R' and the destination is 'W' at 'amount'. Make a writable copy first.

//# A readonly member is never viewed as a writable one (R3)
interface R { readonly amount: number } interface W { amount: number } const r: R = { amount: 2 }; function get(ok: boolean): W | undefined { return ok ? r : undefined; }
//! Treating a readonly member as writable is not in Caldril at level 4. The source type is 'R' and the destination is 'W' at 'amount'. Make a writable copy first.

//# level 4 a generic readonly field cannot become writable through an interface
interface I { n: number } class C<T> { constructor(readonly n: T) {} } const x: I = new C(3);
x.n = 4; console.log(x.n);
//! Treating a readonly member as writable is not in Caldril at level 4. The source type is 'C<number>' and the destination is 'I' at 'n'. Make a writable copy first.

//# level 4 an assertion cannot grant write access to a readonly class field
interface W { n: number } class C { constructor(readonly n: number) {} } const w = new C(1) as W;
w.n = 4; console.log(w.n);
//! Treating a readonly member as writable is not in Caldril at level 4. The source type is 'C' and the destination is 'W' at 'n'. Make a writable copy first.

//# A readonly member is never viewed as a writable one (R3)
interface W { n: number } class C { constructor(readonly n: number) {} } function f<T extends C>(c: T): W { return c as W; }
//! Treating a readonly member as writable is not in Caldril at level 4. The source type is 'T' and the destination is 'W' at 'n'. Make a writable copy first.

//# a union accepts an instance with a shared numeric field
type U = { kind: "a"; n: number } | { kind: "b"; n: number }; class K { constructor(public kind: "a" | "b", public n: number) {} } function f(u: U): number { return u.n; } console.log(f(new K("a", 1)));
//= 1

//# a union can observe the tag of a class instance
type U = { kind: 'a'; n: number } | { kind: 'b'; n: number }; class C { kind: 'a' | 'b' = 'a'; n = 2; } const x: U = new C();
console.log(x.kind, x.n);
//= a 2

//# an object with a readonly property of type `"a" | "b"` enters as the member that its value selects
type U = { readonly kind: "a"; readonly n: number } | { readonly kind: "b"; readonly n: number; readonly m?: string };
class C { constructor(readonly kind: "a" | "b", readonly n: number, readonly m?: string) {} }
function f(u: U): string { return u.kind === "a" ? `a${u.n}` : `b${u.n}${u.m ?? "-"}`; }
const c = new C("a", 1), u: U = c;
const all: U[] = [c, new C("b", 2)];
console.log(f(c), f(new C("b", 3, "z")), u === c, all.map(f).join());
//= a1 b3z true a1,b2-

//# a new object of a class, with members that only one of the object types has
type Shape = { readonly kind: "square"; readonly size: number } | { readonly kind: "circle"; readonly r: number };
class Both { constructor(readonly kind: "square" | "circle", readonly size: number, readonly r: number) {} }
function area(s: Shape): number { switch (s.kind) { case "square": return s.size * s.size; case "circle": return s.r * 3; } }
console.log(area(new Both("square", 3, 4)), area(new Both("circle", 3, 4)));
//= 9 12

//# such an object of an interface type, whose kind can change through another reference
type Shape = { readonly kind: "square"; readonly size: number } | { readonly kind: "circle"; readonly r: number };
interface Both { readonly kind: "square" | "circle"; readonly size: number; readonly r: number }
function area(s: Shape): number { switch (s.kind) { case "square": return s.size * s.size; case "circle": return s.r * 3; } }
function measure(b: Both): number { return area(b); }
console.log(measure({ kind: "square", size: 3, r: 4 }), measure({ kind: "circle", size: 3, r: 4 }));
//! Keeping a narrowed object type while another reference can change it is not in Caldril at level 4. The source type is 'Both' and the destination is 'Shape' at 'kind'. Use a readonly view with stable member types.

//# such an object with a boolean or a number as the property, in a union with other members
type Result = { readonly ok: true; readonly v: number } | { readonly ok: false; readonly v: number } | null;
type Step = { readonly k: 1; go(): string } | { readonly k: 2; go(): string; readonly z: number } | { readonly k: 3 } | string;
class R { constructor(readonly ok: boolean, readonly v: number) {} }
class S { readonly z = 9; constructor(readonly k: 1 | 2 | 3) {} go(): string { return `go${this.k}`; } }
function show(r: Result): string { return r === null ? "none" : r.ok ? `ok${r.v}` : `no${r.v}`; }
function step(s: Step): string { return typeof s === "string" ? s : s.k === 3 ? "end" : s.k === 2 ? s.go() + s.z : s.go(); }
console.log(show(new R(true, 4)), show(new R(false, 5)), show(null), step(new S(1)), step(new S(2)), step(new S(3)), step("s"));
//= ok4 no5 none go1 go29 end s

//# such an object behind a readonly member, and one whose other members stay writable
type U = { readonly kind: "a"; n: number } | { readonly kind: "b"; n: number };
class C { readonly kind: "a" | "b" = "b"; n = 2; }
class Holder { c = new C(); }
function f(w: { readonly c: U }): string { const u = w.c; if (u.kind === "b") u.n++; return u.kind + u.n; }
const holder = new Holder();
console.log(f(holder), holder.c.n);
//= b3 3

//# level 3 Rest copies both fields of the original instance.
type U = { readonly kind: "a"; readonly n: number } | { readonly kind: "b"; readonly m: number };
class Both { constructor(readonly kind: "a" | "b", readonly n: number, readonly m: number) {} }
function f(u: U): string { const { kind, ...rest } = u; return kind + ("m" in rest ? rest.m : rest.n); }
console.log(f(new Both("a", 1, 2)), f(new Both("b", 1, 2)));
//= a2 b2

//# a test for Error on the elements of an array, held by a `let` without a type
interface HasCode { readonly code: number }
class Failure extends Error { code = 3; }
function last(xs: readonly HasCode[]): string {
    let out;
    for (const x of xs) out = x instanceof Error ? x.message : `${x.code}`;
    return out ?? "none";
}
console.log(last([{ code: 1 }]), last([{ code: 1 }, new Failure("m")]), last([]));
//= 1 m none

//# level 4 an unnarrowed discriminant cannot be overwritten with a single alternative
type U = { kind: "a"; n: number } | { kind: "b"; n: number };
class C { readonly kind: "a" | "b" = "a"; n = 2; }
const u: U = new C();
u.kind = 'a'; console.log(u.kind);
//! Writing member 'kind' through the unnarrowed union 'U' is not in Caldril at level 4. Narrow the receiver first or write a value that fits every member.

//# of the types that take an object, the one that names no member it lacks
type Shape = { readonly kind: "round"; readonly size: number } | { readonly kind: "round"; readonly size: number; readonly color?: string } | { readonly kind: "square"; readonly size: number };
function text(s: Shape): string { return s.kind === "square" ? "square" : "color" in s ? "color" + s.color : "plain" + s.size; }
class C { readonly kind = "round"; readonly size = 3; }
class D { readonly kind = "round"; readonly size = 3; readonly color = "red"; }
console.log(text({ kind: "round", size: 1 }), text({ kind: "round", size: 1, color: "red" }), text(new C()), text(new D()));
//= plain1 colorred plain3 colorred

//# and not a stored object whose kind can change through another reference
type Shape = { readonly kind: "round"; readonly size: number } | { readonly kind: "round"; readonly size: number; readonly color?: string } | { readonly kind: "square"; readonly size: number };
const stored: { readonly kind: "round" | "square"; readonly size: number } = { kind: "round", size: 4 };
const s: Shape = stored;
console.log(s === stored, s);
//! Keeping a narrowed object type while another reference can change it is not in Caldril at level 4. The source type is '{ readonly kind: "round" | "square"; readonly size: number; }' and the destination is 'Shape' at 'kind'. Use a readonly view with stable member types.

//# a readonly union can observe an overlapping literal tag
type U = { readonly kind: "a"; readonly n: number } | { readonly kind: "a"; readonly m: number } | { readonly kind: "b"; readonly n: number };
class C { readonly kind: "a" | "b" = "a"; readonly n = 2; readonly m = 3; }
const u: U = new C();
console.log(u.kind);
//= a

//# console.log writes the member that the property's value selects, also where the object fits another
type U = { readonly k: "a"; readonly n: number } | { readonly k: "b"; readonly m: number };
class C { constructor(readonly k: "a" | "b", readonly n: number, readonly m: number) {} }
const u: U = new C("a", 1, 2), v: U = new C("b", 1, 2), mixed: (U | number | null)[] = [u, 3, null, v];
console.log(u, v, mixed);
console.log({ x: u }, new Map([["q", v]]));
//= C { k: "a", n: 1, m: 2 } C { k: "b", n: 1, m: 2 } [C { k: "a", n: 1, m: 2 }, 3, null, C { k: "b", n: 1, m: 2 }]
//= { x: C { k: "a", n: 1, m: 2 } } Map(1) { "q" => C { k: "b", n: 1, m: 2 } }

//# and not an object whose discriminant is written through another reference
type U = { readonly k: "a"; readonly n: number } | { readonly k: "b"; readonly m: number };
const c = { k: "a" as "a" | "b", n: 1, m: 2 }, w: U = c as { readonly k: "a" | "b"; readonly n: number; readonly m: number };
console.log(w);
c.k = "b";
console.log(w);
//! Keeping a narrowed object type while another reference can change it is not in Caldril at level 4. The source type is '{ readonly k: "a" | "b"; readonly n: number; readonly m: number; }' and the destination is 'U' at 'k'. Use a readonly view with stable member types.

//# level 3 console.log writes the selected member of a narrowed value, of a copy, and after a generic function
type U = { readonly k: "a"; readonly n: number } | { readonly k: "b"; readonly m: number };
class C { constructor(readonly k: "a" | "b", readonly n: number, readonly m: number) {} }
const u: U = new C("a", 1, 2), v: U = new C("b", 1, 2), c: U = { ...u }, d: U = { ...v };
console.log(c, d, [c, d], new Map([["q", c]]));
function narrowed(p: U): void {
  if (p.k === "a") { const copy = { ...p }; console.log(p, copy, copy.n, [copy], new Map([["q", copy]])); }
  else console.log(p, { ...p });
}
narrowed(u); narrowed(v); narrowed(c);
function id<T>(x: T): T { return x; }
console.log(id(u), id(v), id(c), [id(d)]);
const e: U = { ...id(u) };
console.log(e);
//= { k: "a", n: 1, m: 2 } { k: "b", n: 1, m: 2 } [{ k: "a", n: 1, m: 2 }, { k: "b", n: 1, m: 2 }] Map(1) { "q" => { k: "a", n: 1, m: 2 } }
//= C { k: "a", n: 1, m: 2 } { k: "a", n: 1, m: 2 } 1 [{ k: "a", n: 1, m: 2 }] Map(1) { "q" => { k: "a", n: 1, m: 2 } }
//= C { k: "b", n: 1, m: 2 } { k: "b", n: 1, m: 2 }
//= { k: "a", n: 1, m: 2 } { k: "a", n: 1, m: 2 } 1 [{ k: "a", n: 1, m: 2 }] Map(1) { "q" => { k: "a", n: 1, m: 2 } }
//= C { k: "a", n: 1, m: 2 } C { k: "b", n: 1, m: 2 } { k: "a", n: 1, m: 2 } [{ k: "b", n: 1, m: 2 }]
//= { k: "a", n: 1, m: 2 }

//# console.log of members with the same value, with values of two properties, and with one storage
type U = { readonly k: "a"; readonly n: number } | { readonly k: "a"; readonly n: number; readonly m: number } | { readonly k: "b"; readonly n: number };
class C { constructor(readonly k: "a" | "b", readonly n: number, readonly m: number) {} }
const a: U = new C("a", 1, 2), b: U = new C("b", 1, 2);
console.log(a, b);
type X = { readonly k: "a"; readonly ok: true; readonly p: number } | { readonly k: "a"; readonly ok: false; readonly p: number } | { readonly k: "b"; readonly ok: boolean; readonly q: number };
class D { constructor(readonly k: "a" | "b", readonly ok: boolean, readonly p: number, readonly q: number) {} }
const x: X = new D("a", true, 1, 2), y: X = new D("a", false, 1, 2), z: X = new D("b", true, 1, 2);
console.log(x, y, z);
type V = { readonly t: "x"; readonly n: number } | { readonly t: "y"; readonly m: number };
type W = { readonly t: "x"; readonly m: number } | { readonly t: "y"; readonly n: number };
type Z = { readonly k: "a"; readonly v: V } | { readonly k: "b"; readonly v: W };
class E { constructor(readonly t: "x" | "y", readonly n: number, readonly m: number) {} }
const v: V = new E("x", 1, 2), w: W = new E("x", 1, 2), p: Z = { k: "a", v }, q: Z = { k: "b", v: w };
console.log(p, q);
//= C { k: "a", n: 1, m: 2 } C { k: "b", n: 1, m: 2 }
//= D { k: "a", ok: true, p: 1, q: 2 } D { k: "a", ok: false, p: 1, q: 2 } D { k: "b", ok: true, p: 1, q: 2 }
//= { k: "a", v: E { t: "x", n: 1, m: 2 } } { k: "b", v: E { t: "x", n: 1, m: 2 } }

//# two object types with the same value: one declares all that the object has
type U = { readonly kind: "a"; readonly n: number } | { readonly kind: "a"; readonly n: number; readonly m: string } | { readonly kind: "b"; readonly n: number };
class C { constructor(readonly kind: "a" | "b", readonly n: number, readonly m: string) {} }
function f(u: U): string { return u.kind === "b" ? "b" + u.n : "m" in u ? "m" + u.m : "n" + u.n; }
const c = new C("a", 1, "x"), u: U = c;
console.log(f(c), f(new C("b", 2, "x")), f({ kind: "a", n: 3 }), u === c);
//= mx b2 n3 true

//# two object types with the same value: the values of two properties together say which it is
type U = { readonly k: "a"; readonly ok: true; readonly v: number } | { readonly k: "a"; readonly ok: false; readonly v: number } | { readonly k: "b"; readonly ok: boolean; readonly v: number };
class C { readonly v = 5; constructor(readonly k: "a" | "b", readonly ok: boolean) {} }
function f(u: U): string { return u.k === "b" ? "b" : u.ok ? "v" + u.v : "w"; }
function g(k: "a" | "b", ok: boolean): U { return { k, ok, v: 6 }; }
console.log(f(new C("a", true)), f(new C("a", false)), f(new C("b", true)), f(g("a", true)), f(g("a", false)), f(g("b", false)));
//= v5 w b v6 w b

//# an object literal written where the union is expected is made as the member that its values select
type R = { ok: true; v: number } | { ok: false; v: number; why?: string };
function test(n: number): R { return { ok: n > 0, v: n }; }
function text(r: R): string { return r.ok ? `ok${r.v}` : `no${r.v}${r.why ?? "-"}`; }
const r = test(-1);
r.v = 3;
if (!r.ok) r.why = "x";
console.log(text(test(1)), text(test(-1)), text(r), "why" in r);
async function later(ok: boolean): Promise<R> { return { ok, v: 1 }; }
const x = await later(false), held: { r: R } = { r: { ok: x.ok, v: 2 } }, none: R | null = x.ok ? null : { ok: !x.ok, v: 4 };
console.log(text(x), text(held.r), none === null ? "null" : text(none));
//= ok1 no-1- no3x true
//= no1- no2- ok4

//# the values of such a literal are evaluated once and in order, and enter the member's own types
type E = { kind: "add"; at: { x: number }; n: number | null } | { kind: "del"; at: { x: number }; n: number | null } | { kind: "clear" };
const log: string[] = [];
function p<T>(name: string, value: T): T { log.push(name); return value; }
function make(kind: "add" | "del", n: number): E { return { n: p("n", n), kind: p("kind", kind), at: p("at", { x: 1 }) }; }
function text(e: E): string { return e.kind === "clear" ? "clear" : `${e.kind}${e.at.x}${e.n}`; }
const all = (["add", "del"] as const).map((kind): E => ({ kind, at: { x: 2 }, n: null }));
console.log(text(make("add", 1)), text(make("del", 2)), log.join(), all.map(text).join());
//= add11 del12 n,kind,at,n,kind,at add2null,del2null

//# a fresh result can provide the members of a discriminated union
type U = { kind: "sq"; s: number } | { kind: "ci"; r: number };
function f(kind: "sq" | "ci"): U { return { kind, s: 1, r: 2 }; }
console.log(f("sq").kind, f("ci").kind);
//= sq ci

//# a boolean discriminant can select a fresh method-bearing result
type R = { ok: true; f(): number } | { ok: false; f(): number };
function make(ok: boolean): R { return { ok, f() { return 1; } }; }
console.log(make(true).f(), make(false).f());
//= 1 1

//# a required member that may be undefined, read through an optional readonly member
interface W { readonly v?: number; readonly s?: string; readonly o?: { readonly x: number | string } }
class N { v: number | undefined = undefined; s: string | undefined = "a"; o: { x: number } | undefined = { x: 1 }; }
function f(w: W): string { const { v = 7, s } = w; return `${v} ${w.v ?? "none"} ${s} ${w.v === undefined} ${"v" in w} ${w.o?.x}`; }
const n = new N(), w: W = n;
console.log(f(n)); n.v = 3; n.o = undefined;
console.log(f(n), w.v); console.log(f({}), Object.keys(w).join());
const o = { in: { v: undefined as number | undefined } }, i: { readonly in?: { readonly v?: number } } = o;
o.in.v = 4; console.log(i.in?.v);
//= 7 none a true true 1
//= 3 3 a false true undefined 3
//= 7 none undefined true false undefined v,s,o
//= 4

//# level 3 such a member where the optional member can be written
class N { v: number | undefined = undefined; }
const n = new N(); const w: { v?: number } = n;
w.v = 3; console.log(n.v, w.v); n.v = undefined; console.log(w.v);
//= 3 3
//= undefined

//# level 4 a discriminated union cannot store an unchecked payload
type Leaf = { n: number };
type A = { kind: "a"; payload: JsonValue };
type B = { kind: "b"; payload: JsonValue };
function take(value: A | B): void {}
function put(kind: "a" | "b", leaf: Leaf): void {
    take({ kind, payload: { inner: [{ leaf }] } });
}
//! Using an object whose members cannot be verified against the requested type is not in Caldril at level 4. The source type is 'Leaf' and the destination is 'JsonValue | undefined'. Construct an object with the declared fields.

//# alone A writable member stays invariant (R3)
class A { r: Record<string, number> = {}; } const q: { r: Record<string, number | null> } = new A();
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is 'A' and the destination is '{ r: Record<string, number | null>; }' at 'r'. Expose a readonly view or copy the fields.

//# alone A writable member stays invariant (R3)
async function main() { interface P { a: number; b?: string } const xs: P[] = await Promise.all([Promise.resolve({ a: 1 }), Promise.resolve({ a: 2, b: 'x' })]); } main();
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is '{ a: number; }[]' and the destination is 'P[]' at '[].b'. Expose a readonly view or copy the fields.
//! Ignoring a promise without handling it is not in Caldril at level 4. Await the promise or use void to mark an intentional discard.

//# alone A writable member stays invariant (R3)
class C { n: number | string = 1; } class D { n = 2; } interface W { n: number | string; } function f(x: C | D): W[] { return [x]; }
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is 'C | D' and the destination is 'W' at 'n'. Expose a readonly view or copy the fields.

//# alone A writable member stays invariant (R3)
class C { n: number | string = 1; } class D { n = 2; } interface W { n: number | string; } function f<T extends D>(x: T, out: W[]): void { out.push(x); }
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is 'T' and the destination is 'W' at 'n'. Expose a readonly view or copy the fields.

//# a copied array can expose a shorter callback by its wider signature
interface Column { value: (n: number, i: number) => string }
const rows = [{ value: (n: number) => String(n) }];
const columns: Column[] = [...rows];
console.log(columns.at(0)?.value(4, 1));
//= 4

//# an intersection member is readonly when any constituent declares it readonly
type Term = { readonly kind: "binary"; value: number } | { readonly kind: "other" };
type Binary = Term & { kind: "binary" };
function change(term: Binary): void { term.kind = 'binary'; }
//! intersection-readonly-write

//# an intersection member is readonly when any constituent declares it readonly
type Term = { readonly kind: "binary"; value: number } | { readonly kind: "other" };
type Binary = Term & { kind: "binary" };
function change(term: Binary): void { term['kind'] = 'binary'; }
//! Writing 'kind', which is readonly in one of the intersected types is not in Caldril at level 4. Make a writable copy before changing this member.

//# readonly to mutable
const o: { readonly v: string } = { v: "a" };
const w: { v: string } = o;
//! Treating a readonly member as writable is not in Caldril at level 4. The source type is '{ readonly v: string; }' and the destination is '{ v: string; }' at 'v'. Make a writable copy first.

//# An intersection member is readonly when any constituent declares it readonly.
type T = { v: number } & { readonly v: number };
const o: T = { v: 1 };
o.v = 2;
//! intersection-readonly-write

//# a class whose `kind: string` implements an interface's `readonly kind: string | readonly string[]`
interface I { readonly kind: string | readonly string[] }
class C implements I { kind: string = "a"; }
const c = new C();
const i: I = c;
const j: object = i;
console.log(typeof i.kind === "string" ? i.kind : "?", j === c);
//= a true

//# a readonly map view can widen the value type
const m = new Map<string, number>();
const w: ReadonlyMap<string, number | string> = m;
m.set("k", 4); console.log(w.get("k"));
//= 4

//# a factory may give an object that holds a method's function in a property
interface Mailer { send(to: string): string; }
class Token<T> {
  value: T;
  constructor(value: T) { this.value = value; }
}
function register<T>(token: Token<T>, make: () => T): T {
  token.value = make();
  return token.value;
}
const token = new Token<Mailer>({ send(to) { return "old " + to; } });
const value = { send: (to: string) => "to " + to };
console.log(register<Mailer>(token, () => value).send("ann"));
//= to ann

//# a method that needs no receiver can supply a callback property
interface F { f: () => number }
class M { f(): number { return 1; } }
const x: F = new M();
console.log(x.f());
//= 1

//# level 3 A detached method has no receiver on a plain call
// spec: CMP-HIL-014(1)
class C {
  name = "a";
  m(): string {
    console.log("entered");
    try { return this.name; } catch (e) { return e instanceof TypeError ? "missing" : "unexpected"; }
  }
}
const s = new C();
const f = s.m;
console.log(f());
console.log(s.m());
//= entered
//= missing
//= entered
//= a

//# 'f' implicitly has return type 'any' because it does not have a return type annotation and is referenced directly or indirectly in one of its …
function f(n:number){return n===0?1:f(n-1);}console.log(f(2));
//! TS7023

//# level 4 a fresh array cannot supply a plain object where a class is required
class Animal { constructor(public name: string) {} }
class Dog extends Animal {}
function identity(a: Animal): Animal { return a; }
const animals: Animal[] = [new Animal("cat")];
const dogs: Dog[] =animals.map(identity);
//! Using a plain object as a class instance is not in Caldril at level 4. The source type is 'Animal[]' and the destination is 'Dog[]'. Construct an instance with new.

//# level 4 a fresh nested value cannot substitute for a required class instance
class Animal { constructor(public name: string) {} }
class Dog extends Animal {}
function identity(a: Animal): Animal { return a; }
const animals: Animal[] = [new Animal("cat")];
const dogs: Dog[] =animals.filter(a => a.name !== "");
//! Using a plain object as a class instance is not in Caldril at level 4. The source type is 'Animal[]' and the destination is 'Dog[]'. Construct an instance with new.

//# cannot redeclare exported variable 'default'
export default function a(){} export default function b(){}
//! TS2323
//! TS2393
//! TS2323
//! TS2393

//# a string can be tested for truthiness
function present(x:string|undefined):boolean {if(x)return true;return false;}
console.log(present("x"), present(""), present(undefined));
//= true false false

//# parameter 'x' implicitly has an 'any' type
function id<T>(x:T):T{return x;} function f(x){return id(x);}console.log(f(1));
//! TS7006

//# parameter 'x' implicitly has an 'any' type
const bump=x=>x+1;
//! TS7006

//# property 'x' implicitly has type 'any', because its set accessor lacks a parameter type annotation
class C{set x(n){console.log(n)}}
//! TS7006
//! TS7032

//# type 'string' does not satisfy the constraint 'number'
class C{static m<T extends number>(x:T){} } C.m<string>('x');
//! TS2344

//# level 4 an iterator result cannot supply an unchecked literal argument
const r:IteratorResult<number>={value:2,done:true};const s:1=r.value;function one(x:1){console.log(x);}one(s);
//! Asserting a primitive type without a check is not in Caldril at level 4. Check the primitive with typeof first.

//# accepted forms, a readonly generic array takes spread arguments
const join = <T extends readonly number[]>(xs: T, ys: number[][]): string => xs.concat(...ys).join();
const insert = <T extends readonly number[]>(xs: T, ys: Set<number>): string => xs.toSpliced(1, 1, ...ys).join();
console.log(join([1], [[2], [3]]), insert([1, 2], new Set<number>([8, 9])));
//= 1,2,3 1,8,9

//# level 3 readonly array parameter, forwarding preserves the original element type
function last<U extends (number | string)[]>(q: U) { return q[q.length - 1]; }
function size(q: (number | string)[]): number { return q.length; }
function generic<U>(q: readonly U[]): U { return q[0]; }
function first(q: readonly (number | string)[]) { return q[0]; }
function read<T extends (number | string)[]>(p: T): void {
  console.log(first(p), size(p), last(p), generic(p));
}
const ns: number[] = [1, 2, 3];
const ss: string[] = ["a", "b"];
read(ns);
read(ss);
//= 1 3 3 1
//= a 2 b a

//# level 3 release safety, false narrowing
function f(x:number|string|boolean){const y=x as 1|"a";console.log(y);}f(true);
//^ trap TypeMismatch: main.ts:1:45: expected a value of type "a" | 1

//# level 2 Refused for relying on a previous type check across a possible change — release safety, false narrowing
type R={v:1|2};const x:R={v:1};const y=x;if(x.v===1){y.v=2;const z:1=x.v;console.log(z);}
//! Relying on a previous type check across a possible change is not in Caldril at level 2. Check the value again after the call.

//# Store, pass and return a generic callable with its identity intact.
function id<T>(v: T): T { return v; }
function pass(f: <T>(v: T) => T): <T>(v: T) => T { return f; }
const held = pass(id);
console.log(held === id, held(1), held("a"));
//= true 1 a

//# level 3 capture creation, a capture after assignment is built in every scope
function g(k: number): number {
  let y: number; y = 1;
  switch (k) {
    case 1: let x: number; x = 2; const f = () => x; x = 4; return f();
    case 2: function h(): number { return y; } y = 5; return h();
    case 3: const { a, b: [c] } = { a: 1, b: [2] as [number] }; const s = () => a + c; return s();
    default: let z: number | undefined; const u = () => z; z = 7; return u() ?? 0;
  }
}
function loop(): number { for (let x: number; ;) { x = 8; const f = () => x; return f(); } }
console.log(g(1), g(2), g(3), g(4), loop());
{ let x: number; x = 3; const f = () => x; x = 9; console.log(f()); }
//= 4 5 3 7 8
//= 9

//# assign it before every capture
function g(): number { let n: number; n = 1; const f = (): number => n; return f(); }
console.log(g());
//= 1

//# level 3 A variable declared `let x!: T` needs no such proof; its reads are checked instead.
let n!: number;
const f = (): number => n;
n = 1;
console.log(f());
//= 1

//# A variable or field left unassigned where a condition skips the right side of a '??', or a pattern skips a default, which TypeScript does not see
class A { n = 1; } function f(a: boolean | undefined): number { let y: A; if (a ?? ((y = new A()), false)) { return 0; } return y.n; } console.log(f(false));
//! skipped-assignment

//# level 4 a present property can skip the assignment in a destructuring default
function f(l: { a?: number }[]): boolean { let y: boolean; let a: number; for ({ a = (y = true, 5) } of l) return y; return a! > 1; } console.log(f([{ a: 1 }]));
//! skipped-assignment

//# binding element 'a' implicitly has an 'any' type
function add({a,b}) {return a+b;}
//! TS7031
//! TS7031

//# readonly member view, generic interface reads the instantiated nullable member
interface Box<T> { readonly v: T | undefined; }
class NumberBox implements Box<number> { v: number = 7; }
function show(box: Box<number>): void { console.log(box.v ?? 0); }
const number = new NumberBox();
show(number);
number.v = 11;
show(number);
//= 7
//= 11

//# A closure in the initializer of a destructuring declaration may capture a variable that the declaration makes
const { m, get }: { m: number, get: () => number } = { m: 3, get: (): number => m };
console.log(get());
function f(): void {
  let [a, bump]: [number, () => void] = [5, () => { a = a + 1; }]; bump(); bump(); console.log(a);
  const { n, o }: { n: number, o: { r(): number } } = { n: 6, o: { r(): number { return n; } } }; console.log(o.r());
}
f();
function g(given: { a?: () => number, b: number }): void { const { a = (): number => b, b } = given; console.log(a()); }
g({ b: 4 });
function* h(): Generator<number> { const { n, read }: { n: number, read: () => number } = { n: 1, read: (): number => n }; yield read(); }
for (const v of h()) console.log(v);
//= 3
//= 7
//= 6
//= 4
//= 1

//# alone one that is called before the variable has its value traps
function run(g: () => number): number { return g(); }
function f(): void { const { n }: { n: number } = { n: run((): number => n) }; console.log(n); }
f();
//^ trap NullDeref: main.ts:2:74: FirstValue before declaration of n

//# alone the same at a file's top level
function run(g: () => number): number { return g(); }
const [n]: number[] = [run((): number => n)];
console.log(n);
//^ trap NullDeref: main.ts:2:42: 'n' is read before its declaration has run (FirstValue)

//# In a condition `a ?? b` where `a` is `false`…`b` does not run and the condition fails.
function f(a: boolean | undefined): void {
  if (a ?? (console.log("ran"), true)) console.log("held"); else console.log("failed");
}
f(false);
//= failed

//# A read that can come before any assignment on one is refused
function f(a: boolean | undefined): void {
  let n: number;
  if (a ?? ((n = 1), true)) { console.log("held"); } else { console.log(n); }
}
f(false);
//! skipped-assignment

//# a variable without a type holds the undefined that a function without a result gives
const o = { go(): void {} };
let x; x = o.go(); console.log(x, [x], { x }, typeof x);
x = 4; console.log(x + 1); x = o.go(); const k = x; console.log(k);
//= undefined [undefined] { x: undefined } undefined
//= 5
//= undefined

//# structural use of a class type (a lookalike object or unrelated class where a class type is expected)
class Box<T> { constructor(public value: T) {} }
type NumberBox = Box<number>;
const original = new Box(1);
const alias: NumberBox = original;
const other: NumberBox = { value: 2 };
//! Using a plain object as a class instance is not in Caldril at level 4. The source type is '{ value: number; }' and the destination is 'NumberBox'. Construct an instance with new.

//# type 'K' is not assignable to type 'P'
interface P { readonly x: number } class K { private x: number = 1; } const p: P = new K();
//! TS2322

//# The binding holds the absent value each time its declaration executes.
for (let i = 0; i < 2; i++) { let x; console.log(typeof x); x = i; }
//= undefined
//= undefined

//# At each read, the checker determines its type from the assignments that can reach that read. A direct assignment may change its type.
let x;
x = 1;
console.log(x + 1);
x = "abc";
console.log(x.length);
//= 2
//= 3

//# A closure may read the binding when the checker determines its type there.
let x;
x = 1;
const f = (): number => x;
console.log(f());
//= 1

//# level 3 It can hold any other value, such as an object literal or a Map: each read is of what was assigned last
function f<T>(given: T): T {
  let x;
  x = { a: 1 }; x.a = 5; console.log(x.a);
  x = new Map<string, number>(); x.set("k", 2); console.log(x.get("k")!);
  x = new Set([1]); console.log(x.has(1));
  x = (n: number): number => n + 1; console.log(x(3));
  x = [{ q: 1 }]; x.push({ q: 2 }); console.log(x.length, x[1].q);
  x = [1, "a"] as [number, string]; console.log(x[1]);
  x = given; return x;
}
console.log(f("t"));
//= 5
//= 2
//= true
//= 4
//= 2 2
//= a
//= t

//# level 3 an array that starts empty is made for what is pushed to it, and another array in the same variable is its own
function f(): void {
  let x;
  x = []; for (let i = 0; i < 3; i++) x.push({ i });
  const y = x; y.push({ i: 9 }); console.log(x.length, x[2].i);
  x = [7]; console.log(x[0]);
  x = "a"; console.log(x);
}
f();
//= 4 2
//= 7
//= a

//# objects of different types meet at a read, which a test of the discriminant tells apart
function f(b: boolean): void {
  let x;
  if (b) x = { kind: "n" as const, n: 1 }; else x = { kind: "s" as const, s: "z" };
  if (x.kind === "n") console.log(x.n); else console.log(x.s);
}
f(true); f(false);
//= 1
//= z

//# a member that only some of the objects at a read have
function f(b: boolean): void { let x; if (b) x = { a: 1 }; else x = { b: "z" }; console.log(x.a); }
f(false); f(true);
//= undefined
//= 1

//# a member that only some of the objects at a read have, of which one was made elsewhere
const o = { b: "z" };
function f(b: boolean): void { let x; if (b) x = { a: 1 }; else x = o; console.log(x.a); }
f(false);
//! TS2339

//# level 4 a write must fit every object still held by an evolving variable
function f(b: boolean): void { let x; if (b) x = { a: 1 as number | undefined }; else x = { a: 1 }; x.a = undefined; }
f(false);
//! Writing member 'a' through the unnarrowed union '{ a: number | undefined; } | { a: number; }' is not in Caldril at level 4. Narrow the receiver first or write a value that fits every member.

//# an annotation gives both fresh objects the same writable property
function f(b: boolean): void { let x: {a:number|undefined}; if (b) x = { a: 1 as number | undefined }; else x = { a: 1 }; x.a = undefined; console.log(x.a); }
f(false);
//= undefined

//# an evolving array binding can join two classes for a length read
class A { n = 1; } class B { n = 2; }
function f(b: boolean): number { let x; if (b) x = [new A()]; else x = [new B()]; return x.length; }
console.log(f(true));
//= 1

//# instances of the two classes that never reach the same read
class A { n = 1; } class B { n = 2; }
function f(): number { let x; x = new A(); const a = x.n; x = new B(); return a * 10 + x.n; }
console.log(f());
//= 12

//# A function may read one of a file's top level, and gets what it holds at that moment
let list;
list = [];
list.push("a");
const show = (): string => list.join("-");
console.log(show());
list.push("b");
console.log(show());
//= a
//= a-b

//# a function declaration cannot tell what the variable holds, and TypeScript refuses the read
let x;
x = 1;
function f(): void { console.log(x); }
f();
//! TS7034
//! TS7005

//# alone A readonly member is never viewed as a writable one (R3)
import * as m from './a.ts'; function write(v: { n: number }): void { v.n = 3; } write(m);
//@ a.ts
export let n = 1;
//! Treating a readonly member as writable is not in Caldril at level 4. The source type is 'typeof import("a")' and the destination is '{ n: number; }'. Make a writable copy first.

//# A for…of loop may assign it, by its name or in a pattern
function f(): void {
  let x, y;
  for (x of []) {} console.log(x);
  for (x of [1, 2]) console.log(x); console.log(x);
  for (x of new Map([["k", 1]])) console.log(x[0], x[1]);
  for ([x, y] of [[1, "p"] as [number, string]]) console.log(x, y);
  for ({ x } of [{ x: true }]) console.log(x);
}
f();
//= undefined
//= 1
//= 2
//= 2
//= k 1
//= 1 p
//= true

//# level 3 A destructuring assignment may assign it
function f(): void {
  let x, y;
  [x, y] = [1, "s"]; console.log(x, y);
  [x, y] = [y, x]; console.log(x, y);
  ({ x, a: { y } } = { x: true, a: { y: { m: 2 } } }); console.log(x, y.m);
  [x, ...y] = [1, 2, 3]; console.log(x, y.length, y[1]);
  const none: string[] = [];
  [x = "d", ...y] = none; console.log(x, y.length);
}
f();
//= 1 s
//= s 1
//= true 2
//= 1 2 3
//= d 0

//# object rest into one, whose type TypeScript does not give
function f(o: { a: number, b: string }): void { let a, x; ({ a, ...x } = o); }
f({ a: 1, b: "s" });
//! Spreading an unchecked value is not in Caldril at level 4. Validate the source and copy the known fields explicitly.

//# an exported evolving binding retains each assigned value
let current;
current = "idle";
console.log(current);
current = 3;
console.log(current + 1);
export { current };
//= idle
//= 4

//# a namespace import reads a module variable initialized by assignment
import * as me from "./a.ts";
console.log(me.x);
//@ a.ts
let x;
x = 5;
export { x };
//= 5

//# where nothing in the file reads `export let x;`, TypeScript refuses it itself
export let x;
x = 5;
//! TS7005

//# a reexported evolving null binding keeps its final value
import * as me from "./a.ts";
console.log(me.last);
//@ a.ts
let x = null;
x = 5;
export { x as last };
//= 5

//# a default export may name an evolving binding
let x;
x = 5;
console.log(x);
export { x as default };
//= 5

//# where another file names it, TypeScript refuses it too
import { x } from "./a.ts";
console.log(x);
//@ a.ts
let x;
x = 1;
export { x };
//! TS7034
//! TS7005

//# with its type it may be exported, whoever assigns it
import * as me from "./a.ts";
console.log(me.x);
me.set();
console.log(me.x);
//@ a.ts
let x: number | undefined;
export function set(): void { x = 5; }
export { x };
//= undefined
//= 5

//# an inferred result reads a common member of an evolving class binding
class A { n = 1; } class B { n = 2; } function f(b: boolean) { let x; if (b) x = new A(); else x = new B(); return x.n; }
console.log(f(true), f(false));
//= 1 2

//# a function can assign it where every read takes what it assigns: TypeScript does not see when that runs
function f(): number { let x; const set = (): void => { x = 1; }; set(); console.log(x); x = 2; set(); return x; }
console.log(f());
let total;
function put(n: number): void { total = n; }
put(4);
console.log(total, "is", (total));
let best = null;
[3, 5].forEach((n) => { best = n; });
console.log(best);
async function g(): Promise<void> {
  let x; const set = async (): Promise<void> => { await Promise.resolve(); x = "later"; };
  x = 1; const done = set(); console.log(x); await done; console.log(x);
}
await g();
let y;
class C { a = (y = 1); }
console.log(new C().a, y);
let on; on = false; const turn = (): void => { on = true; }; turn(); if (on) console.log("on"); else console.log("off");
let o; const make = (): void => { o = { a: 1, b: [2] }; }; make(); console.log(o); o = undefined; console.log(o);
//= 1
//= 1
//= 4 is 4
//= 5
//= 1
//= later
//= 1 1
//= on
//= { a: 1, b: [2] }
//= undefined

//# level 4 a closure assignment invalidates a previously inferred type
function f() { let n; const set = (): void => { n = "a"; }; set(); return n; }
console.log(f());
//! Relying on a previous type check across a possible change is not in Caldril at level 4. Check the value again after the call.

//# level 4 a closure can change an evolving binding before arithmetic
let n; n = 1; const set = (): void => { n = "a"; }; set(); const m = n + 1; console.log(m);
//! Relying on a previous type check across a possible change is not in Caldril at level 4. Check the value again after the call.

//# level 4 a closure can change an evolving null binding
let n = null; const set = (): void => { n = undefined; }; set(); console.log(n === null);
//! Relying on a previous type check across a possible change is not in Caldril at level 4. Check the value again after the call.

//# with its type a function may assign it, and each read is tested
let total: number | string | undefined;
function put(n: number | string): void { total = n; }
put(4);
console.log(total);
put("s");
console.log(total);
//= 4
//= s

//# the code around it may, also in a branch, a loop and a function called where it is written
let best = null;
for (const n of [3, 5, 4]) if (best === null || n > best) best = n;
console.log(best);
let x;
(() => { x = "in place"; })();
console.log(x);
//= 5
//= in place

//# an annotated result reads a common member of an evolving class binding
class A { n = 1; }
class B { n = 2; }
function f(b: boolean): number { let x; if (b) x = new A(); else x = new B(); return x.n; }
console.log(f(true), f(false));
//= 1 2

//# release safety, valid values
class A{x:4=4;constructor(v:4){console.log(v);}m():4{return this.x;}}class B extends A{constructor(){super(4);console.log(super.m());}}new B();
//= 4
//= 4

//# level 2 Refused for relying on a previous type check across a possible change — release safety, valid values
type R={v:1|2};const x:R={v:1};const y=x;if(x.v===1){y.v=1;const z:1=x.v;console.log(z);}
//! Relying on a previous type check across a possible change is not in Caldril at level 2. Check the value again after the call.

//# level 3 A read before its first assignment traps `NullDeref`: "'x' is read before it is assigned (a.ts:12:9)".
let x!: number;
const f = (): number => x;
console.log(f());
//^ trap NullDeref: main.ts:2:25: 'x' is read before it is assigned (FirstValue)

//# A read that TypeScript's definite assignment proves assigned…is not checked, nor is one in an arrow function or function expression created where …
let x!: number;
x = 1;
const f = (): number => x;
console.log(x, f());
//= 1 1

//# a type that includes the absent value
let x: number | undefined;
function f(): number { return x ?? 0; }
const before = f();
x = 1;
console.log(before, f());
//= 0 1

//# the profile's own assignability checks refuse some programs TypeScript accepts
"a".replace("a", () => 1);
//! TS2769

//# compile a variance annotation on a declaration adds no storage by itself
interface Field<T> { value: T } interface View<out T> { readonly field: Field<T> }

//# level 4 an array test cannot make a readonly source writable
function f<T>(x: string | readonly string[], y: T): void { if (Array.isArray(x)) { const y: unknown[] = x; } }
//! TS4104

//# an array test preserves a readonly branch for reads
function f(x: string | readonly string[]): void { if (Array.isArray(x)) { const a: readonly unknown[] = x; console.log(a.length); } }
const xs: readonly string[] = ["n"]; f(xs);
//= 1

//# an array test preserves a writable branch for writes
function f(x: string | string[]): void { if (Array.isArray(x)) { x.push("b"); console.log(x.join("")); } }
f(["a"]);
//= ab

//# level 4 an array test on unknown supplies no permission to write
function append(x: unknown): void { if (Array.isArray(x)) x.push("bad"); }
const xs: readonly number[] = [1]; append(xs); console.log(xs.length);
//! TS2339

//# variance annotation 'out T' on 'Transform' is incompatible with its use in the declaration
type Transform<out T> = (input: T) => number;
//! TS2636

//# readonly array parameter, exact writable arguments still work
function append<T extends (number | string)[]>(p: T): void { p.push("ok"); }
const xs: (number | string)[] = [1];
append(xs);
console.log(xs.join(","));
//= 1,ok

//# variance and utility, annotation proof checks writable fields
interface Field<T> { readonly value: T }
interface View<out T> { readonly field: Field<T> }
const x: View<number> = {field: {value: 4}};
console.log(x.field.value);
//= 4

//# variance and utility, annotations check the declared direction
interface Box<in out T> { value: T }
type Transform<in T, out U> = (input: T) => U;
const box: Box<number> = {value: 3};
const twice: Transform<number, number> = n => n * 2;
console.log(twice(box.value));
//= 6

//# may declare `out T` when replacing T by a subtype yields an assignable instance
class Animal { name = "a"; }
class Dog extends Animal { age = 1; }
interface Source<out T> { get(): T }
const dogs: Source<Dog> = { get() { return new Dog(); } };
const animals: Source<Animal> = dogs;
console.log(animals.get().name);
//= a

//# For `in T` the assignment must hold in the reverse direction.
class Animal { name = "a"; }
class Dog extends Animal { age = 1; }
interface Sink<in T> { put(v: T): void }
const animals: Sink<Animal> = { put(v) { console.log(v.name); } };
const dogs: Sink<Dog> = animals;
dogs.put(new Dog());
//= a

//# A class, interface or alias for an object, function, constructor or mapped type may declare
type U<out T> = T | undefined;
//! TS2637

//# compile a sink with an explicit variance annotation can be declared
interface Sink<out T> { put(v: T): void }

//# A 'get' accessor cannot have parameters
class A{get m(x:number){}}
//! TS1054
//! TS2378

//# parameter 'x' implicitly has an 'any' type
import {f} from './lib.ts'; console.log(f(2));
//@ lib.ts
export function f(x){return x+1;}
//! TS7006

//# a string literal supports charCodeAt
console.log('a'.charCodeAt(0));
//= 97

//# A numeric literal whose value is a member's is accepted
enum Color { Red = 1, Green = 2 }
const c: Color = 2;
console.log(c === Color.Green);
//= true

//# an enum's value is a `number`
enum Color { Red = 1, Green = 2 }
const n: number = Color.Green;
console.log(n + 1);
//= 3

//# function lacks ending return statement and return type does not include 'undefined'
class C{static m(flag:boolean):1{if(flag)return 1;}}
//! TS2366

//# function lacks ending return statement and return type does not include 'undefined'
class C{get x():1{if(this.flag)return 1;}flag=false;}
//! TS2366

//# level 3 exercism gap, false promise traps before reading a missing field
interface Base { n: number }
interface Child extends Base { extra: number }
function lie(x: Base): x is Child { return true; }
function consume(x: Base): number {
  console.log(lie(x));
  if (lie(x)) return x.extra;
  return x.n;
}
console.log(consume({ n: 2 }));
//^ trap TypeMismatch: main.ts:5:15: PredicateHolds

//# recovery diagnostic, corrected programs
const bump=(x:number)=>x+1; console.log([0,-2].map(bump).join(','),bump(4));
//= 1,-1 5

//# recovery diagnostic, corrected programs
type T={a?:string,b?:number};function f(x:T,k:keyof T){if(typeof x[k]==='string')return x[k].toUpperCase();return '-';}console.log(f({a:'v',b:2},'a'));
//= V

//# Any other value tests whether it is there.
class C { n = 1; }
function f(c: C | undefined): string { return c ? "present" : "absent"; }
console.log(f(new C()), f(undefined));
//= present absent

//# A selected member type E[K] that the call cannot supply as a carrier
type Columns<E> = { [P in keyof E]: E[P][] };
class Table<E extends Record<string, unknown>> {
    fields: Columns<E>;
    constructor(fields: Columns<E>) { this.fields = fields; }
    replace<K extends keyof E>(key: K, values: E[K][]): void { this.fields[key] = values; }
}
const t = new Table<{ readonly id: number; name: string; active: boolean }>({ id: [2], name: ["a"], active: [] });
t.replace<"name" | "active">("name", [true]);
//! Writing through a key with different member types is not in Caldril at level 4. Select one writable key and pass a value of that member's type.

//# A selected member type E[K] that the call cannot supply as a carrier
type Columns<E> = { [P in keyof E]: E[P][] };
class Table<E extends Record<string, unknown>> {
    fields: Columns<E>;
    constructor(fields: Columns<E>) { this.fields = fields; }
    replace<K extends keyof E>(key: K, values: E[K][]): void { this.fields[key] = values; }
}
const t = new Table<{ readonly id: number; name: string; active: boolean }>({ id: [2], name: ["a"], active: [] });
t.replace("id", [3]);
//! Writing readonly member 'id' through a generic key is not in Caldril at level 4. Select one writable key and pass a value of that member's type.

//# project export, a generic function joins two type parameters in a tuple
import { pair } from "Lib/lib.ts";
const p = pair(1, "x");
console.log(p.value[0] + 1, p.value[1].length);
const n = pair(1, 2);
console.log(n.value[0] + n.value[1]);
//@ Lib/lib.ts
export type Box<T> = { readonly value:T };
export function pair<A,B>(a:A,b:B):Box<[A,B]> { return { value:[a,b] }; }
//= 2 1
//= 3

//# project export, a container of `T | undefined`, `T | null` or `A | B` is the program's own at every type argument
import { mix, opt, table, apply, flat } from "Lib/lib.ts";
const o = opt(3);
o.push(undefined, 7);
console.log(o.length, (o[0] ?? 0) + 1, o[1], o[3]);
console.log(opt("s")[0]?.length, opt<number | string>(3)[1], opt({ k: 1 })[0]?.k, opt([1, 2])[0]?.[1]);
for (const x of mix(1, "a")) console.log(typeof x === "number" ? x + 1 : x + "!");
for (const x of mix(1, 2)) console.log(x + 1);
console.log(table("k", 5).get("k"), table<string>("k", null).get("k"));
console.log((apply((x: number | undefined) => (x ?? 0) * 2, 4) ?? 0) + 1, apply<string>(x => undefined, "s"));
console.log(flat([[1, null], [2]]).join(), flat<string>([["a", null]]).join());
//@ Lib/lib.ts
export function opt<T>(x: T): (T | undefined)[] { return [x, undefined]; }
export function mix<A, B>(a: A, b: B): (A | B)[] { return [a, b]; }
export function table<T>(k: string, x: T | null): Map<string, T | null> { const m = new Map<string, T | null>(); m.set(k, x); return m; }
export function apply<T>(f: (x: T | undefined) => T | undefined, x: T): T | undefined { return f(x); }
export function flat<T>(rows: readonly (T | null)[][]): T[] { const out: T[] = []; for (const r of rows) for (const x of r) if (x !== null) out.push(x); return out; }
//= 4 4 undefined 7
//= 1 undefined 1 2
//= 2
//= a!
//= 2
//= 3
//= 5 null
//= 9 undefined
//= 1,2 a

//# level 3 project export, the program's own generic code hands its type parameters to the library's
import { collect, opt } from "Lib/lib.ts";
interface P { name: string; age: number }
function via<E, K extends keyof E>(k: K, v: E[K]): E[K] { return collect<E, K>(k, v)[0]; }
function last<U>(x: U): U | undefined { return opt(x)[1]; }
console.log(via<P, "name">("name", "q").length, via<P, "age">("age", 4) + 1, last(3));
//@ Lib/lib.ts
export function collect<E, K extends keyof E>(key: K, v: E[K]): E[K][] { return [v]; }
export function opt<T>(x: T): (T | undefined)[] { return [undefined, x]; }
//= 1 5 3

//# level 3 project export, a generic function with containers in its signature is a value
import { opt } from "Lib/lib.ts";
const f = opt;
console.log(f(1)[0]! + 1, f("a").length, f === opt);
//@ Lib/lib.ts
export function opt<T>(x: T): (T | undefined)[] { return [x, undefined]; }
//= 2 2 true

//# a stored generic function from a library pairs each item with its index
import { pairs } from "Lib/lib.ts";
const f = pairs; console.log(JSON.stringify(f([3, 4])));
//@ Lib/lib.ts
export function pairs<T extends readonly (string | number)[]>(xs: T): [T[number], number][] { return xs.map((x, i): [T[number], number] => [x, i]); }
//= [[3,0],[4,1]]

//# project export, a class keeps the keys of its type parameter
import { Box } from "Lib/keys.ts";
type Ev = { open: string; close: number };
const b = new Box<Ev>();
b.add("open");
console.log(b.add("close"), b.keys.has("open"), [...b.keys].join());
class Mine extends Box<Ev> { override add(k: keyof Ev): number { return super.add(k) + 10; } }
const m: Box<Ev> = new Mine();
console.log(m.add("close"));
class Open<E extends Record<string, unknown>> extends Box<E> { twice(k: keyof E): number { return this.add(k) + this.add(k); } }
console.log(new Open<Ev>().twice("open"));
//@ Lib/keys.ts
export class Box<E extends Record<string, unknown>> { keys: Set<keyof E> = new Set<keyof E>(); add(k: keyof E): number { this.keys.add(k); return this.keys.size; } }
//= 2 true open,close
//= 11
//= 2

//# level 3 project export, a function and a method take and give a selected member type
import { collect, Events } from "Lib/events.ts";
interface P { name: string; age: number }
console.log(collect<P, "age">("age", 4)[0] + 1, collect<P, "name">("name", "x")[0].length);
const e = new Events<P>();
console.log(e.note("age", 3)[0] + 1, e.note("name", "abc")[0].length);
//@ Lib/events.ts
export function collect<E, K extends keyof E>(key: K, v: E[K]): E[K][] { return [v]; }
export class Events<E> { note<K extends keyof E>(k: K, v: E[K]): E[K][] { return [v]; } }
//= 5 1
//= 4 3

//# level 3 project export, the selected member of a dictionary at the importer
import { collect } from "Lib/events.ts";
console.log(collect<Record<string, number>, string>("a", 3)[0] + 1);
//@ Lib/events.ts
export function collect<E, K extends keyof E>(key: K, v: E[K]): E[K][] { return [v]; }
//= 4

//# level 3 project export, a key whose members are arrays of different types
import { collect } from "Lib/lib.ts";
interface R { a: number[]; b: string[] }
function f(k: "a" | "b", r: R): number { return collect<R, "a" | "b">(k, r[k])[0].length; }
console.log(f("a", { a: [1, 2], b: ["x"] }), f("b", { a: [1, 2], b: ["x"] }));
//@ Lib/lib.ts
export function collect<E, K extends keyof E>(k: K, v: E[K]): E[K][] { return [v]; }
//= 2 1

//# level 3 project export, a mapped type over a type parameter
import { Holder, same, rows, Table } from "Lib/lib.ts";
interface P { name: string; age: number }
const h = new Holder<P>({ name: ["a", "b"], age: [1] });
console.log(h.table.name.length, h.get().age[0] + 1, same<P>(h.table).name[1]);
const t: Table<P> = h.table;
t.age.push(8);
console.log(h.table.age.length);
class Store<E> {
    constructor(public t: Table<E>) {}
    size<K extends keyof E>(k: K): number { return this.t[k].length; }
    count<K extends keyof E>(k: K): number { return rows<E, K>(this.t, t => t[k]); }
}
const s = new Store<P>(t);
console.log(s.size("age"), s.count("name"));
//@ Lib/types.ts
export type Table<E> = { [P in keyof E]: E[P][] };
//@ Lib/lib.ts
import { Table } from "./types.ts";
export type { Table } from "./types.ts";
export class Holder<E> { constructor(public readonly table: Table<E>) {} get(): Table<E> { return this.table; } }
export function same<E>(t: Table<E>): Table<E> { return t; }
export function rows<E, K extends keyof E>(t: Table<E>, pick: (t: Table<E>) => E[K][]): number { return pick(t).length; }
//= 2 2 b
//= 2
//= 2 2

//# level 3 project export, a mapped type over a dictionary at the importer
import { Holder } from "Lib/lib.ts";
const h = new Holder<Record<string, number>>({ a: [1, 2] });
h.table["b"] = [7];
console.log(h.table["a"].length, Object.keys(h.table).join(), h.table["b"][0] + 1);
//@ Lib/lib.ts
export type Table<E> = { [P in keyof E]: E[P][] };
export class Holder<E> { constructor(public readonly table: Table<E>) {} }
//= 2 a,b 8

//# project export, a library reads a mapped type's member of another program's object by a key it is given
import { Store } from "Lib/lib.ts";
interface Row { n: number; s: string }
const store = new Store<Row>({ n: [1, 2], s: ["x"] });
console.log(store.size("n"), store.size("s"), new Store({ z: [true] }).size("z"));
//@ Lib/lib.ts
export type Table<E> = { [P in keyof E]: E[P][] };
export class Store<E> { constructor(public t: Table<E>) {} size<K extends keyof E>(k: K): number { return this.t[k].length; } }
//= 2 1 1

//# project export, a library's generic code through another library's
import { both, Two, made } from "Mid/mid.ts";
import { Cell } from "Base/base.ts";
const r = both(1, "two");
console.log((r.a.first() ?? 0) + 1, r.b.items[0]?.length, r.b.items[1], r.p.value[0], r.p.value[1]);
const t = new Two<number>(5, 6);
console.log((t.second() ?? 0) + (t.first() ?? 0), t.items.length);
const c: Cell<number> = t;
c.items.push(undefined);
console.log(t.items.length, made.first(), new Cell<string>(["q", undefined]).items[1]);
//@ Base/base.ts
export type Box<T> = { readonly value: T };
export class Cell<T> { constructor(public items: (T | undefined)[]) {} first(): T | undefined { return this.items[0]; } }
export function cell<T>(x: T): Cell<T> { return new Cell<T>([x, undefined]); }
//@ Mid/mid.ts
import { Cell, cell, Box } from "Base/base.ts";
export function both<A, B>(a: A, b: B): { a: Cell<A>; b: Cell<B>; p: Box<[A, B]> } { return { a: cell(a), b: cell(b), p: { value: [a, b] } }; }
export class Two<T> extends Cell<T> { constructor(x: T, y: T) { super([x, y]); } second(): T | undefined { return this.items[1]; } }
export const made: Cell<number> = cell(4);
//= 2 3 undefined 1 two
//= 11 2
//= 3 4 undefined

//# alone A value is stored as JsonValue only when its type is JsonValue or one of its members
function emit(v: JsonValue): void { console.log(JSON.stringify(v)); }
const ks: string[] = ["k1"];
emit({ "a-b": { "x\"y": ks } });
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is 'string[]' and the destination is 'JsonValue | undefined'. Expose a readonly view or copy the fields.

//# level 4 mapping any values cannot silently produce a typed array
const a: any[] = [1]; const n: number[] = a.map(v => v);
//! Accessing an object through `any` or `unknown` is not in Caldril at level 4. The source type is 'any[]' and the destination is 'number[]' at '[]'. Check the fields and construct a typed object.

//# cannot find name 'document'
console.log(document.title);
//! Ambient document access is not in Caldril at level 4. Pass page data as text or use a declared page service.

//# property 'b' does not exist on type 'P'
interface P{a:number} type Bad = P['b'];
//! TS2339

//# A readonly map view can read values through a wider type.
interface Wide { readonly v: ReadonlyMap<string, number | string>; }
class Narrow implements Wide { v = new Map<string, number>(); }
function use(value: Wide): void { console.log(value.v.size); }
use(new Narrow());
//= 0

//# the profile's assignability relation refuses what only TypeScript accepts
let xs = []; xs.push(1); const texts: string[] = []; xs = texts;
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is 'string[]' and the destination is 'any[]'. Write through the original type or make a separate copy.

//# the profile's assignability relation refuses what only TypeScript accepts
const xs = []; const alias = xs; xs.push(1);
//! TS7034
//! TS7005

//# a fresh generic array result can be widened before use
function wrap<T>(a: T): T[] { return [a]; }
function keep<T>(items: T[]): T[] { return items; }
function pair<T>(a: T, b: T): T[] { return [a, b]; }
function build<T>(n: number, f: (i: number) => T): T[] { const o: T[] = []; for (let i = 0; i < n; i++) o.push(f(i)); return o; }
function box<T>(a: T): { items: T[] } { return { items: [a] }; }
function two<A, B>(a: A, b: B): [A, B] { return [a, b]; }
function mapOf<T>(a: T): Map<string, T> { const m = new Map<string, T>(); m.set("a", a); return m; }
async function later<T>(a: T): Promise<T[]> { return [a]; }
interface P { a: number; b?: string }
class M { wrap<T>(a: T): T[] { return [a]; } }
type Mixed = (number | string)[];
function show(r: Mixed): void { r.push("x"); console.log(r.join()); }
const yes = Math.max(1, 2) > 1;
function only<T extends number>(a: T): T[] { return [a]; } const r: Mixed = only(1);
show(r);
//= 1,x

//# a callback can observe the original item before a fresh list is widened
function wrap<T>(a: T): T[] { return [a]; }
function keep<T>(items: T[]): T[] { return items; }
function pair<T>(a: T, b: T): T[] { return [a, b]; }
function build<T>(n: number, f: (i: number) => T): T[] { const o: T[] = []; for (let i = 0; i < n; i++) o.push(f(i)); return o; }
function box<T>(a: T): { items: T[] } { return { items: [a] }; }
function two<A, B>(a: A, b: B): [A, B] { return [a, b]; }
function mapOf<T>(a: T): Map<string, T> { const m = new Map<string, T>(); m.set("a", a); return m; }
async function later<T>(a: T): Promise<T[]> { return [a]; }
interface P { a: number; b?: string }
class M { wrap<T>(a: T): T[] { return [a]; } }
type Mixed = (number | string)[];
function show(r: Mixed): void { r.push("x"); console.log(r.join()); }
const yes = Math.max(1, 2) > 1;
function each<T>(a: T, f: (x: T) => void): T[] { f(a); return [a]; } const r: Mixed = each(1, (x: number) => { console.log(x); });
show(r);
//= 1
//= 1,x

//# level 4 a method implementation must accept the arguments supplied through its interface
class Animal { name: string = "animal"; }
class Dog extends Animal { bark(): string { return "woof"; } }
interface Handler { handle(a: Animal): string; }
class DogHandler implements Handler { handle(d: Dog): string { return d.bark(); } }
const h: Handler = new DogHandler(); console.log(h.handle(new Animal()));
//! Passing an argument outside the method's declared parameter type is not in Caldril at level 4. Accept every argument allowed by the exposed signature.

//# level 4 an alias of a derived array cannot accept base instances
class Animal { name: string = "animal"; }
class Dog extends Animal { bark(): string { return "woof"; } }
const dogs: Dog[] = [new Dog()];
const animals: Animal[] = dogs;
animals.push(new Animal()); console.log(dogs.length);
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is 'Dog[]' and the destination is 'Animal[]'. Write through the original type or make a separate copy.

//# alone the profile's assignability relation refuses what only TypeScript accepts
class Animal { name: string = "animal"; }
class Dog extends Animal { bark(): string { return "woof"; } }
const dogs: Dog[] = [new Dog()];
const animals: Animal[] = [new Animal()];
const r: { v: Animal[] }[] = dogs.map(d => ({ v: [d] }));
const w: { v: Animal[] }[] = dogs.map(d => ({ v: dogs }));
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is '{ v: Dog[]; }[]' and the destination is '{ v: Animal[]; }[]' at '[].v'. Expose a readonly view or copy the fields.
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is '{ v: Dog[]; }[]' and the destination is '{ v: Animal[]; }[]' at '[].v'. Expose a readonly view or copy the fields.

//# a list spread from sets and map values can be used only for reading lengths
class Animal { name: string = "animal"; }
class Dog extends Animal { bark(): string { return "woof"; } }
const dogs: Dog[] = [new Dog()];
const animals: Animal[] = [new Animal()];
const x = [...new Set([dogs]), animals];
const m = new Map<string, Dog[]>([["a", dogs]]);
const y = [...m.values(), animals];
console.log(x.length,y.length);
//= 2 2

//# a wider array annotation can be observed without writing
class Animal { name: string = "animal"; }
class Dog extends Animal { bark(): string { return "woof"; } }
const dogs: Dog[] = [new Dog()];
const animals: Animal[] = [new Animal()];
const view: Animal[] = dogs;
console.log(view.length);
//= 1

//# A tuple with an optional position retains the derived instance.
class Animal { name: string = "animal"; }
class Dog extends Animal { bark(): string { return "woof"; } }
const dogs: Dog[] = [new Dog()];
const animals: Animal[] = [new Animal()];
const p: [Dog, number?] = [new Dog()];
const q: [Animal, number?] = p;
console.log(q[0] === p[0], q.length);
//= true 1

//# the profile's assignability relation refuses what only TypeScript accepts
interface N { held: (number | string)[] } function f<T extends N>(box: T): void { box.held.push("a"); } const b: { held: number[] } = { held: [1] }; f(b);
//! Using '{ held: number[]; }' under the writable array constraint 'N' is not in Caldril at level 4. The call is unsafe because both would be one array, and what is written through the second type could be wrong for the first. Use a readonly array constraint or declare the array with the wider item type.

//# the profile's assignability relation refuses what only TypeScript accepts
async function main() { const t = await Promise.all([Promise.resolve(1), Promise.resolve(2)]); const xs: (number | string)[] = t; xs.push('x'); } await main();
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is '[number, number]' and the destination is '(string | number)[]'. Write through the original type or make a separate copy.

//# level 4 a number binding cannot stand in for an enum member
enum E { A, B }
function f(e: E): void {}
const n: number = 0;
f(n);
//! Using a number as an enum member is not in Caldril at level 4. Use a declared enum member.

//# arithmetic updates a numeric enum value
enum E { A, B }
let e: E = E.A;
e += 1;
console.log(e);
//= 1

//# the profile's assignability relation refuses what only TypeScript accepts
function keep<T>(items: T[]): T[] { return items; }
const numbers = [1, 2];
const both: (number | string)[] = keep(numbers);
both.push("bad");
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is 'number[]' and the destination is '(string | number)[]'. Write through the original type or make a separate copy.

//# level 4 a source object with the same method cannot create a native handle
/** @library a */ export interface A { get(): number; }
/** @library a */ export interface B { get(): number; }
interface Shape { get(): number; }
const a: A = { get() { return 1; } };
//! native-conversion

//# level 4 a native handle cannot satisfy a structural type parameter
/** @library a */ export interface A { get(): number; }
/** @library a */ export interface B { get(): number; }
interface Shape { get(): number; }
function g<T extends Shape>(t: T): number { return t.get(); }
function f(a: A): number { return g(a); }
//! native-conversion

//# level 4 a readonly property does not allow a source object to create a native handle
/** @library a */ export interface A { readonly id: string; }
const a: A = { id: 'x' };
//! native-conversion

//# the profile's assignability relation refuses what only TypeScript accepts
export interface Size { readonly w: number; }
/** @library gen */
export interface Arguments { readonly [name: string]: number | string | Size | undefined; }
/** @library gen */
export declare const Arguments: { fromEntries(entries: readonly (readonly [string, number | string | Size])[]): Arguments; };
/** @library gen */
export interface Numbers { readonly [name: string]: number; }
/** @library gen */
export declare const Numbers: { fromEntries(entries: readonly (readonly [string, number])[]): Numbers; };
/** @library gen */
export interface IPart { compose(args: Arguments, text?: string): string; sum(values?: Numbers): number; }
/** @library gen */
export declare const Generators: { compose(part: IPart, args: Arguments): string; };
/** @library gen */
export declare const Log: { note(text: string): void; };
const part = create<IPart>();
const open: Record<string, number> = { a: 1 }; const fixed = { a: 1 }; const all: Numbers[] = []; const m = new Map<string, Numbers>([['a', fixed]]);
//! native-conversion

//# the profile's assignability relation refuses what only TypeScript accepts
interface S { f(): void; }
/** @library a */ export interface A extends S { g(): void; }
//! native-interface-sealed
//! native-conversion

//# the profile's assignability relation refuses what only TypeScript accepts
/** @library a */
export interface Bag { readonly [name: string]: number | string | undefined; }
/** @library a */ export declare const Bag: { fromEntries(entries: readonly (readonly [string, number])[]): Bag; };
/** @library a */
export interface IPart { take(bag: Bag): void; }
create<IPart>().take({ a: 1 });
//! native-conversion

//# the profile's assignability relation refuses what only TypeScript accepts
/** @library a */
export interface Bag { readonly [name: string]: number | string | undefined; }
/** @library a */ export declare const Bag: { fromEntries(entries: readonly (readonly [string, number | string])[]): void; };
/** @library a */
export interface IPart { take(bag: Bag): void; }
create<IPart>().take({ a: 1 });
//! native-conversion

//# the profile's assignability relation refuses what only TypeScript accepts
/** @library sample.kernel
 * @version 2
 * @namespace Sample */
export interface INode { title(): string; }
/** @library sample.kernel
 * @version 2
 * @namespace Sample */
export interface IOwner { owner(): INode; }
/** @library sample.kernel
 * @version 2
 * @namespace Sample */
export interface IBody extends INode, IOwner { volume(): number; twin(): IBody; }
/** @library sample.kernel
 * @version 2
 * @namespace Sample */
export interface ISheet extends IBody {}
function f(bodies: IBody[]): INode[] { return bodies; }
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is 'IBody[]' and the destination is 'INode[]'. Expose a readonly view or copy the fields.

//# the profile's assignability relation refuses what only TypeScript accepts
const a = [[2, 1]].at(0);
const o = [[{ q: 1 }]].at(0);
const m = [[1, [2]] as (number | number[])[]].at(0);
const u = [[1] as unknown[]].at(0);
const r = (<T extends unknown[]>(x: T) => x.filter((y): y is { q: number } => true))([1]);
//! filter-unknown-test

//# level 4 a generic subclass cannot give unchecked access to an unknown element
interface P { x: number; name?: string }
class C { constructor(public n: number) {} }
class Node<T> { constructor(readonly value: T) {} }
class Leaf<T> extends Node<T> { leaf(): T { return this.value; } }
const xs: any[] = [1]; const ns: number[] = xs;
//! Accessing an object through `any` or `unknown` is not in Caldril at level 4. The source type is 'any[]' and the destination is 'number[]' at '[]'. Check the fields and construct a typed object.

//# the profile's assignability relation refuses what only TypeScript accepts
interface F { f(n: number | string): void } const x: F = { f(n: number) {} };
//! Assigning a method that accepts fewer values than callers may pass is not in Caldril at level 4. The source type is '{ f(n: number): void; }' and the destination is 'F' at 'f'. Match the method parameter types at the declaration.

//# the profile's assignability relation refuses what only TypeScript accepts
function f(n: number[]): void { } const o: { a: any[] } = { a: [1] }; f(o.a);
//! Accessing an object through `any` or `unknown` is not in Caldril at level 4. The source type is 'any[]' and the destination is 'number[]' at '[]'. Check the fields and construct a typed object.

//# A generic call whose result is held differently at its destination is made at the type arguments the destination needs, as if they were written.
function wrap<T>(a: T): T[] { return [a]; }
const r: (number | string)[] = wrap(1);
r.push("x");
console.log(r.join(","));
//= 1,x

//# level 3 TypeScript's type for the call does not change.
function wrap<T>(a: T): T[] { return [a]; }
const r = wrap(1) satisfies (number | string)[];
r.push(2);
console.log(r[0] + r[1]);
//= 3

//# A `K extends keyof E` selects an entry of a dictionary
function get<E extends Record<string, unknown>, K extends keyof E>(e: E, k: K): E[K] { return e[k]; }
const d: Record<string, number> = { a: 1 };
console.log(get(d, "a"));
//= 1

//# A stored `keyof E` of a dictionary type holds any of its keys, a number key as a number
class Counts<E extends Record<string, unknown>> {
    counts = new Map<keyof E, number>();
    last: keyof E | undefined;
    add<K extends keyof E>(k: K): number {
        const n = (this.counts.get(k) ?? 0) + 1;
        this.counts.set(k, n);
        this.last = k;
        return n;
    }
}
const c = new Counts<Record<string, number>>();
c.add("x");
console.log(c.add("x"), c.add("y"), c.last);
const d = new Counts<{ [name: string]: string }>();
d.add(5);
d.add("5");
for (const key of d.counts.keys()) console.log(key, typeof key);
function make<T extends Record<string, unknown>>() { return new Counts<T>(); }
console.log(make<Record<string, boolean>>().add("z"));
//= 2 1 y
//= 5 number
//= 5 string
//= 1

//# level 3 A key of the class's key type is stored beside undefined or null
class Seen<E extends Record<string, unknown>> {
    readonly list: (keyof E | null)[] = [];
    last: keyof E | undefined;
    see<K extends keyof E>(k?: K): void { this.last = k; this.list.push(k ?? null); }
}
const s = new Seen<{ a: number; b: string }>();
s.see("b");
s.see();
console.log(s.list[0], s.list[1], s.last);
//= b null undefined

//# level 3 A blank name is a member of a mapped type and of a copy of a readonly member
type Columns<E> = { [P in keyof E]: E[P][] };
function get<E, Q extends keyof E>(m: Columns<E>, q: Q): E[Q] { return m[q][0]; }
type Row = { "": number; "\n": string };
console.log(get<Row, "">({ "": [8], "\n": ["n"] }, ""), get<Row, "\n">({ "": [8], "\n": ["n"] }, "\n"));
interface I { "": number; readonly " ": string; "  "?: boolean }
const i: I = { "": 5, " ": "b" };
i[""]++;
const copy = { ...i, a: 1 };
console.log(copy[""], copy[" "], "  " in i);
//= 8 n
//= 6 b false

//# a method with a tab name remains callable
class K { "\t"(): number { return 1; } ""(): number { return 2; } }
console.log(new K()["\t"]());
//= 1

//# level 3 The members of a mapped type also depend on another type parameter
type Handlers<E, C> = { [K in keyof E]: (value: E[K], ctx: C) => string };
class Hub<E extends Record<string, unknown>, C> {
    constructor(readonly h: Handlers<E, C>, readonly c: C) {}
    emit<K extends keyof E>(k: K, v: E[K]): string { return this.h[k](v, this.c); }
}
type Row = { n: number; s: string };
const a = new Hub<Row, number>({ n: (v, c) => String(v + c), s: (v, c) => v + c }, 2);
const b = new Hub<Row, string>({ n: (v, c) => c.length + v + "!", s: (v, c) => v + c }, "abc");
console.log(a.emit("n", 1), a.emit("s", "q"), b.emit("n", 1), b.emit("s", "q"));
type Tagged<E, C> = { [K in keyof E]: C };
class Same<E extends Record<string, unknown>> {
    constructor(readonly a: Tagged<E, number>, readonly b: Tagged<E, string>) {}
    both<K extends keyof E>(k: K): string { return (this.a[k] + 1) + this.b[k].toUpperCase(); }
}
console.log(new Same<{ z: boolean }>({ z: 1 }, { z: "one" }).both("z"));
//= 3 q2 4! qabc
//= 2ONE

//# level 3 A tuple and an array hold a mapped type over a type parameter, beside another value and null
type Columns<E> = { [P in keyof E]: E[P][] };
function pair<E>(m: Columns<E>): [Columns<E>, number] { return [m, 1]; }
function join<E>(m: Columns<E> | null, n: Columns<E>): (Columns<E> | null)[] { return [m, n]; }
console.log(pair<Record<string, number>>({ a: [2] })[0].a[0], pair<{ a: number }>({ a: [3] })[1]);
const joined = join<{ a: string }>(null, { a: ["x"] });
console.log(joined[0] === null, joined[1]?.a[0]);
//= 2 1
//= true x

//# An optional member of a mapped type is an array after a test for undefined
type Listeners<E> = { [K in keyof E]?: ((x: E[K]) => void)[] };
class Emitter<E extends Record<string, unknown>> {
    constructor(private readonly all: Listeners<E>) {}
    on<K extends keyof E>(k: K, f: (x: E[K]) => void): void {
        const list = this.all[k];
        if (list === undefined) this.all[k] = [f]; else list.push(f);
    }
    emit<K extends keyof E>(k: K, x: E[K]): number {
        const list = this.all[k] ?? [];
        for (const f of list) f(x);
        return list.length;
    }
}
const open = new Emitter<Record<string, number>>({});
open.on("x", n => console.log(n + 1));
open.on("x", n => console.log(n * 2));
console.log(open.emit("x", 5), open.emit("y", 1));
const closed = new Emitter<{ s: string; n: number }>({});
closed.on("s", s => console.log(s.length));
console.log(closed.emit("s", "abc"), closed.emit("n", 1));
//= 6
//= 10
//= 2 0
//= 3
//= 1 0

//# An override returns the member of a mapped type that the method it overrides returns
type Boxed<E> = { [P in keyof E]: { value: E[P] } };
class Reader<E extends Record<string, unknown>> {
    constructor(readonly all: Boxed<E>) {}
    at<K extends keyof E>(k: K): Boxed<E>[K] { return this.all[k]; }
}
class Counter<E extends Record<string, unknown>> extends Reader<E> {
    reads = 0;
    override at<K extends keyof E>(k: K): Boxed<E>[K] { this.reads++; return this.all[k]; }
}
const counter = new Counter<{ n: number; s: string }>({ n: { value: 1 }, s: { value: "a" } });
console.log(counter.at("n").value + 1, counter.at("s").value, counter.reads);
//= 2 a 2

//# level 3 Generic code reads the members that the constraint of E gives each E[K]
interface Named { id: number; go(): string }
class A implements Named { constructor(public id: number) {} go(): string { return "A" + this.id; } }
class Store<E extends Record<string, Named>> {
    readonly ids = new Map<keyof E, number>();
    put<K extends keyof E>(k: K, v: E[K]): string { this.ids.set(k, v.id); v.id++; const { id } = v; return v.go() + id; }
}
const s = new Store<{ a: A }>();
console.log(s.put("a", new A(7)), s.ids.get("a"));
function text<E extends Record<string, string>, K extends keyof E>(v: E[K], k: K): string { return v.toUpperCase() + v.length; }
function sum<E extends Record<string, readonly number[]>, K extends keyof E>(v: E[K], k: K): number { let n = 0; for (const x of v) n += x; return n + v.map(x => x * 2)[0] + v[0] + v.length; }
function call<E extends Record<string, (x: number) => number>, K extends keyof E>(v: E[K], k: K): number { return v(4); }
function add<E extends Record<string, number>, K extends keyof E>(v: E[K], k: K): number { return v + 1; }
console.log(text<{ a: string }, "a">("abc", "a"), sum<{ a: number[] }, "a">([4, 5], "a"), call<{ a: (x: number) => number }, "a">(x => x + 1, "a"), add<{ a: number }, "a">(3, "a"));
type Boxed<E> = { [K in keyof E]: { v: E[K] } };
function boxed<E extends Record<string, { id: number }>, K extends keyof E>(m: Boxed<E>, k: K, more?: E[K]): number { return m[k].v.id + (more?.id ?? 100); }
console.log(boxed<{ a: { id: number; n: string } }, "a">({ a: { v: { id: 9, n: "x" } } }, "a"), boxed<Record<string, { id: number }>, string>({ z: { v: { id: 1 } } }, "z", { id: 2 }));
type Pair = { a: { id: number; p: string }; b: { id: number; q: number } };
function id<E extends Record<string, { id: number }>, K extends keyof E>(v: E[K], k: K): number { return v.id; }
console.log(id<Pair, "a" | "b">({ id: 3, p: "x" }, "a"), id<Pair, "a" | "b">({ id: 4, q: 1 }, "b"));
//= A88 7
//= ABC3 23 5 4
//= 109 3
//= 3 4

//# A test narrows an E[K]
class P { n = 2; }
function show<E, K extends keyof E>(v: E[K], k: K): string {
    if (typeof v === "string") return v.toUpperCase();
    if (v instanceof P) return "P" + v.n;
    return typeof v === "number" ? String(v + 1) : "?";
}
console.log(show<{ a: number }, "a">(3, "a"), show<{ a: string }, "a">("x", "a"), show<{ a: P }, "a">(new P(), "a"), show<{ a: boolean }, "a">(true, "a"));
interface Row { a: number; b: string }
function read<E extends Row, K extends keyof E>(e: E, k: K): string { const v = e[k]; return typeof v === "string" ? v.toUpperCase() : typeof v === "number" ? String(v + 1) : "?"; }
console.log(read({ a: 1, b: "x" }, "a"), read({ a: 1, b: "x" }, "b"));
//= 4 X P2 ?
//= 2 X

//# A value that may be missing is read at its constraint after a test
type Some<E> = { [K in keyof E]?: E[K] };
class Reader<E extends Record<string, { id: number }>> {
    constructor(readonly m: Some<E>) {}
    id<K extends keyof E>(k: K): number { const v = this.m[k]; return v ? v.id : -1; }
    twice<K extends keyof E>(k: K): number { const v = this.m[k]; if (v === undefined) return -1; const w = v; return w.id + v.id; }
}
const r = new Reader<{ a: { id: number }; b: { id: number } }>({ a: { id: 7 } });
console.log(r.id("a"), r.id("b"), r.twice("a"), r.twice("b"));
class Slot<T extends { id: number }> { v: T | null = null; id(): number { return this.v ? this.v.id : -1; } }
const slot = new Slot<{ id: number; z: string }>();
const before = slot.id();
slot.v = { id: 3, z: "" };
console.log(before, slot.id());
function kind<T>(e: T | undefined): string { const v = e; return typeof v === "number" ? "n" + (v + 1) : typeof v === "string" ? v.toUpperCase() : v === undefined ? "none" : "?"; }
console.log(kind(4), kind("a"), kind<string>(undefined), kind(true));
//= 7 -1 14 -1
//= -1 3
//= n5 A none ?

//# A key type may leave out the keys that are not strings, as `keyof E & string`
type Handlers<E> = { [K in keyof E]?: ((x: E[K]) => void)[] };
class Emitter<E> {
    constructor(readonly all: Handlers<E>) {}
    on<K extends keyof E & string>(k: K, f: (x: E[K]) => void): void { const list = this.all[k]; if (list) list.push(f); else this.all[k] = [f]; }
    emit<K extends string & keyof E>(k: K, x: E[K]): string { for (const f of this.all[k] ?? []) f(x); return k.length + k.toUpperCase(); }
}
const e = new Emitter<{ a: number; bb: string }>({});
e.on("a", x => console.log(x + 1));
e.on("bb", x => console.log(x.length));
console.log(e.emit("a", 1), e.emit("bb", "xyz"));
function only<E, K extends Extract<keyof E, string>>(v: E[K], k: K): string { return k + typeof v; }
console.log(only<{ a: number; 1: string }, "a">(1, "a"));
//= 2
//= 3
//= 1A 2BB
//= anumber

//# an indexed type argument can be read through its array object and callback bounds
function size<E extends Record<string, readonly (string | number)[]>, K extends keyof E>(v: E[K], k: K): number { return v.length; }
function hold<E extends Record<string, readonly (string | number)[]>, K extends keyof E>(v: E[K], k: K): E[K][] { return [v]; }
function kind<E extends Record<string, { v: string | number }>, K extends keyof E>(e: E[K], k: K): string { return typeof e.v; }
function run<E extends Record<string, (x: number) => unknown>, K extends keyof E>(e: E[K], k: K): string { return typeof e(1); }
hold<{ a: string[] }, "a">(["x"], "a");
console.log(size<{ a: string[] }, "a">(["x"], "a"));
console.log(kind<{ a: { v: number } }, "a">({ v: 1 }, "a"));
console.log(run<{ a: (x: number) => number }, "a">(x => x, "a"));
//= 1
//= number
//= number

//# An override that takes a union of keys whose members differ
type Boxed<E> = { [P in keyof E]: { value: E[P] } };
type Row = { n: number; s: string };
class Reader<E> {
    constructor(readonly all: Boxed<E>) {}
    at<K extends keyof E>(k: K): Boxed<E>[K] { return this.all[k]; }
    size<K extends keyof E>(k: K): number { return 0; }
}
class Counter<E> extends Reader<E> {
    reads = 0;
    override at<K extends keyof E>(k: K): Boxed<E>[K] { this.reads++; return super.at(k); }
    override size<K extends keyof E>(k: K): number { return super.size(k) + `${this.all[k].value === undefined}`.length; }
}
class Rows extends Counter<Row> { twice(k: keyof Row): number { return super.size(k) * 2; } }
function read(c: Reader<Row>, k: "n" | "s") { return c.at(k).value; }
const c = new Rows({ n: { value: 1 }, s: { value: "a" } });
console.log(read(c, "n"), read(c, "s"), c.reads, c.twice("s"));
const all: Reader<Row>[] = [new Reader<Row>(c.all), c];
for (const r of all) for (const k of ["n", "s"] as (keyof Row)[]) console.log(r.size(k));
//= 1 a 2 10
//= 0
//= 0
//= 5
//= 5

//# An override builds arrays of E[K] where the method that it overrides does not
type Row = { n: number; s: string };
abstract class Source<E> { abstract get<K extends keyof E>(k: K): E[K] | undefined; }
class None<E> extends Source<E> { override get<K extends keyof E>(k: K): E[K] | undefined { return undefined; } }
class Stored<E> extends None<E> {
    constructor(readonly m: { [K in keyof E]?: E[K] }) { super(); }
    override get<K extends keyof E>(k: K): E[K] | undefined {
        const found: E[K][] = [];
        const v = this.m[k];
        if (v !== undefined) found.push(v);
        return found.length === 0 ? undefined : found[0];
    }
}
class A<X, E> { has<K extends keyof E>(x: X, k: K): number { return 0; } }
class B<E> extends A<string, E> {
    constructor(readonly m: { [P in keyof E]: E[P][] }) { super(); }
    override has<K extends keyof E>(x: string, k: K): number { const l: E[K][] = this.m[k]; return l.length + x.length; }
}
const sources: Source<Row>[] = [new None<Row>(), new Stored<Row>({ n: 1 })];
for (const s of sources) console.log(s.get("n"), s.get("s"));
const a: A<string, Row> = new B<Row>({ n: [1], s: ["x", "y"] });
for (const k of ["n", "s"] as (keyof Row)[]) console.log(a.has("ab", k));
//= undefined undefined
//= 1 undefined
//= 3
//= 4

//# A generic class reads a member of a mapped type with 'as', over a closed object
type Getters<T> = { [K in keyof T as `get-${string & K}`]: () => T[K] };
class Reader<T> {
    constructor(readonly all: Getters<T>) {}
    read<K extends keyof Getters<T>>(k: K): Getters<T>[K] { return this.all[k]; }
}
const r = new Reader<{ a: number; b: string }>({ "get-a": () => 1, "get-b": () => "x" });
console.log(r.read("get-a")() + 1, r.read("get-b")(), Object.keys(r.all).join());
//= 2 x get-a,get-b

//# level 3 A generic class reads a mapped type with 'as' over a dictionary, and over one with named keys
type Getters<T> = { [K in keyof T as `get-${string & K}`]: T[K] };
class Reader<T> {
    constructor(readonly all: Getters<T>) {}
    read<K extends keyof Getters<T>>(k: K): Getters<T>[K] { return this.all[k]; }
}
const r = new Reader<{ [k: string]: number }>({ "get-z": 1, "get-a": 2 });
console.log(r.read("get-z") + 1, Object.keys(r.all).join(), r.all["get-a"]);
const n = new Reader<{ total: number; [k: string]: number }>({ "get-total": 5, "get-y": 6 });
console.log(n.read("get-total") + n.read("get-y"), Object.keys(n.all).join());
//= 2 get-z,get-a 2
//= 11 get-total,get-y

//# level 3 A mapped type with 'as' is itself the type argument of generic code that maps it, and Object.keys lists the result
type Prefixed<T> = { [K in keyof T as `x-${string & K}`]: T[K][] };
type Same<E> = { [P in keyof E]: E[P] };
function first<E, K extends keyof E>(e: Same<E>, k: K): E[K] { return e[k]; }
const p: Prefixed<{ a: number; b: string }> = { "x-a": [1], "x-b": ["q"] };
console.log(first<Prefixed<{ a: number; b: string }>, "x-a">(p, "x-a")[0] + 1, first<Prefixed<{ a: number; b: string }>, "x-b">(p, "x-b")[0]);
type Scores = { total: number; [k: string]: number };
const d: Prefixed<Scores> = { "x-total": [3], "x-m": [4, 5] };
console.log(first<Prefixed<Scores>, "x-total">(d, "x-total")[0], first<Prefixed<Scores>, "x-m">(d, "x-m").length, Object.keys(d).join());
type Columns<E> = { [P in keyof E]: E[P][] };
class Table<E extends Readonly<Record<string, unknown>>> { constructor(readonly f: Columns<E>) {} get<K extends keyof E>(k: K): Columns<E>[K] { return this.f[k]; } }
const t = new Table<Prefixed<{ a: number; b: string }>>({ "x-a": [[1, 2]], "x-b": [] });
console.log(t.get("x-a")[0].length, Object.keys(t.f).join());
const t2 = new Table<Prefixed<Scores>>({ "x-total": [[1]], "x-b": [] });
console.log(t2.get("x-total")[0][0], t2.get("x-b").length, Object.keys(t2.f).join());
//= 2 q
//= 3 2 x-total,x-m
//= 2 x-a,x-b
//= 1 0 x-total,x-b

//# Optional members mapped from a type with 'as' are tested in a generic class
type Prefixed<T> = { [K in keyof T as `x-${string & K}`]: T[K] };
class Emit<E extends Readonly<Record<string, unknown>>> {
  constructor(readonly h: { [K in keyof E]?: ((x: E[K]) => void)[] }) {}
  emit<K extends keyof E>(k: K, x: E[K]): number { const l = this.h[k]; if (l) for (const f of l) f(x); return l ? l.length : 0; }
}
const e = new Emit<Prefixed<{ a: number; b: string }>>({ "x-a": [n => console.log(n + 1)] });
console.log(e.emit("x-a", 1), e.emit("x-b", "s"));
//= 2
//= 1 0

//# level 3 A mapped type whose names after 'as' are a string pattern is a dictionary with such keys
type M = { [K in string as `get-${K}`]: number };
const m: M = { "get-a": 1 }; m["get-b"] = 2;
console.log(m["get-a"] + m["get-b"], Object.keys(m).join());
//= 3 get-a,get-b

//# A named key of a dictionary answers for itself whether it can be missing in a mapped type
type Opt = { a?: number; [k: string]: number | undefined };
type G<T> = { [K in keyof T as `g-${string & K}`]: T[K] };
class R<T> { constructor(readonly all: G<T>) {} read<K extends keyof G<T>>(k: K): G<T>[K] { return this.all[k]; } }
console.log(new R<Opt>({}).read("g-a") === undefined, new R<Opt>({ "g-b": 2 }).read("g-b"));
//= true 2

//# level 3 Generic code maps dictionaries with named keys, readonly ones and ones with key patterns
type Columns<E> = { [P in keyof E]: E[P][] };
type Same<E> = { [P in keyof E]: E[P] };
class Table<E extends Record<string, unknown>> {
  constructor(readonly f: Columns<E>) {}
  get<K extends keyof E>(k: K): Columns<E>[K] { return this.f[k]; }
}
type Scores = { total: number; [k: string]: number };
const t = new Table<Scores>({ total: [3], a: [1, 2] });
console.log(t.get("total")[0], t.get("a").length, Object.keys(t.f).join());
type Ids = { readonly name: string; readonly [k: string]: string | number };
class Ro<E extends Readonly<Record<string, unknown>>> { constructor(readonly f: Same<E>) {} get<K extends keyof E>(k: K): Same<E>[K] { return this.f[k]; } }
const u = new Ro<Ids>({ name: "nn", b: 1 });
console.log(u.get("name").length, u.get("b"));
type Opt = { a?: number; [k: `x-${string}`]: string };
class S<E> { constructor(readonly f: Same<E>) {} get<K extends keyof E>(k: K): Same<E>[K] { return this.f[k]; } }
const s = new S<Opt>({ "x-1": "v" });
console.log(s.get("a") === undefined, s.get("x-1").length);
function pick<E, K extends keyof E>(e: Same<E>, k: K): E[K] { return e[k]; }
console.log(pick<Scores, "total">({ total: 7 }, "total") + 1);
//= 3 2 total,a
//= 2 1
//= true 1
//= 8

//# A mapped type over a closed object with the caller's own type parameter as the other argument
type Pairs<E, C> = { [K in keyof E]: { v: E[K]; c: C } };
function f<E, C, K extends keyof E>(m: Pairs<E, C>, k: K): C { return m[k].c; }
function g<C>(c: C): C { return f<{ a: number }, C, "a">({ a: { v: 1, c } }, "a"); }
console.log(g("x"));
//= x

//# level 3 A mapped type over a dictionary type is a dictionary, read and written by a key of the type parameter
type Columns<E> = { [P in keyof E]: E[P][] };
class Table<E extends Record<string, unknown>> {
    constructor(readonly fields: Columns<E>) {}
    get<K extends keyof E>(key: K): E[K][] { return this.fields[key]; }
    replace<K extends keyof E>(key: K, values: E[K][]): void { this.fields[key] = values; }
}
const cols: Record<string, number[]> = { a: [1] };
const t = new Table<Record<string, number>>(cols);
t.get("a").push(2);
t.replace("b", [7]);
console.log(cols.a.join(), cols.b.join(), t.fields.b[0]);
const s = new Table<{ [k: string]: string }>({ a: ["x"] });
const c = new Table<{ a: boolean }>({ a: [true] });
console.log(s.get("a")[0].length, c.get("a")[0]);
//= 1,2 7 7
//= 1 true

//# A key that a mapped dictionary does not have gives undefined where the member type admits it
type Notes<E> = { [P in keyof E]?: { value: E[P] } };
class Book<E extends Record<string, unknown>> {
    constructor(readonly notes: Notes<E>) {}
    has<K extends keyof E>(key: K): boolean { return this.notes[key] !== undefined; }
    put<K extends keyof E>(key: K, value: E[K]): void { this.notes[key] = { value }; }
}
const b = new Book<Record<string, number>>({ a: { value: 1 } });
b.put("c", 2);
console.log(b.has("a"), b.has("b"), b.has("c"), Object.keys(b.notes).join());
//= true false true a,c

//# level 3 alone A key that a mapped dictionary does not have traps where the member type does not admit undefined
type Columns<E> = { [P in keyof E]: E[P][] };
function first<E, K extends keyof E>(m: Columns<E>, k: K): E[K] { return m[k][0]; }
console.log(first<Record<string, number>, string>({ q: [9] }, "r"));
//^ trap TypeMismatch: main.ts:2:74: expected an array

//# level 4 a readonly mapped column cannot become writable
type Columns<E> = { [P in keyof E]: E[P][] };
class Table<E extends Readonly<Record<string, unknown>>> {
    constructor(readonly fields: Columns<E>) {}
    put<K extends keyof E>(key: K, v: E[K][]): void { this.fields[key] = v; }
}
new Table<Readonly<Record<string, number>>>({ a: [1] }).put("a", [2]);
//! Treating a readonly member as writable is not in Caldril at level 4. Make a writable copy first.

//# A member of a mapped type that a union of keys selects is the union of the member types, for arrays and objects too
type Columns<E> = { [P in keyof E]: E[P][] };
type Boxed<E> = { [P in keyof E]?: { value: E[P] } };
type Row = { n: number; s: string; t: number };
class Table<E extends Record<string, unknown>> {
    constructor(readonly fields: Columns<E>, readonly boxes: Boxed<E>) {}
    get<K extends keyof E>(key: K): Columns<E>[K] { return this.fields[key]; }
    box<K extends keyof E>(key: K): Boxed<E>[K] { return (this.boxes[key]); }
    size<K extends keyof E>(key: K): number { return this.get(key).length; }
}
const t = new Table<Row>({ n: [1], s: ["x", "y"], t: [5] }, { n: { value: 1 }, s: { value: "q" } });
function count(k: "n" | "s"): number { return t.get(k).length; }
function text(k: "n" | "s" | "t"): string {
    const b = t.box(k);
    return b === undefined ? "none" : typeof b.value === "number" ? "number " + b.value : "text " + b.value;
}
console.log(count("n"), count("s"), text("n"), text("s"), text("t"));
t.get("n").push(3);
console.log(t.fields.n.join(), t.size("s"));
function column<E, K extends keyof E>(m: Columns<E>, k: K): Columns<E>[K] { return m[k]; }
const picked = column<Row, "n" | "s">(t.fields, "s");
console.log(picked === t.fields.s, typeof picked[0]);
//= 1 2 number 1 text q none
//= 1,3 2
//= true string

//# level 3 A function that does more with the member than return it takes a union of keys
type Columns<E> = { [P in keyof E]: E[P][] };
type Row = { n: number; s: string; b: boolean };
function first<E, K extends keyof E>(m: Columns<E>, k: K): E[K] { return m[k][0]; }
class Table<E> {
    constructor(readonly fields: Columns<E>) {}
    size<K extends keyof E>(k: K): number { return this.fields[k].length; }
    twice<K extends keyof E>(k: K): number { return this.size(k) * 2; }
    clear<K extends keyof E>(k: K, why: string): void { console.log(why, this.size(k)); this.fields[k].length = 0; }
    column<K extends keyof E>(k: K): Columns<E>[K] { const c = this.fields[k]; this.reads++; return c; }
    reads = 0;
}
const t = new Table<Row>({ n: [1], s: ["x", "y"], b: [true, false, true] });
const keys: (keyof Row)[] = ["n", "s", "b"];
function make() { console.log("make"); return t; }
function why(k: string) { console.log("why"); return "clear " + k; }
console.log(keys.map(k => t.twice(k)).join(), keys.map(k => first<Row, keyof Row>(t.fields, k)).join(), t.column(keys[1]).length, t.reads);
for (const k of keys) make().clear(k, why(k));
console.log(keys.map(k => t.size(k)).join());
//= 2,4,6 1,x,true 2 1
//= make
//= why
//= clear n 1
//= make
//= why
//= clear s 2
//= make
//= why
//= clear b 3
//= 0,0,0

//# level 4 a list selected by a union key must accept the appended value for every key
type Columns<E> = { [P in keyof E]: E[P][] };
type Row = { n: number; s: string };
function list<E, K extends keyof E>(m: Columns<E>, k: K): E[K][] { return m[k]; }
function add<E, K extends keyof E>(m: Columns<E>, k: K, v: E[K]): void { m[k].push(v); }
const m: Columns<Row> = { n: [1], s: ["x", "y"] };
function f(k: keyof Row) { list<Row, keyof Row>(m, k); add<Row, keyof Row>(m, k, "x"); }
f('n');console.log(m.n.join());
//! Writing through a key with different member types is not in Caldril at level 4. Select one writable key and pass a value of that member's type.

//# A field stores a key of a type parameter that has no constraint
class Sorter<T> {
    key: keyof T | undefined;
    readonly seen: (keyof T)[] = [];
    constructor(readonly first: keyof T) {}
    use(k: keyof T): void { this.key = k; this.seen.push(k); }
    is<K extends keyof T>(k: K): boolean { return this.key === k; }
}
interface P { n: number; name: string }
const s = new Sorter<P>("n");
s.use("name");
console.log(s.key, s.first, s.seen.join(), s.is("name"), s.is("n"));
const u = new Sorter<{ 1: string; b: number }>(1);
u.use("b");
console.log(typeof u.first, u.key);
const r = new Sorter<Record<string, number>>("a");
console.log(r.first, r.key);
type Column<T> = { key: keyof T; title: string };
function header<T>(cols: Column<T>[]): string { return cols.map(c => c.title).join("|"); }
console.log(header<P>([{ key: "n", title: "N" }, { key: "name", title: "Name" }]));
//= name n name true false
//= number b
//= a undefined
//= N|Name

//# A stored key is told apart by a test, as the keys of a member named by a number are numbers
class Held<T> {
    constructor(readonly k: keyof T) {}
    isA(): boolean { return this.k === "a"; }
    text(): string {
        const k = this.k;
        return typeof k === "string" ? k.toUpperCase() : typeof k === "number" ? "n" + (k + 1) : "symbol";
    }
}
type Mixed = { 1: string; a: number };
const one = new Held<Mixed>(1);
const a = new Held<Mixed>("a");
console.log(one.isA(), a.isA(), one.text(), a.text(), typeof one.k);
console.log(new Held<{ 1: string; 2: string }>(2).k + 1);
//= false true n2 A number
//= 3

//# An uninitialized optional key of an array starts undefined.
class Sorter<T> { key: keyof T | undefined; }
const s = new Sorter<number[]>(); console.log(s.key);
//= undefined

//# level 3 A dictionary type is a type argument of generic code that uses `E[K]`, which is the type of the dictionary's values
function pack<E, K extends keyof E>(key: K, payload: E[K]): E[K][] { return [payload]; }
const xs = pack<Record<string, number>, "external">("external", 42);
xs.push(1);
const name: string = "dyn";
console.log(xs.join(","), pack<{ [key: string]: string }, string>(name, "v")[0].length);
class Bus<E> {
    on<K extends keyof E>(key: K, value: E[K], f: (x: E[K]) => void): void { f(pack<E, K>(key, value)[0]); }
}
const bus = new Bus<Record<string, number | undefined>>();
bus.on("a", undefined, x => console.log(x));
bus.on("b", 3, x => console.log(x));
//= 42,1 1
//= undefined
//= 3

//# level 4 a list of indexed type arguments still needs a checked read
function pack<E, K extends keyof E>(key: K, payload: E[K]): E[K][] { return [payload]; }
console.log(pack<{ [key: string]: string }, number>(5, "x")[0]);
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.

//# A member name does not start with `<>`
const o = { "<>a": 1 };
console.log(o["<>a"]);
//! Declaring member '<>a' is not in Caldril at level 4. A member cannot be named '<>a'. Choose a name without the reserved '<>' prefix.

//# mapped key remapping, getter names use the closed type argument
type Getters<T> = { [K in keyof T as `get${Capitalize<string & K>}`]: () => T[K] };
function label(g: Getters<{ id: number; name: string }>): string {
    return g.getName() + g.getId();
}
console.log(label({ getId: () => 4, getName: () => "row" }));
//= row4

//# mapped key remapping, renames filters and expands keys
type Fields<T> = { -readonly [K in keyof T as K extends "skip" ? never :
    K extends string ? K | `get-${K}` : never]-?: T[K] };
type View = Fields<{ readonly x?: number; skip: boolean; y: string }>;
function change(v: View): string {
    v["get-x"] += 2;
    return v["get-y"] + v["get-x"];
}
const v: View = { x: 1, "get-x": 3, y: "a", "get-y": "b" };
console.log(change(v));
//= b5

//# Where a value needs a layout, the checker must resolve the output keys to a finite set of string or numeric literal property names.
type M = { [K in "a" | "b" as K extends "a" ? "x" : 1]: number };
const m: M = { x: 1, 1: 2 };
console.log(m.x, m[1]);
//= 1 2

//# A union of output keys contributes each name
type M = { [K in "a" as K | "b"]: number };
const m: M = { a: 1, b: 2 };
console.log(m.a, m.b);
//= 1 2

//# names after 'as' may depend on a type parameter, and the value goes through functions and classes unchanged
type Getters<T> = { [K in keyof T as `get${Capitalize<string & K>}`]: () => T[K] };
function same<T>(g: Getters<T>): Getters<T> { return g; }
function relay<U>(g: Getters<U>): Getters<U> { return same<U>(g); }
class Holder<T> { constructor(readonly g: Getters<T>) {} pair<U>(other: Getters<U>): [Getters<T>, Getters<U>] { return [this.g, other]; } }
const g: Getters<{ id: number; name: string }> = { getId: () => 4, getName: () => "row" };
const r = relay<{ id: number; name: string }>(g);
console.log(r === g, r.getName() + r.getId());
const held = new Holder<{ id: number; name: string }>(g);
console.log(held.g === g, held.pair<{ on: boolean }>({ getOn: () => true })[1].getOn());
//= true row4
//= true true

//# a member of such a type is selected by a key parameter, read, written and passed on
type Getters<T> = { [K in keyof T as `get${Capitalize<string & K>}`]: () => T[K] };
function read<T, K extends keyof Getters<T>>(g: Getters<T>, k: K): Getters<T>[K] { return g[k]; }
function put<T, K extends keyof Getters<T>>(g: Getters<T>, k: K, v: Getters<T>[K]): void { g[k] = v; }
function over<T, K extends keyof Getters<T>>(g: Getters<T>, k: K): Getters<T>[K] { return read<T, K>(g, k); }
type R = { id: number; name: string };
const g: Getters<R> = { getId: () => 4, getName: () => "row" };
put<R, "getId">(g, "getId", () => 9);
console.log(read<R, "getId">(g, "getId")() + 1, over<R, "getName">(g, "getName")() + "!");
//= 10 row!

//# an array of keys selects members, and maps and optional results hold such a type
type On<T> = { [K in keyof T as `on${string & K}`]: T[K] };
function pick<T, K extends keyof On<T>>(x: On<T>, ks: K[]): On<T>[K][] { return ks.map(k => x[k]); }
console.log(pick<{ a: number; b: number }, "ona" | "onb">({ ona: 1, onb: 2 }, ["onb", "ona"]).join());
class Table<T> { items = new Map<string, On<T>>(); put(k: string, x: On<T>): this { this.items.set(k, x); return this; } get(k: string): On<T> | undefined { return this.items.get(k); } }
const t = new Table<{ a: number }>().put("k", { ona: 8 });
console.log(t.get("k")?.ona, t.get("z") === undefined);
//= 2,1
//= 8 true

//# names that depend on two type parameters, on the parameter's own keys, or are left out by one
type Prefixed<T, P extends string> = { [K in keyof T as `${P}${string & K}`]: T[K] };
type On<K extends string> = { [P in K as `on${P}`]: number };
type Without<T, U> = { [K in keyof T as K extends keyof U ? never : K]: T[K] };
function f<T, P extends string>(x: Prefixed<T, P>): Prefixed<T, P> { return x; }
function g<K extends string>(x: On<K>): On<K> { return x; }
function h<T, U>(x: Without<T, U>): Without<T, U> { return x; }
console.log(f<{ a: number }, "my_">({ my_a: 5 }).my_a, g<"A" | "B">({ onA: 1, onB: 2 }).onB, h<{ a: number; b: number }, { b: string }>({ a: 4 }).a);
//= 5 2 4

//# two keys given one name by a type parameter make one member of both types
type Joined<T> = { [K in keyof T as "value"]: T[K] };
function f<T>(x: Joined<T>): Joined<T> { return x; }
const v = f<{ a: number; b: string }>({ value: 1 });
console.log(v.value);
v.value = "two";
console.log(v.value);
//= 1
//= two

//# readonly and optional members of such a type keep their meaning
type Opt<T> = { readonly [K in keyof T as K | "all"]?: T[K] };
function f<T>(x: Opt<T>): Opt<T> { return x; }
const r = f<{ a: number; b: string }>({ all: "x", a: 2 });
console.log(r.all, r.a ?? 0, r.b ?? "none");
//= x 2 none

//# a remapped key can be read through a generic constraint
type On<T> = { [K in keyof T as `on${string & K}`]: T[K] };
function get<T extends { a: number }>(x: On<T>): number { return x.ona; }
console.log(get<{ a: number }>({ ona: 1 }));
//= 1

//# a remapped key can be destructured through a generic constraint
type On<T> = { [K in keyof T as `on${string & K}`]: T[K] };
function get<T extends { a: number }>(x: On<T>): number { const { ona } = x; return ona; }
console.log(get<{ a: number }>({ ona: 1 }));
//= 1

//# level 3 A generic function whose parameter is a mapped type with 'as' is stored as a value
type On<T> = { [K in keyof T as `on${string & K}`]: T[K] };
const f = <T>(x: On<T>): On<T> => x;
function same<T>(x: On<T>): On<T>[] { return [x, x]; }
const all: Record<string, <T>(x: On<T>) => On<T>[]> = { same };
console.log(f<{ a: number }>({ ona: 1 }).ona, all["same"]<{ b: string }>({ onb: "q" })[1].onb);
//= 1 q

//# level 3 A generic function that selects a member by its key is stored as a value
type Columns<E> = { [P in keyof E]: E[P][] };
type Row = { n: number; s: string };
type Pick = <E, K extends keyof E>(m: Columns<E>, k: K) => E[K];
function last<E, K extends keyof E>(m: Columns<E>, k: K): E[K] { return m[k][m[k].length - 1]; }
function size<E, K extends keyof E>(m: Columns<E>, k: K): number { return m[k].length; }
const m: Columns<Row> = { n: [1, 2], s: ["x"] };
const picks: Pick[] = [last, <E, K extends keyof E>(m: Columns<E>, k: K): E[K] => m[k][0]];
function via<E, K extends keyof E>(m: Columns<E>, get: Pick, k: K): E[K][] { return [get(m, k)]; }
const lib = { last, size };
console.log(picks.map(p => p(m, "n") + 1).join(), via(m, picks[0], "s")[0], lib.last(m, "s"));
for (const k of ["n", "s"] as (keyof Row)[]) console.log(picks[0](m, k), lib.size(m, k));
//= 3,2 x x
//= 2 2
//= x 1

//# A property, a parameter and a method of an interface take a key and a value of its member
type Row = { n: number; s: string };
type Setter<E> = <K extends keyof E>(k: K, v: E[K]) => void;
interface Props { value: Row; set: Setter<Row>; reset?: <K extends keyof Row>(k: K) => Row[K][]; }
interface Store<E> { get<K extends keyof E>(k: K): E[K]; set<K extends keyof E>(k: K, v: E[K]): void; }
class Form<E> { constructor(readonly on: <K extends keyof E>(k: K, v: E[K]) => void) {} set<K extends keyof E>(k: K, v: E[K]) { this.on(k, v); } }
class Rows implements Store<Row> {
    row: Row = { n: 1, s: "x" };
    get<K extends keyof Row>(k: K): Row[K] { return this.row[k]; }
    set<K extends keyof Row>(k: K, v: Row[K]): void { console.log("set", k, v); }
}
const log: string[] = [];
const props: Props = { value: { n: 1, s: "x" }, set: <K extends keyof Row>(k: K, v: Row[K]) => { const all: Row[K][] = [v]; log.push(k + all.length + String(v)); } };
props.set("n", 5); props.set("s", "q" + props.value.s);
console.log(log.join(), props.reset?.("n").length);
const form = new Form<Row>(props.set);
form.set("n", 4);
const store: Store<Row> = new Rows();
store.set("n", store.get("n") + 1);
console.log(log.length, store.get("s"));
//= n15,s1qx undefined
//= set n 2
//= 3 x

//# A generic function that stores keys of its type parameter is stored as a value
function has<T>(ks: (keyof T)[], k: keyof T): boolean { return ks.includes(k); }
const h = has;
const all: (<T>(ks: (keyof T)[], k: keyof T) => boolean)[] = [has];
console.log(h<{ a: number }>(["a"], "a"), all[0]<{ a: number; b: string }>(["a"], "b"));
//= true false

//# level 4 a typed alias preserves the key and value contract of a column write
// spec: CMP-HIL-007(2)
type Columns<E> = { [P in keyof E]: E[P][] };
type Row = { n: number; s: string };
function size<E, K extends keyof E>(m: Columns<E>, k: K): number { return m[k].length; }
function put<E, K extends keyof E>(m: Columns<E>, k: K, v: E[K]): void { m[k].push(v); }
const g: <E, K extends keyof E>(m: Columns<E>, k: K) => number = size;
const p: <E, K extends keyof E>(m: Columns<E>, k: K, v: E[K]) => void = put;
function f(m: Columns<Row>, k: keyof Row) { p(m, k, "x"); }
f({n:[1],s:[]},'n');
//! Writing through a key with different member types is not in Caldril at level 4. Select one writable key and pass a value of that member's type.

//# level 4 A stored generic writer must check every possible column type
// spec: CMP-HIL-006(15)
type Columns<E> = { [P in keyof E]: E[P][] };
type Row = { n: number; s: string };
function size<E, K extends keyof E>(m: Columns<E>, k: K): number { return m[k].length; }
function put<E, K extends keyof E>(m: Columns<E>, k: K, v: E[K]): void { m[k].push(v); }
const g: <E, K extends keyof E>(m: Columns<E>, k: K) => number = size;
const p: <E, K extends keyof E>(m: Columns<E>, k: K, v: E[K]) => void = put;
function f(m: Columns<Row>, k: keyof Row) { p(m, k, "x"); }
//! Writing through a key with different member types is not in Caldril at level 4. Select one writable key and pass a value of that member's type.

//# Object.keys lists the members of a mapped type in generic code, whatever the type argument is
type Columns<E> = { [P in keyof E]: E[P][] };
type Some<E> = { [P in keyof E]?: E[P] };
type On<E> = { [P in keyof E as `on${string & P}`]: E[P] };
type AB = { a: number; b: string };
class Table<E> { constructor(readonly m: Columns<E>) {} names(): string[] { return Object.keys(this.m); } }
function some<E>(m: Some<E>): number { return Object.keys(m).length; }
function on<E>(m: On<E>): string { return Object.keys(m).join(); }
const names = <E,>(m: Columns<E>): string => Object.keys(m).join();
const ab: Columns<AB> = { b: ["x"], a: [1] };
console.log(new Table<AB>(ab).names().join(), names<{ c: number }>({ c: [] }), names<Record<string, number>>({ z: [], y: [1] }));
console.log(some<AB>({ b: "x" }), some<AB>({}), on<AB>({ ona: 1, onb: "q" }));
//= b,a c z,y
//= 1 0 ona,onb

//# Object.keys in generic code lists the members of the type argument, also for an object that is seen as two types of the map
type Columns<E> = { [P in keyof E]: E[P][] };
type AB = { a: number; b: string };
function names<E>(m: Columns<E>): string { return Object.keys(m).join(); }
const ab: Columns<AB> = { b: ["x"], a: [1] };
const a: Columns<{ a: number }> = ab;
console.log(names<AB>(ab), names<{ a: number }>(a));
//= b,a b,a

//# A mapped type over an object type with a type parameter of the caller, read and written by a key
type Rules<T, C> = { [K in keyof T]: (value: T[K], context: C) => boolean };
function check<T, C, K extends keyof T>(rules: Rules<T, C>, key: K, value: T[K], context: C): boolean { return rules[key](value, context); }
function both<C>(rules: Rules<{ size: number; name: string }, C>, context: C, name: string): string {
    return `${check(rules, "size", 5, context)} ${check(rules, "name", name, context)}`;
}
class Box { constructor(readonly n: number) {} }
console.log(both({ size: (v, l: number) => v < l, name: (v, l) => v.length === l }, 9, "abc"));
console.log(both({ size: (v, l: string) => `${v}` === l, name: (v, l) => v === l }, "5", "5"));
console.log(both({ size: (v, l: Box) => v < l.n, name: (v, l) => v.length < l.n }, new Box(2), "a"));
type Pairs<A, B> = { [K in keyof A]: { v: A[K]; other: B } };
function other<A, B, K extends keyof A>(a: Pairs<A, B>, k: K): B { return a[k].other; }
function set<A, B, K extends keyof A>(a: Pairs<A, B>, k: K, v: A[K], other: B): void { a[k] = { v, other }; }
function via<C>(c: C, d: C): C[] {
    const p: Pairs<{ a: number; b: string }, C> = { a: { v: 1, other: c }, b: { v: "x", other: c } };
    set(p, "b", "y", d);
    return [other(p, "a"), other(p, "b"), p.b.other];
}
console.log(via(1, 2), via("p", "q"), via<number | null>(null, 3), via([1], [2]));
class Table<T, C> { constructor(readonly rules: Rules<T, C>) {} test<K extends keyof T>(k: K, v: T[K], c: C): boolean { return this.rules[k](v, c); } }
function table<C>(c: C, f: (v: number, c: C) => boolean): boolean { return new Table<{ n: number }, C>({ n: f }).test("n", 3, c); }
console.log(table(3, (v, c) => v === c), table("3", (v, c) => v === 3 && c === "4"));
//= true false
//= true true
//= false true
//= [1, 2, 2] ["p", "q", "q"] [null, 3, 3] [[1], [2], [2]]
//= true false

//# a mapped generic wrapper can be nested under a second generic type
type Pairs<A, B> = { [K in keyof A]: { v: A[K]; other: B } };
function count<A, B>(a: Pairs<A, B>): Pairs<A, B>[] { return [a]; }
function open<A, C>(a: Pairs<A, C>): number { return count<A, C>(a).length; }
function via<C>(c: C): number { return count<{ a: C }, C>({ a: { v: c, other: c } }).length; }
console.log(open<{ n: number }, string>({ n: { v: 1, other: "a" } }), via("x"));
//= 1 1

//# A numeric key indexes a string dictionary.
const tag = Symbol("t");
interface P { n: number; [tag]: string }
class Sorter<T> { constructor(readonly by: keyof T) {} }
const s = new Sorter<P>("n");
function get<E, K extends keyof E>(m: { [Q in keyof E]: E[Q] }, k: K): E[K] { return m[k]; }
const d: { [k: string]: number } = { "1": 5 };
console.log(s.by, get(d, 1));
//= n 5

//# level 3 The type argument of a mapped type is inferred from the object that is given
type Boxed<E> = { [P in keyof E]: { value: E[P] } };
type Fns<E> = { [P in keyof E]: () => E[P] };
class Form<E> { constructor(readonly m: Boxed<E>) {} get<K extends keyof E>(k: K): E[K] { return this.m[k].value; } }
function run<E, K extends keyof E>(m: Fns<E>, k: K): E[K] { return m[k](); }
function names<E>(m: Boxed<E>): string { return Object.keys(m).join(); }
function none<E>(m: Boxed<E>): E[] { return []; }
const form = new Form({ n: { value: 1 }, p: { value: { x: 2 } } });
console.log(form.get("n") + form.get("p").x, names(form.m), run({ a: () => 1, b: () => "x" }, "b"));
const list = none(form.m);
list.push({ n: 3, p: { x: 4 } });
const all: { n: number; p: { x: number } }[] = list;
console.log(all[0].p.x + list[0].n);
//= 3 n,p x
//= 7

//# level 3 An overloaded method takes a key and a value of its member, beside Object.keys of the same field
type Boxed<E> = { [P in keyof E]: { value: E[P] } };
class Form<E> {
    constructor(readonly m: Boxed<E>) {}
    value<K extends keyof E>(k: K): E[K];
    value<K extends keyof E>(k: K, next: E[K]): E[K];
    value<K extends keyof E>(k: K, next?: E[K]): E[K] { if (next !== undefined) this.m[k].value = next; return this.m[k].value; }
    names(): string[] { return Object.keys(this.m); }
}
const f = new Form<{ n: number; s: string }>({ n: { value: 1 }, s: { value: "x" } });
console.log(f.value("n", 5) + 1, f.value("s"), f.names().join());
//= 6 x n,s

//# level 3 A stored function that selects by a key, for…in and the rest of a pattern with a mapped type
type Columns<E> = { [P in keyof E]: E[P][] };
type Row = { n: number; s: string };
function pick<E, K extends keyof E>(m: Columns<E>, k: K): E[K] { return m[k][0]; }
const m: Columns<Row> = { n: [1], s: ["x"] };
const { n, ...rest } = m;
let out = "";
for (const k of Object.keys(m)) { out += k; for (const x of Object.keys(rest)) out += x; }
const g = pick;
console.log(out, g(m, "n") + n.length, pick(rest, "s"));
//= nsss 2 x

//# A stored function with a key in a `let` without a type, called by the functions of a mapped type with as
type Row = { n: number; s: string };
type Setter<E> = <K extends keyof E>(k: K, v: E[K]) => void;
type On<E> = { [P in keyof E as `on${string & P}`]?: (v: E[P]) => void };
let last;
const set: Setter<Row> = <K extends keyof Row>(k: K, v: Row[K]) => { console.log(k, v); };
last = set;
last("n", 2);
const on: On<Row> = { ons: v => set("s", v + "!") };
on.ons?.("q");
function names<E>(o: On<E>): string { return Object.keys(o).join(); }
console.log(names<Row>(on));
//= n 2
//= s q!
//= ons

//# level 2 Refused for declaring getters or setters in object literals — An override that selects by a key, called with a union of keys in a get accessor of a literal
type Row = { n: number; s: string[] };
class A { row: Row = { n: 1, s: ["x"] }; get<K extends keyof Row>(k: K): Row[K] { return this.row[k]; } }
class B extends A { override get<K extends keyof Row>(k: K): Row[K] { const all = [super.get(k)]; return all[0]; } }
function read(a: A, k: "n" | "s") { return a.get(k); }
const o = { a: new B() as A, get first() { return read(this.a, "s"); } };
console.log(o.first, read(o.a, "n"));
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# A library's function lists the keys of an open mapped type of the program's
import { names } from "Lib/lib.ts";
console.log(names({ b: [1], a: ["x"] }).join(), names<{ q?: number }>({}).length);
//@ Lib/lib.ts
export type Columns<E> = { [P in keyof E]: E[P][] };
export function names<E>(m: Columns<E>): string[] { return Object.keys(m); }
//= b,a 0

//# level 3 Object.values of an open mapped type gives its members, and for…in goes through the names
type Columns<E> = { [P in keyof E]: E[P][] };
function values<E>(m: Columns<E>): number { return Object.values(m).length; }
function loop<E>(m: Columns<E>): void { for (const k of Object.keys(m)) console.log("k"); }
const c: Columns<{ a: number; b: string }> = { a: [1], b: [] }; console.log(values(c), values<{ a: number }>({ a: [] })); loop(c);
//= 2 1
//= k
//= k

//# level 3 A method of an interface gives a container of the interface's type parameter and its own
interface Or<A> { with<B>(b: B): [A, B][] }
class N implements Or<number> { with<B>(b: B): [number, B][] { return [[7, b]]; } }
const o: Or<number> = new N();
const r = o.with("x"); const [a, b] = r[0]; console.log(a + 1, b.toUpperCase(), r.length);
const s = o.with(5); s.push([1, 2]); console.log(s.map(([p, q]) => p * q).join());
//= 8 X 1
//= 35,2

//# level 3 Generic code makes such an object and calls the method through the interface
interface Or<A> { with<B>(b: B): [A, B][] }
function make<A>(a: A): Or<A> { return { with<B>(b: B): [A, B][] { return [[a, b]]; } }; }
const r = make("k").with(3); r[0][1] += 1; console.log(r[0][0], r[0][1]);
const q = make(1).with(3); q[0][1] += 1; console.log(q[0][0] + q[0][1]);
//= k 4
//= 5

//# level 3 What the method of the interface gives, whatever type the interface has
interface Or<A> { with<B>(b: B): [A, B][] }
function make<A>(a: A): Or<A> { return { with<B>(b: B): [A, B][] { return [[a, b]]; } }; }
console.log(make<unknown>(1).with("p")[0][1], make<string | number>(2).with("r")[0].length, make<string | undefined>(undefined).with(true)[0][0]);
//= p 2 undefined

//# A generic function calls it where the interface's type parameter is its own
interface Bag<A> { put<B>(xs: [A, B][]): number; or<B>(b: B): (A | B)[] }
class S implements Bag<string> { put<B>(xs: [string, B][]): number { return xs.length; } or<B>(b: B): (string | B)[] { return ["s", b]; } }
function f<A>(bag: Bag<A>, a: A): number { bag.put([[a, 1]]); return bag.put([[a, "x"], [a, "y"]]) + bag.or(true).length; }
console.log(f(new S(), "q")); console.log(f<string>(new S(), "q"), new S().or("t").join());
//= 4
//= 4 s,t

//# level 3 The class's method has the type that the interface has there
interface Bag<A> { id<B>(b: B, a: A): [A, B][] }
class S implements Bag<string> { id<B>(b: B, a: string): [string, B][] { return [[a, b]]; } }
class U implements Bag<string | number> { id<B>(b: B, a: string | number): [string | number, B][] { return [[a, b]]; } }
function f<A>(bag: Bag<A>, a: A): A { return bag.id(1, a)[0][0]; }
console.log(f(new S(), "q"), f(new U(), 4), f(new U(), "z")); 
//= q 4 z

//# level 3 A stored generic function gives a container of T | undefined
interface P { opt<B>(b: B): (B | undefined)[] }
const p: P = { opt<B>(b: B): (B | undefined)[] { return [b, undefined]; } };
const n = p.opt(4); const t = p.opt("u"); console.log(n[0]! + 1, n[1], t[0]!.length, t[1]);
//= 5 undefined 1 undefined

//# level 3 A list of generic functions that give tuples
function pair<T>(x: T): [T, number][] { return [[x, 1]]; }
const fs: (<T>(x: T) => [T, number][])[] = [pair, <T>(x: T): [T, number][] => [[x, 2]]];
for (const g of fs) console.log(g("a")[0][0], g(5)[0][0] + g(5)[0][1]);
//= a 6
//= a 7

//# level 3 The library calls such a function
function wrap<T>(x: T): (T | undefined)[] { return [x, undefined]; }
const w = wrap; console.log([1, 2].map(w).map(l => l.length).join(), ["a"].map(wrap)[0][0]);
//= 2,2 a

//# A container that only the body of a stored function has
interface I { n<B>(b: B): number }
class C implements I { n<B>(b: B): number { const a: [number, B][] = [[1, b]]; return a[0][0] + a.length; } }
const i: I = new C(); console.log(i.n("x"), i.n(2));
//= 2 2

//# A function declaration with such a container is a value
function f<T>(x: T): number { const a: (T | undefined)[] = [x, undefined]; return a.length; }
const g = [f]; console.log(g[0](1), g[0]("x"));
//= 2 2

//# level 3 The method gives an instance of a class that needs more than its type argument
class Box<T> { all: (T | undefined)[] = []; constructor(t: T) { this.all.push(t, undefined); } }
interface M { box<B>(b: B): Box<B> }
const m: M = { box<B>(b: B): Box<B> { return new Box<B>(b); } };
class C implements M { box<B>(b: B): Box<B> { return new Box<B>(b); } }
const c: M = new C();
console.log(m.box(3).all[0]! + 1, c.box("x").all[0]!.length, c.box(4).all.length);
//= 4 1 2

//# An instance of such a class in the body alone
class Box<T> { all: (T | undefined)[] = []; constructor(t: T) { this.all.push(t, undefined); } }
interface M { box<B>(b: B): number }
const m: M = { box<B>(b: B): number { return new Box<B>(b).all.length; } };
class C implements M { box<B>(b: B): number { return new Box<B>(b).all.length; } }
const c: M = new C(); const h = <B>(b: B): number => new Box<B>(b).all.length; const hs = [h];
console.log(new Box<number>(1).all.length, m.box(3), c.box("x"), hs[0](1));
//= 2 2 2 2

//# alone Maps, sets and promises of a join behind an interface
interface M { m<B>(b: B): Map<string, B | number>; s<B>(b: B): Set<B | undefined>; p<B>(b: B): Promise<[B, string]> }
class C implements M {
  m<B>(b: B): Map<string, B | number> { return new Map<string, B | number>([["a", b], ["n", 1]]); }
  s<B>(b: B): Set<B | undefined> { return new Set<B | undefined>([b, undefined]); }
  async p<B>(b: B): Promise<[B, string]> { return [b, "p"]; }
}
const c: M = new C(); console.log(c.m("q").get("a"), c.m(2).get("a"), c.s(1).has(1), c.s("w").size);
const v = await c.p(8); console.log(v[0], v[1]);
//= q 2 true 2
//= 8 p

//# level 3 A callback that takes a container of a join
interface M { each<B>(xs: B[], f: (x: B | undefined, i: number) => void): void; over<B>(f: (xs: [B, number][]) => B, b: B): B }
class C implements M { each<B>(xs: B[], f: (x: B | undefined, i: number) => void): void { for (let i = 0; i < 2; i++) f(i < xs.length ? xs[i] : undefined, i); }
 over<B>(f: (xs: [B, number][]) => B, b: B): B { return f([[b, 1]]); } }
const c: M = new C(); c.each(["a"], (x, i) => console.log(x, i)); c.each([5], (x, i) => console.log(x, i));
console.log(c.over(xs => xs[0][0] + "!", "z"), c.over(xs => xs[0][0] + xs[0][1], 4));
//= a 0
//= undefined 1
//= 5 0
//= undefined 1
//= z! 5

//# The method's body calls other generic functions and captures
function rep<T>(x: T, y: T | undefined): (T | undefined)[] { return [x, y]; }
interface M<A> { two<B>(b: B): (A | B)[]; r<B>(b: B): (B | undefined)[] }
function mk<A>(a: A): M<A> { const kept: A[] = [a]; return { two<B>(b: B): (A | B)[] { const out: (A | B)[] = [...kept]; out.push(b); return out; }, r<B>(b: B): (B | undefined)[] { return rep(b, undefined); } }; }
const m = mk(1); console.log(m.two("s").join(), m.two(2).map(x => x + 1).join(), m.r("k").length, m.r(3)[0]);
function use<X, Y>(m: M<X>, y: Y): (X | Y)[] { return m.two(y); }
console.log(use(m, "t").join(), use(m, 9).map(x => x * 2).join());
//= 1,s 2,3 2 3
//= 1,t 2,18

//# A subclass overrides the method behind the interface
interface Or<A> { with<B>(b: B): [A, B][] }
class N implements Or<number> { with<B>(b: B): [number, B][] { return [[7, b]]; } }
class M extends N { override with<B>(b: B): [number, B][] { return [[8, b], [9, b]]; } }
const os: Or<number>[] = [new N(), new M()]; for (const o of os) console.log(o.with("x").length, o.with(1).map(([a, b]) => a + b).join());
//= 1 8
//= 2 9,10

//# level 3 An optional method of such a type
interface Or<A> { with?<B>(b: B): [A, B][] }
class N implements Or<number> { with<B>(b: B): [number, B][] { return [[7, b]]; } }
const o: Or<number> = new N(); console.log(o.with?.("x")[0][1], o.with!(2)[0][1]);
//= x 2

//# level 3 The method taken from an object
interface Or<A> { with<B>(b: B): [A, B][] }
class N { with<B>(b: B): [string, B][] { return [["s", b]]; } }
const g = new N().with; console.log(g(1)[0][1]);
const l: Or<string>[] = [new N(), { with: g }]; console.log(l.map(o => o.with(true)[0][0]).join());
//= 1
//= s,s

//# level 3 A constraint on the method's type parameter
interface Bag<A> { id<B extends { n: number }>(b: B, a: A): [A, B][] }
class S implements Bag<string> { id<B extends { n: number }>(b: B, a: string): [string, B][] { return [[a + b.n, b]]; } }
function f<A>(bag: Bag<A>, a: A): A { const r = bag.id({ n: 1, k: "k" }, a); console.log(r[0][1].k); return r[0][0]; }
console.log(f(new S(), "q"));
//= k
//= q1

//# level 3 A generic class keeps such an object
interface Or<A> { with<B>(b: B): [A, B][] }
class Holder<A> { constructor(private readonly o: Or<A>) {} go<C>(c: C): number { return this.o.with(c).length; } s(): [A, string][] { return this.o.with("s"); } }
const h = new Holder<number>({ with<B>(b: B): [number, B][] { return [[1, b]]; } }); console.log(h.go(true), h.go(1), h.s()[0][1], h.s()[0][0] + 1);
//= 1 1 s 2

//# level 3 A type alias for such a function
type Join<A> = <B>(b: B) => (A | B)[];
const j = <A>(a: A): Join<A> => <B>(b: B): (A | B)[] => [a, b];
const k = j(1); console.log(k(2).map(x => x + 1).join(), k("x").join(), k(null)[1]);
const byName: Record<string, Join<string>> = { a: j("s") }; console.log(byName["a"]!("t").map(s => s.length).join());
//= 2,3 1,x null
//= 1,1

//# level 3 A function that gives such a function
const j = <A>(a: A): (<B>(b: B) => [A, B][]) => <B>(b: B): [A, B][] => [[a, b]];
const k = j(1);
console.log(k("x")[0][1]);
//= x

//# An async method behind the interface
interface Or<A> { with<B>(b: B): Promise<(A | B)[]> }
const o: Or<number> = { async with<B>(b: B): Promise<(number | B)[]> { return [1, b]; } };
console.log((await o.with("x")).join(), (await o.with(4)).map(x => x + 1).join());
//= 1,x 2,5

//# A union of objects with such containers
interface Or<A> { with<B>(b: B): { ok: true; pair: [A, B]; list: (A | B)[] } | { ok: false } }
const o: Or<number> = { with<B>(b: B): { ok: true; pair: [number, B]; list: (number | B)[] } | { ok: false } { return { ok: true, pair: [1, b], list: [b] }; } };
const r = o.with(3); if (r.ok) console.log(r.pair[0] + r.pair[1], r.list.length);
//= 4 1

//# Beside a stored function that other type arguments are given, a method reads its constraint
interface Bag { id<B extends { n: number }>(b: B, a: string): string }
class S implements Bag { id<B extends { n: number }>(b: B, a: string): string { return a + b.n; } }
const s: Bag = new S(); console.log(s.id({ n: 1 }, "q"));
const g = [<T>(x: T): T => x]; console.log(g[0](1), g[0](true));
//= q1
//= 1 true

//# level 3 An instance of a generic class, a class below it, and an override, behind one interface
interface Series<T> { zip<U>(u: U): [T, U][] }
class Col<T> implements Series<T> { constructor(protected t: T) {} zip<U>(u: U): [T, U][] { return [[this.t, u]]; } }
class Two<X, T> extends Col<T> { constructor(public x: X, t: T) { super(t); } }
class Three<T> extends Col<T> { override zip<U>(u: U): [T, U][] { return [[this.t, u], [this.t, u]]; } }
class Num extends Col<number> { override zip<U>(u: U): [number, U][] { return [[this.t + 1, u]]; } }
class Plain extends Col<string> {}
const all: Series<number>[] = [new Col(1), new Two("x", 2), new Three(3), new Num(4)];
console.log(all.map(s => s.zip("a").map(([n, a]) => n.toFixed(1) + a).join("+")).join(" "));
const s: Series<string> = new Plain("p"); const t: Series<string> = new Two(true, "q");
console.log(s.zip(1)[0][0].length + s.zip(1)[0][1], t.zip(true)[0][1], t.zip(true)[0][0]);
//= 1.0a 2.0a 3.0a+3.0a 5.0a
//= 2 true q

//# level 3 Generic code makes the view of a generic class
// spec: CMP-HIL-014(1)
interface Series<T> { zip<U>(u: U): [T, U][]; both<U>(u: U): (T | U)[]; id<V>(v: V): V; m: T }
class Col<T> implements Series<T> { constructor(public m: T) {} zip<U>(u: U): [T, U][] { return [[this.m, u]]; } both<U>(u: U): (T | U)[] { return [this.m, u]; } id<V>(v: V): V { return v; } }
function mk<T>(t: T): Series<T> { return new Col(t); }
const a = mk(1), b = mk("s"), c = mk(true);
console.log(a.zip("a")[0][1], b.zip(2)[0][1] + 1, c.both(3).length, c.both("z").join(","), a.id(5) + 1, b.id("r").length, c.m);
const f = <U>(u: U) => a.zip(u); console.log(f("k")[0][0] + 1);
//= a 3 2 true,z 6 1 true
//= 2

//# A view of a generic class keeps its object
interface Series<T> { zip<U>(u: U): [T, U][] }
class Col<T> implements Series<T> { constructor(public t: T) {} zip<U>(u: U): [T, U][] { return [[this.t, u]]; } }
const s: Series<number> = new Col(1); const u: unknown = s;
console.log(u instanceof Col ? "col" : "no", s === s);
const opt: Series<number> | undefined = [1].length > 2 ? undefined : new Col(7); console.log(opt?.zip("q")[0][0]);
//= col true
//= 7

//# level 3 Generic code calls such a method of a generic class through its constraint
interface Z<T> { zip<U>(u: U): [T, U][] }
class Box<T> { constructor(public t: T) {} zip<U>(u: U): [T, U][] { return [[this.t, u]]; } }
function go<P extends Z<string>>(p: P): string { return p.zip(41)[0].join("-"); }
console.log(go(new Box("s")));
//= s-41

//# level 3 Such a method of a generic class reads its constraint, beside a stored function given numbers
interface Bag<A> { id<B extends { n: number }>(b: B, a: A): [A, B][] }
class S<A> implements Bag<A> { constructor(public k: A) {} id<B extends { n: number }>(b: B, a: A): [A, B][] { return b.n > 0 ? [[a, b]] : [[this.k, b]]; } }
const s: Bag<string> = new S("k"); console.log(s.id({ n: 1 }, "q")[0][0], s.id({ n: 0 }, "q")[0][0]);
const g = [<T>(x: T): (T | undefined)[] => [x]]; console.log(g[0](1).length, g[0](true).length);
//= q k
//= 1 1

//# level 3 The method of a generic class taken from its view
// spec: CMP-HIL-014(1)
interface Z<T> { zip<U>(u: U): [T, U][] }
class Box<T> { constructor(public t: T) {} zip<U>(u: U): [T, U][] { return [[this.t, u]]; } }
const b = new Box(1); const z: Z<number> = b; b.t = 5; const f = z.zip;
try { f("a"); } catch (e) { console.log(e instanceof TypeError); }
console.log(z.zip("a")[0][0], z.zip(b)[0][1] === b);
//= true
//= 5 true

//# Such a method makes another instance of its class
interface Z<T> { mk<U>(u: U): Z<U>; t: T }
class Box<T> { constructor(public t: T) {} mk<U>(u: U): Z<U> { return new Box(u); } }
const z: Z<number> = new Box(1); console.log(z.mk("a").mk(true).t);
//= true

//# level 3 The class has another parameter list than the interface
interface Z<T> { zip<U>(u: U): [T, U][] }
class Box<P, Q> { constructor(public p: P, public q: Q) {} zip<U>(u: U): [Q, U][] { return [[this.q, u]]; } }
const z: Z<string> = new Box(1, "two"); console.log(z.zip(1)[0][0]); const y: Z<number> = new Box("a", 3); console.log(y.zip(1)[0][0] + 1);
//= two
//= 4

//# level 3 The class's own type parameters take none of the four
interface Z<T> { all<U, V>(u: U, v: V): [T, U][]; }
class Box<T, W, X, Y> { constructor(public t: T, public w: W, public x: X, public y: Y) {} all<U, V>(u: U, v: V): [T, U][] { const q: [W, V][] = [[this.w, v]]; return q.length === 1 ? [[this.t, u]] : []; } }
const z: Z<number> = new Box(1, "w", true, 2); console.log(z.all("u", 3)[0].join());
//= 1,u

//# level 3 The arrays of such a method are read as readonly arrays of a wider element type
interface Row<T> { both<U>(u: U): (T | U)[]; zip<U>(u: U): [T, U][] }
class Cell<T> implements Row<T> { constructor(private t: T) {} both<U>(u: U): (T | U)[] { return [this.t, u]; } zip<U>(u: U): [T, U][] { return [[this.t, u]]; } }
const row: Row<number> = new Cell(1);
const wide: readonly (number | string | boolean)[] = row.both("a"); const nums: readonly unknown[] = row.both(2);
console.log(wide.length, wide.map(v => typeof v).join(), nums.length, wide.slice(1)[0]);
const list = []; list.push(...row.both("p")); console.log(list.length, list[1]);
//= 2 number,string 2 a
//= 2 p

//# level 3 Such a method in an object spread, an optional chain and a callback
interface Row<T> { zip<U>(u: U): [T, U][] }
class Cell<T> implements Row<T> { constructor(private t: T) {} zip<U>(u: U): [T, U][] { return [[this.t, u]]; } }
const rows: Row<string>[] = [new Cell("a"), { zip<U>(u: U): [string, U][] { return [["l", u], ["m", u]]; } }];
const maybe: Row<string> | undefined = rows.find(r => r.zip(1).length === 2);
for (const [k, v] of rows.flatMap((r, i) => r.zip(i))) console.log(k, v);
console.log(maybe?.zip(true)[1][0], new Map(rows.map(r => r.zip(3)[0])).get("a"));
//= a 0
//= l 1
//= m 1
//= m 3

//# A stored function takes up to sixteen type arguments, its containers' among them
interface Or<A> { w<B, C>(b: B, c: C): [Map<string, [A, B]>, (B | undefined)[], (A | C)[]] }
class N implements Or<number> { w<B, C>(b: B, c: C): [Map<string, [number, B]>, (B | undefined)[], (number | C)[]] { return [new Map<string, [number, B]>(), [b], [c]]; } }
const o: Or<number> = new N(); console.log(o.w("x", 1)[1][0]);
//= x

//# a stored generic function can return a tuple of selected arguments
function f<A, B, C, D, E, F, G, H, I, J, K, L, M, N, O>(a: A, b: B, c: C, d: D, e: E, f: F, g: G, h: H, i: I, j: J, k: K, l: L, m: M, n: N, o: O): { x: [A, B]; y: [C, D] } { return { x: [a, b], y: [c, d] }; }
const h = f; console.log(h(1, "x", 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14).x.join());
//= 1,x

//# level 3 A container inside other objects of one type
interface Cell<T> { readonly v: T; readonly all: T[] }
function cell<T>(v: T): Cell<T> { return { v, all: [v] }; }
interface M { m<B>(b: B): Cell<Cell<B | undefined>> }
const m: M = { m<B>(b: B): Cell<Cell<B | undefined>> { return cell(cell<B | undefined>(b)); } };
console.log(m.m(4).v.all[0]! + 1, m.m("s").all[0]!.all.length);
//= 5 1

//# linked generic methods preserve tuple slots and optional array items
import { type Or, make, use, Pairs, wrap, inner } from "Joined/joined.ts";
class Own implements Or<string> { with<B>(b: B): [string, B][] { return [["own", b]]; } or<B>(b: B): (string | B)[] { return ["o", b]; } }
const made: Or<number> = make(1);
console.log(made.with("x").at(0)?.[1], made.or(2).map(x => x + 1).join(), use(made).map(([a, b]) => a + b).join(), use(new Own()).at(0)?.[0]);
const pairs: Or<number> = new Pairs();
console.log((pairs.with(5).at(0)?.[1] ?? 0) + (pairs.with(5).at(0)?.[0] ?? 0), pairs.or("p").join(), [1, 2].map(wrap).length, inner(3));
const kept = wrap;
console.log(kept("k").at(0)?.length, (kept(4).at(0) ?? 0) + 1);
//@ Joined/joined.ts
export interface Or<A> { with<B>(b: B): [A, B][]; or<B>(b: B): (A | B)[] }
export function make<A>(a: A): Or<A> { return { with<B>(b: B): [A, B][] { return [[a, b]]; }, or<B>(b: B): (A | B)[] { return [a, b]; } }; }
export function use<A>(o: Or<A>): [A, number][] { return o.with(2); }
export class Pairs implements Or<number> { with<B>(b: B): [number, B][] { return [[7, b]]; } or<B>(b: B): (number | B)[] { return [7, b]; } }
export function wrap<T>(x: T): (T | undefined)[] { return [x]; }
export function inner(x: number): number { const f = wrap; return f(x).length; }
//= x 2,3 3 own
//= 12 7,p 2 1
//= 1 5

//# level 3 A library makes the view of its generic class, and generic code of the program a view of its own
import { type Series, series, first } from "Kept/kept.ts";
class Own<T> implements Series<T> { constructor(private t: T) {} zip<U>(u: U): [T, U][] { return [[this.t, u], [this.t, u]]; } }
const s: Series<number> = series(3), o: Series<string> = new Own("o");
console.log(s.zip("a")[0].join(), series(true).zip(1)[0].join(), o.zip(1).length, first(o, 2), first(new Own(4), 5));
//@ Kept/kept.ts
export interface Series<T> { zip<U>(u: U): [T, U][] }
class Column<T> implements Series<T> { constructor(readonly t: T) {} zip<U>(u: U): [T, U][] { return [[this.t, u]]; } }
export function series<T>(t: T): Series<T> { return new Column(t); }
export function first<T>(s: Series<T>, n: number): string { const [t, k] = s.zip(n)[0]; return typeof t + k; }
//= 3,a true,1 2 string2 number5

//# a generic method can return a fresh list through a wider result view
interface Or<A> { with<B>(b: B): (A | B)[] }
const plain = { with<B>(b: B): B[] { return [b]; } };
const o: Or<number> = plain;
console.log(o.with('a').length);
//= 1

//# The body of a method holds what the method and its class join, called from outside, a subclass and super
class Holder<A> { constructor(readonly a: A) {} go<C>(c: C): string { const x: [A, C][] = [[this.a, c]]; const [p, q] = x[0]; return x.length + typeof p + typeof q; } }
class Sub<Z> extends Holder<Z[]> { more(z: Z): string { return this.go(1) + super.go("t"); } }
class Fixed extends Holder<number> { m(): string { return this.go(2); } }
const s = new Sub<string>(["i"]); console.log(s.go(3)); console.log(s.more("z")); console.log(new Fixed(4).m(), new Fixed(5).go("f"));
//= 1objectnumber
//= 1objectnumber1objectstring
//= 1numbernumber 1numberstring

//# level 3 a name 'string' after 'as' gives a dictionary, and its values have the type of every key's member
type M = { [K in "a" as string]: number };
function sum(x: M): number { let n = 0; for (const k of Object.keys(x)) n += x[k] ?? 0; return n; }
const m: M = { p: 1, q: 2 };
m["r"] = 4;
const same: Record<string, number> = m;
console.log(sum(m), Object.keys(m).join(), JSON.stringify(m), same === m);
type Loose<T> = { [K in keyof T as string]: T[K] };
const w: Loose<{ a: number; b: string }> = { x: 1, y: "s" };
const x = w["x"];
console.log(typeof x === "number" ? x + 1 : "?", w["y"]);
function pass<T>(v: Loose<T>): Loose<T> { return v; }
console.log(pass<{ a: number; b: string }>(w) === w);
//= 7 p,q,r {"p":1,"q":2,"r":4} true
//= 2 s
//= true

//# level 3 a name beside 'string' is a member that every write by key fits, and readonly keeps its meaning
type R = { [K in "a" | "b" as K extends "a" ? string : "b"]: number };
const r: R = { b: 2, c: 4 };
r["c"] = r.b + 1;
type Fixed = { readonly [K in "a" as string]: number };
const f: Fixed = { z: 1 };
console.log(r.b, r["c"], f["z"]);
//= 2 3 1

//# a readonly dictionary is not written
type Fixed = { readonly [K in "a" as string]: number };
const f: Fixed = { z: 1 };
f["z"] = 2;
//! TS2542

//# compile a mapped string index can retain a named numeric property
type R = { [K in "a" | "b" as K extends "a" ? string : "b"]: K extends "a" ? number | string : number };
function f(x: R): void {}

//# compile a mapped string index can coexist with a unique symbol key
const t: unique symbol = Symbol("t");
type R = { [K in "a" | "b" as K extends "a" ? string : typeof t]: number };
function f(x: R): void {}

//# compile a mapped index type may use number or symbol keys
type A = { [K in "a" as number]: number };
function f(x: A): void {}
type B = { [K in "a" as symbol]: number };
function g(x: B): void {}

//# a symbol after 'as' names the member that the symbol names in any object
const token: unique symbol = Symbol("t");
const other: unique symbol = Symbol("o");
type M = { [K in "a" as typeof token]: number };
function f(x: M): number { x[token] += 1; return x[token]; }
class C { [token] = 3; }
console.log(f({ [token]: 7 }), f(new C()));
type Src = { a: number; [token]: string };
type Keep = { [K in keyof Src as K]: Src[K] };
type Swap = { [K in keyof Src as K extends "a" ? typeof other : "text"]: Src[K] };
const k: Keep = { a: 1, [token]: "x" };
const s: Swap = { [other]: 2, text: "y" };
console.log(k.a, k[token], s[other], s.text);
type G<T> = { [K in keyof T as typeof token]: T[K] };
function g<T>(x: G<T>): G<T> { return x; }
console.log(g<{ a: number }>({ [token]: 5 })[token]);
//= 8 4
//= 1 x 2 y
//= 5

//# a blank name after 'as' names a member as any other does
type M = { [K in "a" | "b" as K extends "a" ? " " : ""]: number };
function f(x: M): number { return x[" "] * 10 + x[""]; }
const m: M = { " ": 1, "": 2 };
m[""] = 3;
console.log(f(m), "" in m, JSON.stringify(m));
type G<T> = { [K in keyof T as K extends "a" ? "" : " "]: T[K] };
function g<T>(x: G<T>): G<T> { return x; }
const r = g<{ a: number; b: string }>({ "": 1, " ": "z" });
console.log(r[""], r[" "]);
//= 13 true {" ":1,"":3}
//= 1 z

//# level 3 a member of an object type may have an empty or a blank name
interface S { "": number; "\t"?: string; a: number }
const s: S = { "": 2, a: 1 };
s["\t"] = "tab";
const { "": e, ...rest } = s;
const t = { ...s, "": 5 };
console.log(s[""], e, rest.a, rest["\t"], t[""]);
type U = { "": "a"; v: number } | { "": "b"; w: string };
function g(u: U): string { return u[""] === "a" ? "v" + u.v : u.w; }
function h(x: { "": number; " ": number }, k: "" | " "): number { return x[k]; }
console.log(g({ "": "a", v: 1 }), g({ "": "b", w: "w" }), h({ "": 7, " ": 8 }, " "));
interface P { " "(n: number): number }
class C { "" = 3; }
const p: P = { " ": n => n + 1 };
const c: { "": number } = new C();
console.log(p[" "](4), c[""]);
//= 2 2 1 tab 5
//= v1 w 8
//= 5 3

//# level 3 a member may be a function with a declared 'this', which is the object that it is written in
type N = { [K in "a" as "b"]: (this: N, n: number) => number };
function f(x: N): number { return x.b(2); }
console.log(f({ b: n => n * 3 }), f({ b(n) { return n + 1; } }), f({ b: function (n) { return n === 0 ? 0 : 10 + this.b(n - 1); } }));
type M = { k: number } & { [K in "a" as "b"]: (this: { k: number }, n: number) => number };
const m: M = { k: 5, b(n) { return this.k * n; } };
console.log(m.b(3));
type G<T> = { [K in keyof T as `do${string & K}`]: (this: G<T>, v: T[K]) => T[K] };
function pass<T>(x: G<T>): G<T> { return x; }
console.log(pass<{ a: number }>({ doa: v => v + 1 }).doa(4));
//= 6 3 20
//= 15
//= 5

//# a function type with a declared 'this' means the same outside a mapped type
class C { k = 2; m(n: number): number { return this.k * n; } }
const u: { m(this: { k: number }, n: number): number; k: number } = new C();
const list: ((this: void, n: number) => number)[] = [n => n + 1];
const both: { k: number; f(this: { k: number }): () => number } = { k: 6, f() { return () => this.k; } };
console.log(u.m(5), list[0]!(1), [1, 2].map(list[0]!).join(), both.f()());
//= 10 2 2,3 6

//# such a member is called on an object that its 'this' takes
type M = { [K in "a" as "b"]: (this: { k: number }) => number };
const m: M = { b: () => 3 };
m.b();
//! TS2741

//# level 4 a remapped callback cannot discard its receiver
type M = { [K in "a" as "b"]: (this: { k: number }) => number };
const m: M = { b() { return this.k; } };
const o = { k: 3, b: m.b };
console.log(o.b());
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. The source type is '{ b(this: { k: number; }): number; }' and the destination is 'M' at 'b'. Call it on its receiver inside an arrow function.

//# a remapped callback keeps its explicit receiver
type M = { [K in "a" as "b"]: (this: M) => number };
function use(g: (this: M) => number): number { const o: M = { b: g }; return o.b(); }
console.log(use(function run() { return this.b === run ? 1 : 0; }));
//= 1

//# a library's functions, fields and variables may have such types
import { make, sum, blank, own, row, Box, hold, maybe, token, tagged, type Getters, type Loose, type Tagged } from "Lib/lib.ts";
const g = make();
console.log(g.getName(), g.getId(), row.getId());
const l: Loose = { q: 5 };
console.log(sum(l), blank({ "": 4, " ": 2 }), own({ b: n => n + 1 }));
console.log(new Box(g).get() === g, hold({ g: { getOn: () => true } }), maybe() === undefined, maybe(g)?.getId());
const t: Tagged = { [token]: 4 };
console.log(tagged(t), t[token]);
function id<T>(x: Getters<T>): Getters<T> { return x; }
console.log(id<{ a: string }>({ getA: () => "a" }).getA());
//@ Lib/lib.ts
type Src = { id: number; name: string };
export const token: unique symbol = Symbol("t");
export type Getters<T> = { [K in keyof T as `get${Capitalize<string & K>}`]: () => T[K] };
export type Loose = { [K in "a" as string]: number };
export type Tagged = { [K in "a" as typeof token]: number };
export type Blank = { [K in "a" | "b" as K extends "a" ? "" : " "]: number };
export type Own = { [K in "a" as "b"]: (this: Own, n: number) => number };
export function make(): Getters<Src> { return { getId: () => 1, getName: () => "lib" }; }
export function sum(x: Loose): number { let n = 0; for (const k of Object.keys(x)) n += x[k]!; return n; }
export function blank(x: Blank): number { return x[""] * 10 + x[" "]; }
export function own(x: Own): number { return x.b(3); }
export function tagged(x: Tagged): number { return x[token] * 2; }
export function maybe(x?: Getters<Src>): Getters<Src> | undefined { return x; }
export const row: Getters<Src> = make();
export class Box { constructor(readonly g: Getters<Src>) {} get(): Getters<Src> { return this.g; } }
export interface Holder { g: Getters<{ on: boolean }> }
export function hold(h: Holder): boolean { return h.g.getOn(); }
//= lib 1 1
//= 5 42 4
//= true true true 1
//= 8 4
//= a

//# project export, a mapped type whose names its type parameter gives
import { Holder, id, Getters } from "Lib/lib.ts";
interface P { name: string; age: number }
const g: Getters<P> = { getName: () => "n", getAge: () => 5 };
console.log(new Holder<P>(g).g.getAge() + 1, id<P>(g).getName());
function pass<E>(x: Getters<E>): Getters<E> { return id<E>(x); }
console.log(pass<P>(g).getAge());
//@ Lib/lib.ts
export type Getters<T> = { [K in keyof T as `get${Capitalize<string & K>}`]: () => T[K] };
export function id<T>(x: Getters<T>): Getters<T> { return x; }
export class Holder<T> { constructor(public g: Getters<T>) {} }
//= 6 n
//= 5

//# a renamed member that has several call signatures is called by each
type M = { [K in "a" as "b"]: { (n: number): string; (s: string): number } };
function g(n: number): string; function g(s: string): number;
function g(x: number | string): string | number { return typeof x === "number" ? "n" + x : x.length; }
function f(x: M): string { const n: number = x.b("four"); return x.b(2) + (n + 1); }
console.log(f({ b: g }));
//= n25

//# compile a remapped member can declare multiple call signatures
type M = { [K in "a" as "b"]: { (n: number): string; (...s: string[]): number } };
function f(x: M): void {}

//# type '2' is not assignable to type '1'
import {C} from './lib.ts';console.log(C.m());
//@ lib.ts
export class C { static m():1{return 2;} }
//! TS2322

//# level 4 an imported iterator result cannot supply an unchecked literal
import type {R} from './lib.ts';const i:R={value:2,done:true};const j:1=i.value;console.log(j);
//@ lib.ts
export type R=IteratorResult<number>;
//! Asserting a primitive type without a check is not in Caldril at level 4. Check the primitive with typeof first.

//# a field declared as `(T | undefined)[]` in a class instantiated at `string` holds an array of nullable strings
class C<T> { items: (T | undefined)[] = []; }
const c = new C<string>();
c.items.push("a", undefined);
const items: (string | undefined)[] = c.items;
console.log(items[0] ?? "", items[1] === undefined);
//= a true

//# A result of type `[number, T]` at `T = number` holds two unboxed numbers.
function pair<T>(v: T): [number, T] { return [1, v]; }
const p = pair(2);
function sum(xs: [number, number]): number { const s = xs[0] + xs[1]; xs[1] = 9; return s; }
console.log(sum(p), p[1]);
//= 3 9

//# A terminating recursive call can nest the array type.
function grow<T>(a: T, repeat: boolean): boolean {
  const pair: [T[], number[]] = [[a], [1]];
  return repeat ? grow<T[]>([a], false) : pair[0][0] === a;
}
console.log(grow(0, true));
//= true

//# level 4 a filter cannot narrow elements without a test
export class Node { id = 1; }
export class Rule extends Node { label = "rule"; }
export function node(key: string): Node | null {
    if (key === "missing") return null;
    if (key === "base") return new Node();
    return new Rule();
}
export function nodes(): Node[] { return [new Node(), new Rule(), new Node()]; }
export function isNumber(v: string | number): v is number { return true; }
const ks: string[] = ["x"];
const impossible = ks.filter(k => isNumber(k));
//! Relying on a user-defined type predicate is not in Caldril at level 4. Use an inline typeof or discriminant check.

//# a filter that tests an impossible primitive can return an empty list
const a = [[2, 1]].at(0);
const o = [[{ q: 1 }]].at(0);
const m = [[1, [2]] as (number | number[])[]].at(0);
const u = [[1] as unknown[]].at(0);
const r = a?.filter((x): x is never => typeof x === 'string');
console.log(r?.length);
//= 0

//# an array of strings can be observed through a readonly JSON view
const xs: string[] = ["a"];
const view: readonly JsonValue[] = xs;
console.log(view.length);
//= 1

//# exercism gap, recursive reduction reads the stamped array
function visit<A, T extends (A | A[])[]>(xs: T): A[] {
  return xs.reduce((out: A[], x) => Array.isArray(x)
    ? out.concat(visit(x)) : out.concat(x), []);
}
const xs: (number | number[])[] = [1, [2,3], 4];
console.log(visit<number, (number | number[])[]>(xs).join(","));
//= 1,2,3,4

//# A value of `K | undefined` narrowed by an absence check can be compared with a value of `K` using the equality rule.
function same<K>(a: K | undefined, b: K): boolean { return a !== undefined && a === b; }
console.log(same("a", "a"), same<number>(undefined, 1));
//= true false

//# A generic caller forwards the arguments its callees need.
function wrap<T>(v: T): (T | undefined)[] { return [v]; }
function relay<U>(v: U): (U | undefined)[] { return wrap(v); }
console.log(relay(1)[0] ?? 0);
//= 1

//# level 3 with a hard `FellOffEnd` trap if the expression completes normally
function read(): number { return 1; }
const n: never = read() as never;
//^ trap TypeMismatch: main.ts:2:18: expected a value of type never

//# a filter narrowing to never can discard every element
function isText(v: unknown): v is string { return typeof v === "string"; }
const xs: number[] = [1];
console.log(xs.filter((x): x is never => false).length);
//= 0

//# alone writable array covariance (Dog[] used as Animal[]) is refused for writable arrays and writable tuples
function view(xs:number[]):(number|string)[]{return xs;}
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is 'number[]' and the destination is '(string | number)[]'. Expose a readonly view or copy the fields.

//# level 4 an assertion cannot expose a readonly map for mutation
interface H { readonly m: ReadonlyMap<string, number> } function f(h: H) { return h as { m: Map<string, number> }; }
//! Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.

//# level 4 an assertion cannot make the arrays in a readonly map writable
function f(m: ReadonlyMap<string, readonly number[]>) { return m as ReadonlyMap<string, number[]>; }
//! Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.

//# a JSON list entered into a class union keeps its original identity
class Node1 { constructor(readonly id: string) {} }
class Evidence { constructor(readonly at: string) {} }
function emit(v: Evidence | Node1 | JsonValue): void { console.log(v instanceof Node1 ? "node" : "other"); }
const ks: string[] = ["k1"];
emit(ks);
//= other

//# level 4 an assertion cannot make a registration bucket writable
interface Registration<T> { readonly listener: (p:T) => void }
function bucket<E,K extends keyof E>(list:Registration<never>[]):Registration<E[K]>[] {
  return list as Registration<E[K]>[];
}
//! Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.

//# readonly array parameter, loops and spreads read the actual slots
function count(...items: (number | string)[]): number { return items.length; }
function loop<T extends (number | string)[]>(p: T): number {
  let n = 0;
  for (const x of p) if (typeof x === "number") n += x;
  return n;
}
function index<T extends (number | string)[]>(p: T): string {
  let text = "";
  for (let i = 0; i < p.length; i++) text += String(p[i]);
  return text;
}
function copy<T extends (number | string)[]>(p: T): number {
  return [...p].length + count(...p);
}
const xs: number[] = [1, 2, 3];
console.log(loop(xs), index(xs), index(["a", "b"]), copy(xs));
//= 6 123 ab 6

//# level 3 Make an explicit copy at the wider type (`const ys: ReadonlyArray<number | string> = [...xs]`)
const xs: number[] = [1];
const ys: ReadonlyArray<number | string> = [...xs];
console.log(ys[0]);
//= 1

//# level 3 widen the source's declared element type
const xs: (number | string)[] = [1];
const ys: ReadonlyArray<number | string> = xs;
console.log(ys[0]);
//= 1

//# An assertion on an existing array must preserve its element type when the resulting array is writable.
class A { n = 1; }
class B extends A { m = 2; }
const bs: B[] = [new B()];
const as = bs as A[];
as.push(new A());
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is 'B[]' and the destination is 'A[]'. Write through the original type or make a separate copy.

//# `null` before the function that reads the variable, or `undefined` in its type
let x: number | null = null;
let u: number | null | undefined;
let k: unknown;
function show(): void { console.log(x, u, k); }
show();
function f(): void {
  let y: string | null;
  y = null;
  const g = (): void => { console.log(y); };
  g();
}
f();
//= null undefined undefined
//= null

//# level 3 An assertion from a union of object types to one member, in a variable, an array and generic code
type A = { k: "a"; x: number }; type B = { k: "b"; y: string };
const u: (A | B)[] = [{ k: "a", x: 1 }, { k: "b", y: "s" }]; const w: A | B = u[0]!;
interface Like { k: "a"; x: number }
function f<T extends A | B>(t: T): number { return (t as A).x; }
class C { k = "a" as const; x = 9; }
const c: A | B = new C();
console.log((w as A).x, (u[1] as B).y, (w as Like).x, f({ k: "a", x: 7 }), (c as A).x);
//= 1 s 1 7 9

//# level 3 An assertion to the other member of a union of object types traps
type A = { k: "a"; x: number }; type B = { k: "b"; y: string };
const u: (A | B)[] = [{ k: "a", x: 1 }, { k: "b", y: "s" }];
console.log((u[1]! as A).x);
//^ trap TypeMismatch

//# level 3 an array of numbers is read as a readonly array of a wider union, and is the same array
const xs: number[] = [1, 2];
const ys: ReadonlyArray<number | string> = xs;
xs.push(3);
console.log(ys.length, ys[2], ys.join(), ys.includes(2), ys.indexOf("a"));
for (const y of ys) console.log(typeof y, y);
const [first, ...rest] = ys;
rest.push("r");
console.log(first, rest.join());
console.log([1, 2].map((x, i, all: readonly (number | string)[]) => x + all.length).join());
//= 3 3 1,2,3 true -1
//= number 1
//= number 2
//= number 3
//= 1 2,3,r
//= 3,4

//# what makes a new array from such a view makes one of the wider type
const xs: number[] = [2, 1];
const ys: readonly (number | string)[] = xs;
const made = [ys.slice(), ys.concat("b"), ys.filter(y => y !== 1), [...ys], ys.toReversed(), ys.with(0, "g"), ys.toSpliced(0, 1, "h"), Array.from(ys),
    ys.toSorted((a, b) => Number(a) - Number(b))];
for (const one of made) one.push("z");
console.log(made.map(one => one.join("")).join());
console.log(xs.join());
console.log(ys.with(0, xs.push(3)).join(), ys.toSpliced(0, xs.push(4) - 3, "s").join());
//= 21z,21bz,2z,21z,12z,g1z,h1z,21z,12z
//= 2,1
//= 3,1,3 s,1,3,4

//# numbers and booleans are read as elements that may be absent
const ns: number[] = [0, 2];
const vs: readonly (number | undefined)[] = ns;
const none: readonly (number | undefined)[] = [] as number[];
const [z = 5] = none;
const bs: boolean[] = [true, false];
const o: { view: readonly (boolean | undefined)[] } = { view: bs };
console.log(vs[0], vs[1], vs.length, vs.includes(undefined), z, o.view[1]);
//= 0 2 2 false 5 false

//# a tuple is read as a readonly tuple with a wider type at a position
interface Wide { readonly v: readonly [number | string]; }
class Narrow implements Wide { v: readonly [string] = ["a"]; }
const use = (value: Wide) => { const [x] = value.v; return x; };
const t: [number, number] = [1, 2];
const wide: readonly [number, number | string] = t;
const absent: readonly [number, number | undefined] = t;
const [, second] = wide;
console.log(wide[1], absent[1], second, wide.length, use(new Narrow()));
//= 2 2 2 2 a

//# level 3 an array of instances is read as a readonly array of their base class, and is the same array
class A { constructor(public n: number) {} name(): string { return "a" + this.n; } }
class B extends A { override name(): string { return "b" + this.n; } }
function g(bs: readonly B[]): readonly A[] { return bs; }
const bs = [new B(1)];
const as = g(bs);
bs.push(new B(2));
console.log(as.length, as[1]!.name(), as.map(a => a.name()).join());
const copy = as.slice();
copy.push(new A(3));
console.log(copy.map(a => a.name()).join(), bs.length);
console.log(bs.map((x, i, all: readonly A[]) => all.length).join());
//= 2 b2 b1,b2
//= b1,b2,a3 2
//= 2,2

//# level 3 alone such a view is kept by a Map, an array, a promise, a generator, a generic class and a union
class A { constructor(public n: number) {} }
class B extends A {}
class Box<T> { constructor(public v: T) {} }
const bs: B[] = [new B(1)];
const view: readonly A[] = bs;
const map = new Map<string, readonly A[]>([["a", bs]]);
const list: (readonly A[])[] = [view];
list.push(bs);
function* all(): Generator<readonly A[]> { yield bs; }
for (const one of all()) console.log(one[0]!.n);
console.log(map.get("a")![0]!.n, list[1]![0]!.n, new Box<readonly A[]>(bs).v[0]!.n, (await Promise.resolve(view))[0]!.n);
function count(u: readonly A[] | A | undefined): number { return u === undefined ? 0 : Array.isArray(u) ? u.length : u instanceof A ? u.n : -1; }
console.log(count(view), count(bs), count(new A(7)), count(undefined));
function either(u: readonly A[] | readonly string[]): number { return u.length; }
console.log(either(view), either(["a", "b"]));
//= 1
//= 1 1 1 1
//= 1 1 7 0
//= 1 2

//# level 3 an array of instances is read as a readonly array of an interface that they have
interface Shape { x: number; }
class Circle { x = 0; }
const xs: Circle[] = [new Circle()];
const o: { view: readonly Shape[] } = { view: xs };
o.view[0]!.x = 4;
console.log(xs[0]!.x);
class Part { constructor(public name: string, public parts: Part[]) {} }
interface Tree { readonly name: string; readonly parts: readonly Tree[]; }
const show = (t: Tree): string => t.name + "(" + t.parts.map(show).join() + ")";
const roots: Part[] = [new Part("a", [new Part("b", [])])];
const trees: readonly Tree[] = roots;
console.log(trees.map(show).join());
//= 4
//= a(b())

//# level 3 the objects of a readonly view have a wider, an optional or no property
const xs: { x: number; y: string }[] = [{ x: 1, y: "y" }];
const wider: readonly { readonly x: number | string }[] = xs;
const optional: readonly { readonly x?: number }[] = xs;
const fewer: readonly { readonly y: string }[] = xs;
xs[0]!.x = 5;
console.log(wider[0]!.x, optional[0]!.x, fewer[0]!.y);
//= 5 5 y

//# level 3 the arrays in an array are read as readonly arrays of other objects, which may name an optional property more
interface Column { title: string; width?: number; value: (n: number) => string }
interface Named { readonly title: string }
const rows = [{ title: "a", value: (n: number) => String(n) }];
const columns: readonly Column[] = rows;
console.log(columns[0]!.title, columns[0]!.width, columns[0]!.value(3));
const grid = [rows];
const names: readonly (readonly Named[])[] = grid;
rows.push({ title: "b", value: () => "" });
console.log(names[0]!.map(c => c.title).join());
//= a undefined 3
//= a,b

//# the objects of a view may have a method as a readonly property of a function type
interface M { readonly run: (n: number) => number }
class C { run(n: number): number { return n + 1; } }
const cs: C[] = [new C()];
const ms: readonly M[] = cs;
cs.push(new C());
console.log(ms.map(m => m.run(1)).join());
//= 2,2

//# alone a writable array is never read at a wider element type, also inside a readonly one
class A { n = 1; }
class B extends A {}
const bs: B[][] = [];
const as: readonly A[][] = bs;
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is 'B[][]' and the destination is 'readonly A[][]' at '[]'. Expose a readonly view or copy the fields.

//# level 2 Refused for accessing an object through `any` or `unknown` — any, what lies deeper is tested where it is read
const a: any = { p: { q: "x" } };
const v: { p: { q: number } } = a;
console.log(v.p.q);
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.

//# any, a literal type that no read tests is refused
const a: any = { p: ["a"] };
const v: { p: "a"[] } = a;
//! Accessing an object through `any` or `unknown` is not in Caldril at level 4. Check the fields and construct a typed object.

//# level 2 Refused for accessing an object through `any` or `unknown` — instanceof, an annotation names the type arguments
class Node<T> { constructor(readonly value: T) {} }
class Leaf<T> extends Node<T> { extra = 1; }
const n: Node<number> = new Leaf(3);
if (n instanceof Leaf) { const leaf: Leaf<number> = n; console.log(leaf.value + leaf.extra); }
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. The source type is 'Leaf<any>' and the destination is 'Leaf<number>' at 'value'. Check the fields and construct a typed object.

//# level 2 Refused for accessing an object through `any` or `unknown` — instanceof, an annotation with other type arguments traps
class Leaf<T> { constructor(readonly value: T) {} }
const n: object = new Leaf(3);
if (n instanceof Leaf) { const leaf: Leaf<string> = n; }
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. The source type is 'Leaf<any>' and the destination is 'Leaf<string>' at 'value'. Check the fields and construct a typed object.

//# level 3 alone predicate, a use at the declared type is not tested
class A { a = 1; }
class B extends A { b = 2; }
function isB(v: A): v is B { return true; }
function f(v: A): void { if (isB(v)) { const w: A = v; console.log(w.a); } }
f(new A());
//= 1

//# level 3 alone predicate, and one at the claimed type is
class A { a = 1; }
class B extends A { b = 2; }
function isB(v: A): v is B { return true; }
function g(v: A): void { if (isB(v)) { const w: B = v; console.log(w.a); } }
g(new A());
//^ trap TypeMismatch: main.ts:4:30: PredicateHolds

//# level 4 a class implementing a wider interface cannot accept an incompatible write
interface I { kind: string | number }
class C implements I { kind: string = "a"; }
console.log(new C().kind);
const i: I = new C();
i.kind = 2; console.log(i.kind);
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is 'C' and the destination is 'I' at 'kind'. Write through the original type or make a separate copy.

//# an object may have more members, and is shared
const t: { a: number; b: number } = { a: 1, b: 2 };
const u: { a: number } = t;
u.a = 7;
console.log(t.a);
//= 7

//# level 3 fresh arrays, a callback needs a written result type
function build<T>(n: number, f: (i: number) => T): T[] { const o: T[] = []; for (let i = 0; i < n; i++) o.push(f(i)); return o; }
const xs: (number | string)[][] = build(1, (i): (number | string)[] => [i]);
xs[0].push("x");
console.log(xs[0].join(","));
//= 0,x

//# level 3 A readonly function property can be called on its object through the view
// spec: CMP-HIL-014(1)
interface Named { readonly name: (n: number) => string }
class Cat { mark = "c"; name(n: number): string { return this.mark + n; } }
class Lion extends Cat { override name(n: number): string { return "l" + super.name(n); } }
const cat = new Cat(), all: Named[] = [cat, new Lion()];
console.log(all.map(one => one.name(1)).join());
const read = (n: number) => all[1].name(n);
cat.mark = "d";
console.log(read(2), [3, 4].map(n => all[0].name(n)).join());
function twice<T extends Named>(one: T): string { const name = (n: number) => one.name(n); return name(5) + one.name(6); }
console.log(twice(cat));
//= c1,lc1
//= lc2 d3,d4
//= d5d6

//# a class method can supply a named callback that reads no receiver
interface Named { name: () => string }
class Cat { name(): string { return "c"; } }
const named: Named = new Cat();
console.log(named.name());
//= c

//# a method with an optional parameter can supply a readonly callback
interface Named { readonly name: () => string }
class Cat { name(long?: boolean): string { return "c"; } }
const named: Named = new Cat();
console.log(named.name());
//= c

//# level 2 Refused for declaring getters or setters in object literals — a let without a type holds an object literal with accessors, whose rest is a copy
function f(b: boolean): void {
  let x; let held = 1;
  x = { get twice(): number { return held * 2; }, set twice(v) { held = v / 2; }, k: "k" };
  x.twice = 10;
  console.log(held, x.twice);
  const { k, ...rest } = x;
  held = 50;
  console.log(k, rest.twice, x.twice);
  if (b) x = { twice: 1, k: "z" };
  console.log(x.twice, x.k);
  x = { get twice(): number { return held + 0.5; }, k: "f" };
  console.log(x.twice, x.k);
}
f(true); f(false);
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# a let without a type holds a function with an optional parameter
function add(a: number, b = 1): number { return a + b; }
let f;
f = add;
console.log(f(1), f(1, 5));
const g = (x: number): number => f(x);
console.log(g(2));
function run(b: boolean): number { let h; if (b) h = add; else h = (x: number, y?: number): number => x * (y ?? 3); return h(4) + h(4, 2); }
console.log(run(true), run(false));
type F = (x: number) => number;
let k: F; let e; ({ k, e } = { k: add, e: "e" }); console.log(k(4), e, k === add);
//= 2 6
//= 3
//= 11 20
//= 5 e true

//# stale read, a call in the arm that does not go on is not between the test and the read, nor is the name that a type parameter hides
interface F { readonly x: number }
interface D { readonly n?: number; readonly f: F }
function draw(d: D): number { return d.n ?? 0; }
function build<F>(d: D): number {
  return d.n === undefined ? draw(d) : draw({ n: d.n, f: d.f });
}
console.log(build<string>({ n: 1, f: { x: 1 } }));
//= 1

//# stale read, a call behind a test that returns, one that keeps the member and one that takes it away
interface F { readonly x: number }
interface D { readonly n?: number; readonly f: F }
function draw(d: D): number { return d.n ?? 0; }
function build<F>(d: D): number {
  if (d.n === undefined) return draw(d);
  return draw({ n: d.n, f: d.f });
}
function build2<F>(d: D, go: () => void): number {
  if (d.n === undefined) return draw(d);
  go();
  return draw({ n: d.n, f: d.f });
}
console.log(build<string>({ n: 1, f: { x: 1 } }));
const m: { n?: number; f: F } = { n: 1, f: { x: 1 } };
console.log(build2<string>(m, () => { m.n = undefined; }));
console.log(build2<string>({ n: 7, f: { x: 1 } }, () => {}));
//= 1
//= 0
//= 7

//# level 3 stale read, each kind of type whose name something else has where the value is read
class Hidden { constructor(readonly v: number) {} }
enum Color { Red = "r", Blue = "b" }
type Pair<T> = { a: T; b: T };
interface D { n?: number; h: Hidden; c: Color; p: Pair<Hidden>; l: Hidden[]; m: Map<string, Hidden>; f: (h: Hidden) => Color; t: [Hidden, Color] }
const show = (d: D): string => `${d.n ?? "-"} ${d.h.v} ${d.c} ${d.p.a.v} ${d.l.length} ${d.m.size} ${d.f(d.h)} ${d.t[1]}`;
function f<Hidden, Color, Pair>(d: D, go: () => void): string {
  if (d.n === undefined) return "none";
  go();
  return show({ n: d.n, h: d.h, c: d.c, p: d.p, l: d.l, m: d.m, f: d.f, t: d.t });
}
const h = new Hidden(3);
const d: D = { n: 1, h, c: Color.Red, p: { a: h, b: h }, l: [h], m: new Map([["a", h]]), f: x => x.v > 1 ? Color.Blue : Color.Red, t: [h, Color.Blue] };
console.log(f<number, string, boolean>(d, () => {}));
console.log(f<number, string, boolean>(d, () => { d.n = undefined; }));
//= 1 3 r 3 1 1 b b
//= - 3 r 3 1 1 b b

//# level 3 stale read, members of types that another file does not export
import type { Frame, Key } from "./types.ts";
import { secret, shape } from "./types.ts";
interface D { n?: number; readonly f: Frame; readonly s: Key; readonly w: typeof shape; readonly r: { f: Frame }[] }
function draw(d: D): number { return (d.n ?? 0) + d.f.x + d.s.k + d.w.u + d.r.length; }
function build(d: D, go: () => void): number {
  if (d.n === undefined) return draw(d);
  go();
  return draw({ n: d.n, f: d.f, s: d.s, w: d.w, r: d.r });
}
const d: D = { n: 1, f: { x: 1 }, s: secret, w: shape, r: [] };
console.log(build(d, () => {}), build(d, () => { d.n = undefined; }));
//@ types.ts
interface FrameRecord { readonly x: number; readonly next?: FrameRecord }
export type Frame = FrameRecord;
class Secret { #k = 2; get k(): number { return this.#k; } }
export const secret = new Secret();
export type Key = Secret;
export const shape = { u: 1, deep: { v: "s" } };
//= 5 4

//# level 3 stale read, a call between the test and the read that takes the member away stops the program where the overload has no room for it
type D = { n?: number };
function set(d: D): void { d.n = undefined; }
function over(o: { readonly n: number }): string;
function over(o: { readonly n?: number }): number;
function over(o: { readonly n?: number }): string | number { return o.n === undefined ? -1 : "s"; }
function f(d: D): string { if (d.n === undefined) return ""; set(d); return over({ n: d.n }); }
console.log(f({ n: 1 }));
//^ trap TypeMismatch: main.ts:6:87: Unchanged for number

//# alone A writable member stays invariant (R3), push
type R = { a: number; b?: string }; const l: R[] = [{ a: 1 }]; const c = { a: 1, b: "d" }; l.push(c);
//! Treating a required member as optional is not in Caldril at level 4. The source type is '{ a: number; b: string; }' and the destination is 'R' at 'b'. Keep the member required in the destination.

//# alone A writable member stays invariant (R3), unshift
type R = { a: number; b?: string }; const l: R[] = [{ a: 1 }]; const c = { a: 1, b: "d" }; l.unshift(c);
//! Treating a required member as optional is not in Caldril at level 4. The source type is '{ a: number; b: string; }' and the destination is 'R' at 'b'. Keep the member required in the destination.

//# alone A writable member stays invariant (R3), splice
type R = { a: number; b?: string }; const l: R[] = [{ a: 1 }]; const c = { a: 1, b: "d" }; l.splice(0, 1, c);
//! Treating a required member as optional is not in Caldril at level 4. The source type is '{ a: number; b: string; }' and the destination is 'R' at 'b'. Keep the member required in the destination.

//# a shared optional field can be viewed without mutation after a spread
type R = { a: number; b?: string }; const l: R[] = [{ a: 1 }]; const c = { a: 1, b: "d" }; const cs = [c]; l.push(...cs);
console.log(l.length);
//= 2

//# alone A writable member stays invariant (R3), concat
type R = { a: number; b?: string }; const l: R[] = [{ a: 1 }]; const c = { a: 1, b: "d" }; const cs = [c]; console.log(l.concat(cs).length);
//! Treating a required member as optional is not in Caldril at level 4. The source type is '{ a: number; b: string; }[]' and the destination is 'ConcatArray<R>' at 'b'. Keep the member required in the destination.

//# a retained promise can be added to a list for a length read
type R = { a: number; b?: string }; const l: Promise<R>[] = []; const p = Promise.resolve({ a: 1, b: "d" }); l.push(p);
console.log(l.length);
//= 1

//# An object of the same type, or a literal, is pushed where a member is optional
type R = { a: number; b?: string }; const l: R[] = []; const c: R = { a: 1, b: "d" }; l.push(c); l.push({ a: 2 }, { a: 3, b: "e" }); l.unshift(...[c]); const v: { readonly a: number; readonly b?: string }[] = []; v.push({ a: 1, b: "d" }); console.log(l.map(x => x.b ?? "-").join(), l.concat([c]).length, v.length);
//= d,d,-,e 5 1

//# level 2 Refused for asserting an object type without a distinguishing tag — a read of a member that an asserted literal does not have yet traps
type P = { n: number; s: string }; const o = {} as P; o.s = "x"; console.log(o.n);
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 2 Refused for asserting an object type without a distinguishing tag — a read of a member that a literal in an asserted list does not have yet traps
const l = [{ a: 1 }] as { a: number; b: number }[]; console.log(l[0]!.b);
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 2 Refused for asserting an object type without a distinguishing tag — an object literal is asserted to a type and filled in steps
type P = { n: number; s: string; at: number | null };
const p = {} as P;
console.log(p, Object.keys(p).length, "n" in p);
p.s = "x"; p.at = null;
console.log(p, "n" in p, "at" in p, p.at);
const copy = { ...p, z: 1 }, { s, ...rest } = p;
console.log(copy, "n" in copy, s, rest);
p.n = 1; p.s = "y"; p.n += 1;
console.log(p, Object.keys(p).join());
for (const key in p) console.log(key);
function fill(into: P, all: boolean): P { into.at = 4; if (all) into.n = 5; return into; }
console.log(fill({} as P, true), fill({ s: "w" } as P, false), Object.entries(fill(<P>{}, true)).length);
const seen: { readonly n?: number } = {} as P, any: unknown = fill({} as P, false);
console.log(seen.n, "n" in seen, any);
function made<T>(v: T) { const m = {} as { v: T; l: T[] }; m.l = [v]; m.v = v; return m; }
console.log(made("a"), made(2).v + 1);
const list = [{ n: 1 }, {}] as P[]; list[1]!.n = 7;
console.log(list, list.map(one => one.n).join());
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 4 asserting a data object cannot add a missing method
type P = { n: number; f(): number }; const p = {} as P; p.n = 1;
//! Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.

//# level 3 an assertion of a literal whose members the type lets be missing
type P = { n: number; s: string };
const o = {} as Partial<P>; o.n = 1; console.log(o.n, o.s, "s" in o);
const d = {} as Record<string, number>; d.a = 2; console.log(d.a);
const { n = 3 } = {} as { n?: number }; console.log(n);
//= 1 undefined false
//= 2
//= 3

//# level 2 Refused for asserting an object type without a distinguishing tag — a read of a member that neither an asserted copy nor its source has traps
const e: { a: number } = { a: 1 };
const o = { ...e } as { a: number; b: number };
console.log(o.b);
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# an object that enters a union by its value has the optional members of each member it can be
type R = { readonly k: "a" } | { readonly k: "b"; readonly s?: string };
const make = (k: "a" | "b"): R => ({ k }); const r: R = make("b"); if (r.k === "b") console.log(r.s, "s" in r);
const f = (r: R): string => { switch (r.k) { case "a": return "a"; case "b": return r.s ?? "none"; } };
console.log(f(make("b")), f({ k: "b", s: "q" }), f({ k: "a" }));
//= undefined false
//= none q a

//# and not one whose discriminant can change through another reference
type R = { readonly k: "a" } | { readonly k: "b"; readonly s?: string };
const x: { readonly k: "a" | "b" } = { k: "b" }; const r: R = x; if (r.k === "b") console.log(r.s);
//! Keeping a narrowed object type while another reference can change it is not in Caldril at level 4. The source type is '{ readonly k: "a" | "b"; }' and the destination is 'R' at 'k'. Use a readonly view with stable member types.

//# level 3 two untyped lists of different objects that are joined keep the members of both
const x = []; x.push({ a: 1 }); const y = []; y.push({ b: "t" });
for (const o of [...x, ...y]) console.log("b" in o ? o.b : "n", o.a);
const l = [...y, ...x]; console.log(l[0]!.b, l[1]!.b, l.map(o => "a" in o), l);
const z = [x[0]!, y[0]!]; console.log(z[1]!.b, "b" in z[1]!); const q = x.length > 0 ? y[0]! : x[0]!; console.log("b" in q ? q.b : "n");
//= n 1
//= t undefined
//= t undefined [false, true] [{ b: "t" }, { a: 1 }]
//= t true
//= t

//# level 4 Reject unproved member predicates and the untagged intersection assertion
// spec: CMP-HIL-006(1,9)
class M { a = 1; b?: string; constructor(b?: string) { this.b = b; } get c(): string | undefined { return this.b; } }
function has(x: M): x is M & { b: string } { return x.b !== undefined; }
function hasC(x: M): x is M & { readonly c: string } { return x.c !== undefined; }
for (const x of [new M(), new M("t")]) if (has(x)) { console.log(x.b.length, x.a); x.b = "long"; console.log(x.b); }
const m = new M("abc");
if (hasC(m)) console.log(m.c.length);
type T = { a: number; b?: string; readonly n: number | null };
function hasB(x: T): x is T & { b: string } { return x.b !== undefined; }
function whole(x: T): x is Required<T> { return x.b !== undefined; }
function hasN(x: T): x is T & { readonly n: number } { return x.n !== null; }
function use(x: Required<T>): number { return x.b.length; }
const ts: T[] = [{ a: 1, n: null }, { a: 2, b: "tt", n: 3 }];
for (const x of ts) {
  if (hasB(x)) console.log(x.b.length);
  if (whole(x)) console.log(use(x));
  if (hasN(x)) console.log(x.n + 1);
}
const y = ts[1] as T & { b: string };
y.b = "w";
console.log(ts[1].b);
//! Relying on a user-defined type predicate is not in Caldril at level 4. Use an inline typeof or discriminant check.
//! Relying on a user-defined type predicate is not in Caldril at level 4. Use an inline typeof or discriminant check.
//! Relying on a user-defined type predicate is not in Caldril at level 4. Use an inline typeof or discriminant check.
//! Relying on a user-defined type predicate is not in Caldril at level 4. Use an inline typeof or discriminant check.
//! Relying on a user-defined type predicate is not in Caldril at level 4. Use an inline typeof or discriminant check.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.

//# level 3 Read the tested member and write through the checked array item
// spec: CMP-HIL-006(1,9)
class M { a = 1; b?: string; constructor(b?: string) { this.b = b; } get c(): string | undefined { return this.b; } }
function has(x: M): x is M & { b: string } { return x.b !== undefined; }
function hasC(x: M): x is M & { readonly c: string } { return x.c !== undefined; }
for (const x of [new M(), new M("t")]) if (has(x)) { console.log(x.b.length, x.a); x.b = "long"; console.log(x.b); }
const m = new M("abc");
if (hasC(m)) console.log(m.c.length);
type T = { a: number; b?: string; readonly n: number | null };
function hasB(x: T): x is T & { b: string } { return x.b !== undefined; }
function whole(x: T): x is Required<T> { return x.b !== undefined; }
function hasN(x: T): x is T & { readonly n: number } { return x.n !== null; }
function use(x: Required<T>): number { return x.b.length; }
const ts: T[] = [{ a: 1, n: null }, { a: 2, b: "tt", n: 3 }];
for (const x of ts) {
  if (hasB(x)) console.log(x.b.length);
  if (whole(x)) console.log(use(x));
  if (hasN(x)) console.log(x.n + 1);
}
const y = ts.at(1);
if (y === undefined || !hasB(y)) throw new Error("missing b");
y.b = "w";
console.log(ts[1].b);
//= 1 1
//= long
//= 3
//= 2
//= 2
//= 4
//= w

//# level 3 A type guard in generic code reads an object that was made at type arguments
type Cell<T> = { pure: boolean; value?: T };
type Computed<T> = { pure: boolean; deps: number } & { value?: T };
type Full<T> = { pure: boolean; value: T };
function isComputed<T>(o: Cell<T>): o is Computed<T> { return o.pure; }
function isFull<T>(o: Cell<T>): o is Full<T> { return o.value !== undefined; }
function deps<T>(o: Cell<T>): number { return isComputed(o) ? o.deps : -1; }
function read<T>(o: Cell<T>, other: T): T { return isFull(o) ? o.value : other; }
const c: Computed<number> = { pure: true, deps: 2 };
const d: Cell<string> = { pure: false, value: "v" };
console.log(deps(c), deps(d), read(c, 5), read(d, "w"));
class Held<T> { value?: T; constructor(value?: T) { this.value = value; } }
function isHeld<T>(h: Held<T>): h is Held<T> & { value: T } { return h.value !== undefined; }
const h = new Held("abc");
if (isHeld(h)) console.log(h.value.length);
//= 2 -1 5 v
//= 3

//# level 3 An object of the wider type stays one beside the narrower type in a union
type T = { a: number; n?: number };
type R = { a: number; n: number };
function has(x: T): x is R { return x.n !== undefined; }
function text(u: R | T): string { return `${u.n} ${"n" in u}`; }
const x: T = { a: 1 };
const r: R = { a: 1, n: 2 };
if (has(x)) console.log(x.n);
console.log(text(x), text(r));
//= undefined false 2 true

//# level 3 A guard that says wrongly that a member is there traps where the object is read as having it
type T = { a: number; b?: string };
function has(x: T): x is T & { b: string } { return true; }
const x: T = { a: 1 };
if (has(x)) console.log(x.b.length);
//^ trap TypeMismatch: main.ts:4:5: PredicateHolds

//# level 2 Refused for asserting an object type without a distinguishing tag — A guard or an assertion in generic code tells one of several object types by its members
type C<T> = { d: boolean } & { value?: T };
type E = { e: number };
function isC<T>(o: C<T> | E): o is { d: boolean } { return "d" in o; }
function f<T>(o: C<T> | E): boolean { return isC(o) ? o.d : false; }
function g<T>(o: C<T> | E | null): boolean { return (o as { d: boolean }).d; }
console.log(f({ d: true, value: 1 }), f({ e: 1 }), g({ d: true, value: 1 }));
type P = { d: boolean; value?: number };
type R = { d: boolean; value: number };
function read(o: P | E | null): number { return (o as R).value; }
function viewed(q: { readonly value: number }): number { return q.value; }
const p: P = { d: true, value: 4 };
console.log(read(p), viewed(p as R));
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 2 Refused for asserting an object type without a distinguishing tag — An assertion of one of several object types to another traps
type P = { d: boolean; value?: number };
function f(o: P | { e: number }): boolean { return (o as { d: boolean }).d; }
console.log(f({ e: 1 }));
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 3 A guarded object goes on to a type that names only some of its members
interface M { a: number; b?: number }
class K { a = 3; b?: number; constructor(b?: number) { this.b = b; } }
const has = (x: M): x is Required<M> => x.b !== undefined;
const hasK = (x: K): x is K & { b: number } => x.b !== undefined;
class Box { constructor(public q: { b: number }) {} }
const g = (q: { b: number }): number => q.b;
const wide = (q: { readonly b: number | string }): string => `w${q.b}`;
const on = (q: { b: number }): string => wide(q);
const either = (q: { b: number } | string): number => typeof q === "string" ? 0 : q.b;
function given(m: M): { b: number } | null { return has(m) ? m : null; }
const kept: { b: number }[] = [];
for (const m of [{ a: 2 }, { a: 2, b: 5 }] as M[]) {
  console.log(has(m) ? g(m) : "none", given(m)?.b);
  if (has(m)) {
    const q: { b: number } = m;
    q.b++;
    kept.push(m);
    console.log(m.b, on(m), either(m), new Box(m).q.b, { ...m }.b);
  }
}
for (const k of [new K(), new K(7)]) {
  console.log(hasK(k) ? g(k) : "none");
  if (hasK(k)) { kept.push(k); console.log(on(k), new Box(k).q.b); }
}
console.log(kept.map(g).join());
//= none undefined
//= 5 5
//= 6 w6 6 6 6
//= none
//= 7
//= w7 7
//= 6,7

//# level 4 An alias cannot add an undeclared optional member or rely on an unproved predicate
// spec: CMP-HIL-006(1,12)
interface M { a: number; b?: number }
const has = (x: M): x is Required<M> => x.b !== undefined;
const other = { a: 1, b: 5 };
const first: { a: number } = other;
const lone: { a: number } = { a: 1 };
const wider: { a: number; b?: string } = lone;
for (const m of [{ a: 2 }, { a: 2, b: 5 }] as M[])
  if (has(m)) {
    const read: { b: number } = m;
    const narrow: { a: number } = m;
    console.log(m.b + 1, read.b, narrow.a);
  }
console.log(first.a, wider.b);
//! Keeping a narrowed object type while another reference can change it is not in Caldril at level 4. The source type is '{ a: number; }' and the destination is '{ a: number; b?: string | undefined; }' at 'b'. Use a readonly view with stable member types.
//! Relying on a user-defined type predicate is not in Caldril at level 4. Use an inline typeof or discriminant check.

//# level 3 The guard still reads a number when another object declares an optional string
// spec: CMP-HIL-006(1,12)
interface M { a: number; b?: number }
const has = (x: M): x is Required<M> => x.b !== undefined;
const other = { a: 1, b: 5 };
const first: { a: number } = other;
const lone: { a: number; b?: string } = { a: 1 };
const wider: { a: number; b?: string } = lone;
for (const m of [{ a: 2 }, { a: 2, b: 5 }] as M[])
  if (has(m)) {
    const read: { b: number } = m;
    const narrow: { a: number } = m;
    console.log(m.b + 1, read.b, narrow.a);
  }
console.log(first.a, wider.b);
//= 6 5 2
//= 1 undefined

//# a static block may write a file's let without a type, and a closure reads a variable of its own declaration
let x;
class C { static { x = 1; } }
console.log(x);
const { n, read }: { n: number, read: () => number } = { n: 1, read: (): number => n + 1 };
console.log(read());
//= 1
//= 2

//# a class beside an interface that its method gives more narrowly, in ?? without a declared type
class B { m(): number { return 1; } }
interface I { m(): number | string; }
function f(b?: B, s?: I): string { const x = b ?? s; return typeof x?.m(); }
console.log(f(new B()), f(undefined, { m: () => "s" }), f());
//= number string undefined

//# A parameter of the type `A & B` of two type parameters is an object that is both
interface Named { name: string }
interface Aged { age: number }
function merge<A, B>(both: A & B, show: (value: A & B) => string): string { return show(both); }
console.log(merge<Named, Aged>({ name: "Ann", age: 41 }, p => `${p.name} ${p.age} ${Object.keys(p).join(",")}`));
class Pairs<A extends { id: number }, B extends { tag: string }> {
  items: (A & B)[] = [];
  add(item: A & B): this { this.items.push(item); return this; }
  first(): A | undefined { return this.items[0]; }
  tags(): string[] { return this.items.map(item => item.tag + item.id); }
}
const pairs = new Pairs<{ id: number; note?: string }, { tag: string }>();
pairs.add({ id: 1, tag: "a" }).add({ id: 2, tag: "b", note: "x" });
console.log(pairs.tags(), pairs.items, pairs.first());
function inner<A, B>(v: A & B, f: (v: A & B) => number): number { const all: (A & B)[] = [v, v]; return all.map(f).length + f(v); }
function outer<X extends object, Y extends object>(v: X & Y, f: (v: X & Y) => number): number { return inner<X, Y>(v, f) + 1; }
console.log(outer<{ a: number }, { b: number }>({ a: 1, b: 2 }, v => v.a + v.b));
//= Ann 41 name,age
//= ["a1", "b2"] [{ id: 1, tag: "a" }, { id: 2, tag: "b", note: "x" }] { id: 1, tag: "a" }
//= 6

//# A function that generic code returns takes an `A & B`
interface Named { name: string }
interface Aged { age: number }
function both<A, B>(f: (a: A) => string, g: (b: B) => string): (value: A & B) => string { return value => `${f(value)}, ${g(value)}`; }
const show = both((n: Named) => n.name, (a: Aged) => `${a.age} years`);
const wide = { name: "Bo", age: 2, more: true };
console.log(show({ name: "Ann", age: 41 }), show(wide));
//= Ann, 41 years Bo, 2 years

//# a generic intersection can retain its class component
class P { constructor(public x: number) {} }
function same<A, B>(a: A & B): A { return a; }
console.log(same<P, { x: number }>(new P(2)).x);
//= 2

//# level 3 In a generic function too, a closure may capture a variable of a type parameter's type that its own declaration makes
function later<T>(x: T): T { let g: (() => T) | undefined; const { a } = ((h: () => T) => { g = h; return { a: x }; })(() => a); return g!(); }
console.log(later(5), later("s"), later({ q: 1 }), later(undefined));
function arr<T>(x: T, y: T): T[] { let g: (() => T) | undefined; const [p, q] = ((h: () => T): [T, T] => { g = h; return [x, y]; })(() => q); return [p, g!()]; }
console.log(arr(1, 2), arr("a", "b"));
function once<T>(make: () => T): T {
  let result!: T;
  let done = false;
  const get = (): T => { if (!done) { result = make(); done = true; } return result; };
  get();
  return get();
}
let calls = 0;
console.log(once(() => ++calls), once(() => "a"), calls);
//= 5 s { q: 1 } undefined
//= [1, 2] ["a", "b"]
//= 1 a 1

//# alone such a closure that is called before the variable has its value traps
function run(): void {
  function early<T>(x: T): T { const { a } = ((h: () => T) => ({ a: h() }))(() => a); return a; }
  console.log(early(5));
}
run();
//^ trap NullDeref: main.ts:2:83: FirstValue before declaration of a

//# level 3 a variable without a value of a type parameter's type is read by a function after it is assigned
function once<T>(make: () => T): T { let result: T; const get = (): T => result; result = make(); return get(); }
console.log(once(() => 3));
//= 3

//# level 3 and a read that comes before that stops the program
function early<T>(make: () => T): T { let result: T; const get = (): T => result; const x = get(); result = make(); return x; }
console.log(early(() => 3));
//^ trap TypeMismatch: main.ts:2:13: expected Number

//# level 3 the rest of an array read as a readonly array of its elements' base type
class Animal { constructor(readonly name: string) {} }
class Dog extends Animal { constructor(name: string, readonly age: number) { super(name); } }
const dogs = [new Dog("a", 1), new Dog("b", 2), new Dog("c", 3)];
const animals: readonly Animal[] = dogs;
const [first, ...others] = animals;
console.log(first.name, others.map(o => o.name).join(), others[0] === dogs[1]);
const { length } = animals;
console.log(length);
//= a b,c true
//= 3

//# level 3 an object rest over a union's member, and a write through a union, on objects spread into the union
type Disc = { kind: "disc"; r: number }; type Box = { kind: "box"; r: number; w: number };
const discs: Disc[] = [{ kind: "disc", r: 1 }];
const parts: (Disc | Box)[] = [...discs, { kind: "box", r: 2, w: 3 }];
for (const part of parts) { part.r += 10; const { kind, ...rest } = part; console.log(kind, rest.r, "w" in rest); }
console.log(discs[0].r);
//= disc 11 false
//= box 12 true
//= 11

//# level 3 a dictionary's arrays read as readonly arrays of a wider type
class Animal { name = "n"; }
class Dog extends Animal { age = 1; }
const byKey: Record<string, Dog[]> = { a: [new Dog()] };
const seen: (readonly Animal[])[] = [];
for (const key of Object.keys(byKey)) seen.push(byKey[key]!);
byKey["a"]!.push(new Dog());
const { a, ...left } = byKey;
const view: readonly (Animal | string)[] = a!;
console.log(seen[0].length, view.length, Object.keys(left).length);
//= 2 2 0

//# a let without a type holds an array, which is then read as a readonly array of a wider type
let list;
list = [1, 2];
const wide: readonly (number | string)[] = list;
list.push(3);
console.log(wide.join(), wide.length);
let empty = [];
empty.push(4);
const more: readonly (number | undefined)[] = empty;
console.log(more[0]);
//= 1,2,3 3
//= 4

//# level 3 a method read as a readonly property, from a let without a type and through a method of an interface
interface Read { readonly run: (n: number) => number }
interface Call { run(n: number): number }
class Adder { by = 1; run(n: number): number { return n + this.by; } }
let made;
made = new Adder();
const read: Read = made;
const field: Read = { run: n => n * 2 };
const calls: Call[] = [made, field];
made.by = 5;
console.log(read.run(1), calls.map(c => c.run(4)).join());
//= 6 9,8

//# level 3 generic code reads its array as a readonly array of the constraint, or of an interface that the constraint has
interface Named { name: string }
interface Aged extends Named { age: number }
class Dog { age = 1; constructor(public name: string) {} }
class Pup extends Dog {}
function names(xs: readonly Named[]): string { return xs.map(x => x.name).join(); }
function all<T extends Aged>(xs: T[]): string { const view: readonly Named[] = xs; return names(xs) + "/" + view[0].name; }
function through<U extends Aged>(xs: U[]): string { return all(xs) + all<U>([xs[0]]); }
console.log(through([new Dog("a"), new Pup("b")]), all([{ name: "l", age: 2, more: 1 }]));
class Registry<T extends Named> {
  private readonly items: T[] = [];
  add(item: T): this { this.items.push(item); return this; }
  all(): readonly Named[] { return this.items; }
  maybe(): readonly (T | undefined)[] { return this.items; }
}
const registry = new Registry<{ name: string; n: number }>().add({ name: "a", n: 1 });
const seen = registry.all(), maybe = registry.maybe();
registry.add({ name: "b", n: 2 });
console.log(names(seen), maybe[1]!.n, maybe.length);
function nested<T extends Named>(xs: T[][]): string { const view: readonly (readonly Named[])[] = xs; return view.map(names).join("|"); }
console.log(nested([[new Dog("x")], [new Pup("y")]]));
function sum<T extends number>(xs: T[]): number { const view: readonly number[] = xs; return view.reduce((a, b) => a + b, 0); }
console.log(sum([1, 2]));
//= a,b/aa/a l/l
//= a,b 2 2
//= x|y
//= 3

//# level 3 generic code reads its array as a readonly array that may hold undefined, or another type beside it
function first<T>(xs: readonly (T | undefined)[]): T | undefined { return xs.find(x => x !== undefined); }
function show<T>(xs: T[]): string {
  const view: readonly (T | undefined)[] = xs, texts: readonly (T | string)[] = xs;
  const [a, ...rest] = view;
  let absent = 0;
  for (const x of view) if (x === undefined) absent++;
  return [first(xs) === xs[0], a === xs[0], rest.length, rest[0] === xs[1], view.slice(1)[0] === xs[1], view.indexOf(xs[1]), absent, texts[1] === xs[1]].join();
}
console.log(show([1, 2]), show(["a", "b"]));
console.log(show([true, false]), show([{ k: 1 }, { k: 2 }]));
console.log(show([undefined, 1]));
//= true,true,1,true,true,1,0,true true,true,1,true,true,1,0,true
//= true,true,1,true,true,1,0,true true,true,1,true,true,1,0,true
//= false,true,1,true,true,1,1,true

//# a bounded array view supports a length read
interface Long { length: number }
function g<T extends Long>(xs: T[]): number { const view: readonly Long[] = xs; return view.length; }
console.log(g(["ab"]));
//= 1

//# level 3 one of several arrays is read as a readonly array of the elements of all
interface N { readonly n: number }
class B { constructor(readonly n: number) {} }
class C { n = 2; c = 1; }
function f(u: string[] | number[]): readonly (string | number)[] { return u; }
function g(u: B[] | C[]): readonly N[] { return u; }
function h(u: string[] | number[] | undefined): readonly unknown[] { return u ?? []; }
const texts = ["a"];
const view = f(texts);
texts.push("b");
console.log(view.length, view[1], f([7])[0], g([new B(5)])[0].n, g([new C()])[0].n, h([1, 2]).length, h(undefined).length);
//= 2 b 7 5 2 2 0

//# level 3 a readonly array of a wider element type is held by a variable without a type
class A { n = 1; }
class D extends A {}
const list = [1, 2];
const view: readonly (number | string)[] = list;
const dogs: readonly A[] = [new D()];
let q;
q = view;
list.push(3);
const [first, ...rest] = q;
console.log(q.length, q[0], q.indexOf(2), first, rest.length, q === view);
q = dogs;
console.log(q[0].n);
let p = null;
p = view;
console.log(p.map(v => `${v}`).join("+"));
let r;
if (list.length > 2) r = view; else r = "text";
console.log(r.length, typeof r === "string" ? r : r[1]);
//= 3 1 1 1 2 true
//= 1
//= 1+2+3
//= 3 2

//# a const takes what a let without a type holds, whichever object literal it was given
function f(first: boolean): void {
  let v; if (first) v = { a: 1 }; else v = { b: "t" };
  const w = v;
  console.log("a" in w, "b" in w, w.a, w.b, v.a, w === v);
  console.log("a" in w ? "first" : "second");
  const { a, b } = w; console.log(a, b);
}
f(true); f(false);
let k; if ([1].length > 0) k = { k: "n" as const, n: 4 }; else k = { k: "s" as const, s: "t" };
const t = k; console.log(t.k === "n" ? t.n : t.s);
for (const n of [0, 1, 2]) { let x; if (n === 0) x = { a: 1 }; else if (n === 1) x = { b: "t" }; else x = { c: true, a: 3 }; const y = x; console.log(y.a, y.b, y.c, "c" in y); }
//= true false 1 undefined 1 true
//= first
//= 1 undefined
//= false true undefined t undefined true
//= second
//= undefined t
//= 4
//= 1 undefined undefined false
//= undefined t undefined false
//= 3 undefined true true

//# every place takes what a let without a type holds
function id<X>(x: X): X { return x; }
function made(c: boolean) { let v; if (c) v = { a: 1 }; else v = { b: "t" }; return v; }
async function later(c: boolean) { let v; if (c) v = { a: 1 }; else v = { b: "t" }; await Promise.resolve(); return v; }
function* each() { let v; if ([1].length > 0) v = { a: 1 }; else v = { b: "t" }; yield v; }
let v; if ([1].length > 0) v = { a: 1 }; else v = { b: "t" };
console.log([v][0].a, id(v).a, (() => v)().a, { v }.v.a, made(false).b, "a" in made(false));
const u = [1, v] as const; console.log(u[1].a);
for (const w of new Set([v])) console.log("a" in w);
for (const w of each()) console.log("a" in w);
await later(true).then(w => console.log("a" in w, w.b));
//= 1 1 1 1 t false
//= 1
//= true
//= true
//= true undefined

//# level 2 Refused for declaring getters or setters in object literals — the literals inside the literals of a let without a type, and those of a join, have one layout
const c = [1].length > 0; const o = { a: 1 }; const K = "k";
let p; if (c) p = { p: { x: 1 } }; else p = { p: { y: "t" }, q: 1 }; const w = p; console.log("x" in w.p, w.p.x, w.p.y, w.q);
let j; j = c ? { a: 1 } : { b: "t" }; const l = j; console.log("a" in l, l.b);
let s; if (c) s = { ...o, c: 2 }; else s = { b: "t" }; const m = s; if ("a" in m) console.log(m.a, m.c); else console.log(m.b);
let n = null; if (c) n = { [K]: 1 }; else n = { b: "t" }; const h = n; console.log(h.k, h.b);
let g; if (c) g = { get a() { return 1; } }; else g = { b: "t" }; const r = g; console.log("a" in r, r.a);
let i; i = [{ a: 1 }, { b: 2 }]; const q = i; console.log(q[0].a, q[1].a, q[1].b);
let e; [e] = [{ a: 1 }]; if (!c) e = { b: "t" }; const z = e; console.log("a" in z);
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# level 3 a literal that no read finds in another's place keeps its own type
let v; v = { amount: 1 };
const r: Record<string, number> = { ...v }; const o: { amount: number, b?: string } = v; console.log(r.amount, o.b);
v = { b: "t" }; const w = v; console.log(Object.keys(w).join());
v = { amount: 1 }; for (let i = 0; i < 3; i++) v = { amount: v.amount + 1 }; console.log(v.amount);
//= 1 undefined
//= b
//= 4

//# a union of object types enters another by the one member that takes each
type U = { a: number } | { b: string };
class A { a = 1; } class B { b = "t"; }
const has = (x: U): boolean => "a" in x;
let v; if ([1].length > 0) v = { a: 1 }; else v = { b: "t" };
const w = [1].length > 0 ? { a: 1, z: 1 } : { b: "t", z: 2 }; const i = [1].length > 0 ? new A() : new B();
console.log(has(v), has(w), has(i));
const xs: U[] = [v, w, i]; xs.push(v, w, i); console.log(xs.map(has).join(), xs[0] === v);
const m = new Map<number, U>(); m.set(1, v); const s = new Set<U>(); s.add(w); console.log(has(m.get(1)!), has([...s][0]));
console.log(has(v as U), has([1].reduce<U>((x, _) => x, i)), has(new Array<U>(1).fill(w)[0]));
const n: U | null = v; console.log(n !== null && "a" in n);
type T = { k: 1; a: number } | { k: 2; b: string };
const t = [1].length > 0 ? { k: 1 as const, a: 1 } : { k: 2 as const, b: "t" }; const ts: T[] = []; ts.push(t); const x = ts[0];
console.log(x.k === 1 ? x.a : x.b); if (x.k === 1) x.a = 5; console.log(t.a);
//= true true true
//= true,true,true,true,true,true true
//= true true
//= true true true
//= true
//= 1
//= 5

//# a union entry can share the fields of both alternatives
type U = { a: number } | { b: string };
const v = [1].length > 0 ? { a: 1, b: "x" } : { b: "t" };
const xs: U[] = [];
console.log(xs.includes(v));
xs.push(v);
//= false

//# level 3 a list that starts empty holds the functions that are pushed
let q; q = []; q.push((x: number): number => x + 1); const p = q;
console.log(p[0](1), q[0](2), q.map(f => f(3)).join()); for (const f of q) console.log(f(4));
const l = []; l.unshift((x: number): number => x * 2); l.push(Math.abs); console.log(l[0](4), l[1](-3), l.length);
const m: (number | (() => number))[] = []; m.push(() => 1); m.push(2); const v = m[0]; console.log(typeof v === "function" ? v() : v);
//= 2 3 4
//= 5
//= 8 3 2
//= 1

//# level 3 a list that starts empty holds objects of several types, each with the members of the others
let l; l = []; l.push({ a: 1 }); l.push({ b: "t" }); console.log(l[1].b, l[0].a, l[0].b, "b" in l[1], "a" in l[1]);
const m = []; m.push({ a: 1 }, { b: "t" }); for (const x of m) console.log("a" in x, x.b); console.log(m.map(x => x.b ?? "-").join());
const f = () => { const n = []; n.push({ o: { a: 1 } }); n.push({ o: { b: "t" } }); return n; }; console.log(f()[1].o.b, [...m][1].b);
//= t 1 undefined true false
//= true undefined
//= false t
//= -,t
//= t t

//# level 3 a list is read as the objects that it holds so far
const l = []; l.push({ a: 1 }); console.log(l[0].a, l.map(x => x.a).join()); for (const x of l) console.log(x.a);
const [y] = l; console.log(y.a); const z = l.pop(); console.log(z?.a); l.push({ b: "t" }); console.log(l[0].b, l.length);
//= 1 1
//= 1
//= 1
//= 1
//= t 1

//# a list of objects of several types goes into a place with a declared type
type S = { k: 1, first: number } | { k: 2, second: string };
const f = (): S[] => { const l = []; l.push({ k: 1 as const, first: 1 }); l.push({ k: 2 as const, second: "t" }); console.log(l[1].second, l[0].second); for (const x of l) console.log(x.first); return l; };
console.log(f().map(x => x.k === 1 ? x.first : x.second).join());
const g = (u: ({ first: number } | { second: string })[]): string => u.map(x => "first" in x ? "a" : x.second).join();
const l = []; l.push({ first: 1 }); l.push({ second: "t" }); console.log(g(l), "first" in l[1], l[1].second);
let t: ({ first: number } | { second: string })[] = []; const m = []; m.push({ first: 1 }); m.push({ second: "t" }); t = m; t.push({ first: 3 }); console.log(m.length, m[2].second, t === m);
//= t undefined
//= 1
//= undefined
//= 1,t
//= a,t false t
//= 3 undefined true

//# level 3 a compound assignment to a narrowed member of a variable that a closure writes
type U = { k: 1, n: number } | { k: 2, s: string };
class A { k = 1 as const; n = 1; } class B { k = 2 as const; s = ""; }
const v: U = ([{ k: 1, n: 4 }] as U[])[0]; let w: U | undefined; const put = (): number => { w = v; return 2; }; w = v; put();
if (w.k === 1) w.n++;
if (w.k === 1) w.n += put();
if (w.k === 1) console.log(w.n--, w.n *= 2, v.k === 1 ? v.n : 0);
const c: A | B = ([new A()] as (A | B)[])[0]; let d: A | B | undefined; const set = (): void => { d = c; }; d = c; set(); if (d.k === 1) d.n += 4; console.log(c.k === 1 ? c.n : 0);
//= 7 12 12
//= 5

//# level 3 a variable without a type that holds an empty list or another empty value
let q; q = []; console.log(q.length); q.push({ first: 1 }); q.push({ second: "t" }); console.log(q[1].second, "first" in q[1]);
let r; if ([1].length > 0) r = []; else r = [1]; console.log(r.length);
let m; m = new Map<string, number>(); console.log(m.size); m = {}; m = []; m.push("s"); console.log(m[0]);
const f = (): number => { let n; n = []; return n.length; }; console.log(f());
//= 0
//= t false
//= 0
//= 0
//= s
//= 0

//# an object literal beside an instance of a class in an array is not an instance
class Made { a = 1; b = "t"; } const l = [new Made(), { a: 2, b: "u" }]; console.log(l[1].b, l[1] instanceof Made, l[0] instanceof Made);
//= u false true

//# an object literal beside an instance of a class in an array of a declared object type
class Made { a = 1; b = "t"; } const l: { a: number, b: string }[] = [new Made(), { a: 2, b: "u" }]; console.log(l[1].b, l[0].b);
//= u t

//# level 2 Refused for a `for...in` loop — An object is made member by member from a schema of parsers, and its type is what the parsers give
type Parser<T> = { readonly parse: (raw: string | undefined) => T };
const text: Parser<string> = { parse: raw => raw ?? "" }; const count: Parser<number> = { parse: raw => Number(raw ?? "0") };
function fromQuery<T>(spec: { readonly [K in keyof T]: Parser<T[K]> }, query: Record<string, string | undefined>): T {
    const out: Partial<T> = {};
    for (const k in spec) out[k] = spec[k].parse(query[k]);
    return out as T;
}
const q = fromQuery({ name: text, page: count }, { name: "ann", page: "3" }); console.log(q.name, q.page + 1);
const base = { user: "u", page: 9 }; const c = { ...base, ...q }; console.log(c.user, c.page, Object.keys(c).join());
const size = fromQuery({ h: count, w: count }, { w: "2" }); console.log(size.w - 1, size.h, Object.keys(size).join());
const api = { fromQuery }; console.log(api.fromQuery({ page: count }, { page: "8" }).page);
interface Circle { kind: "circle"; r: number } interface Box { kind: "box"; w: number }
const only = <const V extends string>(v: V): Parser<V> => ({ parse: () => v });
function shape(of: Record<string, string | undefined>): Circle | Box { return of["r"] === undefined ? fromQuery<Box>({ kind: only("box"), w: count }, of) : fromQuery<Circle>({ kind: only("circle"), r: count }, of); }
for (const s of [shape({ r: "2" }), shape({ w: "7" })]) console.log(s.kind === "circle" ? s.r * 2 : s.w);
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 2 Refused for a `for...in` loop — Schemas nest, hold arrays, live in a class, and may leave members out
type Parser<T> = { readonly parse: (raw: string | undefined) => T };
const text: Parser<string> = { parse: raw => raw ?? "" }; const count: Parser<number> = { parse: raw => Number(raw ?? "0") };
function object<T>(spec: { readonly [K in keyof T]: Parser<T[K]> }): Parser<T> {
    return { parse: raw => { const parts = (raw ?? "").split(";"); const out: Partial<T> = {}; let i = 0; for (const k in spec) out[k] = spec[k].parse(parts.at(i++)); return out as T; } };
}
function list<T>(item: Parser<T>): Parser<T[]> { return { parse: raw => (raw ?? "").split("|").map(part => item.parse(part)) }; }
const v = object({ name: text, size: object({ w: count }), tags: list(text) }).parse("ann;3;x|y"); console.log(v.name, v.size.w + 1, v.tags.length, v.tags[1]);
class Schema<T> {
    constructor(private readonly spec: { readonly [K in keyof T]: Parser<T[K]> }) {}
    names(): string[] { return Object.keys(this.spec); }
    read(query: Record<string, string | undefined>): T { const out: Partial<T> = {}; for (const k in this.spec) { const v = this.spec[k].parse(query[k]); out[k] = v; } return out as T; }
}
const s = new Schema({ name: text, page: count }); const q = s.read({ name: "z", page: "2" }); console.log(s.names().join(), q.name, q.page + 1, new Schema({ x: count }).read({ x: "5" }).x);
function some<T>(spec: { readonly [K in keyof T]?: Parser<T[K]> }, query: Record<string, string | undefined>): Partial<T> { const out: Partial<T> = {}; for (const k in spec) out[k] = spec[k]?.parse(query[k]); return out; }
const p = some<{ name: string; page: number }>({ name: text }, { name: "x", page: "1" }); console.log(p.name, p.page, Object.keys(p).join());
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.

//# level 2 Refused for a `for...in` loop — A member that the loop's key selects is called with the member of another mapped type, and may give a fixed type
interface Codec<T> { write(value: T): string }
const S: Codec<string> = { write: v => "s:" + v }; const N: Codec<number> = { write: v => "n:" + (v + 1) };
function show<T>(spec: { readonly [K in keyof T]: Codec<T[K]> }, value: Readonly<T>): string { let s = ""; for (const k in spec) s += k + "=" + spec[k].write(value[k]).toUpperCase() + ";"; return s; }
console.log(show({ a: S, b: N }, { a: "x", b: 2 }), show({ a: N }, { a: 5 }));
function valid<T>(rules: { readonly [K in keyof T]: (v: T[K]) => boolean }, value: Readonly<T>): boolean { for (const k in rules) if (!rules[k](value[k])) return false; return true; }
console.log(valid({ a: (v: string) => v !== "", b: (v: number) => v > 0 }, { a: "q", b: 1 }), valid({ a: (v: string) => v !== "" }, { a: "" }));
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.

//# level 2 Refused for a `for...in` loop — The assertion to the type parameter tests that each member it requires is there
type Parser<T> = { readonly parse: (raw: string | undefined) => T };
const text: Parser<string> = { parse: raw => raw ?? "" }; const count: Parser<number> = { parse: raw => Number(raw ?? "0") };
function half<T>(spec: { readonly [K in keyof T]: Parser<T[K]> }): T { const out: Partial<T> = {}; for (const k in spec) { out[k] = spec[k].parse("1"); break; } return out as T; }
half({ page: count }); half({ name: text, page: count });
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 4 a retained mapped object cannot be populated through unchecked assertions
let seen: unknown = null;
function kept<T>(spec: { readonly [K in keyof T]: () => T[K] }): T { const out: Partial<T> = {}; seen = out; for (const k in spec) out[k] = spec[k](); return out as T; }
function last<T>(spec: { readonly [K in keyof T]: () => T[K] }): T { const out: Partial<T> = {}; try { for (const k in spec) out[k] = spec[k](); return out as T; } finally { console.log(Object.keys(out).join()); } }
kept({ a: () => 1 }); last({ a: () => 1 });
//! A `for...in` loop is not in Caldril at level 4. Iterate over Object.keys with for of.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.
//! A `for...in` loop is not in Caldril at level 4. Iterate over Object.keys with for of.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.

//# A schema that its type parameter only bounds is refused, and the message shows the form that is safe
type Parser<T> = { readonly parse: (raw: string | undefined) => T };
function names<S extends Record<string, Parser<unknown>>>(spec: S): void { for (const k in spec) console.log(k); }
//! A `for...in` loop is not in Caldril at level 4. Iterate over Object.keys with for of.

//# A member of a mapped type is named where the bound of the type parameter has it
type Flags<T> = { [K in keyof T]: boolean };
function first<T extends { a: number }>(f: Flags<T>, p: Partial<T>): string { p.a = 3; const { a } = p; return `${f.a} ${a}`; }
const x: Partial<{ a: number; b: string }> = {}; console.log(first<{ a: number; b: string }>({ b: false, a: true }, x), x.a, x.b);
//= true 3 3 undefined

//# a mapped key pattern can describe an object literal
type Events = { [K in `on_${string}`]: number };
const e: Events = { on_a: 1 };
console.log(e.on_a ?? 0);
//= 1

//# level 3 A Record whose names are a pattern
const e: Record<`on_${string}`, number> = { on_a: 1 }; console.log(e["on_a"]);
//= 1

//# level 3 a class that is viewed as one of the lists' types beside joined untyped lists
class Held { a = 1; } const v: { a: number } = new Held(); const x = []; x.push({ a: 2 }); const y = []; y.push({ b: "t" });
const z = [x[0]!, y[0]!, v]; for (const o of [...x, ...y]) console.log(o.b, o.a); console.log(v.a, z.length);
//= undefined 2
//= t undefined
//= 1 3

//# an object of a list of different literals is given to a parameter with optional readonly members
type O = { readonly a: number; readonly b?: number }; const f = (o: O): string => `${o.b ?? o.a}${"b" in o}`;
const l = [{ a: 1, b: 2 }, { a: 3 }]; console.log(l.map(o => f(o))); for (const o of l) console.log(f(o));
const v = l.length > 5 ? { a: 1, b: 2 } : { a: 3 }; console.log(f(v)); const m = []; m.push({ a: 1, b: 2 }); m.push({ a: 4 }); console.log(m.map(f));
//= ["2true", "3false"]
//= 2true
//= 3false
//= 3false
//= ["2true", "4false"]

//# level 3 joined untyped lists, a default of a pattern and a rest without members in one program
const x = []; x.push({ a: 1 }); const y = []; y.push({ b: "t" });
class Own { readonly n = 2; [Symbol.iterator](): ArrayIterator<number> { return [this.n].values(); } }
const f = (o?: Own): number => { let t = 0; for (const i of o ?? []) t += i; return t; };
for (const o of [...x, ...y]) { const { a = f(new Own()), b = "none" } = o; console.log(a, b); }
const { a, ...r } = x[0]!; console.log({ ...r, sum: a + f() });
//= 1 none
//= 2 t
//= { sum: 1 }

//# A Map, a Set and an instance of a generic class are made with the type arguments that their place needs.
interface Part { readonly id: string; note?: string; }
class Shelf<T> { constructor(readonly items: Map<string, T>) {} }
function count(parts: Map<string, Part>): number { return parts.size; }
const parts: Map<string, Part> = new Map([["a", { id: "a" }]]);
parts.set("b", { id: "b", note: "later" });
const mixed: Set<number | string> = new Set([1]);
mixed.add("x");
const shelf = new Shelf<Part>(new Map([["c", { id: "c" }]]));
shelf.items.get("c")!.note = "written";
const other: Shelf<number | null> = new Shelf(new Map([["d", 4]]));
other.items.set("e", null);
console.log(parts.get("b")!.note, mixed.size, count(new Map([["f", { id: "f" }]])), shelf.items.get("c")!.note, other.items.size);
//= later 2 1 written 2

//# level 2 Refused for a `for...in` loop — a schema's objects in a list without a type, a pattern with a rest, and a promise
type Parser<T> = { readonly parse: (raw: string | undefined) => T };
const text: Parser<string> = { parse: raw => raw ?? "" }; const count: Parser<number> = { parse: raw => Number(raw ?? "0") };
async function read<T>(spec: { readonly [K in keyof T]: Parser<T[K]> }, query: Promise<Record<string, string | undefined>>): Promise<T> { const given = await query; const out: Partial<T> = {}; for (const k in spec) out[k] = spec[k].parse(given[k]); return out as T; }
const l = []; for (const page of ["1", "2"]) l.push(await read({ name: text, page: count }, Promise.resolve({ name: "n" + page, page })));
const { name, ...rest } = l[1]!; console.log(name, rest.page + l.length, l.map(x => x.page).join());
const [a, b] = await Promise.all([read({ a: count }, Promise.resolve({ a: "4" })), read({ b: text }, Promise.resolve({}))]); console.log(a.a, b.b === "");
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 2 Refused for a `for...in` loop — schemas and a generic function that merges two objects
type Parser<T> = { readonly parse: (raw: string) => T };
const count: Parser<number> = { parse: raw => Number(raw) }; const text: Parser<string> = { parse: raw => raw };
function from<T>(spec: { readonly [K in keyof T]: Parser<T[K]> }, raw: string): T { const out: Partial<T> = {}; for (const k in spec) out[k] = spec[k].parse(raw); return out as T; }
function stamped<T extends object>(value: T, user: string) { return { ...value, user }; }
const r = stamped(from({ a: count, b: text }, "7"), "u"); console.log(r.a + 1, r.b, r.user);
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 2 Refused for a `for...in` loop — the handlers of a mapped type are called in a loop, with the member of an event
type Handlers<T> = { readonly [K in keyof T]?: (value: T[K]) => void };
function emit<T>(on: Handlers<T>, event: Readonly<T>): string[] { const ran: string[] = []; for (const k in on) { const h = on[k]; if (h) { h(event[k]); ran.push(k); } } return ran; }
interface E { open: number; close: string }
console.log(emit<E>({ close: v => console.log(v + "!") }, { open: 1, close: "c" }).join());
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.

//# level 4 a mapped write must fit the actual member, even when its constraint permits the value
type W<T> = { -readonly [K in keyof T]: T[K] };
function f<T extends { readonly a: number | string }>(p: W<T>): void { p.a = "x"; }
const a = { a: 1 }; f(a); console.log(a.a);
//! writable-field-views

//# level 3 a readonly array of a narrower element type comes back out of an object or a tuple of a generic function
const held = [1];
const v: readonly (number | string)[] = held;
function member<X>(o: { x: X }): X { return o.x; }
function part<X>(t: [number, X]): X { return t[1]; }
function perhaps<X>(t: [number, X | undefined]): X | undefined { return t[1]; }
function deep<X>(m: { a: { b: X }[] }): X { return m.a[0].b; }
class Kept<X> { constructor(public t: [number, X], public o: { x: X }) {} first(): X { return this.t[1]; } second(): X { return this.o.x; } }
const kept = new Kept([1, v], { x: v });
held.push(5);
console.log(member({ x: v }) === v, part([1, v]).length, perhaps([1, v])?.length, deep({ a: [{ b: v }] })[1], kept.first() === v, kept.second().length);
console.log(member({ x: 3 }) + 1, part([1, "s"]), part([1, false]), perhaps<number>([1, undefined]));
//= true 2 2 5 true 2
//= 4 s false undefined

//# patterns of a generic function take a readonly array of a narrower element type
const held = [1];
const v: readonly (number | string)[] = held;
function f<X>(t: [number, X], o: { x: X }, d: X): X[] {
    const [, a] = t; const [, b = d] = t; const { x } = o;
    let n: number; let c: X; let e: X = d; let g: X = d;
    [n, c] = t; [n, e = d] = t; ({ x: g } = o);
    for (const [, h] of [t]) return [a, b, x, c, e, g, h];
    return [];
}
console.log(f([1, v], { x: v }, []).map(each => each === v).join());
console.log(f([1, 2], { x: 3 }, 4).join(), f([1, "p"], { x: "q" }, "r").join());
//= true,true,true,true,true,true,true
//= 2,2,3,2,2,3,2 p,p,q,p,p,q,p

//# level 3 alone a guard that says of another array that it is the type parameter's still ends in a trap
function f<X, Y>(o: { x: X | Y }, is: (v: X | Y) => v is X): X | null { if (is(o.x)) return o.x; return null; }
const r = f<number[], string[]>({ x: ["a"] }, (v): v is number[] => true);
console.log(r === null ? "null" : r[0] + 1);
//^ trap TypeMismatch: main.ts:1:77: PredicateHolds

//# the console writes an object, a tuple or a collection that holds a readonly array of a narrower element type
const held = [2, 1]; const w: readonly (number | string)[] = held;
const t: [number, readonly (number | string)[]] = [1, w]; const o: { a: readonly (number | string)[] | string[] | null } = { a: w };
console.log(t, o, [w], new Map([["a", w]]), new Set([w]));
//= [1, [2, 1]] { a: [2, 1] } [[2, 1]] Map(1) { "a" => [2, 1] } Set(1) { [2, 1] }

//# alone promises of a tuple whose position is a readonly array of a narrower element type
const held = [2, 1]; const v: readonly (number | undefined)[] = held; const t: [number, readonly (number | undefined)[]] = [1, v];
await Promise.all(t).then(([n, xs]) => console.log(n, xs.length, xs === v)); await Promise.all([1, v] as [number, readonly (number | undefined)[]]).then(r => console.log(r[1].length));
//= 1 2 true
//= 2

//# level 3 an object with a method is read through a readonly property of a function type, also in a readonly array
// spec: CMP-HIL-014(1)
interface Task { n: number; run(): string }
type Runs = { readonly run: () => string };
class Job { constructor(public n: number) {} run(): string { return `job ${this.n}`; } }
const literal: Task = { n: 1, run() { return `literal ${this.n}`; } };
const one: Runs = literal; const held = one.run; literal.n = 2;
try { held(); } catch (e) { console.log(e instanceof TypeError); }
console.log(one.run(), literal.run());
const tasks: Task[] = [literal, new Job(3)]; const views: readonly Runs[] = tasks;
tasks.push(new Job(4));
console.log(views.map(view => view.run()).join(), views.length);
const deep: { readonly o: Runs } = { o: literal }; const { run } = deep.o;
try { run(); } catch (e) { console.log(e instanceof TypeError); }
console.log(deep.o.run());
function get<V>(from: { get(): V }): V { const view: { readonly get: () => V } = from; return view.get(); }
console.log(get({ get() { return 5; } }), get({ get() { return "x"; } }));
//= true
//= literal 2 literal 2
//= literal 2,job 3,job 4 3
//= true
//= literal 2
//= 5 x

//# level 3 an optional method is an optional readonly property, absent where the object has none
interface Plugin { start?(): string }
const plugins: Plugin[] = [{ start() { return "on"; } }, {}];
const views: readonly { readonly start?: () => string }[] = plugins;
console.log(views.map(view => view.start?.() ?? "none").join(), views[1].start === undefined);
//= on,none true

//# level 4 a method cannot be detached into a writable callback property
interface Task { run(): string }
const t: Task = { run() { return "x"; } }; const r: { run: () => string } = t;
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. The source type is 'Task' and the destination is '{ run: () => string; }' at 'run'. Call it on its receiver inside an arrow function.

//# level 4 a class method cannot lose its receiver through a callback property
interface Task { run(): string }
class C { run(x?: number): string { return "c" + (x ?? "-"); } }
const t: Task = new C(); const r: { readonly run: () => string } = t;
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. The source type is 'Task' and the destination is '{ readonly run: () => string; }' at 'run'. Call it on its receiver inside an arrow function.

//# A variable without a type is found by its symbol, beside members of its name
class A { v = 1; w = 2; }
const o = new A();
{ let v; if ([1].length > 0) v = { a: 1 }; else v = { b: "t" }; console.log("a" in v, o.v, o?.v); }
{ let w; w = { a: 1 }; const { w: q } = o; if (q > 1) w = { b: "t" }; console.log("b" in w, q); }
//= true 1 1
//= true 2

//# level 2 Refused for accessing an object through `any` or `unknown` — A literal at a place of any type takes what a changed variable holds
let v: { n: number } | undefined = { n: 1 };
const drop = (): void => { v = undefined; };
const show = (x: unknown): void => console.log((x as unknown[])[0] === undefined);
if (v !== undefined) { drop(); const w = v; show([w]); show([v]); console.log({ w }, { a: { v } }); const l: unknown[] = [{ v }]; console.log(l); }
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.

//# level 4 an assertion cannot erase incompatible array elements
const a = [1, "b"] as number[]; const b = [[1], ["b"]] as number[][];
//! Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.

//# level 2 Refused for asserting an object type without a distinguishing tag — an array literal asserted to an element type that each of its elements may be
const u = (x: number | string) => [x, 2] as number[]; console.log(u(1).join(), ([1, 2] as (number | string)[]).length);
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 3 a method of a generic class is read through a readonly property of a function type, at the types of the instance
// spec: CMP-HIL-014(1)
class Held<T> { constructor(public v: T) {} get(): T { return this.v; } all(): T[] { return [this.v]; } put(x: T): void { this.v = x; } }
class Named extends Held<string> { extra = 1; }
class Twice extends Held<number> { override get(): number { return this.v * 2; } }
class Lists<U> extends Held<U[]> {}
type Reads<T> = { readonly get: () => T; readonly all: () => T[] };
const n: Reads<string> = new Named("n"); const t: Reads<number> = new Twice(4); const l: Reads<number[]> = new Lists([1, 2]);
const get = () => t.get(); console.log(n.get(), n.all().join(), t.get(), get(), t.all().join(), l.get().length);
const list: readonly { readonly get: () => number }[] = [new Held(1), new Twice(2)]; console.log(list.map((x) => x.get()).join());
const held = new Held(5); const w: { readonly put: (x: number) => void } = held; w.put(6); console.log(held.v);
function read<V>(from: { get(): V }): V { const view: { readonly get: () => V } = from; return view.get(); }
console.log(read(new Held("s")), read(new Twice(3)), read({ get() { return true; } }));
//= n n 8 8 4 2
//= 1,4
//= 6
//= s 6 true

//# level 3 a member that can be undefined is written through a view where it is optional
const held: { a: number; b: string | undefined; c: number | undefined } = { a: 1, b: "x", c: 2 };
const view: { a: number; b?: string; c?: number } = held;
view.b = "y"; view.c = undefined;
console.log(held, view.b);
//= { a: 1, b: "y", c: undefined } y

//# a member that cannot be undefined is not written through a view where it is optional
const text: { b: string } = { b: "x" }; const none: { b: string | null } = { b: "x" };
const one: { b?: string } = text; const two: { b?: string | null } = none;
one.b = undefined; two.b = undefined;
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is '{ b: string; }' and the destination is '{ b?: string | undefined; }' at 'b'. Write through the original type or make a separate copy.
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is '{ b: string | null; }' and the destination is '{ b?: string | null | undefined; }' at 'b'. Write through the original type or make a separate copy.

//# level 2 Refused for a `for...in` loop — what a loop's key selects is called, its result read, and given to what takes an unknown
interface Checked<T> { readonly ok: boolean; readonly data: T }
type Checks<T> = { readonly [K in keyof T]: { check(value: string): Checked<T[K]> } };
function show(value: unknown): string { return typeof value === "number" ? `number ${value}` : typeof value; }
function run<T>(checks: Checks<T>, given: string): string[] {
  const lines: string[] = [];
  for (const name in checks) { const result = checks[name].check(given); lines.push(`${name} ${result.ok} ${show(result.data)}`, show(checks[name].check(given).data)); }
  return lines;
}
console.log(run({ n: { check: v => ({ ok: v !== "", data: Number(v) }) }, s: { check: v => ({ ok: true, data: v }) } }, "4").join());
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.

//# level 2 Refused for a `for...in` loop — an object that a loop filled is a part of what is returned
type Reads<T> = { readonly [K in keyof T]: () => T[K] };
function kept<T>(reads: Reads<T>): { readonly data: T } { const out: Partial<T> = {}; for (const k in reads) out[k] = reads[k](); return { data: out as T }; }
function based<T extends object>(reads: Reads<T>): { id: number } & T { const out: Partial<T> = {}; for (const k in reads) out[k] = reads[k](); return { id: 7, ...(out as T) }; }
const all = based({ a: () => "x" });
console.log(kept({ a: () => 1 }).data.a, all.id, all.a);
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! Asserting that a value is callable is not in Caldril at level 2. Pass a function with a declared signature.

//# level 2 Refused for asserting an object type without a distinguishing tag — a JSON object as a Record of unknown values
const given: unknown = JSON.parse('{"a":1,"b":null}');
if (typeof given === "object" && given !== null) { const record = given as Record<string, unknown>; console.log(record["a"], record["b"], record["c"]); }
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 2 Refused for accessing an object through `any` or `unknown` — another map as a Record of unknown values
const given: unknown = new Map([["a", 1]]);
const record = given as Record<string, unknown>;
console.log(record["a"]);
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.

//# a class gives its base a `T | undefined` of its own and overrides a method that gives `T | undefined`
abstract class S<T> { abstract check(v: T | undefined): T | undefined; }
class N extends S<number> { check(v: number | undefined): number | undefined { return v === undefined ? 9 : v + 1; } }
class O<T> extends S<T | undefined> { constructor(private readonly i: S<T>) { super(); } check(v: T | undefined): T | undefined { const w: T | undefined = v; return w === undefined ? w : this.i.check(w); } }
const o = new O(new N()); console.log(o.check(3), o.check(undefined)); const p: S<number | undefined> = o; console.log(p.check(4), (p.check(4) ?? 0) + 1);
class P<T> extends O<T> { override check(v: T | undefined): T | undefined { return super.check(v); } }
const q = new P(new N()); console.log(q.check(1)); const xs = [q.check(1)]; console.log(xs);
class R<T> extends S<T | undefined> { check(v: T | undefined): T | undefined { return v; } } console.log(new R<string>().check("a"), new R<string>().check(undefined), new R<boolean>().check(false));
//= 4 undefined
//= 5 6
//= 2
//= [2]
//= a undefined false

//# an override in a generic class gives a list, a union, a function or an object where the base gives `T | undefined`
class C { constructor(readonly n: number) {} }
abstract class S<T> { abstract get(v: string): T | undefined; }
class A<T> extends S<T[]> { constructor(private readonly x: T) { super(); } get(v: string): T[] | undefined { return v === "" ? undefined : [this.x]; } }
class N<T> extends S<number> { constructor(readonly x: T) { super(); } get(v: string): number { return v.length; } }
class K<T> extends S<C> { constructor(readonly x: T) { super(); } get(v: string): C | undefined { if (v === "") return undefined; return new C(v.length); } }
class F<T> extends S<() => T> { constructor(readonly x: T) { super(); } get(v: string): (() => T) | undefined { return v === "" ? undefined : () => this.x; } }
class O<T> extends S<{ readonly v: T }> { constructor(readonly x: T) { super(); } get(v: string): { readonly v: T } | undefined { return v === "" ? undefined : { v: this.x }; } }
class M<T> extends S<T[]> { constructor(readonly inner: S<T[]>) { super(); } get(v: string): T[] | undefined { const xs = this.inner.get(v); xs?.reverse(); return xs; } }
const a = new A("q"); console.log(a.get("1")?.length, a.get("1")?.[0]?.toUpperCase(), a.get("")); const xs: string[] | undefined = a.get("1"); console.log(xs);
const n = new N("q"); console.log(n.get("abc") + 1); const ns: S<number> = n; console.log((ns.get("ab") ?? 0) + 1);
console.log(new K(1).get("abc")?.n, new K(1).get(""), new F(5).get("a")?.(), new O(true).get("z")?.v, new M(a).get("1"));
const sf: S<() => number> = new F(6); const g = sf.get("a"); if (g) console.log(g() + 1);
//= 1 Q undefined
//= ["q"]
//= 4
//= 3
//= 3 undefined 5 true ["q"]
//= 7

//# alone an async override of a method that gives `T | undefined`, where the class gives a promise
abstract class S<T> { abstract get(): T | undefined; }
class A<T> extends S<Promise<T>> { constructor(private readonly x: T) { super(); } async get(): Promise<T> { return this.x; } }
const s: S<Promise<number>> = new A(4);
console.log(await new A(3).get(), await s.get());
//= 3 4

//# an override gives a list to its own class's caller and to the base's, and calls the one above it
abstract class S<T> { get(): T | undefined { return undefined; } }
class A<T> extends S<T[]> { constructor(protected readonly x: T) { super(); } override get(): T[] { return super.get() ?? [this.x]; } }
class B<T> extends A<T> { override get(): T[] { return [...super.get(), this.x]; } }
console.log(new B(3).get().length, new A("k").get().map(x => x + "!")); const s: S<string[]> = new B("p"); console.log(s.get());
//= 2 ["k!"]
//= ["p", "p"]

//# level 2 Refused for deleting a property with `delete` — a predicate says that a dictionary of JSON is a Record, and it is read, written, listed and changed
function isRecord(v: unknown): v is Record<string, unknown> { return typeof v === "object" && v !== null; }
const read: unknown = JSON.parse('{"a":1}');
if (isRecord(read)) { read["b"] = 2; console.log(read["b"], Object.keys(read).join()); delete read["b"]; for (const k in read) console.log(k, read[k]); }
const counts: unknown = { x: 1 } as Record<string, number>; const isCounts = (v: unknown): v is Record<string, number> => true;
if (isCounts(counts)) { counts["x"]++; counts["x"] += 2; counts["y"] ??= 5; console.log(counts["x"], counts["y"]); }
const isMap = (v: unknown): v is Map<string, number> => true; const map: unknown = new Map([["a", 1]]); if (isMap(map)) console.log(map.get("a"), map.size);
//! Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.

//# level 3 a predicate says that a Map is a Record, and a read of it stops
function isRecord(v: unknown): v is Record<string, unknown> { return typeof v === "object" && v !== null; }
const value: unknown = new Map<string, unknown>([["a", 1]]);
if (isRecord(value)) console.log(value["a"]);
//^ trap TypeMismatch: main.ts:3:5: PredicateHolds

//# level 3 a predicate says that a Set is a Record, and a read of it stops
function isRecord(v: unknown): v is Record<string, unknown> { return typeof v === "object" && v !== null; }
const value: unknown = new Set(["a"]);
if (isRecord(value)) console.log(value["a"]);
//^ trap TypeMismatch: main.ts:3:5: PredicateHolds

//# level 3 a predicate says that an array is a Record, and a read of it stops
function isRecord(v: unknown): v is Record<string, unknown> { return typeof v === "object" && v !== null; }
const value: unknown = [1];
if (isRecord(value)) console.log(value["a"]);
//^ trap TypeMismatch: main.ts:3:5: PredicateHolds

//# level 3 a predicate says that an instance is a Record, and a read of it stops
function isRecord(v: unknown): v is Record<string, unknown> { return typeof v === "object" && v !== null; }
class Point { a = 1; }
const value: unknown = new Point();
if (isRecord(value)) console.log(value["a"]);
//^ trap TypeMismatch: main.ts:4:5: PredicateHolds

//# level 3 a predicate says that a Date is a Record, and a read of it stops
function isRecord(v: unknown): v is Record<string, unknown> { return typeof v === "object" && v !== null; }
const value: unknown = new Date(0);
if (isRecord(value)) console.log(value["a"]);
//^ trap TypeMismatch: main.ts:3:5: PredicateHolds

//# level 3 a member that a predicate says is a Record holds a Map
function isRecord(v: unknown): v is Record<string, unknown> { return typeof v === "object" && v !== null; }
const held: { value: unknown } = { value: new Map<string, unknown>([["a", 1]]) };
if (isRecord(held.value)) held.value["b"] = 2;
//^ trap TypeMismatch: main.ts:3:5: PredicateHolds

//# level 2 Refused for accessing an object through `any` or `unknown` — what JSON.parse made is no Map
const value: unknown = JSON.parse('{"a":1}');
console.log((value as Map<string, unknown>).get("a"));
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.

//# level 2 Refused for a `for...in` loop — a mapped type of nothing has no members, and generic code makes {} of it
interface Schema<T> { readonly check: (value: unknown) => T }
type Shape<T> = { readonly [K in keyof T]: Schema<T[K]> };
function object<T>(shape: Shape<T>): Schema<T> { return { check: v => { const out: Partial<T> = {}; for (const k in shape) out[k] = shape[k].check(v); return out as T; } }; }
function count<T extends object>(shape: Shape<T>): number { let n = 0; for (const k in shape) n++; return n + Object.keys(shape).length; }
const user = object({ id: { check: () => 7 }, extra: object({}) }).check(1);
console.log(user.id, typeof user.extra, user.extra === undefined, count({}));
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.

//# level 4 a mapped object must be enumerated with explicit keys
type Shape<T> = { readonly [K in keyof T]: () => T[K] };
function count<T>(shape: Shape<T>): number { let n = 0; for (const k in shape) n++; return n; }
const o = { a: () => 1 };
count<unknown>(o);
let later = {}; later = { a: 1 };
count(later);
//! A `for...in` loop is not in Caldril at level 4. Iterate over Object.keys with for of.

//# level 3 a mapped type over names chosen from a dictionary, or over one beside {}, is a dictionary
type OptionalNames<T> = { [K in keyof T]-?: undefined extends T[K] ? K : never }[keyof T];
type Flat<T> = { [K in keyof T]: T[K] };
type Members<T> = Flat<{ [K in Exclude<keyof T, OptionalNames<T>>]: T[K] } & { [K in OptionalNames<T>]?: T[K] }>;
const scores: Members<Record<string, number>> = { ann: 1 };
scores["bob"] = 2;
const same: Record<string, number> = scores;
console.log(scores["ann"], Object.hasOwn(scores, "x"), Object.keys(same), same === scores);
const made: Members<{ id: number; z: string | undefined }> = { id: 1 }; console.log(made);
//= 1 false ["ann", "bob"] true
//= { id: 1 }

//# compile a mapped type can retain an intersection with an incompatible index
type Flat<T> = { [K in keyof T]: T[K] };
function f(a: Flat<Record<string, number> & { n: string }>): void {}

//# level 3 a class that inherits one method from a generic class and has another of its own
abstract class Maker<T> { abstract make(): T; twice(): T[] { return [this.make(), this.make()]; } }
class Counter extends Maker<number> { n = 0; make(): number { return ++this.n; } }
const c: { readonly twice: () => number[]; readonly make: () => number } = new Counter(); console.log(c.twice().join(), c.make());
//= 1,2 3

//# level 3 a generic function in a block gives its argument a type with fewer or readonly members
{
  function get<V>(from: { get(): V; a: number }): V { const view: { get(): V } = from; return view.get(); }
  function first<V>(from: { get(): V; a: number }): V { const view: { readonly get: () => V } = from; return view.get(); }
  console.log(get({ a: 1, get() { return 5; } }), get({ a: 1, get() { return "x"; } }), first({ a: 1, get() { return "y"; } }));
}
//= 5 x y

//# a new object whose own property says which member of a union it is
type R = { readonly k: "a" } | { readonly k: "b"; readonly s?: string };
const make = (k: "a" | "b"): R => ({ k });
const text = (r: R): string => r.k === "b" ? `b ${r.s}` : "a";
const keys: ("a" | "b")[] = ["b", "a"];
console.log(text(make("a")), text(make("b")), keys.map(k => text({ k })).join());
//= a b undefined b undefined,a

//# and not the elements of a list of such objects
type R = { readonly k: "a" } | { readonly k: "b"; readonly s?: string };
const text = (r: R): string => r.k === "b" ? `b ${r.s}` : "a";
const list: { readonly k: "a" | "b" }[] = [{ k: "b" }, { k: "a" }];
console.log(list.map(e => text(e)).join());
//! Keeping a narrowed object type while another reference can change it is not in Caldril at level 4. The source type is '{ readonly k: "a" | "b"; }' and the destination is 'R' at 'k'. Use a readonly view with stable member types.

//# level 3 lists that start empty, spread together or read into one array, hold objects with the members of each other
const x = []; x.push({ a: 1 });
const y = []; y.push({ b: "t" });
for (const o of [...x, ...y]) console.log("b" in o ? o.b : "none");
console.log([...y, ...x].map(o => o.b ?? "-").join(), [x[0], y[0]].map(o => "b" in o).join());
console.log([...x, { b: "s" }, ...y.slice()].map(o => "b" in o).join());
//= none
//= t
//= t,- false,true
//= false,true,true

//# an object out of a list of different literals, where a member may be left out
type Opt = { readonly a: number; readonly b?: number };
const f = (o: Opt): number => o.b ?? o.a;
const pick = (c: boolean): number => { const o = c ? { a: 1, b: 2 } : { a: 3 }; return f(o); };
const list = [];
list.push({ a: 1, b: 2 });
list.push({ a: 3 });
for (const o of [{ a: 1, b: 2 }, { a: 3 }]) console.log(f(o));
console.log(pick(true), pick(false), list.map(o => f(o)).join());
//= 2
//= 3
//= 2 3 2,3

//# a read-only use of a union can observe an optional field
const f = (o: { a: number; b?: number }): number => o.b ?? o.a;
for (const o of [{ a: 1, b: 2 }, { a: 3 }]) console.log(f(o));
//= 2
//= 3

//# lists that start empty, flattened into one array, give objects with the members of each other
const x = []; x.push({ a: 1 });
const y = []; y.push({ b: "t" });
const z = [x, y].flat();
console.log(z.map(o => "b" in o ? o.b : o.a).join(), z.map(o => "a" in o).join());
console.log([[x], [y]].flat(2).map(o => "b" in o).join());
//= 1,t true,false
//= false,true

//# level 3 untyped lists spread together, a pattern's defaults, a tagged object and an async function
type Hit = { readonly k: "hit"; readonly at: number } | { readonly k: "miss"; readonly why?: string };
const found: Record<string, { at?: number; why?: string }> = { a: { at: 3 } };
const look = (key: string): Hit => { const { at = -1 } = found[key] ?? {}; return at < 0 ? { k: "miss" } : { k: "hit", at }; };
class Log { readonly lines: string[] = []; add({ k, ...rest }: Hit): this { this.lines.push(`${k}:${"at" in rest ? rest.at : "-"}`); return this; } }
const run = async (): Promise<string> => {
    const log = new Log();
    const seen = [];
    seen.push({ name: "a" });
    const extra = [];
    extra.push({ note: "n" });
    for (const o of [...seen, ...extra]) log.add(await Promise.resolve(look(o.name ?? "z")));
    return `${log.lines.join()} ${[seen, extra].flat().length}`;
};
await run().then(text => console.log(text));
//= hit:3,miss:- 2

//# literals of two shapes that are made in different places of one expression
function* make() { yield { a: 1 }; yield { a: 2, b: "x" }; }
class Both { *[Symbol.iterator]() { yield { a: 1 }; yield { a: 2, b: "x" }; } }
for (const x of make()) console.log(x.a, x.b);
for (const { a, b = "none" } of new Both()) console.log(a, b);
console.log([...make()].map(x => x.b ?? "-").join(), [...[{ a: 1 }], ...[{ a: 2, b: "x" }]].map(x => x.b ?? "-").join());
console.log([[{ a: 1 }], [{ a: 2, b: "x" }]].flat().map(x => "b" in x).join());
//= 1 undefined
//= 2 x
//= 1 none
//= 2 x
//= -,x -,x
//= false,true

//# level 3 two lists without a type go into one place, and each object is found with its own members there
const x = []; x.push({ amber: 1 }); const y = []; y.push({ birch: "t" });
const one = [...x, ...y]; for (const o of one) console.log("birch" in o ? o.birch : "n", "amber" in o ? o.amber : "n");
const two = []; two.push(...x); two.push(...y); for (const o of two) console.log("birch" in o, o.birch);
const three = Array.from([...x.slice(), ...y.slice()]); console.log(three.filter(o => "birch" in o).length, three.filter(o => "amber" in o)[0].amber);
const four = [x[0], y[0]]; for (const o of four) if ("amber" in o) console.log("A", o.amber); else console.log("B", o.birch);
const held = { l: [...x, ...y] }; for (const { birch = "none" } of held.l) console.log(birch);
const pick = [1].length > 1 ? [...x] : [...y]; for (const o of pick) console.log("birch" in o);
const made = one.map(o => ({ ...o })); console.log(made[1].birch); const five = one; const six = (() => five.slice())(); console.log(six.length, five.map(o => "birch" in o ? "B" : "A").join());
for (const l of [x, y]) for (const e of l) console.log("birch" in e);
//= n 1
//= t n
//= false undefined
//= true t
//= 1 1
//= A 1
//= B t
//= none
//= t
//= true
//= t
//= 2 A,B
//= false
//= true

//# level 3 the lists of objects whose members are objects themselves
const x = []; x.push({ cedar: { p: 1 } }); const y = []; y.push({ dogwood: { q: 1 } });
for (const o of [...x, ...y]) { console.log("cedar" in o, "dogwood" in o); const copy = { ...o }; console.log(copy); const { cedar, ...r } = o; console.log(cedar, r); }
//= true false
//= { cedar: { p: 1 } }
//= { p: 1 } {}
//= false true
//= { dogwood: { q: 1 } }
//= undefined { dogwood: { q: 1 } }

//# level 3 an object rest has the members in the order in which the object got them, also one that a class declares again
class Low { south = 1; tall = 1; } class High extends Low { zone = 0; override south = 5; }
const { tall, ...r } = new High(); console.log(r); console.log(Object.keys(r).join()); console.log({ ...r });
const f = ({ tall, ...rest }: High) => rest; console.log(f(new High())); for (const { zone, ...rest } of [new High()]) console.log(rest);
class Box<T> { held: T; tall = 1; constructor(held: T) { this.held = held; } } class Num extends Box<number> { zone = 0; override held = 5; constructor() { super(1); } }
{ const { tall, ...rest } = new Num(); console.log(rest); }
//= { south: 5, zone: 0 }
//= south,zone
//= { south: 5, zone: 0 }
//= { south: 5, zone: 0 }
//= { south: 5, tall: 1 }
//= { held: 5, zone: 0 }

//# level 3 the rest tuple of a callback, a method on `[]` and the method of a generic class with lists that start empty and object rests
class Cell<T> { constructor(readonly v: T) {} get(): T { return this.v; } }
const x = []; x.push({ a: 1 }); const y = []; y.push({ b: "t" });
console.log([...x, ...y].map((...[o, i]: [{ readonly a?: number; readonly b?: string }, number]) => `${o.a ?? o.b}${i}`).join());
const cells: { readonly get: () => number }[] = [].slice(); cells.push(new Cell(2), ...[3, 4].map((...a: [number]) => new Cell(a[0])));
const { v, ...rest } = new Cell(7); console.log(cells.map((c) => c.get()).join(), v, rest, [x, y].flat(...([1] as const)).length);
//= 10,t1
//= 2,3,4 7 {} 2

//# level 3 a test directly on an element of a list without a type knows the objects as they were pushed
const l = []; l.push({ a: 1 }); l.push({ b: "t" });
const first: string | number = "a" in l[0] ? l[0].a : l[0].b;
const i = 1; const second: string | number = "a" in l[i] ? l[i].a : l[i].b;
if (!("a" in l[1])) { const s: string = l[1].b; console.log(first, second, s); }
function made(c: boolean): string | number { let v; if (c) v = { a: 1 }; else v = { b: "t" }; return "a" in v ? v.a : v.b; }
console.log(made(true), made(false));
const nested = []; nested.push({ p: { a: 1 } }); nested.push({ p: { b: "t" } });
const inner: string | number = "a" in nested[1].p ? nested[1].p.a : nested[1].p.b; console.log(inner);
//= 1 t t
//= 1 t
//= t

//# and through a variable, which takes the objects with the members of each other, a member can be undefined
const l = []; l.push({ a: 1 }); l.push({ b: "t" }); const x = l[0];
const v: string | number = "a" in x ? x.a : x.b;
//! TS2322

//# level 3 a compound assignment and a step of a member that may be missing, after it was written or tested
class C { a?: number; b: number | null = null; s?: string; static n?: number; up(): void { this.a = 1; this.a += 2; this.a++; } }
const c = new C(); c.up(); c.b = 3; c.b *= 2; c.s = "x"; c.s += "y"; C.n = 1; C.n += 1; C.n++; console.log(c.a, c.b, c.s, C.n);
const n: { p: { a?: number; g?: bigint } } = { p: {} }; n.p.a = 1; n.p.a += 5; n.p.g = 2n; n.p.g += 3n; n.p.g++; console.log(n.p.a, n.p.a--, ++n.p.a, n.p.g);
const f = (o: { a?: number }): number => { if (o.a === undefined) return 0; o.a += 1; o.a -= 0.5; return o.a; }; console.log(f({}), f({ a: 1 }));
const g = (o: { a?: number }): number => { o.a ??= 4; return o.a += 1; }; console.log(g({}), g({ a: 1 }));
const r: Record<string, number | undefined> = {}; r.x = 1; r.x += 1; r["x"]++; const l: (number | undefined)[] = [1]; if (l[0] !== undefined) { l[0] += 1; l[0]++; } console.log(r.x, l);
//= 4 6 xy 3
//= 6 6 6 6n
//= 0 1.5
//= 5 2
//= 3 [3]

//# objects of joined untyped lists whose members are objects with different members
class K { constructor(public z: number) {} }
const x = []; x.push({ a: 1, k: { z: 1 } }); const y = []; y.push({ b: "t" }); const z = []; z.push({ k: { w: 2 } }); const l = [...x, ...y, ...z];
for (const o of l) console.log(o.a, o.b, "k" in o, o.k?.w, o.k?.z);
for (const o of [...x, ...z]) { const { k } = o; console.log(k.w ?? 0, k.z ?? 0, "w" in k, o); }
const q: { z: number } = new K(5); const held = []; held.push({ a: 2, k: q }); for (const o of [...x, ...held]) console.log(o.k.z);
const p = []; p.push({ a: 1, k: { m: { z: 1 } } }); const r = []; r.push({ k: { m: { w: 2 } } }); for (const o of [...p, ...r]) console.log(o.k.m.w, o.k.m.z, o.a);
//= 1 undefined true undefined 1
//= undefined t false undefined undefined
//= undefined undefined true 2 undefined
//= 0 1 false { a: 1, k: { z: 1 } }
//= 2 0 true { k: { w: 2 } }
//= 1
//= 5
//= undefined 1 1
//= 2 undefined undefined

//# level 2 Refused for asserting an object type without a distinguishing tag — an object of optional members is filled in steps and asserted to the whole type
type T = { n: number; s: string };
function made(): T { const o: Partial<T> = {}; o.s = "a"; o.n = 1; return o as T; }
const t = made();
console.log(t.n + 1, t.s.length, t, Object.keys(t).join());
const part: Partial<T> = { s: "p" }, seen = part as T;
console.log("n" in seen, seen, { ...seen });
seen.n = 5;
console.log(part.n, part === seen, part, "n" in seen);
class Builder {
    #o: Partial<T> = {};
    n(v: number): this { this.#o.n = v; return this; }
    s(v: string): this { this.#o.s = v; return this; }
    build(): T { return this.#o as T; }
}
console.log(new Builder().n(1).s("x").build());
const parts: Partial<T>[] = [{ n: 1, s: "q" }];
console.log(parts.map(p => p as T)[0]!.n, (parts[0] as unknown as T).s);
const isWhole = (o: Partial<T>): o is T => o.n !== undefined && o.s !== undefined;
const w: Partial<T> = {};
w.n = 2; w.s = "w";
if (isWhole(w)) { const whole: T = w; console.log(whole.n + 1, whole); }
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.

//# level 2 Refused for asserting an object type without a distinguishing tag — members that may be null or undefined, of an object of optional members asserted to the whole type
type T = { n: number | null; s: string | undefined };
const o: Partial<T> = {}, t = o as T;
console.log("n" in t, "s" in t, t.s);
t.n = null; t.s = undefined;
console.log("n" in t, "s" in t, t.n, t.s, o);
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 2 Refused for asserting an object type without a distinguishing tag — an object that is filled in steps goes through a guard, a union and an assertion of generic code
type Row = { id: number; tag: string };
function isRow(o: Partial<Row>): o is Row { return o.id !== undefined && o.tag !== undefined; }
function take<V extends object>(o: V, f: (v: V) => string): string { return f(o); }
const o: Partial<Row> = {};
console.log(isRow(o), "tag" in o);
o.tag = "x"; o.id = 0;
if (isRow(o)) console.log(o.id + 1, o.tag, take(o, v => Object.keys(v).join()));
const rows = [1, 2].map(id => { const r = {} as Row; r.tag = "t" + id; r.id = id; return r; });
const both: (Row | { other: boolean })[] = [...rows, { other: true }];
console.log(both.map(b => "tag" in b ? b.tag : b.other), rows);
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 2 Refused for asserting an object type without a distinguishing tag — a read of a member that an object of optional members lacks traps at the whole type
type Whole = { count: number; label: string };
const o: Partial<Whole> = {};
o.count = 1;
const t = o as Whole;
console.log(t.label);
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 2 Refused for asserting an object type without a distinguishing tag — the entries of Object.fromEntries make the object that an assertion names
type T = { a: number; b: number };
type K = "p" | "q";
const t = Object.fromEntries([["b", 1], ["a", 2]]) as T;
console.log(t.a - t.b, t);
const ks: K[] = ["q", "p"];
const r = Object.fromEntries(ks.map((k, i) => [k, { v: i }])) as Record<K, { v: number }>;
r.p.v++;
console.log(r.p.v, r.q.v, r);
const some = Object.fromEntries([["b", 1]]) as T;
console.log("a" in some, some, (Object.fromEntries([["a", 1]]) as Partial<T>).b);
some.a = 4;
console.log(some, Object.fromEntries(Object.entries(some).map(([k, v]) => [k, v * 2])) as T);
const pairs: [string, string][] = [["k", "x"]];
console.log((Object.fromEntries(pairs) as { k: "x" | "y" }).k, (Object.fromEntries(new Map([["a", 1]])) as unknown as T).a);
type Mixed = { n: number; s: string };
console.log(Object.fromEntries([["n", 1], ["s", "x"]] as [string, number | string][]) as Mixed);
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 2 Refused for asserting an object type without a distinguishing tag — an entry whose key the asserted type does not name traps
const pairs: [string, number][] = [["a", 1], ["c", 2]];
const t = Object.fromEntries(pairs) as { a: number };
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 2 Refused for asserting an object type without a distinguishing tag — a read of a member for which Object.fromEntries had no entry traps
const t = Object.fromEntries([["a", 1]]) as { a: number; b: number };
console.log(t.b);
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 2 Refused for asserting an object type without a distinguishing tag — an entry's value that is not of the literal type of the member traps
const pairs: [string, string][] = [["k", "z"]];
const t = Object.fromEntries(pairs) as { k: "x" | "y" };
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 2 Refused for accessing an object through `any` or `unknown` — a member's value that is not of the literal type traps past an `as unknown` too
const o: { k?: string } = {};
o.k = "z";
const t = o as unknown as { k: "x" | "y" };
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.

//# level 2 Refused for accessing an object through `any` or `unknown` — another type seen past an `as unknown` where a member is of another type traps
const o: { k?: string } = {};
o.k = "z";
const t = o as unknown as { k: number };
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.

//# level 4 a dictionary assertion cannot establish required fields
const d: Record<string, number> = { a: 1 };
const t = d as { a: number };
//! Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.

//# level 2 Refused for asserting an object type without a distinguishing tag — empty literals inside an asserted literal, an array and a conditional are filled in steps
type P = { x: number; y: number };
const o = { a: {}, list: [{}] } as { a: P; list: P[]; b: string };
o.a.y = 2; o.list[0]!.x = 1; o.b = "q";
console.log(o, "x" in o.a);
const all = [{}, { x: 1, y: 2 }] as P[];
all[0]!.x = 3;
const either = (yes: boolean): P => (yes ? {} : { x: 1, y: 2 }) as P;
const e = either([1].length > 0);
e.x = 7;
console.log(all, e, either(false).x);
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 4 an assertion cannot narrow a member of an erased carrier
const x: {} = { x: "s" };
const o = { n: x } as { n: { x: number } };
//! Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.
//! Treating a readonly member as writable is not in Caldril at level 4. The source type is '{}' and the destination is '{ x: number; }' at 'x'. Make a writable copy first.

//# level 2 Refused for asserting an object type without a distinguishing tag — objects that are made in steps, by keys, in a field and in reduce
type K = "a" | "b";
type X = { id: string; v: number };
type State = { n: number; s: string };
const r = {} as Record<K, number>;
for (const k of ["b", "a"] as K[]) r[k] = k.length;
console.log(r.a + r.b, r);
class C {
    state = {} as State;
    set(n: number): boolean { const had = "n" in this.state; this.state.n = n; return had; }
}
const c = new C();
console.log(c.set(2), c.set(3), c.state);
const xs: X[] = [{ id: "p", v: 1 }, { id: "q", v: 2 }];
const by = xs.reduce((acc, x) => { acc[x.id] = x; return acc; }, {} as Record<string, X>);
console.log(by["p"]!.v, Object.keys(by).join());
console.log((["a", "b"] as K[]).reduce((acc, k) => { acc[k] = 1; return acc; }, {} as Record<K, number>), xs.reduce((acc, x) => ({ ...acc, n: x.v }), {} as State));
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 4 a spread cannot copy an unverified member selected by a computed key
type K = "a" | "b";
const set = (r: Record<K, number>, k: K): Record<K, number> => ({ ...r, [k]: 1 });
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# A union of arrays names the element type that its arrays are read at
function t<T extends readonly (string | number)[]>(x: T | undefined): string { return `${x?.length}${x?.[0]}`; } function g(n: number[] | string[]): string { return t(n); }
console.log(g([5]), g(["a", "b"]));
//= 15 2a

//# a library lists the members of a mapped type of another program's objects
import { Store, names, type Table } from "Lib/lib.ts";
interface Row { id: number; name: string; note?: string }
const t: Table<Row> = { name: ["a"], id: [1, 2] };
console.log(new Store<Row>(t).names().join(), names<Row>(t).join(), names<{ b: number; a: string }>({ b: [1], a: [] }).join());
//@ Lib/lib.ts
export type Table<E> = { [P in keyof E]: E[P][] };
export class Store<E> { constructor(public t: Table<E>) {} names(): string[] { return Object.keys(this.t); } }
export function names<E>(t: Table<E>): string[] { return Object.keys(t); }
//= name,id name,id b,a

//# project export, a library reads a member of a mapped type by a key it is given
import { check, type Rules } from "Lib/lib.ts";
interface User { name: string; age: number }
const rules: Rules<User> = { name: (v) => v.length > 0, age: (v) => v >= 18 };
console.log(check(rules, "name", "Ann"), check(rules, "age", 12));
//@ Lib/lib.ts
export type Rules<E> = { [K in keyof E]: (value: E[K]) => boolean };
export function check<E, K extends keyof E>(rules: Rules<E>, key: K, value: E[K]): boolean {
  const rule = rules[key];
  return rule(value);
}
//= true false

//# project export, such a member is written, of a dictionary, of the library's own object and in a class
import { read, write, own, Form, type Table } from "Lib/lib.ts";
interface User { name: string; age: number; tags: string[] }
const t: Table<User> = { name: "a", age: 3, tags: ["x"] };
write(t, "name", "b"); write(t, "age", 4);
console.log(read(t, "name").length, read(t, "age") + 1, read(t, "tags").join(), t.name, t.age);
const d: Record<string, number> = { k: 5 };
console.log(read<Record<string, number>, string>(d, "k"), own());
const form = new Form<User>({ name: "n", age: 1, tags: [] });
form.set("age", 9);
console.log(form.get("age"), form.get("name"));
//@ Lib/lib.ts
export type Table<E> = { [K in keyof E]: E[K] };
export function read<E, K extends keyof E>(t: Table<E>, key: K): Table<E>[K] { return t[key]; }
export function write<E, K extends keyof E>(t: Table<E>, key: K, value: Table<E>[K]): void { t[key] = value; }
export function own(): number { const t: Table<{ q: number }> = { q: 7 }; return read(t, "q"); }
export class Form<E> { constructor(private t: Table<E>) {} get<K extends keyof E>(key: K): Table<E>[K] { return this.t[key]; } set<K extends keyof E>(key: K, value: Table<E>[K]): void { this.t[key] = value; } }
//= 1 5 x b 4
//= 5 7
//= 9 n

//# level 3 project export, members read by a key that are optional, functions, arrays and instances
import { read, write, entries, type Opt, type Lists } from "Lib/lib.ts";
class P { constructor(readonly n: number) {} }
interface U { a?: number; b: string | null; c: P; d: number[]; e: (x: number) => string; f: "x" | "y"; g: bigint }
const u: Opt<U> = { b: null, c: new P(3), d: [1, 2], f: "x", e: (x) => `e${x}`, g: 5n };
console.log(read(u, "a"), read(u, "b"), read(u, "c")?.n, read(u, "d")?.length, read(u, "e")?.(4), read(u, "f"), read(u, "g"));
write(u, "a", 8); write(u, "c", new P(4)); write(u, "a", undefined);
console.log(u.a, "a" in u, u.c?.n);
const l: Lists<{ s: string; n: number }> = { s: ["q"], n: [1] };
console.log(entries(l, "s").map(x => x.length).join(), entries(l, "n").map(x => x + 1).join());
//@ Lib/lib.ts
export type Opt<E> = { [K in keyof E]?: E[K] };
export type Lists<E> = { [K in keyof E]: E[K][] };
export function read<E, K extends keyof E>(t: Opt<E>, k: K): Opt<E>[K] { return t[k]; }
export function write<E, K extends keyof E>(t: Opt<E>, k: K, v: Opt<E>[K]): void { t[k] = v; }
export function entries<E, K extends keyof E>(t: Lists<E>, k: K): E[K][] { const all = t[k]; all.push(all[0]); return all; }
//= undefined null 3 2 e4 x 5n
//= undefined true 4
//= 1,1 2,2

//# project export, a class of the library that reads by a key at two types, and one that extends it
import { Reg } from "Lib/lib.ts";
interface A { n: number }
interface B { n: string; m: boolean }
const r = new Reg<A>({ n: 1 }), s = new Reg<B>({ n: "s", m: true });
console.log(r.get("n") + 1, s.get("n").length, s.get("m"), r.both("n").length);
class Sub extends Reg<B> { twice(): string { return this.get("n") + super.get("n"); } }
console.log(new Sub({ n: "t", m: false }).twice());
//@ Lib/lib.ts
export type T<E> = { readonly [K in keyof E]: E[K] };
export class Reg<E> { constructor(private t: T<E>) {} get<K extends keyof E>(k: K): T<E>[K] { return this.t[k]; } both<K extends keyof E>(k: K): T<E>[K][] { return [this.t[k], this.t[k]]; } }
//= 2 1 true 2
//= tt

//# project export, generic generators over mapped keys and static factories
// spec: CMP-HIL-014(1)
import { values, Model, take } from "Lib/lib.ts";
interface Q { x: number; y: number }
const q: Q = { x: 1, y: 2 };
console.log([...values<Q, "x" | "y">(q, ["x", "y", "x"])].join());
class User extends Model { override name(): string { return "u"; } }
console.log([...take([() => User.create(), () => Model.create()])].map((m) => m.name()).join());
//@ Lib/lib.ts
export type T<E> = { [K in keyof E]: E[K] };
export function* values<E, K extends keyof E>(t: T<E>, ks: K[]): Generator<T<E>[K], void, unknown> { for (const k of ks) yield t[k]; }
export class Model { name(): string { return "m"; } static create(): Model { return new this(); } }
export function* take<R>(fs: (() => R)[]): Generator<R, void, unknown> { for (const f of fs) yield f(); }
//= 1,2,1
//= u,m

//# project export, such a library behind another library
import { show } from "Mid/mid.ts";
import { read } from "Lib/lib.ts";
interface P { x: number; y: string }
console.log(show({ x: 2, y: "s" }, "y"), read<P, "x">({ x: 2, y: "s" }, "x"));
//@ Lib/lib.ts
export type Table<E> = { [K in keyof E]: E[K] };
export function read<E, K extends keyof E>(t: Table<E>, key: K): Table<E>[K] { return t[key]; }
//@ Mid/mid.ts
import { read, type Table } from "Lib/lib.ts";
export function show<E, K extends keyof E>(t: Table<E>, key: K): Table<E>[K] { console.log(read({ m: 1 }, "m")); return read(t, key); }
//= 1
//= s 2

//# project export, a library's write to a readonly member is refused where the object is given
import { write } from "Lib/lib.ts";
interface P { readonly x: number }
const p: P = { x: 1 };
write(p, "x", 2);
console.log(p.x);
//@ Lib/lib.ts
export type Table<E> = { [K in keyof E]: E[K] };
export function write<E, K extends keyof E>(t: Table<E>, key: K, value: Table<E>[K]): void { t[key] = value; }
//! Writing readonly member 'x' through a generic key is not in Caldril at level 4. Select one writable key and pass a value of that member's type.

//# project export, a union key that selects members of different forms is refused for a library too
import { check, type Rules } from "Lib/lib.ts";
interface User { name: string; age: number }
const rules: Rules<User> = { name: (v) => v.length > 0, age: (v) => v >= 18 };
function pick(): "name" | "age" { return "age"; }
console.log(check(rules, pick(), "Ann"));
//@ Lib/lib.ts
export type Rules<E> = { [K in keyof E]: (value: E[K]) => boolean };
export function check<E, K extends keyof E>(rules: Rules<E>, key: K, value: E[K]): boolean { const rule = rules[key]; return rule(value); }
//! mapped-access-key
//! Calling a member through a key with different argument types

//# project export, a method's key of a class's mapped type
import { Form } from "Lib/lib.ts";
interface User { name: string; age: number }
const f = new Form<User>({ name: "n", age: 1 });
function pick(): "name" | "age" { return "age"; }
f.set("name", "m");
console.log(f.get(pick()), f.get("name"));
//@ Lib/lib.ts
export type Table<E> = { [K in keyof E]: E[K] };
export class Form<E> { constructor(private t: Table<E>) {} get<K extends keyof E>(key: K): Table<E>[K] { return this.t[key]; } set<K extends keyof E>(key: K, value: Table<E>[K]): void { this.t[key] = value; } }
//= 1 m

//# level 4 a library's write by a key of several types is refused where the key is given
import { write } from "Lib/lib.ts";
interface User { name: string; age: number }
const u: User = { name: "n", age: 1 };
function pick(): "name" | "age" { return "age"; }
write<User, "name" | "age">(u, pick(), "x");
console.log(u.age);
//@ Lib/lib.ts
export type Table<E> = { [K in keyof E]: E[K] };
export function write<E, K extends keyof E>(t: Table<E>, key: K, value: Table<E>[K]): void { t[key] = value; }
//! Writing through a key with different member types is not in Caldril at level 4. Select one writable key and pass a value of that member's type.

//# level 3 Two type parameters and three joins of them are within the eight
interface Or<A> { w<B, C>(b: B, c: C): [Map<string, [A, B]>, (B | undefined)[], (A | C)[]] }
class N implements Or<number> { w<B, C>(b: B, c: C): [Map<string, [number, B]>, (B | undefined)[], (number | C)[]] { return [new Map<string, [number, B]>([["k", [1, b]]]), [b], [c]]; } }
const o: Or<number> = new N();
const [m, bs, cs] = o.w("x", true);
console.log(m.get("k")?.join(), bs[0], cs[0]);
//= 1,x x true

//# an object of a type that TypeScript leaves out of a list's union keeps its members there
interface Wide { a: number; b?: string } interface Slim { a: number }
const s: Wide = { a: 1 }; const t: Slim = { a: 2 }; const pick = (n: number): Wide | Slim => n > 0 ? s : t; const v = pick(1);
const list = [v, { b: "o" }]; for (const e of list) console.log("a" in e, "a" in e ? e.a : e.b);
//= true 1
//= false o

//# an object with a readonly member is not pushed onto a list of objects that can be written
const s: { readonly a: number } = { a: 1 }; const list: { a: number }[] = []; list.push(s); list[0]!.a = 2; console.log(s.a);
//! Treating a readonly member as writable is not in Caldril at level 4. The source type is '{ readonly a: number; }' and the destination is '{ a: number; }' at 'a'. Make a writable copy first.
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.

//# level 4 a rest value with hidden members cannot acquire a narrower optional member
interface Wide { a: number; b?: string } interface Slim { a: number }
const { q, ...rest } = { q: 0, a: 1, b: "r" }; const slim: Slim = rest; const wide: Wide = slim; console.log(q, wide.b);
//! Keeping a narrowed object type while another reference can change it is not in Caldril at level 4. The source type is 'Slim' and the destination is 'Wide' at 'b'. Use a readonly view with stable member types.

//# level 4 An existing narrow view cannot promise the type of an unmentioned optional field
// spec: CMP-HIL-006(1,12)
const o = { a: 1, b: 5 }; const s: { a: number } = o; class Q { a = 2; b = 7; } const q: { a: number } = new Q(); console.log(s.a, q.a);
const r: { a: number } = { a: 1 }; const w: { a: number; b?: string } = r; console.log(w.b, (r as { a: number; readonly b?: string }).b, w === r);
const n: { a: number } | null = [1].length > 0 ? { a: 1 } : null; const m: { a: number; readonly b?: string } | null = n; console.log(m?.b);
//! Keeping a narrowed object type while another reference can change it is not in Caldril at level 4. The source type is '{ a: number; }' and the destination is '{ a: number; b?: string | undefined; }' at 'b'. Use a readonly view with stable member types.
//! Keeping a narrowed object type while another reference can change it is not in Caldril at level 4. The source type is '{ a: number; } | null' and the destination is '{ a: number; readonly b?: string | undefined; } | null' at 'b'. Use a readonly view with stable member types.

//# level 4 A declared optional slot remains absent through a shared view
// spec: CMP-HIL-006(1,12)
const o = { a: 1, b: 5 }; const s: { a: number } = o; class Q { a = 2; b = 7; } const q: { a: number } = new Q(); console.log(s.a, q.a);
const r: { a: number; b?: string } = { a: 1 }; const w: { a: number; b?: string } = r; console.log(w.b, (r as { a: number; readonly b?: string }).b, w === r);
const n: { a: number; readonly b?: string } | null = [1].length > 0 ? { a: 1 } : null; const m: { a: number; readonly b?: string } | null = n; console.log(m?.b);
//= 1 2
//= undefined undefined true
//= undefined

//# level 3 a list of several object types is read as a readonly list of what they share
type Part = { kind: 1; size: number } | { kind: 2; size: number; note: string };
const parts: Part[] = [{ kind: 1, size: 5 }, { kind: 2, size: 6, note: "x" }];
const sized: readonly { size: number }[] = parts;
parts.push({ kind: 1, size: 9 });
console.log(sized.map(p => p.size).join(), sized.length);
const large = (n: number): readonly { size: number }[] => parts.filter(p => p.size > n);
console.log(large(5)[0]!.size);
//= 5,6,9 3
//= 6

//# level 3 a generic function gives back a readonly list that was made at a narrower element type
const numbers: number[] = [2, 1];
const wide: readonly (number | undefined)[] = numbers;
const first = <X>(l: X[]): X => l[0]!;
const either = <X>(a: X | undefined, b: X): X => a ?? b;
console.log(first([wide]).length, either(wide, wide)[0]);
//= 2 2

//# level 3 alone A logical assignment as a statement needs no value: its literal can hold functions of another type than the target
type Two = (x: number, y?: number) => number; const two: Two = (x, y = 5) => x + y; type One = (x: number) => number;
let fs: One[] | undefined; fs ??= [two, two]; console.log(fs[0]!(1), fs.length); fs ||= [two]; fs &&= [two]; console.log(fs.length, fs[0]!(2));
const o: { f?: One } = {}; o.f ??= two; (o.f ??= (x) => -x); console.log(o.f(1));
//= 6 2
//= 1 7
//= 6

//# an object that a variable without a type holds does not hide the members of the ones beside it
let x; x = { a: 1 }; const w = { a: 2, b: "x" };
console.log([x, w]); const y = [1].length > 1 ? x : w; console.log(y);
let v; v = [{ a: 1 }]; const l = [{ a: 2, b: "x" }]; console.log([...v, ...l]);
const u = []; u.push({ a: 1 }); const m = [...u, ...l]; console.log([...m, ...u]);
let n; n = { e: { a: 1 } }; console.log([n, { e: w }]);
const f = (all: readonly { a: number }[]): number => all.length; const both = [x, w];
for (const o of both) if ("b" in o) console.log(o.b, f(both));
//= [{ a: 1 }, { a: 2, b: "x" }]
//= { a: 2, b: "x" }
//= [{ a: 1 }, { a: 2, b: "x" }]
//= [{ a: 1 }, { a: 2, b: "x" }, { a: 1 }]
//= [{ e: { a: 1 } }, { e: { a: 2, b: "x" } }]
//= x 2

//# a declaration takes the object at its members, and a list of it and a longer one is a list of those
let x; x = { a: 1 }; const q = x; const l = [q, { a: 2, b: "x" }], w = { a: 2, b: "x" };
const all = [q, w], short: { a: number }[] = all;
console.log(l, all, short.length);
//= [{ a: 1 }, { a: 2, b: "x" }] [{ a: 1 }, { a: 2, b: "x" }] 2

//# an object that a loop gives a variable without a type is read as the type that TypeScript gives where the paths meet
let x; x = { a: 1 }; const w = { a: 2, b: "x" };
for (const e of [x, w]) { x = e; }
console.log(x.a);
const l: ({ a: number; b: string } | { a: number })[] = [{ a: 1 }]; l.push(w);
let y; y = { a: 0 }; for (const e of l) if (e.a > 1) y = e;
const z = y; console.log(z.a, y);
//= 2
//= 2 { a: 2, b: "x" }

//# a nested union retains each object in a list
const p = { e: { a: 1 } }, q = { e: { a: 2, b: "x" } };
const y = [p, q]; console.log(y);
//= [{ e: { a: 1 } }, { e: { a: 2, b: "x" } }]

//# a function and a generator can return nested objects with different members
const p = { e: { a: 1 } }, q = { e: { a: 2, b: "x" } };
function* g() { yield p; yield q; }
const f = (i: number) => { if (i > 0) return p; return q; };
console.log(f(1).e.a, [...g()].length);
//= 1 2

//# level 2 Refused for assuming a spread of open types satisfies their intersection — Changes and a second object go into one copy
const layered = <A extends object, B extends object>(a: A, changes: Partial<A>, b: B): A & B => ({ ...a, ...changes, ...b });
const one = layered({ a: 1, b: "x" }, { a: 5 }, { z: true }); console.log(one.a, one.b, one.z, Object.keys(one).join());
const over = layered<{ a?: number }, { a?: number; c: string }>({}, { a: 2 }, { c: "c" }); console.log(over.a, over.c, Object.keys(over).join());
//! Assuming a spread of open types satisfies their intersection is not in Caldril at level 2. Name the combined fields explicitly and resolve overlapping keys.

//# an untyped variable that is given the result of a function without one
function f(): void { } let a; a = f(); console.log(a); a = 3; console.log(a + 1);
//= undefined
//= 4

//# level 2 Refused for accessing an object through `any` or `unknown` — an object literal that is `unknown` is asserted to a type with fewer members
interface Named { name: string }
const u: unknown = { name: "a", age: 3 }; console.log((u as Named).name);
const list: unknown[] = [{ name: "b", f() { return 1; } }]; console.log((list[0] as Named).name);
const give = (value: any): Named => value; console.log(give({ name: "c", z: null }).name);
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.

//# level 2 Refused for accessing an object through `any` or `unknown` — an object literal that is `unknown` and lacks a member of the type is not asserted to it
interface Named { name: string }
const w: unknown = { nom: "d", age: 3 }; console.log((w as Named).name);
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.

//# level 2 Refused for accessing an object through `any` or `unknown` — an instance is asserted to an intersection of object types
interface Left { l: number } interface Right { r: string }
class Both { l = 1; r = "r"; } class Half { l = 2; }
const u: unknown = new Both(); const b = u as Left & Right; console.log(b.l, b.r, b === u);
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.

//# level 2 Refused for accessing an object through `any` or `unknown` — an instance that lacks a member of an intersection is not asserted to it
interface Left { l: number } interface Right { r: string }
class Both { l = 1; r = "r"; } class Half { l = 2; }
const u: unknown = new Both(); const h: unknown = new Half(); const b = h as Left & Right; console.log(b.l, u);
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.

//# level 3 alone a guard says of an `unknown` object that it is of an object type, whatever made the object
interface Sized { size: number }
class Box { size = 2; colour = "red"; } class Cell<T> { constructor(public size: T) {} }
const made = <T>(size: T) => ({ size, made: true });
const isSized = (u: unknown): u is Sized => typeof u === "object" && u !== null && "size" in u && typeof u.size === "number";
function sized(u: unknown): asserts u is Sized { if (!isSized(u)) throw new Error("not sized"); }
const all: unknown[] = [{ size: 1, more: "m" }, new Box(), new Cell(3), new Cell("x"), made(4), made("y"), { size: "z" }, 5, null];
for (const u of all) if (isSized(u)) { console.log(u.size); u.size += 10; }
const kept: unknown = new Cell(6); sized(kept); kept.size++; console.log(kept.size); console.log(all[0]);
//= 1
//= 2
//= 3
//= 4
//= 7
//= { size: 11, more: "m" }

//# level 3 alone a guard that is wrong about an `unknown` object stops where the object is used
interface Sized { size: number }
class Cell<T> { constructor(public size: T) {} }
const claim = (u: unknown): u is Sized => typeof u === "object";
const c: unknown = new Cell("x"); if (claim(c)) console.log(c.size);
//^ trap TypeMismatch

//# an object that may be no instance is joined with an instance of a class of the same members at the object's type
interface K { k: string } class A { constructor(public k: string) {} } class G<T> { constructor(public k: T) {} }
const z: K = { k: "l" }; const none = ([] as K[]).at(0); const a = new A("s"); const g = new G("g");
console.log((none ?? a).k, (z ?? a).k, (none || g).k, (a ?? z).k, ([1].length > 0 ? z : a).k, ([1].length > 1 ? z : g).k);
const l = [z, a, g]; console.log(l.map(x => x.k).join(), l.map(x => x instanceof A).join(), l.indexOf(a));
const pick = (b: boolean) => b ? z : a; const held = pick(false); held.k += "!"; console.log(pick(true).k, a.k, held === a, held instanceof A);
class B { k = "b"; } const two = [new B(), a]; console.log(two.map(x => x instanceof A).join());
//= s l g s l g
//= l,s,g false,true,false 1
//= l s! true true
//= false,true

//# a Date instance can satisfy a named time reader
interface T { getTime(): number } const t: T = new Date(5); console.log(t.getTime());
//= 5

//# an instance of a generic class enters a union with an object type in every place that holds one
interface I { v: number } interface M { get(): number } class A<T> { constructor(public v: T) {} get(): T { return this.v; } } class D extends A<number> { w = 1; }
const show = (x: I | string | undefined) => typeof x === "object" ? x.v : x;
const r: Record<string, I | string> = { a: new A(1), b: "s" }; const m = new Map<string, I | string>(); m.set("a", new A(2)); const l: (I | string)[] = [new A(3), "t"]; l.push(new A(4), new D(5));
console.log(show(r["a"]), show(r["b"]), show(m.get("a")), l.map(show).join(), show(new A(6)), show([new A(7)].at(0)));
class H { x: I | string = new A(8); } const a = new A(9); const x: I | string = a; if (typeof x === "object") x.v++; console.log(show(new H().x), a.v, x === a, a instanceof A);
const f = (x: M | null) => x !== null ? x.get() : 0; const all: (I | string)[] = [...[new A(1), new A(2)], "u"]; console.log(f(new A(3)), f(null), all.map(show).join());
//= 1 s 2 3,t,4,5 6 7
//= 8 10 true true
//= 3 0 1,2,u

//# two instantiations of a class can supply different union members
interface I { v: number } interface J { v: string } class A<T> { constructor(public v: T) {} }
const f = (x: I | J) => x.v; console.log(f(new A(1)), f(new A("s")));
//= 1 s

//# an instance of a library's class is joined with an object that has its members
import { Cat, Box, Kept, type N } from "Lib/cat.ts"; interface M { name: string } const m: M = { name: "m" }; const c = new Cat("a");
const l = [m, c]; console.log(l.map(x => x.name).join(), l[1] === c, l[1] instanceof Cat); const p = [new Box(2), { v: 1 }]; console.log(p.map(x => x.v).join(), p);
const f = (c: Cat | undefined) => { const d = c ?? { name: "x" }; d.name += "!"; return d.name; }; console.log(f(c), c.name, f(undefined)); for (const x of l) if (x instanceof Cat) console.log(x.name);
const n: N = { name: "n" }; const k: N[] = [n, new Kept("k")]; console.log(k.map(x => x.name).join());
//@ Lib/cat.ts
export class Cat { constructor(public name: string) {} } export class Box<T> { constructor(public v: T) {} } export interface N { name: string } export class Kept implements N { constructor(public name: string) {} }
//= m,a true true
//= 2,1 [Box { v: 2 }, { v: 1 }]
//= a! a! x!
//= a!
//= n,k

//# a spread can combine an instance and a record for a length read
interface O { k: string; n?: number } class C { k = "a"; n = 5; } const x = new C(); const y: O = { k: "k" }; const j = [...[x], y]; console.log(j.length);
//= 2

//# level 3 a generic member that cannot be of the type is not made to be, by its constraint or by what a class extends
function one<T extends number>(n: T) { return { n }; } function two<T extends string>(n: T) { return { n }; } console.log(one<number>(4).n + 1, two("a").n);
class Cell<T> { constructor(public size: T) {} } class Sizes extends Cell<number[]> {} const u: unknown[] = [new Cell(3), new Sizes([1, 2]), two("b")];
const sized = (u: unknown): u is { size: number } => u instanceof Cell && !(u instanceof Sizes); for (const x of u) console.log(sized(x) ? x.size + 1 : "other"); console.log(new Sizes([5]).size[0]);
//= 5 a
//= 4
//= other
//= other
//= 5

//# level 4 an inferred array of tuples still requires an index guard
class A { constructor(public k: string) {} } class B { k = "b"; f() { return 1; } } const x = new B(); const y = new A("a");
const id = <T>(l: [string, T][]) => l[0]![1]; console.log(id([["a", [1].length > 0 ? x : y], ["b", y]]).k);
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.

//# level 4 an interface value cannot replace a class inside a tuple list
interface K { k: string } const z: K = { k: "z" }; class A { constructor(public k: string) {} } const l = (l: [string, A][]) => l.length; console.log(l([["b", new A("a")], ["a", z]]));
//! Using a plain object as a class instance is not in Caldril at level 4. The source type is 'K' and the destination is 'A'. Construct an instance with new.

//# held array use, a set takes the elements and not the array
const a = []; a.push(2); a.push(3); const s = new Set(a); a.push('x'); console.log(s.size, a.length);
//= 2 3

//# level 3 A union of array types for a T whose constraint is a readonly array of what they hold
function longest<T extends readonly (string | number)[]>(items: T, limit: number): boolean { return items.length > limit; }
function first<T extends readonly (string | number)[]>(items: T): T[number] { return items[0]; }
function each<T extends readonly (string | number)[]>(items: T): T { for (const item of items) console.log(item); return items; }
function forward<U extends readonly (string | number)[]>(items: U): number { return first(items) === "a" ? 1 : 0; }
function pick(words: boolean): number[] | string[] { return words ? ["a", "b"] : [1, 2, 3]; }
console.log(longest(pick(true), 2), longest(pick(false), 2));
//= false true
console.log(first(pick(true)), first(pick(false)), forward(pick(true)), forward(pick(false)));
//= a 1 1 0
const held = pick(false);
console.log(each(held) === held);
//= 1
//= 2
//= 3
//= true

//# Such a T that is held by a class and a map, and can be absent
class Holder<T extends readonly (string | null)[]> { constructor(readonly list: T) {} text(): string { return this.list.map(item => item ?? "-").join(); } }
function given(words: boolean): string[] | null[] { return words ? ["a"] : [null, null]; }
console.log(new Holder(given(true)).text(), new Holder(given(false)).text());
//= a -,-
function count<T extends readonly (string | number)[]>(x: T | undefined) { return x?.length; }
function counted(n: number[] | string[] | undefined) { return count(n); }
console.log(counted([1]), counted(undefined));
//= 1 undefined

//# It is not given to a writable constraint
function put<T extends (string | number)[]>(items: T): void { items.push("s"); }
function either(words: boolean): number[] | string[] { return words ? ["a"] : [1]; }
put(either(false));
//! profile-assignability

//# level 3 Two lists of different element types in a list or a condition that is only read
const x = [{ a: 1, b: "s" }]; const w: { a: number }[] = [{ a: 2 }]; const none = null as { a: number }[] | null;
console.log([x, w].flat().map(e => e.a).join(), [x, w].map(l => l.length).join(), [x, w].reduce((l, e) => [...l, ...e]).length);
for (const l of [x, w]) for (const e of l) e.a += 10;
console.log(x[0].a, w[0].a, [...(none ?? x), ...w].length, (none ?? x).length);
const seen: number[] = []; for (const [first] of [x, w]) seen.push(first.a);
for (const e of x.length > 1 ? w : x) seen.push(e.a);
x.push({ a: 3, b: "t" }); console.log(seen, x.length);
function total(ns: number[], ms: (number | string)[]): string { let text = ""; for (const l of [ns, ms]) text += l.join("+") + ";"; return text; }
console.log(total([1, 2], ["a"]));
//= 1,2 1,1 2
//= 11 12 2 1
//= [11, 12, 11] 2
//= 1+2;a;

//# with a generic function that takes any number of values, and a list that began without a type
function count<T>(...r: T[]): number { return r.length; }
const x = []; x.push(1); x.push(2); const w: (number | string)[] = ["a"];
console.log([x, w].map(l => l.length).join(), [x, w].flat().map(count).join());
x.push(5); console.log(x.length);
//= 2,1 3,3,3
//= 3

//# a direct alias can grow a list while its length is observed
const x = [1]; const w: (number | string)[] = ["a"]; const y = x;
for (const l of [x, w]) { y.push(2); console.log(l.length); }
//= 2
//= 1

//# a callback can grow a list while its length is observed
const x = [1]; const w: (number | string)[] = ["a"]; function grow(n: number): void { x.push(n); }
for (const l of [x, w]) { [7].forEach(grow); console.log(l.length); }
//= 2
//= 1

//# an object field can grow a list while its length is observed
const x = [1]; const w: (number | string)[] = ["a"]; const o = { x }; function grow(): void { o.x.push(1); }
for (const l of [x, w]) { grow(); console.log(l.length); }
//= 2
//= 1

//# and in an accessor behind an interface
interface Sized { readonly n: number }
class Grows implements Sized { get n(): number { x.push(5); return 1; } }
const x = [1]; const w: (number | string)[] = ["a"]; const o: Sized = new Grows();
for (const l of [x, w]) { const n = o.n; console.log(l.length, n); }
//! Exposing a class accessor as a data property is not in Caldril at level 4. The source type is 'Grows' and the destination is 'Sized' at 'n'. Declare the accessor in the exposed type.

//# level 4 reading a retained nested list needs a checked index
const x = [1]; const w: (number | string)[] = ["a"]; const kept = [x, w].map(l => ({ l })); x.push(2); console.log(kept[0].l.length);
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.

//# level 3 a closure takes a variable before its value, and reads it after
function f(): () => number { let x: number; const early = () => () => x; x = 3; return () => x + early()(); }
console.log(f()());
//= 6

//# level 3 a closure takes a variable that one path leaves without a value: only the read there stops
function f(flag: boolean): () => number { let x: number; try { if (flag) throw new Error(); x = 3; } catch {} return () => x; }
f(false)(); f(true)();
//^ trap NullDeref: main.ts:1:124: FirstValue of x

//# level 3 a closure that is called before the variable has a value stops at the read
{ let x: number; const f = () => x; console.log(f()); x = 1; }
//^ trap NullDeref: main.ts:1:34: 'x' is read before it is assigned (FirstValue)

//# level 3 the same for an object, in a switch
function g(k: number): number { switch (k) { default: let x: { n: number }; const f = () => x.n; const r = f(); x = { n: 1 }; return r; } }
g(1);
//^ trap NullDeref: main.ts:1:93: FirstValue of x

//# level 3 a closure made before the assignment reads the value after it
function g(): number { let n: number; const f = (): number => n; n = 1; return f(); }
console.log(g());
//= 1

//# level 3 a function reads a module variable that gets its value after its declaration
let x: number;
export function f(): number { return x; }
x = 1;
console.log(f());
//= 1

//# Array(n) is new Array(n), whose slots nothing has written
const y=Array(2).map((_,i)=>i); const f=x=>x;
//! TS7006

//# level 4 a closure must see an initialized binding before reading it
let x: number | null;
function show(): void { console.log(x); }
x = 1;
show();
function f(): void {
  let y: string | null;
  const g = (): void => { console.log(y); };
  y = null; g();
}
f();
class C { static s: number | null; }
//! Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read.
//! Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read.

//# level 3 a variable of a type parameter's type gets its value after a closure takes it
function once<T>(make: () => T): T { let result: T; const get = (): T => result; result = make(); return get(); }
console.log(once(() => 4), once(() => "s"));
//= 4 s

//# level 3 a closure gives a variable of a type parameter's type its value
function one<T>(make: () => T): T { let made: T; const get = (): T => { made = make(); return made; }; return get(); }
function two<T>(make: () => T): T | string { let made: T | string; const get = (): T | string => { made = make(); return made; }; return get(); }
console.log(one(() => 1), two(() => 2));
//= 1 2

//# level 3 alone `let x: T;` assigned later and read in functions, in async code and at a type parameter
let resolve: (n: number) => void; const later = new Promise<number>(r => { resolve = r; });
function finish(): void { resolve(5); }
finish(); void later.then(n => console.log("later", n));
async function run(): Promise<number> { let v: number; const g = () => v + 1; v = await Promise.resolve(4); return g(); }
void run().then(n => console.log("run", n));
class Lazy<T> { get(make: () => T): T { let v: T; const set = () => { v = make(); }; set(); const read = () => v; return read(); } }
console.log(new Lazy<string>().get(() => "a"), new Lazy<number>().get(() => 2));
//= a 2
//= later 5
//= run 5

//# a variable that is tested for a value before it surely has one says `undefined` in its type
function f(): number { let m: { n: number }; const get = () => m ?? { n: 2 }; m = { n: 1 }; return get().n; }
console.log(f());
//! Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read.

//# level 2 Refused for asserting an object type without a distinguishing tag — an assertion on an array that the expression makes tests each element
const xs: (string | undefined)[] = ["a", undefined, "", "b"];
const ys = xs.filter(Boolean) as string[]; ys.push("c"); console.log(ys.join(), xs.length);
function compact<T>(all: readonly (T | null | undefined)[]): T[] { return all.filter(x => x != null) as T[]; }
console.log(compact(["a", null, "b", undefined]).join(), compact([0, null]).length);
class D { n = 1; }
const mixed: (D | string)[] = [new D(), "s"]; console.log((mixed.filter(x => typeof x !== "string") as D[])[0].n);
const u: unknown[] = [true, false]; console.log(([...u] as boolean[]).length);
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 2 Refused for asserting an object type without a distinguishing tag — an element that is missing stops there
const xs: (string | undefined)[] = ["a", undefined]; const ys = xs.slice() as string[]; console.log(ys.length);
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 2 Refused for asserting an object type without a distinguishing tag — an element of another type stops there
const u: unknown[] = ["a", 1]; const v = u.slice() as string[]; console.log(v.length);
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 4 a retained array assertion and an unchecked read each need a guard
const xs: (string | undefined)[] = ["a"]; const ys = xs as string[]; console.log(ys[0]);
//! Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.

//# level 2 Refused for asserting an object type without a distinguishing tag — names taken out of a text: the object is a dictionary in the generic code, and its members are read by name where the text is known
type Names<P extends string> = P extends `${infer A}/${infer B}` ? Names<A> | Names<B> : P extends `:${infer N}` ? N : never;
type Params<P extends string> = { readonly [K in Names<P>]: string };
interface Ctx<P extends string> { readonly path: string; readonly params: Params<P> }
function match<P extends string>(pattern: P, path: string): Params<P> | undefined {
  const a = pattern.split("/"), b = path.split("/");
  if (a.length !== b.length) return undefined;
  const params: Record<string, string> = {};
  for (let i = 0; i < a.length; i++) {
    if (a[i]!.startsWith(":")) params[a[i]!.slice(1)] = b[i]!;
    else if (a[i] !== b[i]) return undefined;
  }
  return params as Params<P>;
}
function route<P extends string>(pattern: P, handler: (ctx: Ctx<P>) => string): (path: string) => string {
  return path => { const params = match(pattern, path); return params ? handler({ path, params }) : "404"; };
}
const r = route("/users/:id/posts/:post", ({ params }) => `${params.id} wrote ${params.post}`);
console.log(r("/users/7/posts/12"), r("/x"));
const m = match("/a/:b", "/a/1");
if (m) { console.log(m.b, m, Object.keys(m).length); const { b } = m; console.log(b); }
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# names taken out of a text, given as a literal and read by a computed key
type Holes<T extends string> = T extends `${string}{${infer Name}}${infer Rest}` ? Name | Holes<Rest> : never;
type Data<T extends string> = { readonly [K in Holes<T>]: string | number };
interface Template<T extends string> { readonly subject: string; render(data: Data<T>): string }
function template<const T extends string>(subject: string, text: T): Template<T> {
  return { subject, render: data => text.replace(/\{(\w+)\}/g, (_, name: string) => String((data as Record<string, string | number>)[name] ?? `{${name}}`)) };
}
const t = template("hi", "Dear {name}, you owe {sum}.");
console.log(t.subject, t.render({ name: "Ada", sum: 3 }));
//= hi Dear Ada, you owe 3.

//# level 2 Refused for asserting an object type without a distinguishing tag — a required name that is not there stops with a message
type Names<P extends string> = P extends `:${infer N}` ? N : never;
type Params<P extends string> = { [K in Names<P>]: string };
function make<P extends string>(p: P): Params<P> { return {} as Record<string, string> as Params<P>; }
const q = make(":id");
console.log(q.id.length);
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
