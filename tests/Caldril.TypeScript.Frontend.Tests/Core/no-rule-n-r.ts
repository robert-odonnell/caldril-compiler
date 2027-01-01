//# level 3 never, a false assertion to never evaluates its operand then hard traps
function read(): number { console.log("read"); return 1; }
try { const n: never = read() as never; console.log(n); }
catch { console.log("caught"); }
//^ trap TypeMismatch: main.ts:2:24: expected a value of type never

//# never, a union method and an optional call terminate only on the selected path
function fail(): never { throw new Error("fail"); }
class A { read(): never { return fail(); } }
class B { read(): number { return 7; } }
function read(x: A | B): number { return x.read(); }
function optional(f: (() => never) | undefined): string { return f?.() ?? "absent"; }
console.log(read(new B()));
try { console.log(read(new A())); } catch { console.log("method"); }
console.log(optional(undefined));
try { console.log(optional(fail)); } catch { console.log("call"); }
//= 7
//= method
//= absent
//= call

//# alone never, bottom operands preserve short circuiting and earlier effects
function fail(): never { console.log("fail"); throw new Error(); }
function first(): number { console.log("first"); return 3; }
function last(): number { console.log("last"); return 1; }
function sum(a: number, b: number, c: number): number { return a + b + c; }
function guard(b: boolean): boolean { return b && fail(); }
console.log(guard(false));
try { console.log(sum(first(), fail(), last())); } catch {}
try { console.log(first() + fail()); } catch {}
try { if (fail()) console.log("after"); } catch {}
try { const xs: number[] = [fail()]; console.log(xs.length); } catch {}
try { await fail(); } catch {}
//= false
//= first
//= fail
//= first
//= fail
//= fail
//= fail
//= fail

//# never, exhaustive defaults and never arguments
type Expr = { tag: "n"; n: number } | { tag: "s"; s: string };
function impossible(x: never): never { return x; }
function show(x: Expr): string {
  switch (x.tag) {
    case "s": return x.s;
    case "n": return String(x.n);
    default: { const end: never = x; return impossible(end); }
  }
}
console.log(show({ tag: "n", n: 3 }));
console.log(show({ tag: "s", s: "done" }));
//= 3
//= done

//# level 3 never, explicit widening copy and forwarding arrow run
const xs: number[] = [1, 2];
const ys: ReadonlyArray<number | string> = [...xs];
xs[0] = 9;
const f = (x: number | string): boolean => x === 1;
const g: (x: number) => boolean = (x) => f(x);
console.log(ys[0]);
console.log(g(1));
//= 1
//= true

//# never, imported functions keep their declared or instantiated result slots
import { fail, stop } from "Bottom/fail.ts";
function named(): number { return fail(); }
function generic(): string { return stop<never>(); }
try { console.log(named()); } catch (e) { if (e instanceof Error) console.log(e.message); }
try { console.log(generic()); } catch (e) { if (e instanceof Error) console.log(e.message); }
//@ Bottom/fail.ts
export function fail(): never { throw new Error("named"); }
export function stop<T>(): T { throw new Error("generic"); }
//= named
//= generic

//# alone never, never slots in arrays fields generic arguments and promises
function fail(): never { throw new Error("failed"); }
class Box<T> { readonly items: T[]; constructor(items: T[]) { this.items = items; } }
class Field { readonly value: never; constructor(value: never) { this.value = value; } }
function field(x: Field): string { return x.value; }
const empty: never[] = [];
const box = new Box<never>(empty);
console.log(box.items.length);
async function reject(): Promise<never> { return fail(); }
async function adopt(): Promise<number> { return reject(); }
const fresh: () => Promise<string> = async (): Promise<never> => fail();
try { console.log(await fresh()); } catch { console.log("fresh"); }
const work = async (): Promise<string> => await reject();
try { console.log(await adopt()); } catch { console.log("adopt"); }
try { console.log(await work()); } catch { console.log("await"); }
try { console.log(field(new Field(fail()))); } catch { console.log("field"); }
//= 0
//= fresh
//= adopt
//= await
//= field

//# never, only the selected branch runs and its exception leaves the expression
function fail(site: string): never { console.log(site); throw new Error(site); }
function get(x: number | undefined): number { return x ?? fail("missing"); }
function pick(b: boolean): string { return b ? fail("left") : "right"; }
function stop(): number { return fail("named"); }
const closure = (): string => fail("closure");
console.log(get(0));
console.log(pick(false));
try { console.log(get(undefined)); } catch { console.log("caught"); }
try { console.log(pick(true)); } catch { console.log("caught"); }
try { console.log(stop()); } catch { console.log("caught"); } finally { console.log("finally"); }
try { console.log(closure()); } catch { console.log("caught"); }
//= 0
//= right
//= missing
//= caught
//= left
//= caught
//= named
//= caught
//= finally
//= closure
//= caught

//# level 3 nullable array regression, nullable numbers remain boxes across array reads writes and iteration
function total(xs: (number | null)[]): number {
  let sum: number = 0;
  for (const x of xs) sum += x ?? 0;
  return sum;
}
function main(): number {
  const xs: (number | null)[] = [1.5, null, 4];
  if (xs[1] !== null || xs[0]! !== 1.5) return 1;
  xs[1] = 2.5;
  xs[2] = null;
  if (total(xs) !== 4 || xs[2] !== null) return 2;
  return 0;
}
const result = main();
if (result !== 0) throw new Error(`unexpected result ${result}`);

//# numeric gap regression, number remainder preserves signs and handles non finite operands
function main(): number {
  const infinity = 1 / 0;
  const negativeZero = -4.0 % 2.0;
  let angle: number = 8.5;
  angle %= 3;
  if (angle !== 2.5 || -8.5 % 3 !== -2.5 || 8.5 % -3 !== 2.5) return 1;
  if (1 / negativeZero !== -infinity || 8.5 % infinity !== 8.5) return 2;
  const zeroDivisor = 8.5 % 0;
  const infiniteDividend = infinity % 3;
  if (zeroDivisor === zeroDivisor || infiniteDividend === infiniteDividend) return 3;
  return 0;
}
const result = main();
if (result !== 0) throw new Error(`unexpected result ${result}`);

//# alone optional context regression, async functions adopt a task they return
class Counter { count: number = 0; }
class Document { id: string; constructor(id: string) { this.id = id; } }
async function build(counter: Counter, id: string): Promise<Document> {
    counter.count++;
    return new Document(id);
}
async function part(counter: Counter): Promise<Document> {
    return build(counter, 'part');
}
async function assembly(counter: Counter): Promise<Document> {
    const first = await part(counter);
    return build(counter, `${first.id}+assembly`);
}
async function main(): Promise<number> {
    const counter = new Counter();
    const built = (await assembly(counter));
    if (built.id !== 'part+assembly') return 1;
    return counter.count === 2 ? 0 : 2;
}
const result = await main();
if (result !== 0) throw new Error(`unexpected result ${result}`);

//# optional context regression, coalescing with an optional fallback keeps the optional union
function choose(x: number | undefined, backup: number | undefined): number | undefined { return x ?? backup; }
console.log(choose(0, 2), choose(undefined, 2), choose(undefined, undefined));
//= 0 2 undefined

//# parameters and operators, bitwise numbers wrap at thirty two bits
function bits(x: number, n: number): void {
  console.log(x & -1, ~x, x << n, x >> n, x >>> n);
}
bits(-4294967297.9, 32);
bits(2147483648.75, -1);
bits(-2147483648.75, 33);
bits(9007199254740991, 4.9);
bits(1e300, Infinity);
bits(NaN, 0);
bits(-Infinity, NaN);
let x = 17;
x |= 2; x ^= 1; x &= 30; x <<= 29; x >>= 2; x >>>= 0;
console.log(x);
//= -1 0 -1 -1 4294967295
//= -2147483648 2147483647 0 -1 1
//= -2147483648 2147483647 0 -1073741824 1073741824
//= -1 0 -16 -1 268435455
//= 0 -1 0 0 0
//= 0 -1 0 0 0
//= 0 -1 0 0 0
//= 268435456

//# parameters and operators, closure rest signatures survive higher order calls
function invoke(f: (...xs: number[]) => number): number { return f(1, 2, 3); }
function count(...xs: number[]): number { return xs.length; }
const f: (a?: number) => number = (a = 4) => a;
console.log(invoke(count), invoke((...xs) => xs.length), f(), f(0));
//= 3 3 4 0

//# parameters and operators, compound assignment snapshots a narrowed receiver
class Entry { count = 0; }
function run(child: Entry | undefined): void {
  if (child === undefined) child = new Entry();
  child.count++;
  const old = child;
  child.count += (child = new Entry()).count + 4;
  console.log(old.count, child.count);
}
run(undefined);
//= 5 0

//# parameters and operators, constructor and method calls forward their rest arguments
class Base {
  size: number;
  constructor(...xs: string[]) { this.size = xs.length; }
  count(...ys: string[]): number { return this.size + ys.length; }
}
class Inherited extends Base {}
class Explicit extends Base {
  constructor(first: string, ...xs: string[]) { super(first, ...xs, "z"); }
}
const xs = ["a", "b"];
console.log(new Inherited(...xs).size, new Explicit(...["x"], ...xs).count(...xs));
function label(x: number, ...xs: string[]): string { return x + xs.join(""); }
const pair: [number, string] = [3, "a"];
console.log(label(...pair, "b"));
//= 2 6
//= 3ab

//# level 3 parameters and operators, element and field writes keep their original receiver
class Box { n?: number; }
let reads = 0;
function select(b: Box): Box { reads++; return b; }
const b = new Box();
console.log(select(b).n ??= 3, select(b).n ??= 4, reads);
const x: (number | undefined)[] = [undefined, 7];
let i = 0;
x[i++] ??= 4;
x[i++] ??= 9;
console.log(x[0], x[1], i);
let a = [1]; const old = a;
function position(): number { a = [2]; return 0; }
a[position()] |= 8;
console.log(old[0], a[0]);
//= 3 3 2
//= 4 7 2
//= 9 2

//# parameters and operators, fixed tuples supply and destructure positions
function format(x: number, s: string): string { return s + x; }
function read([x, s]: [number, string]): string { return format(x, s); }
const pair: [number, string] = [3, "v"];
console.log(format(...pair));
console.log(read(pair));
console.log(...pair, ...[4, "w"]);
console.log(Math.pow(...[2, 3]));
const m = new Map<number, string>();
m.set(...pair);
console.log(m.get(3));
//= v3
//= v3
//= 3 v 4 w
//= 8
//= v

//# level 3 parameters and operators, forwarding an open rest array preserves typed elements
function first<T>(...xs: T[]): T { return xs[0]; }
function forward<T>(x: T, ...xs: T[]): T { return first(...xs, x); }
class Box { value = 4; }
console.log(forward(1, 2.5), forward(false, true), forward("a", "b"), forward(new Box()).value);
//= 2.5 true b 4

//# level 3 parameters and operators, generic overloads keep the selected type argument
function first<T>(x: T): T;
function first<T>(x: T, y: T): T;
function first<T>(x: T): T { return x; }
console.log(first(3), first("a", "b"));
//= 3 a

//# parameters and operators, generic rest arguments use the instantiated element type
function count<T>(...values: T[]): number { return values.length; }
class Sized<T> {
  size: number;
  constructor(...values: T[]) { this.size = values.length; }
  count(...more: T[]): number { return this.size + more.length; }
}
const s = new Sized<string>("a", "b");
console.log(count<number>(), count("a", "b"), s.count("c", "d", "e"));
//= 0 2 5

//# level 3 parameters and operators, logical assignments read once and only write on the taken branch
class Switch {
  state = false;
  get on(): boolean { console.log("read"); return this.state; }
  set on(v: boolean) { console.log("write"); this.state = v; }
}
function run(v?: number): void {
  const s = new Switch();
  const pick = () => { console.log("pick"); return s; };
  const yes = () => { console.log("yes"); return true; };
  console.log(pick().on &&= yes());
  console.log(pick().on ||= yes());
  console.log(pick().on ||= yes());
  const xs: boolean[] = [true, false];
  let i = 0;
  xs[i++] &&= false;
  xs[i++] ||= true;
  console.log(i, xs.join(","));
  console.log(v ??= 5, v ??= 8);
}
run();
//= pick
//= read
//= false
//= pick
//= read
//= yes
//= write
//= true
//= pick
//= read
//= true
//= 2 false,true
//= 5 5

//# level 3 parameters and operators, overload implementations may ignore later arguments
function zero(): number;
function zero(x: string, y: number): number;
function zero(): number { return 0; }
let hits = 0;
console.log(zero("x", ++hits), hits);
function outer(): string {
  function label(x: number): number;
  function label(x: string): string;
  function label(x: number | string): number | string { return x; }
  return label("x") + label(1);
}
console.log(outer());
//= 0 1
//= x1

//# level 3 parameters and operators, overloads check the call and run the implementation
function twice(x: number): number;
function twice(x: string): string;
function twice(x: number | string): number | string {
  return typeof x === "number" ? x * 2 : x + x;
}
console.log(twice(6) + 1, twice("a").length);
//= 13 2

//# parameters and operators, patterns and closure defaults bind at entry
interface Point { x: number; y: number }
function point({x, y: second}: Point, z = x): number { return x + second + z; }
function pair([a, b]: [number, number]): number { return a - b; }
const offset = 5;
const arrow = ({x, y}: Point, more = x + offset) => x + y + more;
const closure = function (a?: number, b = (a ?? 3) + offset): number { return b; };
console.log(point({x: 4, y: 2}), pair([5, 2]));
console.log(arrow({x: 1, y: 2}), closure(), closure(2), closure(2, 0));
//= 10 3
//= 9 8 7 0

//# parameters and operators, rest arrays are fresh and spreads evaluate in order
function collect(head: number, ...xs: number[]): string {
  xs.push(head);
  return xs.join(",");
}
class Bag {
  values: number[];
  constructor(...xs: number[]) { this.values = xs; }
  add(...xs: number[]): string { return collect(this.values.length, ...xs); }
}
const input = [1, 2];
const bag = new Bag(...input);
bag.values.push(8);
const later = () => { input.push(9); return 3; };
console.log(collect(0, ...input, later(), ...input, 4));
console.log(bag.add());
console.log(bag.add(7, ...input));
const arrow = (...xs: number[]) => xs.join(":");
const closure = function (...xs: number[]): string { return arrow(...xs, 5); };
console.log(closure());
console.log(closure(1, 2));
function print(...xs: (number | string)[]): void { for (const x of xs) console.log(x); }
print("before", ...input, "after");
function fixed(a: number, b: number): number { return 10 * a + b; }
const pair: [number, number] = [4, 2];
console.log(fixed(...pair), fixed(...[2, 1]));
//= 1,2,3,1,2,9,4,0
//= 3
//= 7,1,2,9,3
//= 5
//= 1:2:5
//= before
//= 1
//= 2
//= 9
//= after
//= 42 21

//# parameters and operators, shifts agree for every low five bit count
function check(x: number): number {
  let hash = 0;
  for (let i = 0; i < 32; i++) {
    hash = (hash * 31 + (x >>> i)) ^ (x << (i - 64)) ^ (x >> (i + 32));
  }
  return hash;
}
console.log(check(-1), check(-0), check(-3.99), check(4503599627370495.5));
console.log(check(18446744073709548000), check(5e-324), check(1.7976931348623157e308));
//= 2117785207 0 -581494389 2117785207
//= -991465342 0 0

//# parameters and operators, tuple bindings and defaults use the actual value
const t: [number, string] = [1, "a"];
console.log(t[0]);
const [first, ...rest] = [1, 2];
console.log(first, rest.length);
const f = (x: number = 1): number => x;
console.log(f());
function m(n: number): number | undefined { return n > 0 ? n : undefined; }
let y = m(1); y ??= 5; console.log(y ?? 0);
function read([x = 7]: (number | undefined)[]): number { return x; }
console.log(read([undefined]), read([0]), read([]));
//= 1
//= 1 1
//= 1
//= 1
//= 7 0 7

//# parser closure regression, a line that starts with a parenthesis after a cast is its own statement
function g(x: number): number { return x + 40; }
function main(): number {
    const n = 1;
    let m = 0;
    const k = n as number
    (g)(1)
    m = g(k);
    return m as number;
}
const result = main();
if (result !== 41) throw new Error(`unexpected result ${result}`);

//# parser closure regression, a line that starts with a parenthesis after an arrow function is its own statement
function g(x: number): number { return x + 40; }
function main(): number {
    let n = 0;
    let m = 0;
    const f = (): void => { n = 100; }
    (g)(1)
    m = g(1);
    return (n + m) as number;
}
const result = main();
if (result !== 41) throw new Error(`unexpected result ${result}`);

//# parser closure regression, an arrow function in parentheses is still called
function main(): number {
    const k = ((): number => { return 7; })();
    return k as number;
}
const result = main();
if (result !== 7) throw new Error(`unexpected result ${result}`);

//# parser closure regression, generic construction still compiles
class Box<T> { v: T; constructor(v: T) { this.v = v; } }
function main(): number {
    const b = new Box<number>(7);
    return b.v as number;
}
const result = main();
if (result !== 7) throw new Error(`unexpected result ${result}`);

//# pattern and member sweep, a bigint member counts up and down
class C { #m = 1n; get m() { return this.#m; } set m(v) { this.#m = v; } } const c = new C(); c.m++; ++c.m; c.m--; --c.m; c.m++; console.log(String(c.m), String(c.m++), String(--c.m));
//= 2 2 2

//# pattern and member sweep, a bigint member counts up and down
class C { static m = 1n; } C.m++; ++C.m; C.m--; --C.m; C.m++; console.log(String(C.m), String(C.m++), String(--C.m));
//= 2 2 2

//# level 3 pattern and member sweep, a bigint member counts up and down
const r: Record<string, bigint> = { m: 1n }; r.m++; ++r.m; r.m--; --r.m; r.m++; console.log(String(r.m), String(r.m++), String(--r.m));
//= 2 2 2

//# pattern and member sweep, a method runs after an optional link
interface H { xs: number[] } function f(h?: H) { return h?.xs.flatMap(v => v + 1).join(); } function g(h: { xs?: number[] }) { return h.xs?.flatMap(v => v + 1).join(); } console.log(f({ xs: [1, 2] }), f(), g({ xs: [1, 2] }), g({}));
//= 2,3 undefined 2,3 undefined

//# pattern and member sweep, a method runs after an optional link
interface H { xs: [number, string] } function f(h?: H) { return h?.xs.length; } function g(h: { xs?: [number, string] }) { return h.xs?.length; } console.log(f({ xs: [1, "a"] }), f(), g({ xs: [1, "a"] }), g({}));
//= 2 undefined 2 undefined

//# level 3 pattern and member sweep, a nested pattern takes its source apart
let a = 0; const l = [4, 5]; ({ s: [a] } = { s: new Set([3]) }); console.log(a); ({ s: [, a] } = { s: l }); console.log(a);
//= 3
//= 5

//# level 3 pattern and member sweep, a nested pattern takes its source apart
const l: Iterable<number>[] = [[1, 2], new Set([3, 4])]; for (const [a, b] of l) console.log(a, b);
//= 1 2
//= 3 4

//# level 3 pattern and member sweep, a spread in a spread literal keeps its own type
const c = [1].length > 0; const o: { b: number | string } = { b: 1, ...{ ...(c && { b: "r" }) } }; console.log(o.b);
//= r

//# level 3 pattern and member sweep, a spread in a spread literal keeps its own type
const c = [1].length > 0; const o: { b: number | string; d?: number } = { b: 1, ...{ d: 2, ...(c ? { b: "r" } : {}) } }; console.log(o.b, o.d);
//= r 2

//# level 3 pattern and member sweep, an array pattern takes a set or a map apart
const s = new Set([1]); const l = [0, 0]; [l[(s.add(5), 0)], l[1]] = s; console.log(l.join());
//= 1,5

//# level 3 pattern and member sweep, an array pattern takes a set or a map apart
const s = new Set([1]); let a = 0; const w = ([a] = s); let b = 0; const o = { s }; const v = ({ s: [b] } = o); console.log(a, w.size, b, v === o);
//= 1 1 1 true

//# pattern and member sweep, an empty array takes the type of the result
class C { n = 0; get f() { if (this.n > 0) return ["a"]; return []; } } const l = new C().f; l.push("b"); console.log(l.join());
//= b

//# pattern and member sweep, an empty array takes the type of the result
interface R<T> { f(a: T): T[] } function mk<T>(): R<T> { return { f(a) { return []; } }; } console.log(mk<number>().f(1).length);
//= 0

//# alone pattern and member sweep, an empty array takes the type of the result
interface R { f(): Promise<number[]> } const r: R = { async f() { return []; } }; await r.f().then(l => console.log(l.length));
//= 0

//# level 3 pattern and member sweep, an iterator steps after the target is evaluated
const log: string[] = [];
function* g(...values: number[]): Generator<number, void, undefined> { try { for (const v of values) { log.push("y" + v); yield v; } } finally { log.push("end"); } }
const o: { x: number; y: number; l: number[]; r: number[] } = { x: 0, y: 0, l: [0, 0], r: [0] };
const t = <A>(name: string, value: A): A => { log.push(name); return value; };
[t("a", o).x, t("b", o).l[t("i", 1)]] = g(1, 2);
console.log(log.join(), o.x, o.l.join(), o.r.join());
//= a,y1,b,i,y2,end 1 0,2 0

//# level 3 pattern and member sweep, an iterator steps after the target is evaluated
const log: string[] = [];
function* g(...values: number[]): Generator<number, void, undefined> { try { for (const v of values) { log.push("y" + v); yield v; } } finally { log.push("end"); } }
const o: { x: number; y: number; l: number[]; r: number[] } = { x: 0, y: 0, l: [0, 0], r: [0] };
const t = <A>(name: string, value: A): A => { log.push(name); return value; };
for ([t("a", o).x] of [g(3)]) log.push("body");
console.log(log.join(), o.x, o.l.join(), o.r.join());
//= a,y3,end,body 3 0,0 0

//# pattern and member sweep, an optional chain reads each link
interface R { g?: (a: number) => { x: number[] } } const f = (r: R | undefined) => r?.g?.(1).x[0]; console.log(f({ g: a => ({ x: [a] }) }), f({}));
//= 1 undefined

//# pattern and member sweep, an optional chain reads each link
class A { g?: () => number; } class B { g?: () => number; } const f = (r: A | B | undefined) => r?.g?.(); const b = new B(); b.g = () => 4; console.log(f(new A()), f(b), f(undefined));
//= undefined 4 undefined

//# plan branch, ordinary code works
function f<T extends number>(x: T): string { return x.toFixed(1); } console.log(f(1));
//= 1.0

//# plan branch, ordinary code works
interface R { a: number; b: string } class A { m<K extends keyof R>(r: R, k: K): R[K] { return r[k]; } } class B extends A { override m<K extends keyof R>(r: R, k: K): R[K] { const x: R[K][] = [r[k]]; return x[0]!; } } const a: A = new B(); console.log(a.m({ a: 1, b: "x" }, "b"));
//= x

//# level 3 plan branch, ordinary code works
class A { m(x: number): number; m(x: string, y: number): string; m(x: number | string): number | string { return x; } } const a: A | undefined = new Map<string, A>([["a", new A()]]).get("a"); console.log((a?.m(1) ?? 0) + 1, a?.m("a", 2));
//= 2 a

//# level 3 plan branch, ordinary code works
class A<T> { constructor(readonly v: T) { } m(): T; m(n: number): T[]; m(n?: number): T | T[] { return n === undefined ? this.v : [this.v]; } } class C<T> extends A<T> { t(): T { return super.m(); } u(): number { return super.m(1).length; } } console.log(new C(3).t(), new C("a").u());
//= 3 1

//# policy branch, a thrown value that is no object of a class traps
function f<T>(x: T): never { throw x; } f(1);
//^ trap Caldril.TypeScript.Runtime.Error: Uncaught exception

//# policy branch, ordinary code works
const m = new Map([[1, "a"]]);
const xs: number[] = [];
xs.push?.(2);
xs.push?.(3);
console.log(m.get?.(1), m.get?.(1)?.length, m.get?.(2), xs.length, xs.at?.(0));
console.log("abc".slice?.(1), (1.5).toFixed?.(0).length, (255n).toString?.(16), /a/.test?.("a"));
function text(b: bigint | undefined): string | undefined { return b?.toString(16); }
console.log(text(255n), text(undefined));
//= a 1 undefined 2 2
//= bc 1 ff true
//= ff undefined

//# policy branch, ordinary code works
class C { *[Symbol.iterator](): Generator<number, void, unknown> { yield 1; yield 2; } }
function* g(): Generator<number, void, unknown> { yield 4; }
function any(xs: Iterable<number>): number { return Math.sumPrecise(xs); }
function held<T extends readonly number[]>(xs: T): number { return Math.sumPrecise(xs); }
function each<T extends number>(xs: T[]): number { return Math.sumPrecise(xs); }
console.log(any([1, 2]), any(new Set([3])), any(new Map([[4, 5]]).values()), Math.sumPrecise(new C()), Math.sumPrecise(g()));
console.log(held([1, 2]), each([3, 4]), [[1], [2, 3]].map(Math.sumPrecise).join());
//= 3 3 5 3 4
//= 3 7 1,5

//# profile audit fix, array literal defaults
let log = ''; function get(n: number): number | undefined { log += n; return n > 1 ? n : undefined; } const [a = get(3), b = get(4)] = [get(1), get(2)]; console.log(log); console.log(a, b);
//= 123
//= 3 2

//# profile audit fix, array literal defaults
const [p = { x: 9 }] = [undefined as { x: number } | undefined]; console.log(p.x);
//= 9

//# level 3 profile audit fix, filter builds narrowed array
const xs: (number | undefined)[] = [undefined, 3, 5]; const ys: number[] = xs.filter((x): x is number => x !== undefined); ys[0]++; console.log(ys.join(',')); console.log(xs[1]);
//= 4,5
//= 3

//# level 3 profile audit fix, filter builds narrowed array
const xs: readonly (number | undefined)[] = [undefined, 3, 5]; const ys: number[] = xs.filter((x): x is number => x !== undefined); ys[0]++; console.log(ys.join(',')); console.log(xs[1]);
//= 4,5
//= 3

//# level 3 profile audit fix, filter in generic function
function present<T>(xs: (T | undefined)[]): T[] { return xs.filter((x): x is T => x !== undefined); } console.log(present<number>([undefined, 4])[0] + 1); console.log(present<string>(['abc'])[0].length);
//= 5
//= 3

//# level 3 profile audit fix, filter primitive union
const xs: (string | number)[] = [1, 'a', 3]; const ys = xs.filter((x, i): x is string => i > 0 && typeof x === 'string'); console.log(ys[0].length);
//= 1

//# level 3 profile audit fix, filter uses checked class and retains identity
class A { a = 1; } class B extends A { b = 2; } const b = new B(); const xs: readonly A[] = [new A(), b]; const bs = xs.filter((x): x is B => x instanceof B); console.log(bs[0].b, bs[0] === b);
//= 2 true

//# profile audit fix, literal member
interface Getter<T> { get(): T; } class Box<T> { value: T; constructor(v: T) { this.value = v; } get(): T { return this.value; } }
type Member = Getter<number>; type O = { p: Member };
function make(): O | number { return { p: new Box(5) }; } const result = make(); if (typeof result === 'number') throw new Error('wrong arm'); const o = result;
console.log(o.p.get());
//= 5

//# profile audit fix, nullable object defaults
const rows: { a: number | undefined }[] = [{ a: undefined }, { a: 3 }]; for (const { a = 7 } of rows) console.log(a);
//= 7
//= 3

//# profile audit fix, nullable object defaults
const o: { a?: number | undefined } = {}; const { a = 7 } = o; console.log(a);
//= 7

//# profile audit fix, nullable typeof object
function f(x: string | null): boolean { return typeof x === 'object'; } console.log(f(null)); console.log(f('a'));
//= true
//= false

//# profile audit fix, nullable typeof object
function f(x: string | null): boolean { return 'object' !== (typeof x); } console.log(f(null)); console.log(f('a'));
//= false
//= true

//# profile audit fix, nullable typeof takes the audited branch
function f(x: string | null): number { if (typeof x === 'object') return -1; return x.length; } console.log(f(null)); console.log(f('ab'));
//= -1
//= 2

//# profile audit fix, typeof object after null check
function f(x: { a: number } | null): boolean { return x !== null && typeof x === 'object'; } console.log(f(null)); console.log(f({ a: 1 }));
//= false
//= true

//# profile audit fix, typeof object when either absent value is possible
function f(x: string | null | undefined): boolean { return typeof x === 'object'; } console.log(f(null)); console.log(f(undefined)); console.log(f('a'));
//= true
//= false
//= false

//# profile audit fix, typeof object when either absent value is possible
function f(x: string | null | undefined): boolean { return 'object' !== (typeof x); } console.log(f(null)); console.log(f(undefined)); console.log(f('a'));
//= false
//= true
//= true

//# profile audit fix, typeof object when only undefined is possible
function f(x: { a: number } | undefined): boolean { return typeof x === 'object'; } console.log(f(undefined));
//= false

//# profile audit, a declared instance field named prototype is an ordinary field
class Data {
  prototype = 3;
  read(): number { return this.prototype; }
}
console.log(new Data().read());
//= 3

//# profile audit, absent operands are evaluated once in order
function absent(): undefined { console.log("absent"); return undefined; }
function text(): string { console.log("text"); return "a"; }
console.log("a" + undefined);
console.log("a" + null);
console.log(absent() + text());
console.log(text() + absent());
//= aundefined
//= anull
//= absent
//= text
//= undefineda
//= text
//= absent
//= aundefined

//# profile audit, all distinguishes void tasks from tasks returning undefined
async function empty(): Promise<void> {}
async function absent(): Promise<undefined> { return undefined; }
const a = await Promise.all([empty()]);
const b = await Promise.all<undefined>([absent()]);
const c = await Promise.all<undefined>([undefined, absent()]);
console.log(a.length, b.length, a[0] === b[0], c.length, c[0] === undefined);
//= 1 1 true 2 true

//# profile audit, an exported main keeps its source name
import { main as next } from "Utilities/math.ts";
function main(n: number): number { return n === 0 ? next(3) : main(n - 1) + 2; }
const f = main;
console.log(f(2));
//@ Utilities/math.ts
export function main(n: number) { return n + 1; }
//= 8

//# profile audit, main awaits a generic interface at its instantiated type
interface Result<T> { readonly value: T; }
async function read<T extends number | string>(f: () => Promise<T>): Promise<Result<T>> {
  return { value: await f() };
}
async function main(): Promise<void> {
  const n = await read(async () => 7);
  const s = await read(async () => "ab");
  console.log(n.value + 1, s.value.length);
}
await main();
//= 8 2

//# profile regression, a class imported as math keeps its own method
import { Own as Math } from "./custom.ts";
console.log(Math.max(2));
//@ custom.ts
export class Own { static max(value: number): number { return value + 200; } }
//= 202

//# profile regression, a local binding shadows a namespace import
import * as values from "./values.ts";
function f(values: number): number { return values; }
console.log(values.n, f(2));
//@ values.ts
export const n = 1;
//= 1 2

//# profile regression, a nullable union can be narrowed in two steps
interface Box { value: number; }
function f(x: number | Box | null): number {
  if (x === null) return 0;
  return typeof x === "number" ? x : x.value;
}
console.log(f(null), f(6), f({ value: 8 }));
//= 0 6 8

//# profile regression, constructors and methods keep earlier parameter captures and rest plans
function mark(value: number): number { console.log(value); return value; }
class Box {
  value: number = mark(1);
  constructor(first: number = mark(2), read: () => number = (): number => first, ...rest: number[]) {
    this.value = read() + rest.length;
    console.log("body");
  }
  sum(first: number, second: number = first + 1, ...rest: number[]): number {
    return first + second + rest.length;
  }
}
function main(): number {
  const first: number = 99;
  const empty = new Box();
  if (empty.value !== 2 || empty.sum(3) !== 7) return 1;
  const partial = new Box(mark(4));
  if (partial.value !== 4) return 2;
  const values: number[] = [6, 7];
  const spread = new Box(mark(4), (): number => 5, ...values, mark(8));
  if (spread.value !== 8 || spread.sum(1, 2, ...values) !== 5) return 3;
  return first === 99 ? 0 : 4;
}
if (main() !== 0) throw new Error("unexpected result");
//= 1
//= 2
//= body
//= 4
//= 1
//= body
//= 4
//= 8
//= 1
//= body

//# readonly collection and view, a closure can read and initialize an optional captured value
interface Point { x: number }
function find(): void {
  let point: Point | undefined;
  function read(): number { return point?.x ?? -1; }
  console.log(read());
  [3].forEach(x => { point = { x }; });
  console.log(read());
}
find();
//= -1
//= 3

//# readonly collection and view, a linked factory uses the providers conformance
import { make } from "Log/log.ts";
import type { Logger } from "Log/log.ts";
const factory = () => make();
const viewed: () => Logger = factory;
console.log(viewed === factory, viewed().write());
//@ Log/log.ts
export interface Logger { write(): string }
export class FileLogger implements Logger { write(): string { return "file"; } }
export function make(): FileLogger { return new FileLogger(); }
//= true file

//# level 3 readonly collection and view, an absent method uses the destructuring default
interface Action { call?(n: number): number }
function result(a: Action): number {
    const { call = (n: number) => n + 2 } = a;
    return call(2);
}
console.log(result({}), result({ call(n: number) { return n + 4; } }));
//= 4 6

//# level 3 readonly collection and view, branded number parameters and results carry the number
type Unit<D> = number & { readonly __brand: D };
type Meters = Unit<"m">;
function twice(x: Meters): Meters { return (2 * x) as Meters; }
const x = twice(3 as Meters);
console.log(typeof x, x + 1);
//= number 7

//# level 4 A class omitting scale cannot guarantee the optional method through a shared view
// spec: CMP-HIL-006(1,12)
interface Scale { n: number; scale?(x: number): number }
class Fixed implements Scale { n = 2 }
class Product implements Scale { n = 3; scale(x: number): number { return this.n * x; } }
let calls = 0;
function argument(): number { calls++; return 4; }
function check(s: Scale): void {
  console.log("scale" in s, s.scale?.(argument()) ?? 0);
  if (s.scale !== undefined) console.log(s.scale(5));
}
check(new Fixed());
check(new Product());
check({ n: 4 });
check({ n: 5, scale(x) { return this.n + x; } });
console.log(calls);
//! Assuming an undeclared optional member has the requested type is not in Caldril at level 4. The source type is 'Fixed' and the destination is 'Scale'. Declare the optional member in the source type.

//# level 4 A declared optional method stays absent and its arguments are skipped
// spec: CMP-HIL-006(1,12)
interface Scale { n: number; scale?(x: number): number }
class Fixed implements Scale { n = 2; declare scale?: (x: number) => number }
class Product implements Scale { n = 3; scale(x: number): number { return this.n * x; } }
let calls = 0;
function argument(): number { calls++; return 4; }
function check(s: Scale): void {
  console.log("scale" in s, s.scale?.(argument()) ?? 0);
  if (s.scale !== undefined) console.log(s.scale(5));
}
check(new Fixed());
check(new Product());
check({ n: 4 });
check({ n: 5, scale(x) { return this.n + x; } });
console.log(calls);
//= false 0
//= true 12
//= 15
//= false 0
//= true 9
//= 10
//= 2

//# readonly collection and view, readonly collections share their runtime class across projects
import { Index, view } from "Tables/tables.ts";
const names = new Map<string, number>();
const ids = new Set<number>();
const index = new Index(view(names), ids);
names.set("a", 3);
ids.add(3);
console.log(index.names === names, index.ids === ids);
index.names.forEach((v, k, m) => console.log(`${k} ${v} ${m === names}`));
console.log(index.ids.has(3), index.ids.size);
//@ Tables/tables.ts
export class Index {
  readonly names: ReadonlyMap<string, number>;
  readonly ids: ReadonlySet<number>;
  constructor(names: ReadonlyMap<string, number>, ids: ReadonlySet<number>) {
    this.names = names;
    this.ids = ids;
  }
}
export function view<K extends string, V>(m: Map<K, V>): ReadonlyMap<K, V> { return m; }
//= true true
//= a 3 true
//= true 1

//# level 3 readonly collection and view, readonly element members preserve the array and observe writes
interface Field { readonly name: string; readonly value: number }
function view(a: readonly Field[]): readonly Field[] { return a; }
const fields = [{ name: "x", value: 1 }];
const result = view(fields);
fields[0].value = 9;
fields.push({ name: "y", value: 2 });
console.log(result === fields, result.length, result[0].value);
//= true 2 9

//# level 3 readonly collection and view, tagged spread converts the override at each members field type
type Item = { tag: 1; value: number } | { tag: 2; value: string | number };
function reset(i: Item): Item { return { ...i, value: 5 }; }
for (const i of [reset({ tag: 1, value: 9 }), reset({ tag: 2, value: "old" })])
  console.log(i.tag, i.value);
//= 1 5
//= 2 5

//# level 3 readonly collection and view, tagged spread copies before overrides and keeps each member
type Item = { tag: "a"; data: number; label: string } | { tag: "b"; more: string; label: string };
let count = 0;
function source(i: Item): Item { count++; return i; }
function change(i: Item): string {
  if (i.tag === "a") i.data = 99;
  return "new";
}
function copy(i: Item): Item { return { ...source(i), label: change(i) }; }
function show(i: Item): void { console.log(`${i.tag} ${i.tag === "a" ? String(i.data) : i.more} ${i.label}`); }
show(copy({ tag: "a", data: 4, label: "one" }));
show(copy({ tag: "b", more: "two", label: "old" }));
console.log(count);
//= a 4 new
//= b two new
//= 2

//# readonly collection and view, typed set operations
const a = new Set([3, 1, 2]);
const b = new Set([1, 3, 4]);
console.log(`${[...a.intersection(b)].join("")} ${[...a.symmetricDifference(b)].join("")} ${a.isSubsetOf(b)}`);
console.log([...a.intersection(new Set([2, 3]))].join(), [...new Set([2, 3]).intersection(a)].join());
for (const [k,v] of a.entries()) console.log(k, v);
//= 31 24 false
//= 2,3 2,3
//= 3 3
//= 1 1
//= 2 2

//# level 3 readonly dictionary, a readonly dictionary crosses projects
import { make, total } from "Lib/lib.ts"; console.log(total(make()), make()["up"], total({ up: 2 }));
//@ Lib/lib.ts
export function make(): Readonly<Record<string, number>> { return { up: 6 }; }
export function total(counts: Readonly<Record<string, number>>): number { return counts["up"]; }
//= 6 6 2

//# level 3 readonly dictionary, a readonly dictionary is read as a dictionary
type Counts = Readonly<Record<string, number>>;
interface Open { [key: string]: number }
interface Holder { readonly counts: Counts; more?: Readonly<Record<string, string[]>>; open: Readonly<Open> }
function total(counts: Counts): number {
    let sum = 0;
    for (const [, value] of Object.entries(counts)) sum += value;
    return sum + (Object.hasOwn(counts, "b") ? counts["b"] : 100);
}
const written: Record<string, number> = { a: 1, b: 2 };
const holder: Holder = { counts: written, more: { x: ["y"] }, open: { o: 7 } };
written["c"] = 3;
console.log(total(holder.counts), total({}), total({ z: 5 }), Object.keys(holder.counts).join());
console.log(holder.more?.["x"]?.[0] ?? "-", Object.hasOwn(holder.counts, "none"), holder.open["o"]);
console.log(JSON.stringify(holder.counts));
//= 8 100 105 a,b,c
//= y false 7
//= {"a":1,"b":2,"c":3}

//# readonly payload conversion, readonly result payload widens through its own union member
type Result<T> = { readonly ok: true; readonly value: T } | { readonly ok: false };
type Detail = { readonly kind: "range"; readonly limit: number } | { readonly kind: "missing" };
type RangeDetail = { kind: "range"; limit: number };
function widen(result: Result<RangeDetail>): Result<Detail> { return result; }
function check(result: Result<RangeDetail>, item: RangeDetail): void {
  const view = widen(result);
  if (view.ok && view.value.kind === "range") {
    item.limit++;
    console.log(view.value.limit);
    console.log(view.value === item);
  } else {
    console.log("absent");
  }
}
const item: RangeDetail = { kind: "range", limit: 3 };
check({ ok: true, value: item }, item);
check({ ok: false }, item);
//= 4
//= true
//= absent

//# regex, a function replacer can collect its trailing arguments
const replace = (match: string, ...args: unknown[]): string => {
    const maybe = args[0];
    const at = args[1];
    return match + (typeof maybe === "string" ? maybe : "-") + (typeof at === "number" ? at : -1);
};
console.log("bab".replace(/(a)?b/g, replace));
//= b-0aba1

//# level 3 regex, a group that took no part is read with at or a default
const m = "a".match(/(a)(b)?(c)?/)!;
const [, first, second = "default"] = m;
console.log(m.length, m.at(2) ?? "none", m.at(-3), first, second, m.slice(0, 2).join());
console.log(m === m, Array.isArray(m), "a".match(/(?<x>b)?a/)!.groups?.x ?? "unnamed");
m[2] = "B";
m[3] = "C";
m[3] += "!";
const all: string[] = m;
all.push("new");
console.log(m.join(), m.length, all === m);
//= 4 none a a default a,a
//= true true unnamed
//= a,a,B,C!,new 5 true

//# level 3 regex, a match is a string array wherever one is expected
function words(text: string, pattern: RegExp): string[] { return text.match(pattern) ?? []; }
console.log(words("ab cd", /\w+/g).join("|"), words("ab", /(a)(b)/).join("|"), words("ab", /z/g).length);
console.log(("aXbX".match(/X/g) ?? []).length, ("ab cd".match(/\w+/g) ?? []).map(w => w.toUpperCase()).join());
console.log(("x1".match(/\d/) ?? [""])[0], "abcdefg".match(/.{1,5}/g)?.join(" ") ?? "");
const [, key, value] = "k=v".match(/(\w)=(\w)/) ?? [];
console.log(key, value);
let length = 0;
for (const word of "a bb ccc".match(/\w+/g) ?? []) length += word.length;
const chosen = length > 0 ? "q r".match(/\w/g) : [];
console.log(length, chosen?.length ?? -1);
const executed: RegExpExecArray | null = /b/.exec("ab");
console.log(executed?.index ?? -1);
console.log("a1b2".split(/(\d)/, 3).join("|"), "a,b".split(/(,)|(;)/, 2).join("|"));
const parts: (string | undefined)[] = "a,b;c".split(/(,)|(;)/);
console.log(parts.map(p => p ?? "-").join("|"));
//= ab|cd ab|a|b 0
//= 2 AB,CD
//= 1 abcde fg
//= k v
//= 6 2
//= 1
//= a|1|b a|,
//= a|,|-|b|-|;|c

//# level 3 regex, a match is an array of its captures
const DATE = /(?<y>\d+)-(?<m>\d+)/;
const m = DATE.exec("on 2026-12!")!;
const [whole, year, ...rest] = m;
console.log(whole, year, rest.join("/"), m.slice(1).join("|"), [...m].length, m.length);
for (const capture of m) console.log(capture);
console.log(m.map(c => c.length).join(), m.includes("12"), m[0].length, m.at(9) ?? "none");
const view: readonly string[] = m;
console.log(Array.isArray(m), view === m, view.length);
const { index, groups, input } = m;
const { y, m: month, day = "?" } = m.groups!;
console.log(index, groups?.y, input, y, month, day);
function hold<T>(value: T): T { return value; }
const held = new Map<string, RegExpMatchArray>([["a", hold(m)]]);
console.log(held.get("a")?.index, held.get("a")?.[0].length);
for (const [, key, value] of "a=1;b=2".matchAll(/(\w)=(\w)/g)) console.log(key, value);
function kind(v: RegExpMatchArray | string): string { return typeof v === "string" ? v : v[0]; }
console.log(kind(m), kind("s"));
//= 2026-12 2026 12 2026|12 3 3
//= 2026-12
//= 2026
//= 12
//= 7,4,2 true 7 none
//= true true 3
//= 3 2026 on 2026-12! 2026 12 ?
//= 3 7
//= a 1
//= b 2
//= 2026-12 s

//# level 3 regex, a pattern over a match or an array reads only the groups it names
const [, a] = "a".match(/(a)(b)?/) ?? [];
const [, b = "B", c = "C"] = "a".match(/(a)(b)?/) ?? [];
const [d, e] = "x".match(/(a)/) ?? ["D", "E"];
const [f = "F"] = "x".match(/(a)/) ?? [];
const [g, ...rest] = "ab".match(/(a)(b)/) ?? [];
let h = "";
[, h] = "a".match(/(a)(b)?/) ?? [];
console.log(a, b, c, d, e, f, g, rest.join("+"), h);
const all = [, h] = "xy".match(/(x)(y)/) ?? [];
const nothing = [, h = "H"] = "z".match(/(x)/) ?? [];
console.log(all.join(), nothing.length, h);
//= a a C D E F ab a+b a
//= xy,x,y 0 H

//# level 3 regex, a read that tests for absence does not trap
const m = "a".match(/(a)(b)?/)!;
let i = 2;
console.log(m[2] ?? "none", (m[i]) ?? "dynamic", m[1] ?? "no", m[2] ?? m[1] ?? "x", m[2] ?? null);
console.log(m[2] === undefined, undefined !== m[2], m[1] === undefined, (m[2] ?? null) === null);
console.log(m[2]?.length ?? -1, m[1]?.length ?? -1, m[2]?.length === 1, m[2]?.toUpperCase().length, `${m[1]?.length}`);
const take = (text?: string | null, size?: number) => (text ?? "T") + (size ?? "S");
console.log(take(m[2] ?? null, m[2]?.length), take(m[1] ?? null, m[1]?.length));
const maybe = "a".match(/(a)(b)?/);
console.log(maybe?.[2] ?? "chain", maybe?.[2]?.length ?? 0);
if (maybe) console.log(maybe?.[2] ?? "present");
for (const either of "ab".matchAll(/(a)|(b)/g)) console.log(either[1] ?? either[2], either[1] === undefined ? "B" : "A");
m[2] ??= "set";
m[1] ??= "kept";
console.log(m.join());
//= none dynamic a a null
//= true false false true
//= -1 1 false undefined 1
//= TS a1
//= chain 0
//= present
//= a A
//= b B
//= a,a,set

//# regex, a reg exp is written as its literal
const path = new RegExp("a/b", "ig");
console.log(path.toString(), String(path), `${/x/.toString()}`);
//= /a\/b/gi /a\/b/gi /x/

//# level 3 regex, global operations and substitution
const all = "aba".matchAll(/(?<x>a)?b|a/g);
for (const match of all) console.log(match[0], match.groups?.x ?? "-", match.index);
for (const match of "😀".matchAll(/()/g)) console.log(match.index);
const whole = "abba".match(/b/g);
if (Array.isArray(whole)) console.log(whole.join(","));
const split: (string | undefined)[] = "a,;b".split(/(,)|(;)/, 5);
for (const part of split) console.log(part ?? "-");
console.log("xabz".replace(/(?<first>a)(b)/, "$$:$&:$\x60:$':$2:$01:$<first>:$3"));
console.log("aa".replaceAll(/a/g, match => match + "!"));
try { "a".matchAll(/a/); } catch (error) { console.log(error instanceof TypeError); }
try { "a".replaceAll(/a/, "b"); } catch (error) { console.log(error instanceof TypeError); }
//= ab a 0
//= a - 2
//= 0
//= 1
//= 2
//= b,b
//= a
//= ,
//= -
//=
//= -
//= x$:ab:x:z:b:a:a:$3z
//= a!a!
//= true
//= true

//# regex, pattern identity and properties survive common carriers
function fresh(): RegExp { return /a+/im; }
function identity<T>(value: T): T { return value; }
const item = { expression: fresh() };
const optional: { expression?: RegExp } = { expression: item.expression };
function choose(value: RegExp | string): RegExp {
    if (typeof value === "string") return new RegExp(value);
    return value;
}
const expression = identity(choose(optional.expression ?? fresh()));
console.log(expression === item.expression, expression === fresh());
console.log(expression.source, expression.flags, expression.ignoreCase, expression.multiline);
const other = new RegExp("[/]", "ysug");
console.log(other.source, other.flags, other.global, other.dotAll, other.unicode, other.sticky);
console.log(new RegExp("").source, new RegExp("\n").source);
//= true false
//= a+ im true true
//= [/] gsuy true true true true
//= (?:) \n

//# level 3 regex, patterns and matches cross projects
import { WORD, byName, find, rules, Scanner } from "Scan/scan.ts";
const found = find(/(\d)(\d)/, "a42");
if (found) { const [whole, , units] = found; console.log(whole, units, found.index); }
const scanner = new Scanner(WORD);
console.log(scanner.scan("- one"), scanner.last?.[1] ?? "-", scanner.pattern === WORD, "two".match(WORD)?.length ?? 0);
console.log(rules[0].pattern.exec("a77")?.[0] ?? "-", byName.get("word") === WORD, byName.get("word")?.source ?? "-");
//@ Scan/scan.ts
export const WORD = /([a-z])\w*/;
export const rules: { name: string; pattern: RegExp }[] = [{ name: "digits", pattern: /\d+/ }];
export const byName = new Map<string, RegExp>([["word", WORD]]);
export function find(pattern: RegExp, text: string): RegExpMatchArray | null { return pattern.exec(text); }
export class Scanner {
    readonly pattern: RegExp;
    last: RegExpMatchArray | null = null;
    constructor(pattern: RegExp) { this.pattern = pattern; }
    scan(text: string): boolean { this.last = this.pattern.exec(text); return this.last !== null; }
}
//= 42 2 1
//= true o true 2
//= 77 true ([a-z])\w*

//# level 3 The replacement handles the absent alternative.
console.log("a".replace(/(a)|(b)/, (m, a: string, b: string | null) => a + (b ?? "")));
//= a

//# level 3 A missing capture still has a position in the match.
let c = ""; const all = [, c] = "a".match(/(a)(b)?/) ?? []; console.log(all.length);
//= 3

//# level 3 regex, replacers receive captures and code point positions in order
const result = "😀b ab".replace(/(?<α>a)?b/g, (match, capture: string | undefined, index: number, text: string, groups: { [name: string]: string | undefined }) => {
    console.log(match, capture ?? "-", index, text, groups.α ?? "-");
    return capture ?? "x";
});
console.log(result);
const literal = "ab".match(/(a)b/);
console.log(literal?.[1] ?? "-");
const global = "ab".match(/./g);
console.log(global?.join(",") ?? "-");
const iterator = "abc".matchAll(/./g);
for (const item of iterator) { console.log(item[0]); break; }
console.log(iterator.next().value?.[0] ?? "-");
//= b - 2 😀b ab -
//= ab a 4 😀b ab a
//= 😀x a
//= a
//= a,b
//= a
//= b

//# level 3 regex, single matches and exceptions
const pattern = new RegExp("(?<letter>a)?(b)");
const found = pattern.exec("😀b");
if (found !== null) {
    console.log(found[0], found.at(1) ?? "-", found[2], found.index, found.input, found.length);
    console.log(found.groups?.letter ?? "-", found.at(99) ?? "-");
}
console.log(pattern.test("b"), pattern.test("x"), "😀b".search(/b/y), "😀b".search(/b/g));
function tested(stateful: RegExp): boolean { return stateful.test("a"); }
try { tested(new RegExp("a", "g")); }
catch (error) { console.log(error instanceof TypeError); }
try { for (const source of ["["]) new RegExp(source); }
catch (error) { console.log(error instanceof SyntaxError); }
//= b - b 2 😀b 3
//= - -
//= true false -1 2
//= true

//# level 3 regex, the patterns own flags and groups decide the result
const WORD = /[a-z]+/g;
const FIRST = new RegExp("(a)(b)?");
const words: string[] | null = "ab cd".match(WORD);
const inline: string[] | null = "ab cd".match(new RegExp("[a-z]", "g"));
const first: RegExpMatchArray | null = "xab".match(FIRST);
const pieces: string[] = "a, b,c".split(/,\s*/);
const limited: string[] = "a,b,c".split(/,/, 2);
console.log(words?.length, inline?.length, first?.index, pieces.join("|"), limited.length);
console.log("".split(/,/).length, "".split(/(?:)/).length, "a1b".split(/(\d)/).join("|"));
console.log("fooBar".replace(WORD, w => `<${w}>`), "ab".replace(/(a)(b)?/, (_, a: string, b: string | undefined) => (b ?? "") + a));
function read(pattern: RegExp): string {
    const found = "ab ab".match(pattern);
    return found ? found.length + found[0] + (found.at(2) ?? "-") : "none";
}
console.log(read(/(a)(c)?/), read(/a./g), read(/z/));
//= 2 4 1 a|b|c 2
//= 1 0 a|1|b
//= <foo>B<ar> ba
//= 3a- 2ab- none

//# register allocation, a method loads its receiver once
function twice(n: number): number { return n + n; }
class Pair {
  constructor(readonly a: number, readonly b: number) {}
  sum(): number { return this.a + twice(this.b) + this.a; }
}
console.log(new Pair(1, 2).sum());
//= 6

//# representation branch, ordinary code works
let b: boolean = true;
function take(x: unknown): void { console.log(typeof x); }
class Q<T> { constructor(readonly x: T) {} m(): T | string { return this.x; } }
b ? new Map<string, number>() : 1;
void (b ? new Map<string, number>() : 1);
take(b ? new Map<string, number>() : 1);
const xs: unknown[] = [b ? new Map<string, number>() : 1];
new Q(new Map<string, number>()).m();
console.log(xs.length);
//= object
//= 1

//# representation branch, ordinary code works
class A { constructor(readonly c: { made: typeof A } | null) {} static make(c: typeof A): A { return new c(null); } }
console.log(A.make(A).c === null, new A({ made: A }).c !== null);
//= true true

//# level 3 representation regression, annotated alias callbacks retain their closed runtime representation
interface Row {value: number;}
type Item = Row;
type Amount = number;
function main(): number {
  const rows: Item[] = [{value: 2}, {value: 3}];
  const kept = rows.filter((item: Item): boolean => item.value > 1);
  const values = kept.map((item: Item): Amount => item.value);
  return (values[0] + values[1]) as number;
}
const result = main();
if (result !== 5) throw new Error(`unexpected result ${result}`);

//# representation regression, throw messages discover nested callbacks and captured values
function fail(prefix: string): void { throw new Error(["a","b"].map(s => prefix + s).join(";")); }
try { fail("!"); } catch (e) { if (e instanceof Error) console.log(e.message); }
//= !a;!b

//# rest value regression, inferred and explicit function values collect rest and spread arguments
function sum(label: string, ...values: number[]): number {
  let result = label.length as number;
  for (const value of values) result += value;
  return result;
}
function invoke(fn: (label: string, ...values: number[]) => number): number {
  return fn("ab", 1, ...[2, 3]);
}
function main(): number {
  const inferred = sum;
  const explicit: (label: string, ...values: number[]) => number = sum;
  const arrow = (...values: number[]): number => values.length as number;
  if (inferred("a") !== 1 || inferred("a", 2, 3) !== 6) return 1;
  if (explicit("", ...[4, 5]) !== 9 || invoke(explicit) !== 8) return 2;
  if (arrow() !== 0 || arrow(1, ...[2, 3], 4) !== 4) return 3;
  return 0;
}
const result = main();
if (result !== 0) throw new Error(`unexpected result ${result}`);

//# level 3 rest value regression, named rest calls evaluate omitted leading defaults in parameter order
const log: number[] = [0];
function mark(value: number): number {
  log[0] = log[0] * 10 + value;
  return value;
}
function capture(first: number = mark(1), second: number = mark(2), ...rest: number[]): number {
  return first * 100 + second * 10 + rest.length;
}
function main(): number {
  if (capture() !== 120 || log[0] !== 12) return 1;
  log[0] = 0;
  if (capture(mark(3)) !== 320 || log[0] !== 32) return 2;
  log[0] = 0;
  if (capture(mark(4), mark(5), mark(6)) !== 451 || log[0] !== 456) return 3;
  return 0;
}
const result = main();
if (result !== 0) throw new Error(`unexpected result ${result}`);

//# level 3 rest value regression, spread arguments snapshot elements before later operands mutate their source
function mutate(values: number[]): number {
  values[0] = 9;
  return 3;
}
function digits(...values: number[]): number {
  let result: number = 0;
  for (const value of values) result = result * 10 + value;
  return result;
}
function main(): number {
  const fn = digits;
  const first: number[] = [1, 2];
  if (fn(...first, mutate(first), ...first) !== 12392) return 1;
  const second: number[] = [4, 5];
  const array = [...second, mutate(second), ...second];
  return fn(...array) === 45395 ? 0 : 2;
}
const result = main();
if (result !== 0) throw new Error(`unexpected result ${result}`);

//# rule repair, reading again is the fix only where nothing runs
interface View { n: number; s: string | undefined; b: bigint | null; f: boolean | undefined; }
abstract class Shape { abstract sides: number; }
class Square extends Shape { sides = 4; }
class Cell<T> { constructor(public readonly n: number, public value: T) { } }
class Pair { static total = 2; left = new Cell(0, "a"); }
namespace Limits { export const most: number = Math.abs(3); }
function show(v: View, shape: Shape, cell: Cell<string>, pair: Pair, part: Pick<Pair, "left"> & { n: number }, xs: number[], text: string, m: Map<string, number>) {
  console.log(!((v.b ?? 0n) !== 0n));
}
show({ n: 1, s: "", b: 0n, f: false }, new Square(), new Cell(NaN, "b"), new Pair(), { left: new Cell(1, "c"), n: 1 }, [], "x", new Map<string, number>());
//= true

//# rule repair, reading again is the fix only where nothing runs
interface View { n: number; s: string | undefined; b: bigint | null; f: boolean | undefined; }
abstract class Shape { abstract sides: number; }
class Square extends Shape { sides = 4; }
class Cell<T> { constructor(public readonly n: number, public value: T) { } }
class Pair { static total = 2; left = new Cell(0, "a"); }
namespace Limits { export const most: number = Math.abs(3); }
function show(v: View, shape: Shape, cell: Cell<string>, pair: Pair, part: Pick<Pair, "left"> & { n: number }, xs: number[], text: string, m: Map<string, number>) {
  console.log((v.s !== undefined && v.s !== "" ? v.s : "none"));
}
show({ n: 1, s: "", b: 0n, f: false }, new Square(), new Cell(NaN, "b"), new Pair(), { left: new Cell(1, "c"), n: 1 }, [], "x", new Map<string, number>());
//= none

//# rule repair, the falsy value itself is kept
function f(n: number) { return 1 / (n !== 0 && n === n ? 1 : n); } console.log(f(-0), f(0), f(4));
//= -Infinity Infinity 1

//# rule repair, the operands of one condition are repaired together
class Box { n: number | undefined; constructor(n: number | undefined) { this.n = n; } get size(): number { return 0; } }
function show(x: number | undefined, s: string, f: boolean | undefined, box: Box) {
  console.log(x !== undefined && x !== 0 && x === x && s !== "" ? 1 : 2);
}
show(undefined, "", undefined, new Box(undefined));
show(0, "", false, new Box(0));
show(NaN, "a", true, new Box(NaN));
show(-0, "a", true, new Box(2));
show(3, "a", true, new Box(3));
//= 2
//= 2
//= 2
//= 2
//= 1

//# rule repair, truthy is java scripts test
class Box { n: number | undefined; constructor(n: number | undefined) { this.n = n; } get size(): number { return 0; } }
function show(x: number | undefined, s: string, f: boolean | undefined, box: Box) {
  console.log([0, 1, NaN].filter(n => n !== 0 && n === n).length);
}
show(undefined, "", undefined, new Box(undefined));
show(0, "", false, new Box(0));
show(NaN, "a", true, new Box(NaN));
show(-0, "a", true, new Box(2));
show(3, "a", true, new Box(3));
//= 1
//= 1
//= 1
//= 1
//= 1

//# rule repair, truthy is java scripts test
class Box { n: number | undefined; constructor(n: number | undefined) { this.n = n; } get size(): number { return 0; } }
function show(x: number | undefined, s: string, f: boolean | undefined, box: Box) {
  console.log((x !== undefined && x !== 0 && x === x ? s : x));
}
show(undefined, "", undefined, new Box(undefined));
show(0, "", false, new Box(0));
show(NaN, "a", true, new Box(NaN));
show(-0, "a", true, new Box(2));
show(3, "a", true, new Box(3));
//= undefined
//= 0
//= NaN
//= -0
//= a

//# rule repair, var becomes let where nothing can tell
let seen = new Map<number, number>(); function f(n: number) { seen.set(n, n); return seen.size; } console.log(f(1), f(2));
//= 1 2

//# rule repair, var becomes let where nothing can tell
let [a, b] = [1, 2]; const o = { a }; console.log(o.a, b);
//= 1 2

//# runtime library project, a caller catches both the runtime throw and the intermediate projects throw
import { BadToken, parse } from "Parser/parse.ts";
for (const count of [-1, 0]) {
    try { parse(count); }
    catch (e) {
        if (e instanceof RangeError) console.log(e instanceof Error, e.message);
        if (e instanceof SyntaxError) console.log(e instanceof Error, e instanceof BadToken, e.message);
    }
}
//@ Parser/parse.ts
export class BadToken extends SyntaxError {}
export function parse(count: number): string {
    if (count === 0) throw new BadToken("empty");
    return "x".repeat(count);
}
//= true Invalid repeat count
//= true true empty

//# runtime library project, checked members import their checks without emitting local throws
function use(s: string, n: number): void {
    s.repeat(n); s.padStart(n); s.padEnd(n); s.replace(s, s); s.replaceAll(s, s);
    String.fromCodePoint(n);
    n.toFixed(n); n.toExponential(n); n.toPrecision(n); n.toString(n);
    parseInt(s, n);
}
use("ab", 2);
