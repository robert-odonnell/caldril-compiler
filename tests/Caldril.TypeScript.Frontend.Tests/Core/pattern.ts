//# level 4 Taking a number method by destructuring would lose its receiver
const { toFixed } = 5;
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.

//# level 4 Calling the number method on its receiver preserves the value
console.log((5).toFixed(1));
//= 5.0

//# tuple-write-position: A write to an optional or rest tuple position needs a statically known position type
function f(t: [string, ...number[]], i: number) { t[i] = 1; }
//! tuple-write-position

//# level 3 alone contextual result, fresh results use the declared member and preserve existing references
interface Row { readonly tag: "row"; readonly next: string | undefined; readonly values: readonly number[] }
interface End { readonly tag: "end"; readonly count: number }
type Step = Row | End;
const values = [2];
async function result(flag: boolean): Promise<Step> {
  return flag ? { tag: "row", next: undefined, values } : { tag: "end", count: 7 };
}
function make<T>(value: T): () => { readonly value: T } | End {
  const end: End = { tag: "end", count: 5 };
  return () => values.length > 0 ? { value } : end;
}
function maybe(flag: boolean): Row | undefined {
  return flag ? { tag: "row", next: undefined, values } : undefined;
}
async function absent(flag: boolean): Promise<Row | undefined> {
  return flag ? { tag: "row", next: undefined, values } : undefined;
}
const text: (n: number) => number | string = () => 7;
const choose: ((b: boolean) => Step) | undefined =
  b => b ? { tag: "row", next: undefined, values } : { tag: "end", count: 7 };
const page: Row = await Promise.resolve<Row>({ tag: "row", next: undefined, values });
const row = await result(true);
const end = await result(false);
values.push(4);
if (row.tag === "row" && end.tag === "end") console.log(`${row.next} ${row.values[1]} ${end.count}`);
console.log(page.values === values, maybe(false) === undefined, (await absent(false)) === undefined, text(0), choose(true).tag);
const step = make(8)();
if ("value" in step) console.log(step.value);
//= undefined 4 7
//= true true true 7 row
//= 8

//# contextual result, reduce builds the initial pair at the element tuple type
const pairs: readonly [string, number][] = [["elm", 3], ["ash", 5]];
const largest = pairs.reduce((best, next) => next[1] > best[1] ? next : best, ["none", 0]);
console.log(`${largest[0]} ${largest[1]}`);
//= ash 5

//# level 4 Reads from generic arrays need bounds even when the caller supplies an empty literal
// spec: CMP-HIL-005(2,6), CMP-HIL-006(1)
interface P { x: number }
function points<T extends P[]>(a: T): number { a.push({ x: 4 }); return a[0].x; }
function mixed<T extends (number | string)[]>(a: T): number { a.push(1); a.push("s"); return a.length; }
function rows<T extends number[][]>(a: T): number { a.push([1]); a[0].push(2); return a[0].length; }
console.log(points([]), mixed([]), rows([]), rows([[]]));
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.

//# level 3 empty array argument, an empty literal holds the constraints elements
// spec: CMP-HIL-005(2,6), CMP-HIL-006(1)
interface P { x: number }
function points<T extends P[]>(a: T): number { a.push({ x: 4 }); return a[0].x; }
function mixed<T extends (number | string)[]>(a: T): number { a.push(1); a.push("s"); return a.length; }
function rows<T extends number[][]>(a: T): number { a.push([1]); a[0].push(2); return a[0].length; }
console.log(points([]), mixed([]), rows([]), rows([[]]));
//= 4 2 2 1

//# level 3 empty array argument, an empty literal holds the constraints elements
const stored = <T extends number[]>(a: T): number => { a.push(1); return a.length; };
class M { put<T extends number[]>(a: T): number { a.push(1); return a.length; } static put<T extends number[]>(a: T): number { a.push(2); return a[0]; } }
function outer<T extends number[]>(a: T): number { return stored2(a); }
function stored2<T extends number[]>(a: T): number { a.push(1); return a.length; }
console.log(stored([]), new M().put([]), M.put([]), outer([]));
//= 1 1 2 1

//# empty array argument, the length is read through the constraint
function add<T extends number[]>(a: T): number { a.push(1); return a.length; }
console.log(add([4, 5]));
//= 3

//# empty tuple, the empty tuple is an array of length zero
function none(): [] { return []; }
function count(...args: []): number { return args.length; }
type NoArguments = Parameters<() => void>;
const empty: NoArguments = none();
const joined = [...empty, 1, ...none()];
let visits = 0;
for (const item of empty) visits++;
console.log(`${empty.length} ${count()} ${joined.length} ${joined[0]} ${visits}`);
//= 0 0 1 1 0

//# level 3 object spread regression, a generic spread keeps an undefined its type argument has
function merge<T>(d: { v: T }, o: { v?: T }): { v: T } { return { ...d, ...o }; }
const d: { v: string | undefined } = { v: "a" };
const o: { v?: string | undefined } = { v: undefined };
console.log(merge<string | undefined>(d, {}).v, merge<string | undefined>(d, o).v);
//= a undefined

//# level 3 object spread regression, a later operand cannot change what an earlier one gave
interface Options { x?: number; }
const shared: Options = {};
function first(): Options { console.log("first"); return shared; }
function second(): Options { console.log("second"); shared.x = undefined; return {}; }
const before: Options = { ...{ x: 1 }, ...first(), ...second() };
console.log(before.x);
const after: Options = { ...{ x: 1 }, ...first(), ...second() };
console.log(after.x);
//= first
//= second
//= 1
//= first
//= second
//= undefined

//# level 3 object spread regression, a literal operand has what it writes
interface O { x?: number; y?: number; s?: string; }
const o: O = { x: 1, y: 2 };
function maybe(b: boolean): number | undefined { return b ? 5 : undefined; }
function show(r: O): void { console.log("x" in r, r.x, "y" in r, r.y, "s" in r, r.s); }
function pick(c: boolean, b: boolean): void {
  show({ ...o, ...(c ? { x: 3 } : {}) });
  show({ ...o, ...(c ? { x: maybe(b) } : {}) });
  show({ ...{}, ...(c ? { x: maybe(b) } : { x: 9 }) });
}
show({ ...o, ...{ x: undefined } });
show({ ...o, ...{ x: maybe(true), s: "b" } });
show({ ...{ x: 7 }, ...o });
pick(true, false);
pick(false, false);
//= true undefined true 2 false undefined
//= true 5 true 2 true b
//= true 1 true 2 false undefined
//= true 3 true 2 false undefined
//= true undefined true 2 false undefined
//= true undefined false undefined false undefined
//= true 1 true 2 false undefined
//= true 1 true 2 false undefined
//= true 9 false undefined false undefined

//# level 3 object spread regression, a null that the result can hold overrides
interface Settings { name: string | null; }
const d: Settings = { name: "a" };
const o: Partial<Settings> = { name: null };
const m: Settings = { ...d, ...o };
console.log(m.name === null);
//= true

//# level 3 object spread regression, a replaced member does not trap
interface Settings { depth: number; name: string }
function repaired(d: Settings, o: Partial<Settings>): Settings { return { ...d, ...o, depth: o.depth ?? d.depth }; }
const d: Settings = { depth: 1, name: "d" };
console.log(repaired(d, { depth: undefined }).depth, repaired(d, { depth: 4 }).depth);
const later: Settings = { ...d, ...{ depth: undefined } as Partial<Settings>, ...d };
console.log(later.depth);
//= 1 4
//= 1

//# level 3 object spread regression, a replaced member is not converted
interface Opts { x: number; }
interface Text { x: string; z: number; }
interface Some { x?: number; }
const text: Text = { x: "a", z: 1 };
const opts: Opts = { x: 4 };
const some: Some = { x: 6 };
const none: Some = {};
const c = { ...text, ...opts };
const d = { ...text, x: 7 };
const e = { x: undefined, ...some };
const f = { x: undefined, ...none };
console.log(c.x + c.z, d.x + d.z, e.x, f.x, "x" in f);
//= 5 8 6 undefined true

//# level 3 object spread regression, a spread converts a member
class S { x: number | undefined = undefined; }
interface R { x?: number | string; y: number; }
function build(s: S): R { return {  ...s, y: 2 }; }
const r = build(new S());
console.log(r.x, "x" in r);
//= undefined true

//# level 3 object spread regression, a spread converts a member
interface S { x?: string }
interface R { x: number | string; y: number; }
function build(s: S): R { return { x: 5, ...s, y: 2 }; }
const r = build({});
console.log(r.x, "x" in r);
//= 5 true

//# level 3 object spread regression, a spread converts a nested object that may be missing
interface Wide { a: number; b: number; }
interface Narrow { a: number; }
interface S { p: Wide | undefined; q?: Wide; }
interface R { p?: Narrow; q?: Narrow | undefined; }
class Animal { name = "animal"; }
class Dog extends Animal { bark = "woof"; }
interface D { pet: Dog | undefined; }
interface P { pet: Animal | number | undefined; }
function build(s: S): R { return { ...s }; }
function own(d: D): P { return { ...d }; }
const one = build({ p: { a: 1, b: 2 } });
const two = build({ p: undefined, q: { a: 3, b: 4 } });
console.log(one.p?.a, "q" in one, two.p === undefined, "p" in two, two.q?.a);
const pet = own({ pet: new Dog() }).pet;
console.log(pet instanceof Animal ? pet.name : "none", own({ pet: undefined }).pet === undefined);
//= 1 false true true 3
//= animal true

//# level 3 object spread regression, a tagged spread keeps presence
interface Circle { kind: "circle"; r: number; label?: string }
interface Square { kind: "square"; side: number; label?: string }
type Shape = Circle | Square;
function copy(s: Shape): Shape { return { ...s }; }
function label(s: Shape): string {
  const c = copy(s);
  if (c.kind === "circle") { const named: { label?: string } = { ...{ label: "none" }, ...c }; return `${named.label}`; }
  const named: { label?: string } = { ...{ label: "none" }, ...c };
  return `${named.label}`;
}
console.log(label({ kind: "circle", r: 1 }), label({ kind: "circle", r: 1, label: undefined }));
console.log(label({ kind: "square", side: 1, label: "s" }), label({ kind: "square", side: 1, label: undefined }));
//= none undefined
//= s undefined

//# level 4 Refuse adding a field through an alias and copying fields outside its declared type
// spec: CMP-HIL-006(1,12)
interface Small { a: number }
interface Large { a: number; x?: number; readonly y?: string }
const small: Small = { a: 1 };
const seen: Large = small;
function show(o: Large): void { const r: Large = { ...{ a: 0, x: 9, y: "y" }, ...o }; console.log(r.a, r.x, r.y); }
show(seen);
seen.x = undefined;
show(seen);
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is 'Small' and the destination is 'Large' at 'x'. Write through the original type or make a separate copy.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 3 Copy an absent slot before and after writing undefined through the alias
// spec: CMP-HIL-006(1,12)
interface Small { a: number; x?: number; readonly y?: string }
interface Large { a: number; x?: number; readonly y?: string }
const small: Small = { a: 1 };
const seen: Large = small;
function show(o: Large): void { const r: Large = { ...{ a: 0, x: 9, y: "y" }, ...o }; console.log(r.a, r.x, r.y); }
show(seen);
seen.x = undefined;
show(seen);
//= 1 9 y
//= 1 undefined y

//# level 3 object spread regression, an undefined for a primitive type parameter traps
function merge<T extends number>(d: { v: T }, o: { v?: T }): { v: T } { return { ...d, ...o }; }
merge<number>({ v: 1 }, { v: undefined });
//^ trap TypeMismatch: main.ts:1:80: expected Number

//# level 3 object spread regression, an undefined member traps where its type excludes it
interface Inner { n: number }
interface Settings { depth: string; other: number }
function merge(d: Settings, o: Partial<Settings>): Settings { return { ...d, ...o }; }
const defaults: Settings = { depth: "a", other: 1 };
console.log(merge(defaults, { other: 2 }).other);
console.log(merge(defaults, { depth: undefined }).other);
//^ trap TypeMismatch: main.ts:3:70: expected String

//# level 3 object spread regression, an undefined member traps where its type excludes it
interface Inner { n: number }
interface Settings { depth: number[]; other: number }
function merge(d: Settings, o: Partial<Settings>): Settings { return { ...d, ...o }; }
const defaults: Settings = { depth: [1], other: 1 };
console.log(merge(defaults, { other: 2 }).other);
console.log(merge(defaults, { depth: undefined }).other);
//^ trap TypeMismatch: main.ts:3:70: expected Array

//# level 3 object spread regression, an undefined traps after a conversion
interface S { x?: number }
interface R { x: number | string }
function build(s: S): R { return { x: "a", ...s }; }
console.log(build({}).x, build({ x: 1 }).x);
console.log(build({ x: undefined }).x);
//^ trap TypeMismatch: main.ts:3:34: expected Object

//# level 3 object spread regression, an unset class field overrides
class Patch { x?: number; y?: number = 2; }
interface Options { x?: number; y?: number; }
const base: Options = { x: 1, y: 1 };
const r: Options = { ...base, ...new Patch() };
console.log(r.x, r.y);
//= undefined 2

//# level 3 object spread regression, conditional spreads contribute one optional field
interface Extra { count?: number; }
function props(c: boolean): Extra {
  const present: Extra = { count: 2 };
  const absent: Extra = {};
  return { ...(c ? present : absent) };
}
console.log(props(true).count, props(false).count);
//= 2 undefined

//# level 3 object spread regression, every way of writing undefined makes the member present
interface Options { x?: number; y?: number; }
const base: Options = { x: 1, y: 1 };
function show(o: Options): void { const r: Options = { ...base, ...o }; console.log(r.x, r.y); }
function shorthand(x?: number): Options { return { x }; }
function maybe(give: boolean): number | undefined { return give ? 7 : undefined; }
show(shorthand());
show(shorthand(4));
show({ x: maybe(false), y: maybe(true) });
const assigned: Options = {};
assigned.x = undefined;
show(assigned);
assigned.x = 8;
show(assigned);
const removed: Options = { x: 3, y: 3 };
removed.y = undefined;
show(removed);
const keyed: Options = {};
const key: "x" | "y" = maybe(true) === 7 ? "y" : "x";
keyed[key] = undefined;
show(keyed);
const coalesced: Options = {};
coalesced.x ??= undefined;
show(coalesced);
const target: Options = {};
({ x: target.y } = shorthand());
show(target);
//= undefined 1
//= 4 1
//= undefined 7
//= undefined 1
//= 8 1
//= 3 undefined
//= 1 undefined
//= undefined 1
//= 1 undefined

//# object spread regression, inherited fields have distinct slots and base initializers run first
function initial(label: string, value: number): number { console.log(label); return value; }
class Base { x: number = initial("base", 7); }
class Derived extends Base { y: number = initial("derived", 9); }
function main(): number {
  const source = new Derived();
  return (source.x + source.y) as number;
}
const result = main();
if (result !== 16) throw new Error(`unexpected result ${result}`);
//= base
//= derived

//# level 3 object spread regression, presence crosses projects
import { type Options, none, empty, clear, over } from "Lib/options.ts";
function here(o: Options): string {
  const r: Options = { ...{ x: 2, label: "b" }, ...o };
  return `${r.x} ${r.label}`;
}
console.log(here(none()), here(empty()));
console.log(over({ x: undefined }), over({}));
const mine: Options = {};
clear(mine);
const theirs = empty();
theirs.x = undefined;
console.log(here(mine), over(mine), here(theirs), over(theirs));
//@ Lib/options.ts
export interface Options { x?: number; label?: string }
export function none(): Options { return { x: undefined }; }
export function empty(): Options { return {}; }
export function clear(o: Options): void { o.label = undefined; }
export function over(o: Options): string {
  const r: Options = { ...{ x: 1, label: "a" }, ...o };
  return `${r.x} ${r.label}`;
}
//= undefined b 2 b
//= undefined a 1 a
//= 2 undefined 1 undefined undefined b undefined a

//# level 3 object spread regression, presence passes through a chain and after a written member
interface Options { x?: number; label?: string }
const defaults: Options = { x: 1, label: "a" };
function show(o: Options): void { console.log(o.x, o.label); }
const none: Options = { x: undefined };
show({ ...defaults, ...{ ...{}, ...none } });
show({ ...defaults, ...none, ...defaults });
show({ ...defaults, ...none, x: 5 });
const passed: Options = { ...none, ...({} as Options) };
show({ ...defaults, ...passed });
show({ x: 3, label: "b", ...none });
//= undefined a
//= 1 a
//= 5 a
//= undefined a
//= undefined b

//# level 3 object spread regression, spread copies fields once in source order and later values win
interface Point { x: number; y: number; }
function source(label: string, x: number): Point {
  console.log(label);
  return { x, y: 4 };
}
function tick(): number { console.log("override"); return 9; }
function main(): number {
  const original: Point = source("original", 1);
  const copy: Point = { ...original, ...source("spread", 2), y: tick() };
  if (copy.x !== 2 || copy.y !== 9 || original.x !== 1 || original.y !== 4) return 1;
  const inferred = { ...original };
  if (inferred.x !== 1) return 2;
  return 0;
}
const result = main();
if (result !== 0) throw new Error(`unexpected result ${result}`);
//= original
//= spread
//= override

//# level 3 object spread sweep, a literal before an exclamation mark is built for its place
interface T { a?: number; b: number }
const l1: boolean = [1].length === 1;
const d: Record<string, number> = { a: 1 }!, x: number | undefined = l1 ? 4 : undefined; console.log(d.a, x! + 1);
//= 1 5

//# object spread sweep, a literal before an exclamation mark is built for its place
interface T { a?: number; b: number }
const l1: boolean = [1].length === 1;
const f = (t: T) => t.a ?? '-'; console.log(f({ b: 1 }!), f(({ b: 1, a: 4 } satisfies T)!));
//= - 4

//# level 3 object spread sweep, a literal under satisfies is made where it goes
interface T { a?: number; b: number }
interface N { n: number | null }
type U = { k: "a"; n: number } | { k: "b"; s: string };
const yes: boolean = [1].length === 1;
async function f(): Promise<T> { return { a: 1, b: 2 } satisfies T; } async function g(): Promise<T> { return { a: 3, b: 4 }; } await f().then(async o => { console.log(o.a, (await g()).a); });
//= 1 3

//# object spread sweep, a literal under satisfies is made where it goes
interface T { a?: number; b: number }
interface N { n: number | null }
type U = { k: "a"; n: number } | { k: "b"; s: string };
const yes: boolean = [1].length === 1;
const m = new Map<string, T>(); const o: T = m.get("k") ?? ({ a: 2, b: 1 } satisfies T); console.log(o.a, o.b);
//= 2 1

//# object spread sweep, a member of a union type is copied from an alternative
const yes: boolean = [1].length === 1;
const m: number[] | number = yes ? [1, 2] : 3;
const o: { m?: number[] | number } = { ...(yes ? { m } : {}) }, p: { m?: number[] | number } = { ...(yes ? {} : { m }) }, q = { ...(yes ? { m } : {}) };
console.log(typeof o.m, typeof p.m, typeof q.m);
//= object undefined object

//# level 3 object spread sweep, a member of a union type is copied from an alternative
const yes: boolean = [1].length === 1;
const m: { n: number } | { s: string } = yes ? { n: 1 } : { s: "x" };
const o: { m?: { n: number } | { s: string } } = { ...(yes ? { m } : {}) }, p: { m?: { n: number } | { s: string } } = { ...(yes ? {} : { m }) }, q = { ...(yes ? { m } : {}) };
console.log(typeof o.m, typeof p.m, typeof q.m);
//= object undefined object

//# object spread sweep, a nested conditional ends in each empty arm
function f(x: boolean, y: boolean) { const o: { a?: number; b: number } = { b: 1, ...(x ? { a: 2 } : y ? { a: 3 } : {}) }; return `${o.a ?? "-"} ${o.b}`; }
console.log([f(true, false), f(false, true), f(false, false)].join());
//= 2 1,3 1,- 1

//# object spread sweep, a nested conditional ends in each empty arm
function f(x: boolean, y: boolean) { const o: { a?: number; b: number } = { b: 1, ...(x ? { a: 2 } : y ? { a: undefined } : null) }; return `${o.a ?? "-"} ${o.b}`; }
console.log([f(true, false), f(false, true), f(false, false)].join());
//= 2 1,- 1,- 1

//# level 3 Spread copies an optional field from another project.
import { plain, without, literal, optional, instance } from "Lib/lib.ts";
const o: { readonly a?: number; readonly b: number } = { b: 1, ...optional() };
console.log(o.a, o.b);
//@ Lib/lib.ts
export interface A { readonly a?: number }
interface Full { readonly a?: number; readonly b?: number }
class C { a = 1; b = 6; }
export function plain(): A { return { a: 2 }; }
export function without(): A { const y: Full = { a: 2 }; return y; }
export function literal(): A { const y = { a: 2, b: 5 }; return y; }
export function optional(): A { const y: Full = { a: 2, b: 5 }; return y; }
export function instance(): A { return new C(); }
//= 2 5

//# level 3 Spread copies the linked instance fields.
import { plain, without, literal, optional, instance } from "Lib/lib.ts";
const o: { readonly a?: number; readonly b: number } = { b: 1, ...instance() };
console.log(o.a, o.b);
//@ Lib/lib.ts
export interface A { readonly a?: number }
interface Full { readonly a?: number; readonly b?: number }
class C { a = 1; b = 6; }
export function plain(): A { return { a: 2 }; }
export function without(): A { const y: Full = { a: 2 }; return y; }
export function literal(): A { const y = { a: 2, b: 5 }; return y; }
export function optional(): A { const y: Full = { a: 2, b: 5 }; return y; }
export function instance(): A { return new C(); }
//= 1 6

//# level 3 object spread sweep, a widened operand copies what its object has
interface A { readonly a?: number }
interface T { readonly a?: number; b: number }
const yes: boolean = [1].length === 1;
function f(w: A): T { return { b: 1, ...w }; }
class P { a = 1; }
class Q extends P { b = 8; }
class G<X> { a = 1; constructor(public b: X) {} }
class Getter { a = 1; get b() { return 9; } }
class Method { a = 1; b() { return 9; } }
const z = { a: 3, b: 6 }; const m = new Map<string, A>([["k", z]]); const o: T = { b: 1, ...m.get("k") }, p: T = { b: 1, ...m.get("no") }; console.log(o.b, p.b);
//= 6 1

//# level 3 object spread sweep, a widened operand copies what its object has
interface A { readonly a?: number }
interface T { readonly a?: number; b: number }
const yes: boolean = [1].length === 1;
function f(w: A): T { return { b: 1, ...w }; }
class P { a = 1; }
class Q extends P { b = 8; }
class G<X> { a = 1; constructor(public b: X) {} }
class Getter { a = 1; get b() { return 9; } }
class Method { a = 1; b() { return 9; } }
const y: A | undefined = yes ? undefined : { a: 1 }; const z = { a: 3, b: 6 }; const o: T = { b: 1, ...(y ?? z) }; console.log(o.a, o.b);
//= 3 6

//# level 3 A spread copies a method on a literal over the default.
interface A { readonly a?: number }
interface T { readonly a?: number; b: number }
const yes: boolean = [1].length === 1;
function f(w: A): T { return { b: 1, ...w }; }
class P { a = 1; }
class Q extends P { b = 8; }
class G<X> { a = 1; constructor(public b: X) {} }
class Getter { a = 1; get b() { return 9; } }
class Method { a = 1; b() { return 9; } }
console.log(f({}).b); function g(w: A): { readonly a?: number; b(): number } { return { b() { return 1; }, ...w }; } const y = { a: 2, b() { return 5; } }; console.log(g({ a: 1 }).b(), g(y).b());
//= 1
//= 1 5

//# level 3 alone object spread sweep, a widened operand that does not fit traps
interface A { readonly a?: number }
interface T { readonly a?: number; b: number }
const yes: boolean = [1].length === 1;
function f(w: A): T { return { b: 1, ...w }; }
class P { a = 1; }
class Q extends P { b = 8; }
class G<X> { a = 1; constructor(public b: X) {} }
class Getter { a = 1; get b() { return 9; } }
class Method { a = 1; b() { return 9; } }
console.log(f({}).b); f(new G("x"));
//^ trap TypeMismatch: main.ts:4:30: expected Number

//# level 3 object spread sweep, an absent operand is told from a member that holds nothing
interface N { b: { n: number } | null }
const yes: boolean = [1].length === 1;
const held: N = { b: null }, first: { n: number } | null = { n: 1 };
const map = new Map<string, N>([["k", held]]), list: N[] = [held];
const holder: { inner?: { value: N } } = { inner: { value: held } }, empty: { inner?: { value: N } } = {};
function found(is: boolean): N | undefined { return is ? held : undefined; }
const known = found(yes), unknown = found(!yes);
const o: N = { b: first, ...(yes ? held : {}) }, p: N = { b: first, ...(yes ? {} : held) };
console.log(o.b === null ? "-" : "object", p.b === first);
//= - true

//# level 3 object spread sweep, an absent operand is told from a member that holds nothing
interface N { b: boolean | null }
const yes: boolean = [1].length === 1;
const held: N = { b: false }, first: boolean | null = true;
const map = new Map<string, N>([["k", held]]), list: N[] = [held];
const holder: { inner?: { value: N } } = { inner: { value: held } }, empty: { inner?: { value: N } } = {};
function found(is: boolean): N | undefined { return is ? held : undefined; }
const known = found(yes), unknown = found(!yes);
const o: N = { b: first, ...list.find(each => each === held) }, p: N = { b: first, ...list.find(each => each !== held) };
console.log(o.b ?? "-", p.b === first);
//= false true

//# object spread sweep, an operand is evaluated once and in order
const log: string[] = [];
function say(name: string, value: number) { log.push(name); return value; }
function made(name: string, a: number) { log.push(name); return { a }; }
const y = { a: 6 };
const maybe: { a: number } | undefined = log.length === 0 ? y : undefined;
function found(a: number) { log.push("found"); return y.a === a ? y : undefined; }
function change() { log.push("change"); y.a = 8; return 1; }
const r: { a?: number; b: number; c?: number } = { b: 1, ...(say("t", 2) > 1 ? { c: say("x", 8) } : say("no", 2) > 1 ? made("no", 5) : {}) };
console.log(log.length === 0 ? "-" : log.join(), r.a ?? "-", r.b, r.c ?? "-");
//= t,x - 1 8

//# object spread sweep, an operand is evaluated once and in order
const log: string[] = [];
function say(name: string, value: number) { log.push(name); return value; }
function made(name: string, a: number) { log.push(name); return { a }; }
const y = { a: 6 };
const maybe: { a: number } | undefined = log.length === 0 ? y : undefined;
function found(a: number) { log.push("found"); return y.a === a ? y : undefined; }
function change() { log.push("change"); y.a = 8; return 1; }
const r: { a?: number; b: number; c?: number } = { b: 1, ...(maybe ?? made("no", 9)) };
console.log(log.length === 0 ? "-" : log.join(), r.a ?? "-", r.b, r.c ?? "-");
//= - 6 1 -

//# level 3 object spread sweep, null undefined and no member stay apart
interface A { a?: number }
interface T { a?: number; b?: number | null | undefined }
const yes: boolean = [1].length === 1;
const held: T = { a: 2 }, seen: A = held, map = new Map<string, T>([["k", held]]), wide = new Map<string, A>([["k", held]]);
const show = (o: T) => `${o.b === null ? "null" : o.b === undefined ? "undefined" : o.b},${"b" in o}`;
const all: T[] = [{ b: 1, ...held }, { b: 1, ...seen }, { b: 1, ...(yes ? held : undefined) }, { b: 1, ...(yes ? seen : null) }, { b: 1, ...map.get("k") }, { b: 1, ...wide.get("k") }];
console.log(all.map(show).join(" "));
const none: T[] = [{ ...map.get("no") }, { ...wide.get("no") }, { ...(yes ? {} : seen) }];
console.log(none.map(show).join(" "));
//= 1,true 1,true 1,true 1,true 1,true 1,true
//= undefined,false undefined,false undefined,false

//# level 3 object spread sweep, null undefined and no member stay apart
interface A { a?: number }
interface T { a?: number; b?: number | null | undefined }
const yes: boolean = [1].length === 1;
const held: T = { a: 2, b: undefined }, seen: A = held, map = new Map<string, T>([["k", held]]), wide = new Map<string, A>([["k", held]]);
const show = (o: T) => `${o.b === null ? "null" : o.b === undefined ? "undefined" : o.b},${"b" in o}`;
const all: T[] = [{ b: 1, ...held }, { b: 1, ...seen }, { b: 1, ...(yes ? held : undefined) }, { b: 1, ...(yes ? seen : null) }, { b: 1, ...map.get("k") }, { b: 1, ...wide.get("k") }];
console.log(all.map(show).join(" "));
const none: T[] = [{ ...map.get("no") }, { ...wide.get("no") }, { ...(yes ? {} : seen) }];
console.log(none.map(show).join(" "));
//= undefined,true undefined,true undefined,true undefined,true undefined,true undefined,true
//= undefined,false undefined,false undefined,false

//# optional presence, a generic parameter asks its constraint
function has<T extends { x?: number }>(v: T): boolean { return "x" in v; }
const present: { x?: number } = { x: undefined };
const missing: { x?: number } = {};
console.log(has(present), has(missing));
//= true false

//# level 3 optional presence, a member holds null or undefined or is missing
interface Options { x?: number | null; y?: string | null }
function set(o: Options, x: number | null | undefined): Options { o.x = x; return o; }
function show(o: Options): void {
  const r: Options = { ...{ x: 9, y: "d" }, ...o };
  const { y, ...rest } = o;
  console.log("x" in o, o.x, r.x, r.y, "x" in rest, rest.x);
}
show({}); show({ x: null }); show({ x: undefined }); show(set({}, null)); show(set({}, undefined)); show(set({ x: 1 }, null));
show({ ...{ x: null }, ...{} as Options }); show({ ...null as Options | null }); show({ ...undefined as Options | undefined, x: null });
class Held { x?: number | null = null; y?: string | null; }
show(new Held());
class Failure extends Error {}
function caused(c: { cause?: unknown }): boolean { return "cause" in c; }
console.log(caused(new Failure("e", { cause: null })), caused(new Failure("e")));
//= false undefined 9 d false undefined
//= true null null d true null
//= true undefined undefined d true undefined
//= true null null d true null
//= true undefined undefined d true undefined
//= true null null d true null
//= true null null d true null
//= false undefined 9 d false undefined
//= true null null d true null
//= true null null undefined true null
//= true false

//# level 3 optional presence, a tagged rest keeps presence
interface A { kind: "a"; n: number; x?: number }
interface B { kind: "b"; n: number; y?: string }
function strip(s: A | B): void {
  const { n, ...rest } = s;
  console.log(n, rest.kind === "a" ? "x" in rest : "y" in rest);
}
strip({ kind: "a", n: 1 });
strip({ kind: "a", n: 2, x: undefined });
strip({ kind: "b", n: 3, y: undefined });
strip({ kind: "b", n: 4 });
//= 1 false
//= 2 true
//= 3 true
//= 4 false

//# level 3 An explicitly undefined member overwrites a spread default.
interface Options { x?: string | null }
function over(o: Options): { x: string | null } { return { ...{ x: "d" as string | null }, ...o }; }
console.log(over({}).x, over({ x: null }).x, over({ x: "s" }).x);
console.log(over({ x: undefined }).x === undefined);
//= d null s
//= true

//# optional presence, in evaluates its object once
interface Options { x?: number; y?: number }
function make(): Options { console.log("made"); return { x: undefined }; }
console.log("x" in make());
function has(o: Options, key: "x" | "y"): boolean { return key in o; }
console.log(has({ x: undefined }, "x"), has({ x: undefined }, "y"));
//= made
//= true
//= true false

//# optional presence, in narrows a union by presence
interface A { a: number; note?: string }
interface B { b: number; mark?: string }
function which(s: A | B): string { return "note" in s ? "note" : "mark" in s ? "mark" : "none"; }
console.log(which({ a: 1 }), which({ a: 1, note: undefined }), which({ b: 1, mark: undefined }), which({ b: 1 }));
//= none note mark none

//# optional presence, one recorded member among many is found
interface Wide { m0?: number; m1?: number; m2?: number; m3?: number; m4?: number; m5?: number; m6?: number; m7?: number; m8?: number; m9?: number; m10?: number; m11?: number; m12?: number; m13?: number; m14?: number; m15?: number; m16?: number; m17?: number; m18?: number; m19?: number; m20?: number; m21?: number; m22?: number; m23?: number; m24?: number; m25?: number; m26?: number; m27?: number; m28?: number; m29?: number; m30?: number; m31?: number; m32?: number; m33?: number; m34?: number; m35?: number; m36?: number; m37?: number; m38?: number; m39?: number; m40?: number; m41?: number; m42?: number; m43?: number; m44?: number; m45?: number; m46?: number; m47?: number; m48?: number; m49?: number; m50?: number; m51?: number; m52?: number; m53?: number; m54?: number; m55?: number; m56?: number; m57?: number; m58?: number; m59?: number; m60?: number; m61?: number; m62?: number; m63?: number; m64?: number; m65?: number; m66?: number; m67?: number; m68?: number; m69?: number; }
const late: Wide = { m40: undefined };
const last: Wide = {};
last.m69 = undefined;
console.log("m40" in late, "m8" in late, "m69" in late, "m69" in last, "m5" in last);
//= true false false true false

//# level 3 optional presence, rest keeps presence
interface Options { a: number; x?: number; y?: string; at?: { n: number } }
const defaults: { x?: number; y?: string; at?: { n: number } } = { x: 9, y: "y", at: { n: 9 } };
function rest(o: Options): void {
  const { a, ...others } = o;
  const r: { x?: number; y?: string; at?: { n: number } } = { ...defaults, ...others };
  console.log(a, "x" in others, "y" in others, "at" in others, r.x, r.y, r.at?.n);
}
rest({ a: 1 });
rest({ a: 2, x: undefined, at: undefined });
rest({ a: 3, x: 3, y: "z", at: { n: 3 } });
let assigned: { x?: number; y?: string; at?: { n: number } } = {};
let first = 0;
({ a: first, ...assigned } = { a: 4, y: undefined } as Options);
console.log(first, "x" in assigned, "y" in assigned);
//= 1 false false false 9 y 9
//= 2 true false true undefined y undefined
//= 3 true true true 3 z 3
//= 4 false true

//# tuple regression, fixed tuples preserve heterogeneous types through calls and destructuring
function pair(value: number, label: string): [number, string] { return [value, label]; }
function main(): number {
    const values: [number, string][] = [pair(4, 'four'), [7, 'seven']];
    const [value, label] = values[0];
    const second: [number, string] = values[1];
    second[0] = 9;
    return (value + second[0] + label.length + second.length) as number;
}
const result = main();
if (result !== 19) throw new Error(`unexpected result ${result}`);

//# level 3 tuple regression, part style rows keep callbacks records arrays and wide fields
interface Quantity { readonly value: number; }
interface Document { readonly bodies: number; }
async function build(): Promise<Document> { return {bodies: 3}; }
const rows: readonly [string, string, readonly string[], () => Promise<Document>, Quantity, number][] = [
    ['part', 'Part name', ['body'], build, {value: 4}, 5]
];
async function main(): Promise<number> {
    const [id, , names, builder, width, bottom] = rows[0];
    const built = (await builder());
    return (id.length + names.length + built.bodies + width.value + bottom) as number;
}
const result = await main();
if (result !== 17) throw new Error(`unexpected result ${result}`);

//# A readonly payload can be read through a wider object type when both views use the same runtime slots.
interface Point { x: number; y: number }
interface HasX { x: number }
interface Box { readonly payload: Point }
interface WideBox { readonly payload: HasX }
const box: Box = { payload: { x: 1, y: 2 } };
const wide: WideBox = box;
console.log(wide.payload.x);
//= 1

//# For a payload entering a union, each source member must enter an unambiguous destination member with those same slots.
interface A { kind: "a"; x: number }
interface B { kind: "b"; y: number }
interface C { kind: "c"; z: number }
interface Box { readonly payload: A | B }
interface WideBox { readonly payload: A | B | C }
const box: Box = { payload: { kind: "b", y: 4 } } as Box;
const wide: WideBox = box;
if (wide.payload.kind === "b") console.log(wide.payload.y);
//= 4

//# level 4 A readonly union view preserves both properties of the object
interface Source { x: number; y: number }
interface A { x: number }
interface B { y: number }
interface Box { readonly payload: Source }
interface WideBox { readonly payload: A | B }
const box: Box = { payload: { x: 1, y: 2 } };
const wide: WideBox = box;
console.log("x" in wide.payload);
//= true

//# level 3 an empty array literal without an expected type, in an array and in an object
const rows = [[]]; rows.push([]); console.log(rows.length, rows[1].length);
const deep = [[[]]]; console.log(deep[0][0].length);
const box = { items: [] }; console.log(box.items.length);
for (const row of [[], []]) console.log(row.length);
//= 2 0
//= 0
//= 0
//= 0
//= 0

//# level 4 A nested empty array can take its element type from the destination
const rows = [[]]; const wanted: number[][] = rows; console.log(wanted.length);
//= 1

//# an empty array variable in which nothing is stored
const e = []; console.log(e.length);
let again = []; again = []; console.log(again.length);
const count = () => e.length; console.log(count());
//= 0
//= 0
//= 0

//# a method called on an empty array where it is written
const none = [].slice();
const joined = [].concat([]);
console.log(none.length, joined.length, [].length, ([]).slice().length, [].flat().length, [].toSorted().length, [].map((x) => 1).length);
//= 0 0 0 0 0 0 0

//# level 3 the array that such a method makes has the type of its place
const a: number[] = [].slice(); a.push(1);
const b: string[] = [].filter((x) => x); b.push("b");
const c: { x: number }[] = [].toReversed(); c.push({ x: 3 });
const d: number[] = [].concat([]); const e: number[][] = [].flat(); e.push([4]);
const none: never[] = []; const f: string[] = none.toSorted(); f.push("f");
function g(): string[] { return [].slice(); }
console.log(a.join(), b.join(), c[0].x, d.length, e[0][0], f.join(), g().length);
//= 1 b 3 0 4 f 0

//# held array use, a read as a list that leaves out what a function stores is refused
const a = []; a.push(2); a.push(3); const f = () => { a[0] = 'bad'; }; f(); console.log(a.map(n => n + 1).join());
//! untyped-array-read

//# held array use, an array of one type goes anywhere
const a = []; a.push(2); a.push(3); const m = new Map<string, number[]>(); m.set('k', a); console.log(m.get('k') === a);
//= true

//# level 3 held array use, what a read takes has type scripts type
const a = []; a.push(2); a.push(3); a.sort((p, q) => q - p); a[0]++; a[1] += 5; a.push('x'); console.log(a.join());
//= 4,7,x

//# A binding initialized with `[]` … `push`
const items = [];
items.push(1);
items.push("a");
console.log(items.join(","));
//= 1,a

//# everything the program stores in it: … `unshift`
const items = [];
items.unshift(1);
items.unshift("a");
console.log(items.join(","));
//= a,1

//# level 3 Writing index zero appends to an empty array.
const items = [];
items[0] = 1;
console.log(items.length);
//= 1

//# an exported empty array variable
import { parts } from "./a.ts";
console.log(parts.length);
//@ a.ts
export const parts = [];
//= 0

//# level 4 The class omits an optional method that the interface would expose
// spec: CMP-HIL-006(1,12)
interface Command { name: string; merge?(next: Command): Command }
class Plain implements Command { name = "plain" }
interface Command2 { name: string; merge?(next: Command): Command }
const a: Command = new Plain();
const b: Command2 = { name: "literal" };
console.log(typeof a.merge);
console.log(typeof b.merge);
//! Assuming an undeclared optional member has the requested type is not in Caldril at level 4. The source type is 'Plain' and the destination is 'Command'. Declare the optional member in the source type.

//# level 4 The literal may omit the method while the class declares its optional field
// spec: CMP-HIL-006(1,12)
interface Command { name: string; merge?(next: Command): Command }
class Plain implements Command { name = "plain"; declare merge?: (next: Command) => Command }
interface Command2 { name: string; merge?(next: Command): Command }
const a: Command = new Plain();
const b: Command2 = { name: "literal" };
console.log(typeof a.merge);
console.log(typeof b.merge);
//= undefined
//= undefined

//# level 3 An optional method read yields an unbound function or undefined
// spec: CMP-HIL-014(1)
interface Command { name: string; merge?(next: Command): Command }
class Joined implements Command {
  constructor(public name: string) {}
  merge(next: Command): Command { return new Joined(this.name + "+" + next.name); }
}
const first: Command = new Joined("first");
const merge = first.merge;
if (merge) { try { merge(new Joined("second")); } catch (e) { console.log(e instanceof TypeError); } }
console.log(first.merge?.(new Joined("second")).name);
const none: Command = { name: "none" };
console.log(none.merge === undefined);
//= true
//= first+second
//= true

//# spreading a call that gives one of two literals
function run0(x: boolean) { interface T { a?: boolean; b: boolean; c?: boolean }   const show = (v: boolean | undefined) => v === undefined ? "-" : v + ""; const h: T[] = [{ b: true, ...(function () { if (x) return { c: true }; return { c: false }; })(), ...{ a: false } }]; const r = h[0]; console.log(show(r.a), show(r.b), show(r.c)); }
run0(true);
run0(false);
//= false true true
//= false true false

//# level 3 a spread of a union copies the members that the value has, into an object whose type names them all
function f(x: { a: number } | { a: number; b: string }) { const r: { a: number; b?: string } = { ...x }; return "b" in r ? r.a + r.b! : r.a + "-"; }
console.log(f({ a: 1 }), f({ a: 2, b: "q" }));
class A { v = 1; } class P extends A { p = 2; }
function copy(x: A | P) { const r: { v: number; p?: number; z: number } = { ...x, z: 1 }; return `${r.v} ${"p" in r} ${r.z}`; }
console.log(copy(new A()), copy(new P()));
//= 1- 2q
//= 1 false 1 1 true 1

//# level 4 Returning a spread union requires known properties
type A = { a: number }; type B = { a: number; m: string };
const up = (y: A | B): A | B => ({ ...y, a: 5 }); const z = up({ a: 1, m: "x" }); console.log("m" in z ? z.m : "none");
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 3 A spread union keeps the properties of its selected arm
type A = { a: number }; type B = { a: number; m: string };
const up = (y: A | B): A | B => ({ ...y, a: 5 }); const z = up({ a: 1, m: "x" }); console.log("m" in z ? z.m : "none");
//= x

//# level 4 Each spread union needs known properties in its destination
type A = { a: number }; type B = { a: number; m: string };
function take(v: A | B) { return v; }
function f(y: A | B) { const r = { ...y }; return r; }
function g(y: A | B) { return take({ ...y, a: 5 }); }
function h(x: A, y: B, c: boolean): A | B { return { ...(c ? x : y), a: 5 }; }
f({ a: 1 }); g({ a: 1 }); h({ a: 1 }, { a: 1, m: "" }, true);
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 4 Array operations on a spread union need known properties
type Item = { id: number } | { id: number; note: string };
function f(i: Item, items: Item[]) { const l = [{ ...i }, { id: 12 }]; items.push({ ...i, id: 3 }); return [l, items.map(i => i.id === 1 ? { ...i, id: 10 } : i)]; }
f({ id: 1 }, []);
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 4 Spreading a class union requires known instance properties
class A { v = 1; } class P extends A { p = 2; }
function copy(x: A | P) { const r = { ...x, z: 1 }; return r.z; } copy(new P());
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 3 a spread of a union whose members have the same names, or a literal member that tells them apart
type N = { a: number; b: number } | { a: number; b: string };
const same = (y: N): N => ({ ...y, a: 5 }); const list = [same({ a: 1, b: "x" }), same({ a: 1, b: 2 })].map(e => ({ ...e }));
console.log(list[0]!.b, list[1]!.b);
type T = { k: "a"; n: number } | { k: "b"; n: number; m: string };
const told = (y: T): T => ({ ...y, n: 5 }); const z = told({ k: "b", n: 1, m: "x" }); console.log("m" in z ? z.m : "none", z.n);
const free = (y: T) => ({ ...y, n: 6 }); const w = free({ k: "b", n: 1, m: "x" }); console.log(w.k === "b" ? w.m : "none", w.n);
//= x 2
//= x 5
//= x 6

//# level 3 a spread of a union where one type takes it, in the order of the value's members
interface T { a?: number; b?: number; c?: boolean }
const first = { b: 1, a: 2 }, second = { a: 1, b: 2 }; const x: { a: number } = first, y: { a: number } = second;
function g(v: { a: number } | { b: number }): T { return { c: true, ...v }; }
function h(v: { a: number } | { b: number }): T { return { ...v, b: 9 }; }
console.log(Object.keys(g(x)).join(), Object.keys(g(y)).join(), Object.keys(g({ b: 1 })).join());
console.log(Object.keys(h(x)).join(), h(x).b, Object.keys(h({ a: 1 })).join());
function maybe(v: { a: number } | { b: number } | undefined): T { return { ...v }; }
console.log(maybe(undefined).a, maybe({ b: 3 }).b);
//= c,b,a c,a,b c,b
//= b,a 9 a,b
//= undefined 3

//# level 3 a spread of a union evaluates its operand once and in its place
let log = ""; function n(s: string) { log += s; return 1; }
function make(): { a: number } | { b: number } { log += "m"; return { a: 1 }; }
const r: { x: number; y: number; a?: number; b?: number } = { x: n("x"), ...make(), y: n("y") }; console.log(log, r.x + r.y);
//= xmy 2

//# level 3 A hidden own field is present after spread.
function f(x: { a: number } | { a: number; b: string }) { const r: { a: number; b?: string } = { ...x }; return "b" in r; }
const wide = { a: 1, b: 5 }; console.log(f(wide));
//= true

//# level 4 Spreading a wide union requires known properties
function f(v: { a: 1 } | { b: 1 } | { c: 1 } | { d: 1 } | { e: 1 }) { const r = { ...v }; return r; } f({ a: 1 });
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 4 A method and an own function property differ when spread
class A { x = 1; m() {} } class B { y = 1; } function f(v: A | B) { const r = { ...v }; } f(new B());
type Route = { path: string; run(): string } | { path: string; redirect: string };
function g(route: Route): string { const r = { ...route, method: "GET" }; return r.method; }
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 4 A union member can contribute an own function to a spread
type Route = { path: string; run: () => string } | { path: string; redirect: string };
function withMethod(route: Route): string {
  const full = { ...route, method: "GET" };
  return `${full.method} ${full.path} ${"redirect" in full ? full.redirect : full.run!()}`;
}
console.log(withMethod({ path: "/a", run: () => "ok" }), withMethod({ path: "/b", redirect: "/a" }));
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 4 A generic property does not establish the other keys of a spread
function f<T extends string>(t: T, x: { a: number } | { b: number }) { const r = { ...x, t }; return r.t; } console.log(f("k", { a: 1 }));
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 3 a copy has a member that its source's type does not name only when the object has it
class K { z = 1; }
function make(full: boolean): { m: number; l?: K } { return full ? { m: 1, l: new K() } : { m: 1 }; }
function copy(y: { m: number }) { const r: { m: number; l?: K } = { ...y }; return r; }
const some: { m: number } = make(false), full: { m: number } = make(true);
console.log(copy(some).l === undefined, copy(full).l!.z);
//= true 1

//# level 3 an untouched string … literal field uniquely identifies every member, the result is built as the source member
type Shape = { kind: "circle"; r: number; id: number } | { kind: "square"; side: number; id: number };
function renumber(shape: Shape): Shape { return { ...shape, id: 9 }; }
for (const shape of [renumber({ kind: "circle", r: 1, id: 0 }), renumber({ kind: "square", side: 2, id: 0 })]) {
  console.log(shape.kind === "circle" ? `circle ${shape.r} ${shape.id}` : `square ${shape.side} ${shape.id}`);
}
//= circle 1 9
//= square 2 9

//# level 3 an untouched … numeric … literal field uniquely identifies every member
type Shape = { kind: 1; a: string; id: number } | { kind: 2; b: string; id: number };
function renumber(shape: Shape): Shape { return { ...shape, id: 9 }; }
const shape = renumber({ kind: 2, b: "b", id: 0 });
if (shape.kind === 2) console.log(`${shape.b} ${shape.id}`);
//= b 9

//# level 3 A spread of a tagged union makes a value of another union, with a member for what each of its members becomes
type Circle = { kind: "circle"; r: number }; type Square = { kind: "square"; side: number };
type Placed = (Circle | Square) & { at: number };
const place = (shape: Circle | Square, at: number): Placed => ({ ...shape, at });
const placed = [place({ kind: "circle", r: 1 }, 5), place({ kind: "square", side: 2 }, 6)];
for (const shape of placed) console.log(shape.kind, shape.at, shape.kind === "circle" ? shape.r : shape.side);
console.log(placed);
//= circle 5 1
//= square 6 2
//= [{ kind: "circle", r: 1, at: 5 }, { kind: "square", side: 2, at: 6 }]

//# level 3 A spread of a tagged union without a declared type is copied member by member
type Shape = { kind: "circle"; r: number; id: number } | { kind: "square"; side: string; id: number };
const shapes: Shape[] = [{ kind: "circle", r: 1, id: 1 }, { kind: "square", side: "two", id: 2 }];
const copies = shapes.map((shape, index) => ({ ...shape, id: `n${index}`, extra: true }));
for (const copy of copies) console.log(copy.kind, copy.id, copy.extra, copy.kind === "circle" ? copy.r + 1 : copy.side.length);
const only = { ...shapes[1]! };
only.id = 9;
console.log(only, shapes[1]!.id);
//= circle n0 true 2
//= square n1 true 3
//= { kind: "square", side: "two", id: 9 } 2

//# level 4 Overwriting a common field does not prove the remaining keys
type Shape = { a: string; id: number } | { b: string; id: number };
function renumber(shape: Shape): Shape { return { ...shape, id: 9 }; }
const shape = renumber({ b: "b", id: 0 });
console.log(shape.id, "b" in shape ? shape.b : "none", "a" in shape);
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 3 A common field can be overwritten without changing the union arm
type Shape = { a: string; id: number } | { b: string; id: number };
function renumber(shape: Shape): Shape { return { ...shape, id: 9 }; }
const shape = renumber({ b: "b", id: 0 });
console.log(shape.id, "b" in shape ? shape.b : "none", "a" in shape);
//= 9 b false

//# cannot assign to 'x' because it is a constant
const x = 1; ({x} = {x: 2});
//! TS2588

//# accepted forms, an element may hold the result of a call that returns nothing
function nothing(): void {}
const [a] = [nothing()];
const { b } = { b: nothing() };
console.log(typeof a, typeof b);
//= undefined undefined

//# level 3 local pattern, object assignment
let x = 0;
let rest = { c: 0 };
const o = { a: 2, b: 3, c: 4 };
({ a: o.b, b: x, ...rest } = o);
console.log(x, rest.c);
//= 2 4

//# A fresh object literal returned at a declared or contextual result type is built with that type's member slots.
interface Result { value: number | string }
function declared(): Result { return { value: 1 }; }
const contextual: () => Result = () => ({ value: "b" });
for (const result of [declared(), contextual()]) console.log(`${typeof result.value} ${result.value}`);
//= number 1
//= string b

//# An async return uses the promised value type.
interface Result { value: number | string }
async function load(): Promise<Result> { return { value: 1 }; }
const result = await load();
result.value = "b";
console.log(result.value);
//= b

//# level 4 A method implementation must check an asserted object type
interface F { f(): number } const o = {} as F;
//! Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.

//# further optional parameters of an implementation are absent when it is called through the interface
interface Logger { log(text: string): string }
const method: Logger = { log(text: string, level = 5) { return `${text}:${level + 1}`; } };
const arrow: Logger = { log: (text: string, level?: number) => `${text}:${level === undefined}` };
const rest: Logger = { log(text: string, ...more: number[]) { return `${text}:${more.length}`; } };
function plain(text: string, level?: number): string { return `${text}:${level ?? "none"}`; }
const named: Logger = { log: plain };
console.log(method.log("a"), arrow.log("b"), rest.log("c"), named.log("d"), plain("e", 3));
//= a:6 b:true c:0 d:none e:3

//# further optional parameters: a generic, an optional and an async method, `this` and a pattern
interface Box<T> { get(): T }
function make<T>(v: T): Box<T> { return { get(other: T = v) { return other; } }; }
interface Maybe { get?(): number }
const maybe: Maybe = { get(n?: number) { return n ?? 7; } };
interface Loader { load(id: number): Promise<string> }
const loader: Loader = { async load(id: number, tries?: number) { return `${id}${tries === undefined}`; } };
interface P { x: number; at(): string }
const p: P = { x: 4, at({ d }: { d: number } = { d: 9 }) { return `${this.x}${d}`; } };
p.x = 5;
console.log(make(3).get(), make("a").get(), maybe.get?.(), await loader.load(1), p.at());
//= 3 a 7 1true 59

//# further optional parameters of a class's method and of an existing object's, seen through the interface
interface Logger { log(text: string): string }
class C<T> { log(text: string, level?: T, ...more: string[]) { return `${text}:${level === undefined}:${more.length}`; } }
class D extends C<number> { override log(text: string, level = 2, ...more: string[]) { return `${text}:${level}:${more.length}`; } }
const o = { log(text: string, level?: number) { return `${text}:${level ?? "none"}`; } };
const all: Logger[] = [new C<number>(), new D(), o];
console.log(all.map(one => one.log("k")).join(" "), o.log("k", 3));
//= k:true:0 k:2:0 k:none k:3

//# level 2 Refused for assigning a function that requires more arguments than callers supply — an interface's method with a rest parameter, implemented with other parameters
interface Joiner { join(...parts: string[]): string }
const two: Joiner = { join(first: string, second?: string) { return `${first}/${second}`; } };
const later: Joiner = { join(first: string, ...others: string[]) { return first + others.length; } };
console.log(two.join("a", "b", "c"), two.join("a"), later.join("a", "b", "c"));
//! Assigning a function that requires more arguments than callers supply is not in Caldril at level 2. The source type is '{ join(first: string, second?: string | undefined): string; }' and the destination is 'Joiner' at 'join'. Make the extra parameters optional or supply defaults.
//! Assigning a function that requires more arguments than callers supply is not in Caldril at level 2. The source type is '{ join(first: string, ...others: string[]): string; }' and the destination is 'Joiner' at 'join'. Make the extra parameters optional or supply defaults.

//# level 2 Refused for assigning a function that requires more arguments than callers supply — a required parameter without an argument in the call through the interface
interface Joiner { join(...parts: string[]): string }
const one: Joiner = { join(first: string) { return first; } };
console.log(one.join());
//! Assigning a function that requires more arguments than callers supply is not in Caldril at level 2. The source type is '{ join(first: string): string; }' and the destination is 'Joiner' at 'join'. Make the extra parameters optional or supply defaults.

//# level 2 Refused for assigning a function that requires more arguments than callers supply — an overloaded function and a function value with optional parameters implement an interface's methods
interface Hook { read(text: string): string; run: (...names: string[]) => void; stop(why: string): void }
const log: string[] = [];
function parse(text: string): string;
function parse(text: string, radix: number): string;
function parse(text: string, radix = 10): string { return text + radix; }
const later = (name: string, times?: number): void => { log.push(name + (times ?? 1)); };
const hook: Hook = {
    read: parse,
    async run(first: string, second?: string) { log.push(first); await Promise.resolve(); log.push(second ?? "-"); },
    stop: later,
};
hook.run("x", "y");
hook.stop("s");
console.log(hook.read("a"), log.join());
await Promise.resolve(); await Promise.resolve();
console.log(log.join());
//! Assigning a function that requires more arguments than callers supply is not in Caldril at level 2. The source type is '{ read: { (text: string): string; (text: string, radix: number): string; }; run(first: string, se...' and the destination is 'Hook' at 'run'. Make the extra parameters optional or supply defaults.

//# level 2 Refused for declaring getters or setters in object literals — further optional parameters beside a getter of the same literal
interface Logger { readonly level: number; log(text: string): string }
let reads = 0;
const logger: Logger = {
    get level() { reads++; return reads + 1; },
    log(text: string, times?: number) { return text.repeat(times ?? this.level); },
};
console.log(logger.log("a"), logger.log("b"), logger.level, reads);
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# an async method for a `void` property, called through a union
interface Runner { run: (name: string) => void }
interface A extends Runner { readonly kind: "a" }
interface B extends Runner { readonly kind: "b" }
const log: string[] = [];
const a: A = { kind: "a", async run(first: string, tries = 1) { log.push(`a${first}${tries}`); await Promise.resolve(); log.push("end"); } };
const b: B = { kind: "b", run(first: string, second = "z") { log.push(first + second); } };
function go(x: A | B): void { const run = x.run; run("n"); }
go(a); go(b);
console.log(log.join());
await Promise.resolve(); await Promise.resolve();
console.log(log.join());
//= an1,nz
//= an1,nz,end

//# Object.keys of an object that entered a union by the value of its property
type U = { readonly kind: "a"; readonly n: number } | { readonly kind: "b"; readonly m: number };
class Both { constructor(readonly kind: "a" | "b", readonly n: number, readonly m: number) {} }
function keys(u: U): string { return u.kind === "a" ? Object.keys(u).join() : Object.keys(u).join("+"); }
console.log(keys(new Both("a", 1, 2)), keys(new Both("b", 1, 2)));
//= kind,n,m kind+n+m

//# an iterable class whose iterator method has further optional parameters
class Range { *[Symbol.iterator](to = 2): Generator<number> { for (let i = 0; i < to; i++) yield i; } }
function sum(xs: Iterable<number>): number { let total = 0; for (const x of xs) total += x; return total; }
console.log(sum(new Range()), [...new Range()].length);
//= 1 2

//# single parameters for a rest parameter of a tuple type take the values of its positions
interface M { put(...pair: [string, number]): string; opt(a: boolean, ...more: [string, number?, ...boolean[]]): string }
const m: M = { put: (a: string, b: number) => a + (b + 1), opt(a, b, c = 5, ...d) { return `${a}${b}${c}${d.join()}`; } };
const more: [string, number?] = ["z"];
console.log(m.put("a", 1), m.opt(true, "x"), m.opt(true, "x", 1), m.opt(false, "y", undefined, true, false), m.opt(true, ...more));
//= a2 truex5 truex1 falsey5true,false truez5

//# level 4 A method can read a tuple argument through a structural view
interface M { put(...pair: [number[], number]): string }
const m: M = { put(a: { readonly length: number }, b: number) { return `${a.length}${b}`; } };
console.log(m.put([1, 2], 3));
//= 23

//# level 3 a single parameter that takes a tuple's position as a readonly array of a wider element type
interface M { put(...pair: [number[], number]): string }
interface P { put: (...pair: [number[], number]) => string }
const m: M = { put(a: readonly (number | string)[], b: number) { return `${a[0]}${b}`; } };
const p: P = { put(a: readonly (number | string)[], b: number) { return `${a[0]}${b}`; } };
console.log(m.put([5], 2), p.put([6], 3));
//= 52 63

//# level 2 Refused for assigning a function that requires more arguments than callers supply — arrows with single parameters for a method with a rest parameter
interface M { put(...parts: string[]): string }
const m: M = { put: (a, b) => a + b }, n: M = { put: (a: string, b: string) => b + a };
console.log(m.put("a", "b"), n.put("a", "b", "c"));
//! Assigning a function that requires more arguments than callers supply is not in Caldril at level 2. The source type is '{ put: (a: string, b: string) => string; }' and the destination is 'M' at 'put'. Make the extra parameters optional or supply defaults.
//! Assigning a function that requires more arguments than callers supply is not in Caldril at level 2. The source type is '(a: string, b: string) => string' and the destination is '(...parts: string[]) => string'. Make the extra parameters optional or supply defaults.
//! Assigning a function that requires more arguments than callers supply is not in Caldril at level 2. The source type is '{ put: (a: string, b: string) => string; }' and the destination is 'M' at 'put'. Make the extra parameters optional or supply defaults.
//! Assigning a function that requires more arguments than callers supply is not in Caldril at level 2. The source type is '(a: string, b: string) => string' and the destination is '(...parts: string[]) => string'. Make the extra parameters optional or supply defaults.

//# level 3 contextual result, a method builds its closure at the function propertys result type
// spec: CMP-HIL-014(1)
interface Cell { n: number; read: () => number | string }
const cell: Cell = { n: 7, read() { return this.n; } };
const read = cell.read;
cell.n = 8;
console.log(cell.read(), read === cell.read);
//= 8 true

//# contextual result, fresh methods match the function property call slots
interface Cell { read: (x: number) => number; write: (x: number) => void }
let written = 0;
const cell: Cell = {
  read() { return 7; },
  write(x) { written = x; return x; }
};
cell.write(3);
console.log(cell.read(9), written);
//= 7 3

//# level 3 structural types, method syntax can initialize a function property
// spec: CMP-HIL-014(1)
interface Counter { count: number; read: () => number }
const counter: Counter = { count: 4, read() { return this.count; } };
const read = counter.read;
const same = read === counter.read;
counter.count = 7;
console.log(counter.read());
counter.read = () => 8;
try { read(); } catch (e) { console.log(e instanceof TypeError); }
console.log(counter.read(), same);
//= 7
//= true
//= 8 true

//# At construction, method syntax … can supply a fixed method slot.
interface Adder { add(a: number, b: number): number }
const adder: Adder = { add(a, b) { return a + b; } };
console.log(adder.add(1, 2));
//= 3

//# At construction, … an arrow … can supply a fixed method slot.
interface Adder { add(a: number, b: number): number }
const adder: Adder = { add: (a, b) => a + b };
console.log(adder.add(1, 2));
//= 3

//# an object with a function in a property goes where a method is expected
interface HasProperty { send: (to: string) => string }
interface HasMethod { send(to: string): string }
const property: HasProperty = { send: to => "to " + to };
const method: HasMethod = property;
console.log(method.send("ann"));
property.send = to => "new " + to;
console.log(method.send("ann"));
//= to ann
//= new ann

//# level 3 an arrow function in a field implements a method
interface Button { click(): void }
class Save implements Button { click = () => { this.count++; }; count = 0; }
class Louder extends Save { override click = () => { console.log("loud"); }; }
const s = new Save();
const b: Button = s;
b.click();
b.click();
console.log(s.count, b === s);
s.click = () => { console.log("other"); };
b.click();
const held = b.click;
s.click = () => { console.log("third"); };
held();
const l: Button = new Louder();
l.click();
//= 2 true
//= other
//= other
//= loud

//# a field of a generic class, a getter and a parameter property implement methods
interface Src<T> { get(): T; put(x: T): void }
class Cell<T> { constructor(private v: T) { } get = (): T => this.v; put = (x: T): void => { this.v = x; }; }
function use<T>(s: Src<T>, x: T): T { const old = s.get(); s.put(x); return old; }
const c = new Cell(1);
console.log(use(c, 6), c.get(), use(new Cell("a"), "b"));
interface Named { name(): string }
class A { #n = 1; get name(): () => string { this.#n++; return () => `n${this.#n}`; } }
class B<X> { constructor(readonly x: X, public name: () => string) { } }
const a: Named = new A();
const d: Named = new B(1, () => "given");
console.log(a.name(), a.name(), d.name());
//= 1 6 a
//= n2 n3 given

//# an optional method over a property that may hold no function
interface O { click?(): number }
class A { click?: () => number; }
function g(o: O): void { console.log(o.click?.(), "click" in o, o.click === undefined); }
const a = new A();
g(a);
a.click = () => 7;
g(a);
const l: { click?: () => number } = {};
g(l);
l.click = () => 9;
g(l);
//= undefined true true
//= 7 true false
//= undefined false true
//= 9 true false

//# a function that may be absent goes to no required method
interface B { click(): void }
class A { click?: () => void; }
const b: B = new A();
//! TS2322

//# level 4 A method cannot accept fewer input values than its interface
interface B { click(x: string | number): void }
class A { click = (x: string) => { console.log(x); }; }
const b: B = new A();
//! Assigning a method that accepts fewer values than callers may pass is not in Caldril at level 4. The source type is 'A' and the destination is 'B' at 'click'. Match the method parameter types at the declaration.

//# a private field implements no method
interface B { click(): number }
class A { private click = () => 1; m() { return this.click(); } }
const b: B = new A();
//! TS2322

//# level 2 Refused for assigning a function that requires more arguments than callers supply — a method with single parameters where the property's type has a rest parameter
interface Joiner { join: (...parts: string[]) => string }
const joiner: Joiner = { join(first: string) { return first; } };
const join = joiner.join;
console.log(joiner.join("a", "b"), join("c"), join === joiner.join);
//! Assigning a function that requires more arguments than callers supply is not in Caldril at level 2. The source type is '{ join(first: string): string; }' and the destination is 'Joiner' at 'join'. Make the extra parameters optional or supply defaults.

//# level 3 single parameters for a rest parameter: `this`, an optional parameter, a default and a rest at another place
interface Joiner { sep: string; join: (...parts: string[]) => string }
const a: Joiner = { sep: "-", join(first: string, second?: string) { return first + this.sep + (second ?? "none"); } };
const b: Joiner = { sep: "+", join(first, second = "d", ...others) { return [first, second, ...others].join(this.sep); } };
b.sep = "*";
console.log(a.join("x"), a.join("x", "y", "z"), b.join("x"), b.join("x", "y", "z"));
//= x-none x-y x*d x*y*z

//# level 2 Refused for assigning a function that requires more arguments than callers supply — a required parameter for which the call through the property's type passes nothing
interface Joiner { join: (...parts: string[]) => string }
const joiner: Joiner = { join(first: string) { return first; } };
console.log(joiner.join());
//! Assigning a function that requires more arguments than callers supply is not in Caldril at level 2. The source type is '{ join(first: string): string; }' and the destination is 'Joiner' at 'join'. Make the extra parameters optional or supply defaults.

//# level 3 single parameters for a tuple rest parameter of a property: two orders, what is left, `this` and object positions
class C { constructor(readonly n: number) {} }
interface M { k: string; put: (...pair: [string, number]) => string; at: (...three: [C, string, { readonly n: number }]) => string }
interface W { put: (...pair: [number, string]) => string }
const m: M = { k: "K", put(a, ...r) { return a + r.join() + this.k; }, at(a: { readonly n: number }, b) { return a.n + b; } };
const w: W = { put(a, b) { return a.toFixed(1) + b; } }, { put } = w;
console.log(m.put("a", 1), m.at(new C(2), "-", { n: 3 }), w.put(2, "y"), put(3, "z"), put === w.put);
//= a1K 2- 2.0y 3.0z true

//# level 3 a generic function that a property holds is an interface's generic method
interface M { id<B>(b: B): B }
class D { n = 0; id = <B>(b: B): B => b; }
class G { get id(): <B>(b: B) => B { return <B>(b: B): B => b; } }
const d = new D(), m: M = d, all: M[] = [d, new G(), { id: <B>(b: B): B => b }];
const o = { id: <B>(b: B): B => b }, held: M = o;
console.log(m.id(1), m.id("a"), all.map((x, i) => x.id(i)).join(), held.id("o"));
d.id = <B>(b: B): B => { d.n++; return b; };
const read = m.id;
console.log(read(1), read("z"), d.n);
//= 1 a 0,1,2 o
//= 1 z 2

//# level 3 an optional generic method with a constraint, and a generic function of a literal in generic code
interface M { id?<T extends { n: number }>(x: T): T }
class C { id?: <T extends { n: number }>(x: T) => T; }
const c = new C(), m: M = c, q = { n: 4 };
console.log(m.id === undefined);
c.id = <T extends { n: number }>(x: T): T => x;
console.log(m.id?.({ n: 1, k: "a" }).k, m.id!(q) === q);
function make<A>(v: A): { map<B>(f: (a: A) => B): B } { const o = { map: <B>(f: (a: A) => B): B => f(v) }; return o; }
console.log(make(5).map(x => x + 1), make("s").map(x => x.length));
//= true
//= a true
//= 6 1

//# level 4 An object literal may store a function that captures a type parameter
function make<T>(v: T): { get(): T } { const o = { get: (): T => v }; return o; }
console.log(make("ok").get());
//= ok

//# a function of a property with a rest parameter, for a method that passes nothing for it
interface M { log(a: string): string }
class C { log = (a: string, ...r: number[]): string => a + r.length; }
const o = { log: (a: string, b?: string, ...r: number[]): string => `${a}${b}${r.length}` };
const m: M = new C(), n: M = o;
console.log(m.log("a"), n.log("b"));
//= a0 bundefined0

//# one object for an optional readonly member, a held function and a tuple rest parameter
interface O { readonly v?: number; run?(n: number): string; put(...p: [string, number]): string }
class P { v: number | undefined = undefined; run = (n: number): string => `${n}${this.v}`; put = (...p: [string, number]): string => p[0] + p[1]; }
type R = { readonly k: "a"; f: (...p: [string, number]) => string } | { readonly k: "b"; f: (...p: [string, number]) => string };
const p = new P(), o: O = p;
console.log(o.run?.(1), o.v ?? "none", o.put("a", 1));
p.v = 5;
const k = (o.v === 5 ? "b" : "a") as "a" | "b", r: R = { k, f: (...p) => k + o.put(...p) };
console.log(o.run?.(2), r.k === "b" ? r.f("x", 2) : "a");
//= 1undefined none a1
//= 25 bx2

//# level 2 Refused for assigning a function that requires more arguments than callers supply — single parameters for a tuple rest parameter in generic code
interface P<T> { put(...p: [T, number]): string; all(...p: T[]): string; f: (...p: [T, ...T[]]) => string }
function make<T>(f: (t: T) => string): P<T> {
    return { put(a, b) { return f(a) + b; }, all(a, ...b) { return f(a) + b.map(f).join(); }, f(a, b?: T, ...c) { return f(a) + (b === undefined ? "none" : f(b)) + c.length; } };
}
const s = make<string>(x => x + "!"), n = make<number>(x => `n${x}`);
console.log(s.put("x", 1), n.put(5, 1), s.all("x", "y", "z"), n.all(1), s.f("a"), n.f(1, 2, 3));
//! Assigning a function that requires more arguments than callers supply is not in Caldril at level 2. The source type is '{ put(a: T, b: number): string; all(a: T, ...b: T[]): string; f(a: T, b?: T | undefined, ...c: T[...' and the destination is 'P<T>' at 'all'. Make the extra parameters optional or supply defaults.

//# level 4 A function property can read a tuple argument through a structural view
interface M { put: (...pair: [number[], number]) => string }
const m: M = { put(a: { readonly length: number }, b: number) { return `${a.length}${b}`; } };
console.log(m.put([1, 2], 3));
//= 23

//# an async method where the property's result type is `void` runs up to its first await in the call
interface Runner { run: () => void }
const runner: Runner = { async run() { console.log("start"); await Promise.resolve(); console.log("end"); } };
runner.run();
console.log("after");
//= start
//= after
//= end

//# level 3 an async method for a `void` property: `this` and parameters, also further optional ones
interface Saver { saved: string[]; save: (name: string) => void }
const saver: Saver = { saved: [], async save(name: string, tries = 1) { await Promise.resolve(); this.saved.push(name + tries); } };
saver.save("a"); saver.save("b");
console.log(saver.saved.length);
await Promise.resolve(); await Promise.resolve();
console.log(saver.saved.join());
//= 0
//= a1,b1

//# level 4 A record can hold the console namespace
const saved = { console };
saved.console.log("ok");
//= ok

//# The property `x: x`: it reads the variable `x` wherever `x: x` would
const x = 1;
const a = { x };
const b = { x: x };
console.log(`${a.x} ${b.x}`);
//= 1 1

//# a module binding read from a function
let x = 1;
function make(): { x: number } { return { x }; }
x = 2;
console.log(make().x);
//= 2

//# a class instance, generic or not, enters an interface member as itself
interface HasValue { value: number }
class Plain { value = 1; }
class Generic<T> { constructor(public value: T) {} }
interface Holder { a: HasValue; b: HasValue }
const plain = new Plain();
const generic = new Generic<number>(2);
const holder: Holder = { a: plain, b: generic };
console.log(holder.a === plain);
console.log(holder.b === generic);
//= true
//= true

//# A conversion between two types that has no built conversion is refused where the value flows
const [n]: number[] = "abc";
//! TS2322

//# empty tuple, rest binding after the last tuple position creates an empty array
function count([x, ...rest] = [1]) { return rest.length; }
function countMore([x, ...rest] = [1, 2, 3]) { return rest.length; }
console.log(count(), count([4]), countMore());
//= 0 0 2

//# level 3 local pattern, string pattern
const [a, b, ...tail] = "a🚀xy";
console.log(`${a} ${b} ${tail.join("")}`);
//= a 🚀 xy

//# level 3 pattern and member sweep, an array pattern takes a set or a map apart
function f<K, V>(m: Map<K, V>): V { const [[, v]] = m; return v; } console.log(f(new Map([["x", true]])));
//= true

//# level 3 Element reads, and a slice for `rest`.
const arr = [1, 2, 3, 4];
const [a, b, ...rest] = arr;
console.log(`${a} ${b} ${rest.join(",")} ${rest === arr}`);
//= 1 2 3,4 false

//# level 3 A position the array does not have traps (Q2)
const arr = [1];
const [a, b] = arr;
console.log(b);
//^ trap InvalidArray: main.ts:2:11: InRange

//# level 3 unless its binding has a default, which then applies
const arr = [1];
const [a, b = 7] = arr;
console.log(`${a} ${b}`);
//= 1 7

//# a default in a loop over object literals may use another name of the pattern, and is evaluated only where it is taken
for (const { a, b = a } of [{ a: 1 }, { a: 2, b: 7 }]) console.log(b);
let taken = 0;
let p = 0, q = 0;
for ({ p, q = ++taken * 10 } of [{ p: 1 }, { p: 2, q: 3 }, { p: 4 }]) console.log(p, q);
console.log(taken);
//= 1
//= 7
//= 1 10
//= 2 3
//= 4 20
//= 2

//# level 4 object rest needs remaining fields with a fixed layout, and on a union a distinct literal discriminant for each shape
const { length, ...rest } = [1, 2];
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# object rest needs remaining fields with a fixed layout, and on a union a distinct literal discriminant for each shape
const { length, ...rest } = 'abc';
//! TS2700

//# level 4 A union rest binding requires known remaining names
type U = { a: number; b: string } | { a: number; c: string };
function read(u: U): number { const { a, ...rest } = u; return "b" in rest ? a : 0; }
let k = 0, rest: { b: string } | { c: string };
const us: U[] = [{ a: 8, c: "z" }];
({ a: k, ...rest } = us[0]);
console.log(read({ a: 1, b: "x" }), k, rest);
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 3 A rest pattern keeps the remaining properties of its selected arm
type U = { a: number; b: string } | { a: number; c: string };
function read(u: U): number { const { a, ...rest } = u; return "b" in rest ? a : 0; }
let k = 0, rest: { b: string } | { c: string };
const us: U[] = [{ a: 8, c: "z" }];
({ a: k, ...rest } = us[0]);
console.log(read({ a: 1, b: "x" }), k, rest);
//= 1 8 { c: "z" }

//# level 3 an object rest over a union without a literal member, whose members leave the same names
type U = { a: number; b: string } | { a: number; b: number };
function read(u: U): string { const { a, ...rest } = u; return `${a} ${typeof rest.b}`; }
console.log(read({ a: 1, b: "x" }), read({ a: 2, b: 3 }));
//= 1 string 2 number

//# accepted forms, a pattern reads the data members of library objects
const { size } = new Map<string, number>([["a", 1]]);
let count = 0;
({ size: count } = new Set<number>([1, 2]));
function entries({ size }: ReadonlyMap<string, number>): number { return size; }
console.log(size, count, entries(new Map<string, number>()));
const { message, name } = new RangeError("m");
let text = "";
({ message: text } = new Error("r"));
console.log(message, name, text);
class Box<T> { constructor(public v: T) {} }
const { v } = new Box(4);
let w = 0, index = 0;
({ v: w } = new Box(5));
const measure = (x: string | number[]) => { const { length } = x; return length; };
const found = /a/.exec("ba");
if (found) ({ index } = found);
console.log(v, w, measure("ab"), index);
//= 1 2 0
//= m RangeError r
//= 4 5 2 1

//# destructured length, length reads use the evaluated source and skip defaults
let calls = 0;
function items(): number[] { calls++; return [4, 5, 6]; }
const { length: size = ++calls } = items();
let n = 0;
({ length: n } = "abcd");
console.log(size, n, calls);
//= 3 4 1

//# empty iteration source, an empty fallback takes the element type of the whole expression
function texts(given: boolean): string[] | undefined { return given ? ["a", "b"] : undefined; }
function entries(given: boolean): [string, number][] | undefined { return given ? [["a", 1]] : undefined; }
function mixed(): (string | number)[] | undefined { return undefined; }
const some = texts(true), none = texts(false);
const fresh = new Set(none ?? []);
fresh.add("later");
console.log(new Set(some ?? []).size, fresh.size, new Set(some ? some : []).size, new Set(none ? none : (texts(false) ?? [])).size);
const wide = new Set(mixed() ?? []);
wide.add("a").add(1);
console.log(wide.size, new Map(entries(true) ?? []).get("a") ?? -1, new Map(entries(false) ?? []).size);
console.log(Array.from(some ?? [], text => text + "!").join(), Array.from(none ?? []).length);
console.log([...(some ?? [])].join(), [...(none ?? [])].length);
function copy<T>(items: T[]): T[] { return [...items]; }
function unique<T>(items: T[] | undefined): Set<T> { return new Set(items ?? []); }
function kind(value: unknown): string { return typeof value; }
console.log(copy(some ?? []).join(), copy(none ?? []).length, unique(some).size, unique<number>(undefined).size, kind(none ?? []));
//= 2 1 2 0
//= 2 1 0
//= a!,b! 0
//= a,b 0
//= a,b 0 2 0 object

//# level 3 the plan and lowering agree on the source of a nested pattern
interface B { l: number[] }
const o: B | undefined = [{ l: [1, 2] }].at(0);
let z = 0;
({ l: [, z] } = o ?? { l: [5, 6] });
console.log(z);
//= 2

//# Field reads.
const o = { x: 1, y: { z: 2 } };
const { x, y: { z } } = o;
console.log(`${x} ${z}`);
//= 1 2

//# For a union of object types, each named field must occur in every member.
type U = { kind: "a"; id: number } | { kind: "b"; id: number; extra: string };
function read(u: U): number { const { id } = u; return id; }
console.log(read({ kind: "b", id: 5, extra: "" }));
//= 5

//# level 3 A key it lacks traps
const d: Record<string, number> = { a: 1 };
const { b } = d;
console.log(b);
//^ trap TypeMismatch: main.ts:2:9: KeyPresent

//# level 3 Where only some of several literals have the member, the default applies to the others.
for (const { a, b = 2 } of [{ a: 1 }, { a: 1, b: 3 }]) console.log(a + b);
for (const { a, o: { z } = { z: 0 }, l: [f] = [9] } of [{ a: 1 }, { a: 2, o: { z: 3 } }, { a: 3, l: [4] }]) console.log(a, z, f);
for (const [i, { m, n = i }] of [{ m: 5 }, { m: 6 }, { m: 7, n: 30 }].entries()) console.log(m, n);
for (const { a, ...rest } of [{ a: 1 }, { a: 3, b: 4 }]) console.log(a, "b" in rest ? rest.b : "none");
//= 3
//= 4
//= 1 0 9
//= 2 3 9
//= 3 0 4
//= 5 0
//= 6 1
//= 7 30
//= 1 none
//= 3 4

//# level 2 Refused for deleting a property with `delete` — an object rest over a dictionary is a new dictionary of the other entries, in their order
const d: Record<string, number> = { b: 2, a: 1, "10": 3, c: 4 };
const { a, ...rest } = d;
rest.z = 9;
delete rest.c;
console.log(a, JSON.stringify(rest), JSON.stringify(d));
let some: Record<string, number>, x = 0;
({ missing: x = 5, b: x, ...some } = d);
console.log(x, JSON.stringify(some));
const { ...copy } = d;
copy.a = 7;
console.log(d.a, Object.keys(copy).join());
//! Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.

//# level 3 an object rest over a dictionary, in parameters, nested patterns and loops, with absent values, `size` and `length`
function others({ a, ...rest }: Record<string, string | undefined>): string { return Object.keys(rest).join() + (a ?? "-"); }
console.log(others({ q: undefined, a: "x", r: "s" }), others({}));
function frozen({ a, ...rest }: Readonly<Record<string, number>>): string { return Object.keys(rest).join(); }
console.log(frozen({ x: 1, a: 2, y: 3 }));
for (const { d: { a, ...rest } } of [{ d: { a: 1, b: 2 } as Record<string, number> }]) console.log(a, JSON.stringify(rest));
const { size, length, ...m } = { size: "s", length: "l", k: "v" } as Record<string, string>;
console.log(size, length, JSON.stringify(m));
//= q,rx -
//= x,y
//= 1 {"b":2}
//= s l {"k":"v"}

//# level 3 a key that the pattern names and the dictionary lacks traps before the rest is made
const d: Record<string, number> = { a: 1 };
const { b, ...rest } = d;
console.log(b, rest.a);
//^ trap TypeMismatch: main.ts:2:9: KeyPresent

//# level 3 an object rest over a class holds its other static data members, and no method, accessor or private member
class C {
    static a = 1;
    static readonly b = "two";
    static list: number[] = [3];
    static none?: number;
    static f = (x: number) => x + 1;
    static m() { return 1; }
    static get g() { return 5; }
    static #hidden = 7;
    static hidden() { return C.#hidden; }
    y = 1;
}
const { a, ...rest } = C;
console.log(a, rest.b, rest.f(1), "none" in rest, rest.none);
rest.list.push(4);
C.list = [];
console.log(rest.list.length, C.list.length);
let one = 0, own: { b: string };
({ a: one, ...own } = C);
console.log(one, own.b);
class Empty { static only = 1; static m() {} }
const { only, ...nothing } = Empty;
console.log(only, typeof nothing);
//= 1 two 2 true undefined
//= 2 0
//= 1 two
//= 1 object

//# a rest over a class has no prototype
class C { static a = 1; static b = 2; }
const { a, ...rest } = C;
console.log(rest.prototype);
//! TS2339

//# level 4 A class rest binding requires known own names
class B { static x = 1; }
class D extends B { static y = 2; static z = 3; }
const { y, ...rest } = D;
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 3 an object rest over a class whose pattern names the static members of its base class
class B { static x = 1; }
class D extends B { static y = 2; static z = 3; }
const { x, y, ...rest } = D;
console.log(x, y, rest.z);
//= 1 2 3

//# level 4 Rest cannot copy unlisted static fields of an imported class
// spec: CMP-HIL-006(1,3)
import { Settings } from "Lib/lib.ts";
const { size, ...rest } = Settings;
rest.names.push("c");
console.log(size, rest.names.join(), rest.title, Settings.names.length);
//@ Lib/lib.ts
export class Settings { static size = 4; static names: string[] = ["a", "b"]; static readonly title = "t"; static make(): Settings { return new Settings(); } }
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 3 an object rest over a class of a library
// spec: CMP-HIL-006(1,3)
import { Settings } from "Lib/lib.ts";
const { size, ...rest } = Settings;
rest.names.push("c");
console.log(size, rest.names.join(), rest.title, Settings.names.length);
//@ Lib/lib.ts
export class Settings { static size = 4; static names: string[] = ["a", "b"]; static readonly title = "t"; static make(): Settings { return new Settings(); } }
//= 4 a,b,c t 3

//# with an object rest, a string may name a member that the type declares by a number, and the other way round
const o: { 1: number; b: string } = { 1: 5, b: "x" };
const { "1": y, ...rest } = o;
const seen: { 1?: number; b: string } = rest;
console.log(y, rest.b, 1 in seen, seen[1]);
const q: { "2": number; c: string } = { "2": 6, c: "z" };
const { 2: w, ...others } = q;
console.log(w, others.c);
let v = 0, left: { b: string };
({ "1": v, ...left } = o);
console.log(v, left.b);
//= 5 x false undefined
//= 6 z
//= 5 x

//# level 4 A rest binding over classes and optional members requires known names
class I { a = 1; constructor(public b: string) {} get c() { return 5; } }
class J<T> { a = 2; constructor(public d: T) {} }
function f(u: I | J<number> | { a: number; e?: string }): string | number { const { a, ...rest } = u; return "b" in rest ? rest.b : a; }
console.log(f(new I("b")));
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 4 A union rest can leave one member empty
type W = { a: number } | { a: number; s: string };
function g(u: W): string { const { a, ...rest } = u; return "s" in rest ? rest.s : `only ${a}`; }
console.log(g({ a: 1 }), g({ a: 1, s: "S" }));
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 3 an object rest over a tagged union, where nothing is left of one of its members
type T = { k: "a"; x: number } | { k: "b" };
function f(u: T): string | number { const { k, ...rest } = u; return "x" in rest ? rest.x : k; }
console.log(f({ k: "a", x: 3 }), f({ k: "b" }));
//= 3 b

//# level 4 A wide union rest requires known names
type F = { a: number; b: number } | { a: number; c: number } | { a: number; d: number } | { a: number; e: number } | { a: number; f: number };
function f(u: F) { const { a, ...rest } = u; }
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 3 Rest excludes length and keeps enumerable properties of the union member.
type A = { length: number; m: number } | number[];
function g(u: A) { const { length, ...rest } = u; return Object.keys(rest).join(); }
console.log(g({ length: 1, m: 2 }), g([1, 2]));
//= m 0,1

//# level 4 An object rest must account for a method in a union
type M = { a: number; m(): void } | { a: number; c: number };
function m(u: M) { const { a, ...rest } = u; }
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# property 'x' does not exist on type '{}'
const {x,...r} = {x:1}; console.log(r.x);
//! TS2339

//# level 3 local pattern, empty rest
const o = { x: 1 };
const { x, ...a } = o;
const { x: y, ...b } = o;
console.log(a === b, x, y);
//= false 1 1

//# level 3 local pattern, tagged rest
type U = { k: "a", x: number } | { k: "b", y: string };
function show(u: U) {
    const { k, ...r } = u;
    if ("x" in r) console.log(`${k} ${r.x}`);
    else console.log(`${k} ${r.y}`);
}
show({ k: "a", x: 3 });
show({ k: "b", y: "s" });
//= a 3
//= b s

//# level 3 Field reads, and a new fixed-layout object of the remaining fields
const o = { a: 1, b: 2, c: 3 };
const { a, ...others } = o;
console.log(`${a} ${others.b} ${others.c}`);
//= 1 2 3

//# a new fixed-layout object of the remaining fields
const o = { a: 1, b: 2 };
const { a, ...others } = o;
const seen: { a?: number; b: number } = others;
console.log("a" in seen);
console.log("b" in seen);
//= false
//= true

//# level 4 A promise callback with a tuple rest still requires handling its promise
Promise.resolve(1).then((...a: []) => { console.log(a.length); });
//! Ignoring a promise without handling it is not in Caldril at level 4. Await the promise or use void to mark an intentional discard.

//# level 4 Awaiting the callback exposes the incompatible fixed tuple length
await Promise.resolve(1).then((...a: []) => { console.log(a.length); });
//! = Caldril cannot yet compile a different argument count at a fixed tuple call. Call a named function directly with separate arguments of the declared types.

//# level 4 An awaited callback receives the promised item in its tuple
await Promise.resolve(1).then((...a: [number]) => { console.log(a.length); });
//= 1

//# Arguments are evaluated left to right. Each spread contributes its elements at that point.
function log(name: string, value: number): number { console.log(name); return value; }
function list(): number[] { console.log("b"); return [2, 3]; }
function join(...xs: number[]): string { return xs.join(","); }
console.log(join(log("a", 1), ...list(), log("c", 4)));
//= a
//= b
//= c
//= 1,2,3,4

//# Each spread contributes its elements at that point.
const xs = [1];
function grow(): number[] { xs.push(2); return xs; }
console.log([...xs, ...grow()].join(","));
//= 1,1,2

//# level 4 Object.keys accepts a fixed tuple spread
const args: [Record<string, number>] = [{ a: 1 }];
console.log(Object.keys(...args).length);
//= 1

//# The depth of `flat` from a tuple whose type gives its value. The tuple is evaluated once.
const depth: [2] = [2]; let n = 0;
const once = (): readonly [1] => { n++; return [1]; };
const items = [[[1, 2], [3]], [[4]]];
console.log(items.flat(...depth).join(" "), items.flat(...once()).length, n);
//= 1 2 3 4 3 1

//# level 4 A tuple can supply the depth of flat
const depth: [number] = [1];
console.log([[1]].flat(...depth).length);
//= 1

//# level 2 Refused for writing or deleting a field through an incompatible type — Its runtime length must still match its declared length at that spread.
function show(n: number, m: number): void { console.log(n + m); }
const pair: [number, number] = [1, 2];
const numbers = pair as number[];
numbers.push(3);
show(...pair);
//! Writing or deleting a field through an incompatible type is not in Caldril at level 2. The source type is '[number, number]' and the destination is 'number[]'. Write through the original type or make a separate copy.

//# The rest parameter of a callback is a tuple that takes fewer values than the method passes
function numbered(name: string, index: number): string { return `${index + 1}. ${name}`; }
const names = ["tea", "milk"];
console.log(names.map((...args: [string, number]) => numbered(...args).toUpperCase()).join(" "));
[5].forEach((x: number, ...rest: [number]) => { console.log(x + rest[0]); });
console.log(names.map((...[name]: [string]) => name + "!").join(), names.map((...a: [number | string, number]) => { const [x, i] = a; return `${x}${i}`; }).join());
function pairs<T>(xs: T[], f: (x: T, i: number) => string): string { return xs.map((...a: [T, number]) => f(a[0], a[1])).join(); }
console.log(pairs([5, 6], (x, i) => `${x}:${i}`), [3, 1].reduce((...a: [number, number]) => a[0] * 10 + a[1], 0));
//= 1. TEA 2. MILK
//= 5
//= tea!,milk! tea0,milk1
//= 5:0,6:1 31

//# level 3 A generic function whose rest parameter takes whatever a library method passes is a callback of it
function count<T>(...r: T[]): number { return r.length; }
function kinds<T>(...r: T[]): string { return r.map(x => typeof x).join("+"); }
function after<T extends number, U>(first: T, ...r: U[]): string { return `${first}/${r.length}`; }
let seen = 0;
function see<T>(...r: T[]): void { seen += r.length; }
function second<T>(...r: T[]): boolean { return r[1] === 1; }
function down<T>(...r: T[]): number { return (r[1] as unknown as number) - (r[0] as unknown as number) + r.length - 2; }
function each<U>(xs: U[]): string { return xs.map(count).join(); }
[1, 2].forEach(see);
console.log([1, 2].map(count).join(), ["a"].map(kinds).join(), [5, 6].map(after).join(), seen);
console.log([7, 8].filter(second).join(), [1, 2, 3].reduce(count, 0), [1, 3, 2].sort(down).join(), each(["a", "b"]));
//= 3,3 string+number+object 5/2,6/2 6
//= 8 4 3,2,1 3,3

//# level 4 Forwarding callback arguments preserves the index
const f = (a: string, b?: number) => `${a}${b}`; console.log(["a"].map((...a: [string]) => f(...a)).join());
//= a0

//# level 4 A callback supplying extra tuple positions cannot be given a different local shape
console.log(["a"].map((...a: [string]) => { const b = a; return b.length; }).join());
//! = Caldril cannot yet compile a callback supplying extra arguments to a fixed tuple. Write a function with the exact parameter and return types required here and call the original inside it.

//# level 3 accepted forms, a spread operand may be absent or generic
function merge(o: { a: number; b?: string } | null): string { const r = { b: "d", ...o }; return `${r.a} ${r.b}`; }
console.log([merge(null), merge({ a: 1 }), merge({ a: 2, b: "e" })].join());
class Point { x = 1; y?: string = "s"; }
const placed = (p?: Point) => ({ x: 0, ...p });
console.log(placed().x, placed(new Point()).x, placed(new Point()).y);
class Box<T> { constructor(public v: T) {} }
const copy = { ...new Box(3) };
const { ...rest } = new Box(4);
console.log(copy.v, rest.v);
//= undefined d,1 d,2 e
//= 0 1 s
//= 3 4

//# level 3 object spread regression, a present member overrides even when it holds undefined
interface Options { x?: number; name?: string; at?: { n: number }; }
const base: Options = { x: 1, name: "base", at: { n: 1 } };
function over(o: Options | undefined): string {
  const r: Options = { ...base, ...o };
  return `${r.x} ${r.name} ${r.at === undefined ? "none" : r.at.n}`;
}
const explicit: Options = { x: undefined, name: undefined, at: undefined };
console.log(over({}));
console.log(over(undefined));
console.log(over({ x: 2, name: "two", at: { n: 2 } }));
console.log(over(explicit));
console.log(over({ ...explicit }));
console.log(over({ ...explicit, ...{} }));
const three: Options = { ...base, ...explicit, ...{ x: 3 } };
console.log(three.x, three.name);
const again: Options = { ...explicit, ...base };
console.log(again.x, again.name);
const last: Options = { ...base, x: undefined };
const copied: Options = { ...{ x: 5 }, ...last };
console.log(copied.x, copied.name);
//= 1 base 1
//= 1 base 1
//= 2 two 2
//= undefined undefined none
//= undefined undefined none
//= undefined undefined none
//= 3 undefined
//= 1 base
//= undefined base

//# level 3 structural types, a spread replaces an earlier value of another type
interface Held { k: number | undefined; j: number }
interface Named { k: string }
interface Patch { k?: number }
const base = { k: 1, j: 1 };
const held: Held = { k: undefined, j: 2 };
console.log({ ...base, ...held }.k, { ...held, ...base }.k + 1, { ...held, k: 3 }.k + 1, "k" in held);
const named: Named = { k: "n" };
console.log({ ...base, ...named }.k.length, { ...named, ...base }.k + 1);
function patched(p: Patch): string | number { return { ...named, ...p }.k; }
console.log(patched({ k: 4 }), patched({}));
//= undefined 2 4 true
//= 1 2
//= 4 n

//# level 3 the plan and lowering agree on a spread of one of two objects
interface T { a?: number; b: number }
const y: { a: number } | undefined = [1].length === 1 ? undefined : { a: 1 };
const z: { a: number; b: number } = { a: 5, b: 6 };
const r: T = { b: 4, ...(y ?? z) };
console.log(r.a ?? 0, r.b);
//= 5 6

//# A new fixed-layout object built from the computed type.
const base = { a: 1 };
const made = { ...base, extra: 2 };
const seen: { a: number } = made;
console.log(`${made.a} ${made.extra} ${seen === base}`);
//= 1 2 false

//# level 3 Each operand copies the members of its type that are present
interface Part { a?: number; b?: number }
const part: Part = { b: 1 };
const copy: Part = { ...part };
console.log("a" in copy);
console.log("b" in copy);
//= false
//= true

//# level 3 otherwise a read of the copied member as its declared type traps `TypeMismatch`
interface Named { a: number }
class Full { a = 1; b = "hidden"; }
const named: Named = new Full();
const made: { a: number; b?: number } = { ...named };
if (made.b !== undefined) console.log(made.b + 1);
//^ trap TypeMismatch

//# level 3 an array literal under satisfies makes each literal as its own member
interface T { a?: number; b: number }
interface N { n: number | null }
type U = { k: "a"; n: number } | { k: "b"; s: string };
const yes: boolean = [1].length === 1;
const l: T[] = [{ b: 1 }, { b: 2, a: 1 }] satisfies T[]; const y = [{ a: 1, b: 2 }, { b: 3 }] satisfies T[]; console.log(l[1].a, y[1].b);
//= 1 3

//# is `e`
const x = { a: 1 };
const y = x satisfies { a: number | string };
console.log(x === y);
//= true

//# A literal is made … as its own type, never as `T`.
const y = { a: 1 } satisfies { a: number | string };
const z: { a: number } = y;
console.log(z.a + 1);
//= 2

//# level 3 accepted forms, a union of strings and arrays reads and truncates
const length = (x: string | number[]) => x.length;
const second = (x: string | number[]) => x[1];
console.log(length("ab"), length([1]), second("ab"), second([1, 7]));
const optional = (x?: string | number[]) => x?.length;
console.log(optional([1, 2]), optional("abc"), optional());
function cut(u: number[] | string[], to: number) { u.length = to; u.length--; return u.length; }
const texts = ["a", "b", "c"];
console.log(cut(texts, 2), cut([1, 2], 1), texts.length);
class Box<T> { constructor(public label: T) {} }
const sized = (x: { length: number } | Uint8Array) => x.length;
const label = (x: Box<string> | { label: string }) => x.label;
const message = (x: Error | { message: string }) => x.message;
console.log(sized(new Uint8Array(4)), label(new Box("g")), message(new Error("m")), message({ message: "s" }));
//= 2 1 b 7
//= 2 3 undefined
//= 1 0 1
//= 4 g m s

//# level 2 Refused for changing the length of a tuple — tuple regression, rest append after argument truncates prefix traps
function append(t: [string, ...number[]]): void {
    function truncate(): number { t.length = 0; return 1; }
    t.push(truncate());
}
append(["head"]);
//! Changing the length of a tuple is not in Caldril at level 2. Use an array for a variable number of items.

//# level 3 Indexing yields the union of the element types.
function first(xs: number[] | string[]): number | string { return xs[0]; }
console.log(typeof first([1]));
console.log(typeof first(["a"]));
//= number
//= string

//# level 3 The held array supplies its own length, elements and bounds check
function last(xs: number[] | string[], i: number): number | string { console.log(xs.length); return xs[i]; }
last(["a"], 1);
//^ trap TypeMismatch: main.ts:1:101: InRange

//# an assignment to `length` truncates it
const texts = ["a", "b"];
function cut(xs: number[] | string[]): void { xs.length = 1; }
cut(texts);
console.log(texts.length);
//= 1

//# On mutable and readonly arrays, `keys()` yields zero-based indices
const xs = ["a", "b"];
const ys: readonly string[] = xs;
for (const i of xs.keys()) console.log(i);
for (const i of ys.keys()) console.log(i);
//= 0
//= 1
//= 0
//= 1

//# `values()` yields elements
const xs = ["a", "b"];
const ys: readonly string[] = xs;
for (const x of xs.values()) console.log(x);
for (const x of ys.values()) console.log(x);
//= a
//= b
//= a
//= b

//# type '[number]' is not assignable to type 'string'
let n = 0; const bad: string = ([n] = [1]);
//! TS2322

//# local pattern, assignment result
const a: [number, string] = [3, "ok"];
let n = 0;
let text = "";
const result = ([n, text] = a);
console.log(result === a, n, text);
//= true 3 ok

//# Array spread consumes the iterator to completion.
function* items(): Generator<number, void, void> { yield 1; yield 2; console.log("end"); }
console.log([...items()].join(","));
//= end
//= 1,2

//# Generator objects and synchronous user iterables | Array spread consumes the iterator to completion.
class Items { *[Symbol.iterator](): Generator<number, void, void> { yield 1; yield 2; } }
console.log([...new Items()].join(","));
//= 1,2

//# level 3 the value of an assignment whose pattern closes a generator
function* items(): Generator<number, void, void> { try { yield 1; yield 2; } finally { console.log("closed"); } }
let a = 0;
const source = ([a] = items());
console.log(a, source.next().done);
//= closed
//= 1 true

//# level 3 An exhausted position supplies absence, which traps if the destination requires a present value.
function* items(): Generator<number, void, void> { yield 1; }
const [a, b] = items();
console.log(b);
//^ trap InvalidArray: main.ts:2:11: InRange

//# A built-in … iterable of fixed two-position tuples supplies key and value in order.
const pairs: [string, number][] = [["a", 1], ["b", 2]];
for (const [key, value] of new Map(pairs)) console.log(`${key}=${value}`);
//= a=1
//= b=2

//# represented user iterable of fixed two-position tuples supplies key and value in order
function* pairs(): Generator<[string, number], void, void> { yield ["a", 1]; yield ["b", 2]; }
for (const [key, value] of new Map(pairs())) console.log(`${key}=${value}`);
//= a=1
//= b=2

//# Each pair is inserted before the next step is requested.
function* pairs(): Generator<[string, number], void, void> {
  console.log("step 1");
  const pair: [string, number] = ["a", 1];
  yield pair;
  pair[0] = "b";
  console.log("step 2");
  throw new Error("stop");
}
new Map(pairs());
//^ trap Caldril.TypeScript.Runtime.Error: stop

//# level 2 Refused for asserting an object type without a distinguishing tag — an array asserted to a tuple of another length
const a = [1]; const pair = a as [number, number]; console.log(pair[0]);
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 2 Refused for asserting an object type without a distinguishing tag — an array asserted to a tuple with an element of another type
const a: (string | number)[] = ["a", "b"]; const pair = a as [string, number]; console.log(pair[0]);
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 2 Refused for asserting an object type without a distinguishing tag — an array asserted to a tuple that it fits
const a: (string | number)[] = ["a", 1]; const [name, size] = a as [string, number]; console.log(name.length + size);
const [major, minor] = "3.14".split(".").map(Number) as [number, number]; console.log(major, minor);
const known: unknown = [1, "x"]; const pair = known as [number, string]; console.log(pair[1]);
const same = [1, 2]; const view = same as [number, number]; view[0] = 5; console.log(same[0]);
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 2 Refused for asserting an object type without a distinguishing tag — an array asserted to a tuple with a rest and with an optional position
function first(items: number[]) { const [head, ...tail] = items as [number, ...number[]]; return `${head} ${tail.length}`; }
console.log(first([4, 5, 6]), first([7]));
const made: [number, number?] = [1]; const known: unknown = made; const [one, two] = known as [number, number?]; console.log(one, two);
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.

//# level 2 Refused for accessing an object through `any` or `unknown` — an array of numbers alone, held in an unknown, is no tuple with an optional position: its elements are stored in another way
const known: unknown = [1]; const pair = known as [number, number?]; console.log(pair.length);
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.

//# level 2 Refused for asserting an object type without a distinguishing tag — an empty array asserted to a tuple with a first element
const items: number[] = []; const [head] = items as [number, ...number[]]; console.log(head);
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# an array asserted to a tuple that holds its elements in another way
const a = [1, 2]; const pair = a as [number, number | string]; console.log(pair[0]);
//! Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.

//# an array method that could invalidate an optional or rest tuple's length or position types
function f(t: [string, ...number[]]) { t.push('bad'); }
//! Array.push on a tuple with incompatible position types is not in Caldril at level 4. Append a value of the rest element type or make a wider array copy.

//# type '[string, string]' is not assignable to type '[string, ...number[]]'
const t: [string, ...number[]] = ['a', 'b'];
//! TS2322

//# tuple regression, missing optional subscript is undefined
function read(t: [number?]): number | undefined { return t[0]; }
console.log(read([]));
//= undefined

//# level 3 tuple regression, optional and rest positions keep their length and types
function f(x?: number): void {}
function size(p: Parameters<typeof f>): number { return p.length; }
function score(t: [name: string, ...scores: number[]]): number {
    const [name, ...tail] = t;
    tail[0] = 100;
    if (t.push(...tail) !== 5 || t[3] !== 100) throw new Error("append");
    return name.length + t.length + t[1];
}
function suffix(t: [...number[], string]): number {
    return t.length;
}
function optional(t: [string, number?]): number {
    const [, x = 10] = t;
    return x;
}
function sum(...args: [string, ...number[]]): number { return args[0].length + args[1]; }
const args: Parameters<typeof sum> = ["a", 4, 2];
if (sum(...args) !== 5) throw new Error("spread");
function missing(t: [number?]): boolean {
    const [x] = t;
    return x === undefined;
}
const [omitted]: [number?] = [];
if (omitted !== undefined) throw new Error("literal");
if (!missing([]) || !missing([undefined]) || missing([3])) throw new Error("binding");
if (size([]) !== 0 || size([undefined]) !== 1 || size([1]) !== 1) throw new Error("length");
if (optional(["x"]) !== 10 || optional(["x", 4]) !== 4) throw new Error("optional");
if (score(["abc", 7, 8]) !== 15 || suffix([1, 2, "end"]) !== 3 || suffix(["end"]) !== 1)
    throw new Error("rest");

//# A fresh fixed tuple in a contextually typed array converts each position to its declared type before storing it in the shared slot, including a …
interface HasX { x: number }
class Point { x = 5; y = 6; }
const rows: [number | string, HasX][] = [[1, new Point()]];
console.log(`${rows[0][0]} ${rows[0][1].x}`);
//= 1 5

//# Each positional read checks the type at that position.
const pair: [number, string] = [1, "a"];
console.log(`${pair[0] + 1} ${pair[1] + "!"}`);
//= 2 a!

//# Writing the optional tuple position extends the array.
const t: [number, string?] = [1];
t[1] = "a";
console.log(t.length);
//= 2

//# Array methods that could invalidate the layout are refused
const t: [string, ...number[]] = ["a", 1];
t.reverse();
console.log(t.length);
//! Array.reverse on a tuple with incompatible position types is not in Caldril at level 4. Use toReversed() to make a copy.

//# A constant key of an object assignment pattern selects a static member.
class Gear { static size = 5; }
const key = "size" as "size";
let n = 0;
({ [key]: n } = Gear);
console.log(n);
//= 5

//# cannot assign to 'n' because it is a read-only property
function f(c: { readonly n: number }) { [c.n] = [9]; }
//! TS2540

//# type 'string' is not assignable to type 'number'
let n = 0; [n = "x"] = [undefined];
//! TS2322

//# level 3 accepted forms, a pattern stores as an assignment does
const table: Record<string, number> = {};
[table["a"], table.b] = [1, 2];
({ q: table["c"] } = { q: 5 });
const fixed: Record<"x" | "y", number> = { x: 0, y: 0 };
const key: "x" | "y" = "y";
[fixed[key]] = [4];
const row = { m: 0, n: 0 };
function set<K extends "m" | "n">(k: K) { [row[k]] = [9]; }
set("m");
console.log(table["a"], table["b"], table["c"], fixed.y, row.m);
class Cell { held = 0; get v(): number { return this.held; } set v(x: number) { this.held = x * 2; } }
const cell = new Cell(), xs = [1, 2, 3];
[cell.v, xs.length] = [3, 1];
console.log(cell.v, xs.length);
//= 1 2 5 4 9
//= 6 1

//# local pattern, array assignment default
function pick(xs: (number | undefined)[]) {
    let n = 0;
    [n = 7] = xs;
    console.log(n);
}
pick([undefined]);
pick([2]);
//= 7
//= 2

//# local pattern, shape target
interface Cell { n: number }
function set(cell: Cell): void { [cell.n] = [9]; }
const cell = { n: 0 };
set(cell);
console.log(cell.n);
//= 9

//# level 3 Evaluate the right operand once and return that same value.
const xs = [1, 2];
function read(): number[] { console.log("once"); return xs; }
let a = 0;
const value = ([a] = read());
console.log(value === xs);
//= once
//= true

//# In pattern order, assign each selected position or named data field to its existing writable target.
class Target {
  get a(): number { return 0; }
  set a(value: number) { console.log(`a ${value}`); }
  get b(): number { return 0; }
  set b(value: number) { console.log(`b ${value}`); }
}
const target = new Target();
({ b: target.b, a: target.a } = { a: 1, b: 2 });
//= b 2
//= a 1

//# level 3 an entry's methods in an object pattern
const m = new Map<string, number>([["a", 1], ["b", 2]]);
for (const { slice } of m) console.log(typeof slice, slice(1).length);
for (const { 0: key, 1: value, length, join, indexOf: at } of m) console.log(key, value, length, join("-"), at(value));
let join: (separator?: string) => string = () => "";
for ({ join } of m.entries()) console.log(join("+"));
//= function 1
//= function 1
//= a 1 2 a-1 1
//= b 2 2 b-2 1
//= a+1
//= b+2

//# level 4 an entry's rest in an object pattern
const m = new Map<string, number>([["a", 1]]);
for (const { 0: key, ...rest } of m) console.log(key);
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# map entry object bindings expose positions and length
const m = new Map<string, number>(); for (const [k,v,w] of m) {}
//! TS2493

//# local pattern, map entry pattern
const m = new Map<string, number | undefined>();
m.set("a", undefined);
for (const [k, v = 2] of m) console.log(`${k} ${v}`);
for (const [k, ...rest] of m) console.log(rest.length);
for (const { 0: key, length } of m) console.log(`${key} ${length}`);
//= a 2
//= 1
//= a 2

//# An assignment head stores the current item before each iteration body.
let x = 0;
for (x of [1, 2]) console.log(x);
console.log(x);
//= 1
//= 2
//= 2

//# A Map entry supplies two fixed positions.
let key = "";
let value = 0;
for ([key, value] of new Map([["a", 1]])) console.log(`${key} ${value}`);
//= a 1

//# reading a member of a union where a member of the union has a method of that name
function f(o: {p?: {q: number}}) { const {p: {q} = 1} = o; console.log(q); }
//! TS2339

//# local pattern, whole pattern default
let calls = 0;
function fallback(): { q: number } { calls++; return { q: 8 }; }
function pick(o: { p?: { q: number } }) {
    const { p: { q } = fallback() } = o;
    console.log(q, calls);
}
pick({});
pick({ p: { q: 3 } });
//= 8 1
//= 3 1

//# Applied when the value is `undefined`
interface Options { a?: number }
const options: Options = { a: undefined };
const { a = 7 } = options;
const items: (number | undefined)[] = [undefined];
const [b = 8] = items;
function f(c = 9): number { return c; }
let d = 0;
({ a: d = 6 } = options);
console.log(`${a} ${b} ${f(undefined)} ${d}`);
//= 7 8 9 6

//# Applied when the value is `undefined`
const { a = 7 }: { a?: number } = { a: undefined };
console.log(a);
//= 7

//# Selects the fixed member for the symbol declaration
const sym: unique symbol = Symbol("sym");
class Holder { [sym] = 5; }
const o = new Holder();
console.log(o[sym]);
//= 5

//# level 4 A dictionary spread cannot promise a fixed set of keys
const d: Record<string, number> = { a: 1 }; const o: { a?: number; b: number } = { b: 1, ...d };
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# accepted forms, a tuple spreads into an imported function
import { Point, scale } from "Points/point.ts";
const pair: [number, number] = [3, 4];
const p = new Point(...pair);
p.move(...pair);
console.log(scale(...pair), scale(2, ...[5]), p.sum());
//@ Points/point.ts
export class Point {
    constructor(public x: number, public y: number) {}
    move(dx: number, dy: number): void { this.x += dx; this.y += dy; }
    sum(): number { return this.x + this.y; }
}
export function scale(value: number, times: number): number { return value * times; }
//= 12 10 14

//# level 4 Spreading an instance with methods requires its own keys
class C { a = 1; m() { return 1; } } const c = new C(); const o: { a: number; b: number } = { b: 1, ...c };
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 4 Taking the rest of a structural value with methods requires known keys
const o: { a: number; m(): number } = { a: 1, m() { return 2; } }; const { a, ...r } = o; console.log(a);
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# a library object's method taken by a pattern
const { abs, max, PI, floor: down } = Math;
const { log, error: warn } = console;
log(abs(-3), max(1, 2), PI > 3, down(1.5), abs === Math.abs);
warn("to standard error");
const each: (x: number) => void = log;
[1, 2].forEach(each);
let h: (x: number) => number;
let say: (x: string) => void;
({ sqrt: h } = Math);
({ log: say } = console);
say("" + h(9));
function f(): void { const m = Math; const { min } = m; log(min(4, 5)); }
f();
//= 3 2 true 1 true
//= 1 0 [1, 2]
//= 2 1 [1, 2]
//= 3
//= 4

//# level 4 A console method taken by a pattern formats each object
const { log } = console;
class Hidden { private toString(): string { return "h"; } }
log(new Hidden());
log?.("x");
//= h
//= x

//# a function that a pattern took from `console` is a value where no function type is expected, as `console.log` is
const { log } = console;
class T { toString(): string { return "T!"; } }
const p = log; p(1, "a", new T());
const h = { print: log }; h.print("held", 5);
const c = console; const q = c.log; q(...[1, 2], "end");
const pick = q === c.error ? c.error : log; pick("picked");
const f = (l = log): void => l("default", 2); f(); f(p);
for (const l of [log, p, console.log]) l("each");
//= 1 a T!
//= held 5
//= 1 2 end
//= picked
//= default 2
//= default 2
//= each
//= each
//= each

//# level 4 A console method keeps its formatting through two aliases
const { log } = console;
class Hidden { private toString(): string { return "h"; } }
const p = log;
p(new Hidden());
//= h

//# a template's tag that prints
const { log } = console;
log`a`;
//= ["a"]

//# level 4 A pattern can take a static library function
for (const { max } of [Math]) console.log(max(1, 2));
//= 2

//# result data, writes of several types and in a named function share the array
const rows = [];
["a"].forEach(x => { rows.push(x); rows.push(x.length); });
console.log(rows.length);
//= 2

//# result data, writes of several types and in a named function share the array
const rows = [];
function fill() { rows.push("a"); } fill();
console.log(rows.length);
//= 1

//# call it on the object, or write an arrow function that does
const xs = [1];
const push = (x: number): number => xs.push(x);
push(2);
console.log(xs.length);
//= 2

//# level 3 A destructured method has no receiver on a plain call
// spec: CMP-HIL-014(1)
class Point { x = 1; twice(): number { return this.x * 2; } }
const point = new Point();
const { twice } = point;
try { console.log(twice()); } catch (e) { console.log(e instanceof TypeError); }
console.log(point.twice());
//= true
//= 2

//# tested read, a missing optional position is undefined
const t: [number, [number, { n: number }?]?] = [1, [2]]; const v = t[1]?.[1]; console.log(v === undefined, t[1]?.[1]?.n);
//= true undefined

//# tested read, a missing optional position is undefined
function f<T>(t: [T, T?]) { return t[1]; } console.log(f<number>([1]), f<string>(['a', 'b']));
//= undefined b

//# level 4 Reading an array by the text of a position still needs a range proof
const xs = [1];
console.log(xs["0"]);
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.

//# level 4 A checked array read handles an absent position
const xs = [1];
console.log(xs.at(0) ?? 0);
//= 1

//# indexing an array … with a string
const xs = [1];
let key = "0";
console.log(xs[key]);
//! TS7015

//# checked positional reads
const t: [number, string] = [1, "a"];
console.log(t[0]); console.log(t[1]);
//= 1
//= a

//# Map entries use this representation
const m = new Map([["a", 1]]);
for (const e of m) { const t: [string, number] = e; console.log(`${t[0]}${t[1]}`); }
//= a1

//# level 4 A tuple must keep its length through every writable view
interface Place { at: number[] }
const t: [number, number] = [1, 2];
function grow(xs: number[]): void { xs.push(3); }
function add<T>(xs: T[], x: T): void { xs.push(x); }
function given(): number[] { return t; }
const a: number[] = t;
grow(t);
add(t, 4);
const p: Place = { at: t };
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is '[number, number]' and the destination is 'number[]'. Write through the original type or make a separate copy.
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is '[number, number]' and the destination is 'number[]'. Write through the original type or make a separate copy.
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is '[number, number]' and the destination is 'number[]'. Write through the original type or make a separate copy.
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is '[number, number]' and the destination is 'number[]'. Write through the original type or make a separate copy.

//# A tuple is read as a readonly array, and copied into a writable one
const t: [number, number] = [1, 2];
const read: readonly number[] = t;
const copy: number[] = [...t];
let first = 0; let rest: number[] = []; [first, ...rest] = t;
const fresh: number[] = [1, 2];
function count<T>(xs: readonly T[]): number { return xs.length; }
copy.push(3); rest.push(4);
console.log(read.length, copy.length, rest.length, fresh.length, count(t), t.concat([5]).length, Math.max(...t));
//= 2 3 2 2 2 3 2

//# A function whose arguments are together a type parameter is called where it stores them as it reads them
function sum<A extends readonly number[]>(...all: A): number { let s = 0; for (const x of all) s += x; return s; }
function join<A extends readonly string[]>(...all: A): string { return all.join("-"); }
console.log(sum(1, 2), join("x", "y"));
//= 3 x-y

//# level 3 The rest that an assignment pattern takes from a tuple may go into a writable array of the same elements
let a = 0; let r: number[] = []; let m: (number | string)[] = [];
const t: [number, number, number] = [1, 2, 3];
const u: [number, string, number] = [1, "x", 3];
[a, ...r] = t; r.push(1);
[a, ...m] = u; m.push("q");
console.log(r.length, t.length, m.length, m[0], u.length);
//= 3 3 3 x 3

//# level 4 Assignment rest copies the remaining tuple elements
let a = 0; let m: (number | string)[] = [];
const t: [number, number, number] = [1, 2, 3];
[a, ...m] = t;
m.push("text"); console.log(a, m.join(), t.join());
//= 1 2,3,text 1,2,3

//# A writable member is the same type on both sides, a readonly array in it included
interface R { read: () => readonly number[] }
interface W { read: () => number[] }
interface TakesR { take: (xs: number[]) => void }
interface TakesW { take: (xs: readonly number[]) => void }
interface HoldsR { xs: readonly number[] }
interface HoldsW { xs: number[] }
interface DeepR { readonly at: { xs: readonly number[] } }
interface DeepW { readonly at: { xs: number[] } }
class K { read: () => number[] = () => [1]; }
const w: W = { read: () => [1] }; const tw: TakesW = { take: xs => { console.log(xs.length); } }; const hw: HoldsW = { xs: [1] }; const dw: DeepW = { at: { xs: [1] } };
const a: R = w; const b: TakesR = tw; const c: HoldsR = hw; const d: DeepR = dw; const e: R = new K();
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is 'DeepW' and the destination is 'DeepR' at 'at.xs'. Expose a readonly view or copy the fields.

//# level 3 What is only read may be read as a readonly array
interface R { readonly xs: readonly number[]; readonly read: () => readonly number[]; both(): readonly number[] }
class K { xs: number[] = [1]; read: () => number[] = () => [1, 2]; both(): number[] { return [1, 2, 3]; } }
const r: R = new K();
interface Held { xs: readonly number[] }
const own: number[] = [1]; const h: Held = { xs: own };
interface Deep { readonly at: { readonly xs: readonly number[] } }
const w: { at: { readonly xs: number[] } } = { at: { xs: [5] } }; const d: Deep = w;
function count<T>(from: { xs: readonly T[] }): number { return from.xs.length; }
console.log(r.xs.length, r.read().length, r.both().length, h.xs.length, d.at.xs[0], count(h));
//= 1 2 3 1 5 1

//# level 4 A writable field cannot replace the original array with a readonly one
class Box<T> { constructor(public v: T) {} }
class Kept<T> { constructor(readonly v: T) {} }
class Numbers extends Box<number[]> { constructor() { super([1]); } }
const kept: Kept<readonly number[]> = new Kept<number[]>([1]);
const box: Box<number[]> = new Box([1]);
const a: Box<readonly number[]> = box; const b: Box<readonly number[]> | null = new Numbers();
a.v = [3] as const; box.v.push(2); console.log(a.v.join());
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is 'Box<number[]>' and the destination is 'Box<readonly number[]>' at 'v'. Expose a readonly view or copy the fields.

//# the empty tuple goes where a readonly array is expected
const empty: readonly [] = [];
const numbers: readonly number[] = empty;
const names: readonly string[] = [] as [];
console.log(numbers.length, names.join("-").length, numbers.map(n => n + 1).length);
//= 0 0 0

//# '[] as const' is the empty tuple
interface Item { readonly name: string }
class Holder { readonly items = [] as const; }
const none = [] as const;
const holder: { readonly items: readonly Item[] } = new Holder();
console.log(none.length, holder.items.length);
//= 0 0

//# level 3 the last part of an object literal that gives a member decides its value, and the parts run in order
interface Part { a?: number; b?: number }
function value(name: string, x: number): number { console.log(name); return x; }
function part(name: string, p: Part): Part { console.log(name); return p; }
const o = { ...part("first", { a: 1, b: 1 }), a: value("a", 2), ...part("last", { b: 3 }), c: value("c", 4) };
console.log(o.a, o.b, o.c);
//= first
//= a
//= last
//= c
//= 2 3 4

//# each evaluation of an object literal makes a new object
const make = () => ({ n: 1 });
const one = make(), two = make();
one.n = 5;
console.log(one === two, two.n);
//= false 1

//# a default is evaluated only when it applies, and may use an earlier variable
function fallback(): number { console.log("default"); return 9; }
const { a = fallback() }: { a?: number } = { a: 1 };
const { b = fallback(), c = b + 1 }: { b?: number; c?: number } = {};
console.log(a, b, c);
//= default
//= 1 9 10

//# null keeps its place where a pattern has a default
const { a = 7 }: { a?: number | null } = { a: null };
console.log(a);
//= null

//# level 3 an array pattern passes over positions without a name, and its rest may be empty
const xs = [1, 2];
const [, second, ...rest] = xs;
rest.push(3);
console.log(second, rest.length, xs.length);
//= 2 1 2

//# an assignment pattern exchanges two variables
let p = 1, q = 2;
[p, q] = [q, p];
console.log(p, q);
//= 2 1

//# a member read by a pattern may get another name, and its parts may be read beside it
const o = { x: 1, y: { z: 2 } };
const { x: first, y, y: { z } } = o;
console.log(first, z, y === o.y);
//= 1 2 true

//# level 3 an object rest over an instance holds its fields and is no instance
class Point { x = 1; y = 2; }
const { x, ...others } = new Point();
const held: unknown = others;
console.log(x, others.y, held instanceof Point);
//= 1 2 false

//# an index known at run time finds no element in a tuple with an optional position
const t: [number, string?] = [1];
function read(i: number): number | string | undefined { return t[i]; }
console.log(read(0), read(1), read(5));
//= 1 undefined undefined

//# level 3 an index that a tuple without optional positions does not have traps
const t: [string, ...number[]] = ["a", 2];
function read(i: number): number | string { return t[i]; }
console.log(read(2));
//^ trap InvalidArray: main.ts:2:52: InRange

//# level 4 An array spread into an object requires known keys
const o: { a: number } = { a: 1, ...[1] };
console.log(o.a);
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 2 Refused for declaring getters or setters in object literals — an object rest and a spread read a getter once and hold its value
let reads = 0;
const o = { a: 1, get b(): number { reads++; return this.a * 10; }, c: "z", set b(v) { this.a = v; } };
const { a, ...rest } = o;
o.a = 5;
console.log(a, rest.b, rest.c, reads);
rest.b = 7;
console.log(o.b, rest.b, reads);
const copy = { ...o, d: 1 };
o.a = 8;
console.log(copy.b, copy.a);
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# level 2 Refused for declaring getters or setters in object literals — an object rest in a loop reads the getter of a literal
for (const { a, ...rest } of [{ a: 1, get x(): number { return 5; }, set x(v: number) {} }, { a: 2, x: 6 }]) console.log(a, rest.x);
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# level 3 an object rest over a dictionary with named, readonly and pattern keys
interface Env { [key: string]: string | undefined; PATH?: string; HOME?: string }
const env: Env = { USER: "u", PATH: "/bin", HOME: "/root" };
const { PATH, ...others } = env;
console.log(PATH, Object.keys(others).join(), others.HOME, others["USER"], others["PATH"]);
for (const k of Object.keys(others)) console.log(k, others[k]);
type Ids = { [key: `id-${string}`]: number };
const ids: Ids = { "id-b": 2, "id-a": 1, "id-c": 3 };
const { "id-b": b, ...left } = ids;
console.log(b, Object.keys(left).join(), left["id-a"] + 1);
left["id-a"] = 9; console.log(ids["id-a"], left["id-a"]);
interface Prices { readonly [name: string]: number; tea: number }
const prices: Prices = { cake: 3, tea: 2, pie: 4 };
const { tea, ...food } = prices;
console.log(tea, Object.entries(food).map(([k, v]) => k + v).join());
interface Item { readonly [key: string]: string | number; id: number; name: string }
const item: Item = { x: "y", id: 4, name: "n" };
const { id, ...text } = item;
console.log(id * 2, text.name.length, text["x"], Object.keys(text).join());
//= /bin USER,HOME /root u undefined
//= USER u
//= HOME /root
//= 2 id-a,id-c 2
//= 1 9
//= 2 cake3,pie4
//= 8 1 y x,name

//# level 3 an object rest keeps the order of a union's object, a derived class's and a class's static members
type U = { k: "a"; y: number; x: number } | { k: "b"; w: number; v: number; u?: number };
function left(u: U): string { const { k, ...r } = u; return "x" in r ? Object.keys(r).join() : "v" in r ? Object.keys(r).join() : "?"; }
console.log(left({ x: 1, k: "a", y: 2 }), left({ v: 1, u: 2, w: 2, k: "b" }));
class B { x = 1; b = 2; } class C extends B { y = 3; a = 4; }
const { a, ...cr } = new C(); console.log(Object.keys(cr).join());
const cs = { ...new C() }; console.log(Object.keys(cs).join());
class S { static q = 1; static p = 2; static o = 3; }
const { q, ...sr } = S; console.log(Object.keys(sr).join());
const d: Record<string, unknown> = { ...new C(), ...sr }; console.log(Object.keys(d).join());
//= x,y v,u,w
//= x,b,y
//= x,b,y,a
//= p,o
//= x,b,y,a,p,o

//# level 2 Refused for declaring getters or setters in object literals — the accessors of a literal are listed where they were written, and a copy holds their values
interface G { b: number; readonly a: number; c?: number }
let reads = 0;
const o: G = { c: 1, get a(): number { reads++; return 2; }, b: 3 };
console.log(Object.keys(o).join(), reads, Object.values(o).join(), reads);
for (const k in o) console.log(k);
const copy: G = { ...o }; console.log(Object.keys(copy).join(), Object.entries(copy).map(([k, v]) => k + v).join(), reads);
const { b, ...rest } = o; console.log(Object.keys(rest).join(), reads);
const p = { z: 1, get y(): number { return 5; }, set y(v: number) { console.log("set", v); }, x: 3 };
console.log(Object.keys(p).join(), JSON.stringify(p));
const q = { ...{ y: 0 }, get y(): number { return 1; }, x: 2 }; console.log(Object.keys(q).join());
let e; e = { m: 1, l: 2 }; for (const k in e) console.log(k);
const { m, ...er } = e; console.log(Object.keys(er).join());
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! Arithmetic on an unchecked `any` is not in Caldril at level 2. Narrow the value first. Convert strings explicitly and handle bigint separately.
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.

//# level 3 an object rest in an assignment to a variable, a member, an element and in a nested pattern, from an object and from a class
class C { static x = 1; static y = 2; }
const o = { x: 5, y: 7 }, n = { a: { x: 3, y: 4 } };
let x = 0, r: { y: number };
const h: { r: { y: number } } = { r: { y: 0 } }, l: { y: number }[] = [{ y: 0 }];
({ x, ...r } = o); console.log(x, r.y);
({ x, ...h.r } = o); console.log(x, h.r.y);
({ x, ...l[0] } = o); console.log(x, l[0].y);
({ a: { x, ...r } } = n); console.log(x, r.y);
({ x, ...r } = C); console.log(x, r.y);
({ x, ...h.r } = C); console.log(x, h.r.y);
({ x, ...l[0] } = C); console.log(x, l[0].y);
//= 5 7
//= 5 7
//= 5 7
//= 3 4
//= 1 2
//= 1 2
//= 1 2

//# level 3 an object rest in an assignment is made for the place that it goes to
let q = 0;
let opt: { opt?: number } = {};
const d = { opt: undefined as number | undefined, q: 1 };
({ q, ...opt } = d);
console.log(q, opt.opt, "opt" in opt);
({ q, ...opt } = { q: 2, opt: 5 });
console.log(q, opt.opt);
let wide: { z: string | number; a: number } = { z: 1, a: 2 };
const e = { z: "z", q: 3, a: 4, b: true };
({ q, ...wide } = e);
wide.z = 9;
console.log(Object.keys(wide).join(), wide.z, e.z);
class C { r: { v?: number | string } = {}; q = 4; v = 6; static q = 5; static v = 7; }
const c = new C();
({ q, ...c.r } = c); console.log(q, c.r.v);
({ q, ...c.r } = C); console.log(q, c.r.v);
let maps: { m: ReadonlyMap<string, number>; more?: string } = { m: new Map<string, number>() };
({ q, ...maps } = { q: 1, m: new Map([["x", 1]]) }); console.log(maps.m.size, maps.more);
({ q, ...opt } = { q: 8 }); console.log(q, opt.opt);
function open<T>(from: { q: number; v: T }): T | undefined { let r: { v?: T } = {}, n = 0; ({ q: n, ...r } = from); return r.v; }
console.log(open({ q: 1, v: "s" }));
for ({ q, ...opt } of [{ q: 1, opt: 2 }, { q: 3, opt: 4 }]) console.log(q, opt.opt);
//= 1 undefined true
//= 2 5
//= z,a,b 9 z
//= 4 6
//= 5 7
//= 1 undefined
//= 8 undefined
//= s
//= 1 2
//= 3 4

//# level 3 an object rest in an assignment is made as a dictionary where the place is one
let q = 0, r: Record<string, number | string> = {};
const d = { s: "x", q: 1, n: 2 };
({ q, ...r } = d); r["n"] = 3;
console.log(Object.keys(r).join(), r["s"], r["n"], d.n);
({ q, ...r } = { q: 4 }); console.log(q, Object.keys(r).length);
//= s,n x 3 2
//= 4 0

//# level 3 an object rest in an assignment takes a member that only the place names from the object
interface D { q: number; b: number }
const own = { q: 1, b: 2, z: "own" }, d: D = own;
let q = 0, r: { b: number; z?: string } = { b: 0 };
({ q, ...r } = d);
console.log(r.b, r.z);
//= 2 own

//# level 3 a use of such a member of another type traps after an object rest in an assignment
interface D { q: number; b: number }
const own = { q: 1, b: 2, z: true }, d: D = own;
let q = 0, r: { b: number; z?: string } = { b: 0 };
({ q, ...r } = d);
if (r.z !== undefined) console.log(r.z.length);
//^ trap TypeMismatch

//# a member of a rest is an object that exists already, and is seen as the place's type
let q = 0, r: { o: { a?: number } } = { o: {} };
const d = { o: { a: 1 }, q: 1 };
({ q, ...r } = d);
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# an assignment pattern stores an object as the target's type, or is refused
let r: { x: number | string } = { x: 0 };
const d = { o: { x: 1 } };
({ o: r } = d);
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is '{ x: number; }' and the destination is '{ x: string | number; }' at 'x'. Expose a readonly view or copy the fields.

//# a loop and an array pattern over a variable do so too
let r: { x?: number } = {}, a = 0;
const xs = [{ x: 1 }], p: [number, { x: number }] = [1, { x: 3 }];
for (r of xs) console.log(r.x);
[a, r] = p;
//! Treating a required member as optional is not in Caldril at level 4. The source type is '{ x: number; }' and the destination is '{ x?: number | undefined; }' at 'x'. Keep the member required in the destination.
//! Treating a required member as optional is not in Caldril at level 4. The source type is '{ x: number; }' and the destination is '{ x?: number | undefined; }' at 'x'. Keep the member required in the destination.

//# level 4 A pattern cannot widen a shared writable field into a dictionary
let r: Record<string, number> = {}, n = 0;
const d = { o: { x: 1 }, n: 2 };
({ o: r, n } = d);
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is '{ x: number; }' and the destination is 'Record<string, number>'. Expose a readonly view or copy the fields.

//# a function that a pattern takes goes into a variable of a type that fits it
let f: (x: number) => void = () => {};
const d = { f: (x: number | string): void => console.log(typeof x) };
({ f } = d); f(1);
//= number

//# a function that a pattern takes is converted for its place
let f: (x: number) => void = () => {}, g: (x: number) => void = f;
const d = { f: (x: number | string): void => console.log(typeof x, x) };
({ f } = d); f(3);
[g] = [d.f]; g(4);
//= number 3
//= number 4

//# a literal on the right of a pattern is made for the target
let r: { x?: number | string } = {}, s: { x: number } = { x: 0 }, a = 0;
[a, r] = [1, { x: 2 }]; console.log(r.x);
({ p: { r } } = { p: { r: { x: "p" } } }); console.log(r.x);
({ p: [a, s] } = { p: [3, { x: 7 }] }); console.log(a, s.x);
let u: { x?: number | string } = { x: 5 };
[r, u] = [u, r]; console.log(r.x, u.x);
//= 2
//= p
//= 3 7
//= 5 p

//# a pattern gives its default for a member that the literal beside ?? or || does not write
function find(k: string) { return k === "a" ? { k, v: 1, s: "q" } : undefined; }
for (const name of ["a", "b"]) {
  const { k, v = -1, s = "none" } = find(name) ?? { k: "lit" };
  const { v: w = 5 } = find(name) || { k: "zz" };
  console.log(k, v, s, w);
}
let v = 0;
({ v = 7 } = find("b") ?? { k: "" }); console.log(v);
function nested(k: string) { return k === "a" ? { p: { x: 1, y: 2 } } : undefined; }
for (const name of ["a", "b"]) { const { p: { x, y = 5 } } = nested(name) ?? { p: { x: 9 } }; console.log(x, y); }
//= a 1 q 1
//= lit -1 none 5
//= 7
//= 1 2
//= 9 5

//# a literal beside ?? has the members that it writes, also one inside it
function nested(k: string) { return k === "a" ? { p: { x: 1, y: 2 } } : undefined; }
for (const name of ["a", "b"]) { const { p } = nested(name) ?? { p: { x: 9 } }; console.log(p.x, "y" in p); }
//= 1 true
//= 9 false

//# level 3 Rest copies own functions and omits inherited ones.
interface Button { click(): string }
interface Maybe { click?(): string }
const o = { n: 1, click: () => "one" };
const p: Button = { ...o };
o.click = () => "two";
console.log(p.click());
function f(given: { click: () => string } | undefined): Button { return { click() { return "own"; }, ...given }; }
console.log(f(undefined).click(), f(o).click());
const none: { click?: () => string } = {};
const m: Maybe = { ...none };
console.log(m.click?.());
//= one
//= own two
//= undefined

//# level 4 A spread keeps a generic function property callable
interface Same { id<T>(x: T): T }
const o = { id: <T>(x: T): T => x };
const p: Same = { ...o };
console.log(p.id(1), p.id("s"));
//= 1 s

//# level 3 A rest and a pattern stand before super beside an accessor of the class
class A { constructor(readonly n: number) {} }
class B extends A {
    get twice() { return this.n * 2; }
    constructor(o: { a: number, b: number }) { const { a, ...r } = o; const g = () => r.b; super(a + g()); }
}
console.log(new B({ a: 1, b: 2 }).twice);
//= 6

//# level 2 Refused for declaring getters or setters in object literals — console.log writes an accessor, a rest and a dictionary with a named key in the order of their members
const o: { b?: number, a: number, c?: number } = { a: 1 };
o.c = 3;
o.b = 2;
const { a, ...r } = o;
console.log(a, r, { z: 0, ...o });
interface D { [k: string]: number | undefined; size?: number }
const d: D = { x: 1 };
d.size = 2;
d.a = 3;
const { size, ...rest } = d;
console.log(d, size, rest);
console.log({ first: 1, get second() { return 2; } });
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# level 3 a copy of a class's static data, listed and taken apart
class Limits { static low = 1; static name2 = "x"; }
const o = { z: 0, ...Limits }; let keys = ""; for (const k of Object.keys(o)) keys += k + ";";
const { z, ...rest } = o; console.log(keys, Object.keys(rest).join(), rest.low + z);
//= z;low;name2; low,name2 1

//# level 2 Refused for asserting an object type without a distinguishing tag — an optional call of a function that asserts an evolving array to a tuple
function pair(items: number[]) { return items as [number, number]; }
const made = []; made.push(1); made.push(2); const [a, b] = pair?.(made); console.log(a + b);
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# defaults over a join with a value of a declared type
const c = Math.max(1, 2) > 1; const u: { v: string; k: number } | null = c ? null : { v: "", k: 0 }; const { v, k = 7 } = u ?? { v: "f", k: 2, j: 3 }; console.log(v, k); let s = ""; const w: { v: string; k?: number } | undefined = c ? undefined : { v: "" }; const { v: y, k: z = 9 } = w ?? { v: "q" }; console.log(y, z);
//= f 2
//= q 9

//# a default of {} nested in a pattern, where the member it stands for has names of its own
type C = { p?: { r: string; n?: number } }; const f = (c: C) => { const { p: { r = "z" } = {} } = c; return r; }; console.log(f({}), f({ p: { r: "a" } }));
//= z a

//# a default of {} nested in a pattern, two deep and in a callback
type C = { id: number; p?: { r: { q: string; k: number[] }; name: string } };
const cs: C[] = [{ id: 1 }, { id: 2, p: { r: { q: "q", k: [1, 2] }, name: "nm" } }];
console.log(cs.map(({ id, p: { r: { q = "dq", k = [] } = {}, name = "none" } = {} }) => `${id}${q}${k.length}${name}`).join());
for (const { p: { name = `no${cs.length}` } = {} } of cs) console.log(name);
//= 1dq0none,2q2nm
//= no2
//= nm

//# a default of {} nested in a pattern, in an assignment
type C = { p?: { r: string; n?: number } }; const f = (c: C) => { let r: string; ({ p: { r = "z" } = {} } = c); return r; }; console.log(f({}), f({ p: { r: "a" } }));
//= z a

//# a default of {} nested in a pattern, in the positions of arrays and tuples
const f = (l: { r: string; n?: number }[]) => { const [{ r = "z", n = 2 } = {}] = l; return r + n; };
console.log(f([]), f([{ r: "a" }]), f([{ r: "a", n: 1 }]));
const m = new Map<string, { r: string }>([["a", { r: "b" }]]);
let r: string;
({ r = "y" } = m.get("q") ?? {}); console.log(r);
({ r = "y" } = m.get("a") ?? {}); console.log(r);
const g = (l: { r: string }[]) => { let r: string; [{ r = "w" } = {}] = l; return r; };
console.log(g([]), g([{ r: "a" }]));
type Q = [number, { n: number }?]; const tuple = (q: Q) => { const [a, { n = 7 } = {}] = q; return a + n; }; console.log(tuple([1]), tuple([1, { n: 1 }]));
//= z2 a2 a1
//= y
//= b
//= w a
//= 8 2

//# a default of {} nested in a pattern, in assignments of arrays and loops
const l: { p?: { n: number } }[] = [{}]; let n = 0, m = 0; [{ p: { n = 4 } = {} } = {}] = l; [{ p: { n: m = 4 } = {} } = {}] = [] as typeof l; console.log(n, m); let z = 0; for ({ p: { n: z = 6 } = {} } of l) console.log(z); const pr: [number, { n: number }?] = [1]; const [a, { n: y = 7 } = {}] = pr; console.log(a, y);
//= 4 4
//= 6
//= 1 7

//# a default of {} nested in a pattern, an empty array inside it
type C = { p?: { r: { q: string; k: number[] } } }; const f = (c: C) => { const { p: { r: { q = "dq", k = [] } = {} } = {} } = c; return q + k.length; }; console.log(f({}), f({ p: { r: { q: "a", k: [1] } } }));
//= dq0 a1

//# a pattern of x ?? {}, where a key is missing or there
const d: Record<string, { n: number; s: string }> = { a: { n: 1, s: "x" } };
const { n = 7, s = "dflt" } = d["q"] ?? {};
const { n: n2 = 7, s: s2 = "dflt" } = d["a"] ?? {};
console.log(n, s, n2, s2);
const d2: Record<string, { n: number }> = { a: { n: 1 } }; const l: { n: number }[] = [{ n: 2 }]; const { n: n3 = 5 } = l[3] ?? {}; const { n: m = 5 } = l[0] ?? {}; const { n: k = 6 } = l.find(x => x.n > 9) || {}; const { n: j = 6 } = l.find(x => x.n > 1) || {}; const { a: { n: z = 9 } = {} } = d2; const { q: { n: y = 9 } = {} } = d2; console.log(n3, m, k, j, z, y);
//= 7 dflt 1 x
//= 5 2 6 2 1 9

//# a pattern of x ?? {}, x || {} and either arm of a conditional
type P = { n: number; s?: string };
const f = (o: P | undefined | null) => { const { n = 3, s = "d" } = o || {}; return `${n}${s}`; };
const g = (c: boolean, o: P) => { const { n = 3, s = "d" } = c ? {} : o; return `${n}${s}`; };
console.log(f(undefined), f(null), f({ n: 1 }), f({ n: 1, s: "q" }), g(true, { n: 5 }), g(false, { n: 5 }));
//= 3d 3d 1d 1q 3d 5d

//# a pattern of x ?? {}, a class, a union and a type parameter
class K { n = 1; get g(): number { return this.n + 1; } m(): string { return "m"; } }
const f = (k?: K) => { const { n = 3, g = 9 } = k ?? {}; return n + g; };
console.log(f(), f(new K()));
type A = { t: "a"; n: number } | { t: "b"; n: number; x: string };
const tag = (k?: A) => { const { t = "none", n = 0 } = k ?? {}; return `${t}${n}`; };
console.log(tag(), tag({ t: "a", n: 1 }), tag({ t: "b", n: 2, x: "" }));

function g<T extends { n: number }>(t?: T) { const { n = 4 } = t ?? {}; return n; }
console.log(g(), g({ n: 2 }));
//= 12 3
//= none0 a1 b2
//= 4 2

//# level 3 a pattern of x ?? {}, each default is evaluated once and only where it is taken
let c = 0; const next = () => { c++; return "made" + c; };
type P = { n: string; f: () => string };
const f = (o?: P) => { const { n = next(), f = () => "own" } = o ?? {}; return n + f(); };
console.log(f(), f({ n: "a", f: () => "b" }), f(), c);
type S = { get(k: string): { v: string; w: { d: number } } | undefined }; const s: S = { get: k => k === "a" ? { v: "1", w: { d: 2 } } : undefined }; for (const k of ["a", "b"]) { const { v = "none", w: { d = 0 } = {} } = s.get(k) ?? {}; console.log(v, d); } const lz = (): string => { const { v = (() => { throw new Error("required"); })() } = s.get("z") ?? {}; return v; }; try { lz(); } catch (e) { console.log((e as Error).message); }
//= made1own ab made2own 2
//= 1 2
//= none 0
//= required

//# a pattern of x ?? {}, awaited, and undefined or null in the object itself
const f = async (c: boolean, g: () => Promise<{ n: number }>) => { const { n = 3 } = c ? await g() : {}; return n; }; const h = async (g: () => Promise<{ n: number }[]>) => { const [{ n = 8 } = {}] = await g(); return n; }; console.log(await f(true, async () => ({ n: 1 })), await f(false, async () => ({ n: 1 })), await h(async () => []), await h(async () => [{ n: 2 }]));
const nulls = (o?: { n: number | undefined; s: string | null }) => { const { n = 3, s = "d" } = o ?? {}; return `${n} ${s}`; }; console.log(nulls(), nulls({ n: undefined, s: null }), nulls({ n: 1, s: "x" }));
//= 1 3 8 2
//= 3 d 3 null 1 x

//# a pattern of x ?? {}, in an assignment, a loop head and a comma
let q = 0, t = 0; const mk = (): { n: number } | undefined => undefined; const g = (): { n: number } | undefined => ({ n: 2 }); for (({ n: q = 5 } = mk() ?? {}), t = 1; t < 2; t++) console.log(q); ({ n: q = 6 } = g() ?? {}), t = 3; console.log(q); q > 1 && ({ n: q = 8 } = mk() || {}); console.log(q);
//= 5
//= 2
//= 8

//# level 4 A fallback object supplies the value of an assignment pattern
const make = (): { n: number } | undefined => undefined; let n = 0; const kept = ({ n = 5 } = make() ?? {}); console.log(n, kept);
//= 5 {}

//# level 4 An exported array can acquire its item type before export
const items = [];
items.push(1);
console.log(items.length);
export { items };
//= 1

//# a list that a function reads and that is given another type later is refused by TypeScript itself
const l = [];
l.push("a");
const show = (): void => { const s: string[] = l; console.log(s.length); };
l.push(1);
show();
//! TS7034
//! TS7005

//# a function may store an element of the type that the list has
const l = [];
l.push(1);
const add = (): void => { l.push(2); };
add();
console.log(l.map(n => n + 1).join());
//= 2,3

//# A pattern takes an overloaded static method at the type of its place, and one with a default
class C {
    static both(a: number): number;
    static both(a: string): string;
    static both(a: number | string): number | string { return typeof a === "number" ? a + 1 : a + "!"; }
    static add(a: number, b = 5): number { return a + b; }
}
let text: (a: string) => string = a => a;
let one: (a: number) => number = a => a;
({ both: text, add: one } = C);
console.log(text("q"), one(1));
//= q! 6

//# An object with two call signatures is a function that each of them calls
interface F { (): number; (n: number): string }
function call(f: F): string { return f() + f(2); }
function f(): number;
function f(n: number): string;
function f(n?: number): number | string { return n === undefined ? 1 : "n" + n; }
console.log(call(f));
//= 1n2

//# an object without the member is not the union's member that has it, though an `in` test of an `object` or an optional member lists it
function has(o: object): boolean { return "a" in o; }
function opt(o: { readonly a?: unknown; readonly b?: string }): boolean { return o.a === undefined; }
class A { a: unknown = undefined; }
function part(x: { a: unknown } | { b: string }): string { return "a" in x ? "a" + String(x.a) : "b" + x.b; }
const s: { b: string } = { b: "s" };
console.log(opt(s), part({ a: undefined }), part(s), part(new A()), part({ a: null }), has(new A()), has(s));
//= true aundefined bs aundefined anull true false

//# the same of a member that a generic interface declares
interface P<K> { a: K }
const z: P<string> = { a: "z" };
function has(o: object): boolean { return "a" in o; }
function part(x: { a: string } | { b: string }): string { return "a" in x ? "a" + x.a : "b" + x.b; }
console.log(has({ b: "s" }), has(z), part({ a: "q" }), part({ b: "s" }));
//= false true aq bs

//# level 3 A spread of a type parameter's value copies the members that the object has, in their order
function withId<T extends object>(item: T, id: number): T & { id: number } { return { ...item, id }; }
const user = withId({ name: "Ann" }, 7);
console.log(user.name, user.id, "id" in user, user);
const again = withId(user, 8);
console.log(again.id, user.id, Object.keys(again));
interface Row { id: number; note?: string; tags: string[] }
const row: Row = { id: 1, tags: ["a"] };
const moved = withId(row, 2);
moved.tags.push("b");
console.log(moved, row, "note" in moved);
//= Ann 7 true { name: "Ann", id: 7 }
//= 8 7 ["name", "id"]
//= { id: 2, tags: ["a", "b"] } { id: 1, tags: ["a", "b"] } false

//# level 3 A copy of a T is a T: it goes back into the list, and members before the spread are defaults
class Repo<T extends { name: string }> {
  items: (T & { id: number })[] = [];
  add(item: T): T & { id: number } {
    const made = { ...item, id: this.items.length + 1 };
    this.items.push(made);
    return made;
  }
  all(): T[] { const out: T[] = []; for (const item of this.items) out.push(item); return out; }
}
const repo = new Repo<{ name: string; age?: number }>();
repo.add({ name: "A" });
const b = repo.add({ name: "B", age: 2 });
const first = repo.all()[0]!;
console.log(b, "age" in first, Object.keys(first), repo.items.map(item => item.name + item.id));
function clone<T>(x: T): T { return { ...x }; }
const point = { x: 1, y: [2] };
const other = clone(point);
other.x = 5;
console.log(point, other, other.y === point.y);
function filled<T extends object>(x: T): T & { size: number } { return { size: 1, ...x }; }
console.log(filled({ a: 1 }).size, filled({ size: 9 }).size);
//= { name: "B", age: 2, id: 2 } false ["name", "id"] ["A1", "B2"]
//= { x: 1, y: [2] } { x: 5, y: [2] } true
//= 1 9

//# level 4 Spreading an instance cannot promise a generic instance
class P { constructor(public name: string) {} }
function clone<T extends { name: string }>(x: T): T { return { ...x }; }
console.log(clone(new P("a")).name);
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 4 An intersection with a known field cannot reveal every generic key
function names<T extends object>(x: T): string[] { return Object.keys({ ...x, id: 4 }); }
function list<T extends object>(x: T): string[] { const made = { ...x, id: 4 }; return Object.keys(made); }
console.log(list({ a: 1 }), names({ a: 1 }));
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 4 Overwriting one field cannot establish the rest of a generic spread
function f<T extends { name: string }>(x: T): void { const y = { ...x, name: 4 }; console.log(typeof y); }
f({ name: "a" });
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 3 Generic spread copies enumerable methods hidden by a view.
function stamp<T extends object>(x: T): T & { at: number } { return { ...x, at: 1 }; }
const full = { a: 1, greet(): string { return "hi"; } };
const seen: { a: number } = full;
console.log(Object.keys(stamp(seen)).join());
//= a,greet,at

//# level 4 A rest binding and a default still need known keys
type Target = { host: string } | { path: string };
function complete(target: Target): void { const full = { host: 5, ...target }; console.log(full.host); }
complete({ host: "a" });
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# A function that puts its rest arguments behind a value gives the tuple `[string, ...T]`
function tagged<T extends unknown[]>(tag: string, ...rest: T): [string, ...T] { return [tag, ...rest]; }
const [tag, count, open] = tagged("door", 2, true);
console.log(tag, count + 1, open);
const two = tagged("x", "y"); two[1] = "z"; console.log(two, two.length, two[1].toUpperCase(), tagged("none"));
const pair: [number, boolean] = [1, true]; const behind = tagged("p", ...pair); console.log(behind, behind[1] + 1);
const many = [1, 2, 3]; console.log(tagged("m", ...many));
const texts: readonly string[] = tagged("a", "b", "c"); console.log(texts.join("-"));
const mixed = tagged("o", { a: 1 }, undefined, null); console.log(mixed, mixed[1].a, mixed[2] === undefined, mixed[3] === null);
//= door 3 true
//= ["x", "z"] 2 Z ["none"]
//= ["p", 1, true] 2
//= ["m", 1, 2, 3]
//= a-b-c
//= ["o", { a: 1 }, undefined, null] 1 true true

//# A tuple type spreads a type parameter in any place, or two of them
function rotate<A, T extends unknown[]>(a: A, ...rest: T): [...T, A] { return [...rest, a]; }
const turned = rotate(1, "a", true); console.log(turned, turned[2] + 1, turned[0].length);
function join<A extends readonly unknown[], B extends readonly unknown[]>(a: A, b: B): [...A, ...B] { return [...a, ...b]; }
console.log(join([1], ["x"]), join([1, 2], [3]));
function wrap<T extends unknown[]>(...rest: T): { all: [number, ...T]; n: number } { return { all: [rest.length, ...rest], n: rest.length }; }
const w = wrap("a", 2); console.log(w, w.all[1].length + w.all[2]);
class Rows { static of<T extends readonly unknown[]>(k: string, ...r: T): [string, ...T] { return [k, ...r]; } }
console.log(Rows.of("k", 1, "z"));
//= ["a", true, 1] 2 1
//= [1, "x"] [1, 2, 3]
//= { all: [2, "a", 2], n: 2 } 3
//= ["k", 1, "z"]

//# A function that writes to its rest arguments is called with the constraint for them all
function set<T extends unknown[]>(...rest: T): number { rest[0] = "x"; return rest.length; }
console.log(set(1));
//= 1

//# level 4 A rest tuple can be forwarded through generic calls
function count<T extends unknown[]>(...rest: T): number { return rest.length; }
function twice<U extends unknown[]>(...u: U): number { return count(...u) * 2; }
console.log(twice(1, 2));
//= 4

//# level 4 A generic tuple keeps the length of its rest
function size<T extends unknown[]>(t: [string, ...T]): number { const [, ...rest] = t; return rest.length; }
console.log(size(["s", 1, true]));
//= 2

//# a pattern takes an object or the empty literal that stands for a missing one
type P = { n: number; s: string };
const m = new Map<string, P>([["a", { n: 1, s: "x" }]]);
for (const k of ["a", "b"]) { const { n = 3, s = "d" } = m.get(k) ?? {}; console.log(n, s); }
class C { constructor(readonly n: number) {} }
const f = (o?: C): number => { const { n = 7 } = o ?? {}; return n; };
let n = 0; const g = (o?: P): number => { ({ n = 5 } = o ?? {}); return n; };
const h = (o?: P): number | undefined => (o ?? {}).n;
const size = (l?: number[]): number => { const { length = 9 } = l ?? {}; return length; };
console.log(f(), f(new C(2)), g(), g({ n: 4, s: "" }), h(), h({ n: 6, s: "" }), size(), size([1]));
const v = <T>(o: { v: T } | undefined, d: T): T => { const { v: got = d } = o ?? {}; return got; };
console.log(v(undefined, 1), v({ v: "t" }, "d"));
//= 1 x
//= 3 d
//= 7 2 5 4 undefined 6 9 1
//= 1 t

//# a default inside a pattern has only the members that it writes
type P = { n: number; s: string };
const none: { p?: P } = {}, some: { p?: P } = { p: { n: 1, s: "x" } }, l: P[] = [];
for (const o of [none, some]) { const { p: { n = 3, s = "d" } = {} } = o; console.log(n, s); }
for (const o of [none, some]) { const { p: { n = 3, s } = { s: "e" } } = o; console.log(n, s); }
const [{ n: first = 4 } = {}] = l;
let n = 0, s = "";
({ p: { n = 5, s } = { s: "f" } } = none);
console.log(first, n, s);
[{ n = 6 } = {}] = l;
console.log(n);
//= 3 d
//= 1 x
//= 3 e
//= 1 x
//= 4 5 f
//= 6

//# a default for a property that the members of a union declare at object types of their own
type A = { k: 1; p?: { v: number } }; type B = { k: 2; p?: { v: number; z: string } };
const name = (w: A | B): number => { const { p = { v: 9 } } = w; return p.v; };
const taken = ({ p = { v: 9 } }: A | B): number => p.v;
const inner = (w: A | B): number => { const { p: { v } = { v: 9 } } = w; return v; };
const assigned = (w: A | B): number => { let p: { v: number }; ({ p = { v: 9 } } = w); return p.v; };
for (const f of [name, taken, inner, assigned]) console.log(f({ k: 1 }), f({ k: 1, p: { v: 2 } }), f({ k: 2, p: { v: 3, z: "" } }));
class P { constructor(readonly q?: { v: number }) {} } class Q { constructor(readonly q: { v: number; z: string }) {} }
const g = (w: P | Q): number => { const { q = { v: 9 } } = w; return q.v; }; console.log(g(new P()), g(new Q({ v: 2, z: "" })));
//= 9 2 3
//= 9 2 3
//= 9 2 3
//= 9 2 3
//= 9 2

//# level 3 object rest of one of several instantiations of a generic object type
type F<T> = { v: T; k: string };
interface G<T> { v: T[]; w?: G<T>; k: string }
const f = (x: F<number> | F<string> | F<boolean>) => { const { k, ...r } = x; return r.v; };
const g = ({ k, ...r }: G<number> | G<string>): string => `${k}${r.v.length}${r.w?.v.length ?? "-"}`;
const n = (x: F<F<number>> | F<F<string>>) => { const { k, ...r } = x; return r.v.v; };
const l = (x: F<"a"> | F<"b">) => { const { k, ...r } = x; return r.v; };
const mk = <T>(v: T): F<T> => ({ v, k: "" });
console.log(f({ v: 1, k: "" }), f({ v: "a", k: "" }), f({ v: true, k: "" }), f(mk(2)), f(mk("m")));
const one: G<number> = { v: [1], k: "x", w: { v: [], k: "" } }, two: G<string> = { v: ["a", "b"], k: "y" };
console.log(g(one), g(two));
console.log(n({ v: mk(1), k: "" }), n({ v: mk("s"), k: "" }), l({ v: "a", k: "" }), l({ v: "b", k: "" }));
//= 1 a true 2 m
//= x10 y2-
//= 1 s a b

//# level 3 one of several instantiations of a generic object type, spread, printed and read by a key
type F<T> = { v: T; k: string };
const spread = (x: F<number> | F<string>) => ({ ...x, z: 0 }).v;
const rest = (x: F<number> | F<string>) => { const { k, ...r } = x; return r; };
const keyed = (x: F<number> | F<string>, n: "v" | "k") => x[n];
const l: (F<number> | F<string>)[] = [{ v: 1, k: "x" }, { v: "a", k: "y" }];
for (const x of l) console.log(spread(x), keyed(x, "v"), keyed(x, "k"), x);
console.log(l, rest(l[0]!), rest(l[1]!));
//= 1 1 x { v: 1, k: "x" }
//= a a y { v: "a", k: "y" }
//= [{ v: 1, k: "x" }, { v: "a", k: "y" }] { v: 1 } { v: "a" }

//# level 2 Refused for accessing an object through `any` or `unknown` — an assertion to another instantiation of a generic object type
type F<T> = { v: T; k: string };
const given: F<string> = { v: "a", k: "" }, any: unknown = given;
const f = (): F<number> => any as F<number>;
console.log((any as F<string>).v);
f();
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.

//# level 2 Refused for defining a class inside a function — a pattern renames a parameter property in a class inside a function
class V<X> { constructor(public a: X, readonly b?: { n: number }) {} }
function run(): void {
  const v = new V(1, { n: 2 });
  class C {
    m(o: V<number>): number { const { a: got, b: { n: deep } = { n: 7 } } = o; return got + deep; }
    p({ a: got, ...rest }: V<string>): string { return got + (rest.b?.n ?? "-"); }
    each(l: V<number>[]): number { let sum = 0; for (const { a: got } of l) sum += got; return sum; }
  }
  console.log(new C().m(v), new C().m(new V(1)), new C().p(new V("s")), new C().each([v, v]));
}
run();
const E = class { m({ a: got }: V<number>): number { return got; } };
console.log(new E().m(new V(9)));
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# level 3 a plain object type that shares the interface of a generic one, printed, spread and taken apart
type F<T> = { v: T; k: string };
type P = { v: number; k: string } | { v: string; k: string };
const wrap = <T>(v: T): F<T> => ({ v, k: "" });
console.log(wrap(1).v, wrap("a").v);
const rest = (x: P) => { const { k, ...r } = x; return r.v; };
const spread = (x: P) => ({ ...x, z: 1 }).v;
console.log(rest({ v: 1, k: "" }), rest({ v: "a", k: "" }), spread({ v: 2, k: "" }), spread({ v: "b", k: "" }));
for (const w of [{ v: 1 }, { v: "x" }]) console.log(w);
//= 1 a
//= 1 a 2 b
//= { v: 1 }
//= { v: "x" }

//# level 3 a union whose members differ in one that is absent or an object, spread and taken apart
type L = { data: { n: number }; k: string } | { data: null; k: string };
type U = { data: number[] } | { data: undefined };
type D = { data: { a: { n: number } } } | { data: { a: null } };
const step = (l: L): L => ({ ...l });
const left = (l: L) => { const { k, ...r } = l; return r.data; };
const list = (l: U): U => ({ ...l });
const deep = (l: D): D => ({ ...l });
console.log(step({ data: null, k: "" }).data === null, step({ data: { n: 1 }, k: "" }).data?.n);
console.log(left({ data: null, k: "" }) === null, left({ data: { n: 2 }, k: "" })?.n);
console.log(list({ data: undefined }).data === undefined, list({ data: [1] }).data?.length);
console.log(deep({ data: { a: null } }).data.a === null, deep({ data: { a: { n: 3 } } }).data.a?.n);
//= true 1
//= true 2
//= true 1
//= true 3

//# level 3 two unions, one with a member of null and one with undefined, are spread each at its own type
type L = { data: { n: number } } | { data: null };
type U = { data: number[] } | { data: undefined };
const step = (l: L): L => ({ ...l });
const list = (l: U): U => ({ ...l });
console.log(step({ data: null }).data, list({ data: undefined }).data);
//= null undefined

//# a pattern over a union of tuples, of which one ends before a place
const l = [4, 0].map(n => n > 0 ? ["a", n] as const : ["b"] as const); for (const [k, n] of l) console.log(k, n ?? "-");
type E = readonly ["n", number] | readonly ["pair", number, string] | readonly ["z"] | readonly ["o", { k: number }]; const es: E[] = [["n", 1], ["pair", 2, "t"], ["z"], ["o", { k: 4 }]];
for (const [k, v, w = "dflt"] of es) console.log(k, typeof v, w);
const f = ([k, v]: E): string => k + (v === undefined ? "?" : typeof v); console.log(es.map(f).join());
const g = (x: [number] | [number, number]): number => { const [a, b] = x; return a + (b ?? 10); }; console.log(g([1]), g([1, 2]));
const h = (x: [number] | [number, number]): number => { const [a, b = 7] = x; return a + b; }; console.log(h([1]), h([1, 2]));
let p = 0, q: number | undefined; const y = [[1], [2, 3]] as ([number] | [number, number])[]; for ([p, q] of y) console.log(p, q);
//= a 4
//= b -
//= n number dflt
//= pair number t
//= z undefined dflt
//= o object dflt
//= nnumber,pairnumber,z?,oobject
//= 11 3
//= 8 3
//= 1 undefined
//= 2 3

//# a position that one tuple of a union does not have
const x = [[1], [2, 3]] as ([number] | [number, number])[]; for (const e of x) console.log(e[1], e.length, e[1] ?? "none", e[1] === undefined);
const y = [["s"], ["t", 3]] as ([string] | [string, number])[]; for (const e of y) console.log(e[1], e[0], e?.[1]);
const w: [string, number?] = ["w"]; console.log(w[1], w[1] ?? 0);
//= undefined 1 none true
//= 3 2 3 false
//= undefined s undefined
//= 3 t 3
//= undefined 0

//# level 3 the rest of a record over an enum of numbers, over numbers and over names with a dash
enum N { One, Two, Three }
const names: Record<N, string> = { [N.One]: "a", [N.Two]: "b", [N.Three]: "c" }; const { [N.One]: o, ...r } = names;
const { 1: x, ...s } = { 1: "a", 2: "b" } as Record<1 | 2, string>;
const { "a-b": y, ...t } = { "a-b": 1, "c-d": 2 } as Record<"a-b" | "c-d", number>;
console.log(o, r[N.Two], r[N.Three], Object.keys(r).join(), x, s[2], y, t["c-d"]);
//= a b c 1,2 a b 1 2

//# The default [] or {} in the pattern of a loop
interface Size { width?: number; unit?: string }
interface Row { tags?: string[]; size?: Size; pair: [number, number[]?] }
const rows: Row[] = [{ pair: [1] }, { tags: ["x", "y"], size: { width: 4 }, pair: [2, [7]] }];
for (const { tags = [], size = {}, pair: [n, more = []] } of rows) {
  tags.push("q");
  size.unit = "mm";
  console.log(tags.join(""), size.width, n, more.length);
}
for (const [i, { size: { width = 9 } = {} }] of rows.entries()) console.log(i, width);
let tags: string[], w: number;
for ({ tags = [], size: { width: w = 8 } = {} } of rows) console.log(tags.length, w);
const pair: [string, number[]?] = ["p"];
const [k, t = []] = pair;
t.push(1);
console.log(k, t.length);
//= q undefined 1 0
//= xyq 4 2 1
//= 0 9
//= 1 4
//= 0 8
//= 3 4
//= p 1

//# A default for a pattern inside the pattern of an assignment
interface Row { q: [number, { z?: number }?]; o?: { r?: { s?: number } } }
const rows: Row[] = [{ q: [1] }, { q: [2, { z: 3 }], o: { r: { s: 5 } } }];
let n: number, z: number | undefined;
for (const row of rows) {
  ({ q: [n, { z = 8 } = {}] } = row);
  console.log(n, z);
  ({ q: [n, { z } = { z: 1 }] } = row);
  console.log(n, z);
  ({ o: { r: { s: z = 7 } = {} } = {} } = row);
  console.log(z);
}
//= 1 8
//= 1 1
//= 7
//= 2 3
//= 2 3
//= 5

//# level 4 The asserted optional size is missing from both shared source types
// spec: CMP-HIL-006(1,12)
interface Narrow { a: number }
interface Wide { a: number; b: number }
interface Sized { a: number; size?: string }
function tag<T extends object>(item: T): T & { size: number } { return { ...item, size: 7 }; }
console.log(tag({ a: 1, b: 2 }).size);
const narrow: Narrow = { a: 3 };
const wide: Wide = { a: 4, b: 5 };
const one = narrow as Sized, two = wide as Sized;
console.log(one.size, two.a);
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Keeping a narrowed object type while another reference can change it is not in Caldril at level 4. The source type is 'Narrow' and the destination is 'Sized' at 'size'. Use a readonly view with stable member types.
//! Keeping a narrowed object type while another reference can change it is not in Caldril at level 4. The source type is 'Wide' and the destination is 'Sized' at 'size'. Use a readonly view with stable member types.

//# level 3 A tagged copy keeps its own size separate from the two shared views
// spec: CMP-HIL-006(1,12)
interface Narrow { size?: string; a: number }
interface Wide { size?: string; a: number; b: number }
interface Sized { a: number; size?: string }
function tag<T extends object>(item: T): T & { size: number } { return { ...item, size: 7 }; }
console.log(tag({ a: 1, b: 2 }).size);
const narrow: Narrow = { a: 3 };
const wide: Wide = { a: 4, b: 5 };
const one = narrow as Sized, two = wide as Sized;
console.log(one.size, two.a);
//= 7
//= undefined 4

//# level 3 a method read as a value is the function that the property held then
// spec: CMP-HIL-014(1)
interface Button { click(): string }
const source = { click: (): string => "old" };
const button: Button = source;
const saved = button.click;
const { click } = button;
source.click = () => "new";
console.log(saved(), click(), button.click());
class Save { constructor(public click: () => string) {} }
const save = new Save(() => "one"), seen: Button = save, kept = seen.click;
save.click = () => "two";
console.log(kept(), [1].map(seen.click).join());
class Real { n = 1; click(): string { return `real ${this.n}`; } }
const real = new Real(), shown: Button = real, detached = shown.click;
real.n = 2;
try { console.log(detached()); } catch (e) { console.log(e instanceof TypeError); }
console.log(shown.click());
//= old old new
//= one two
//= true
//= real 2

//# level 3 and so with arguments, a result that is dropped, and a method that may be absent
interface Port { send(to: string, times?: number): string; log(...parts: string[]): void; close?(code: number): void }
const port = { send: (to: string, times: number = 1): string => `a ${to} ${times}`, log: (...parts: string[]): void => { console.log("a", parts.join()); }, close: (code: number): void => { console.log("a", code); } };
const p: Port = port;
const send = p.send, log = p.log, close = p.close;
port.send = (to) => `b ${to}`; port.log = () => { console.log("b"); }; port.close = () => { console.log("b"); };
console.log(send("x"), send("y", 2), p.send("z"));
log("1", "2"); p.log("1");
close?.(3); p.close?.(3);
const none: Port = { send: (to) => to, log: () => {} };
console.log(none.close === undefined);
//= a x 1 a y 2 b z
//= a 1,2
//= b
//= a 3
//= b
//= true

//# level 3 and so in generic code, for a generic class and for a getter
interface Src<T> { get(): T; put(x: T): void }
class Cell<T> { constructor(private v: T) {} get = (): T => this.v; put = (x: T): void => { this.v = x; }; }
function first<T>(s: Src<T>, change: () => void): T { const get = s.get; change(); return get(); }
const c = new Cell(1), d = new Cell("a");
console.log(first(c, () => { c.get = () => 2; }), c.get(), first(d, () => { d.get = () => "b"; }), d.get());
function held<S extends Src<number>>(s: S, change: () => void): number { const get = s.get; change(); return get(); }
const e = new Cell(5);
console.log(held(e, () => { e.get = () => 6; }), e.get());
class Counting { n = 0; get click(): () => string { this.n++; return () => `n${this.n}`; } }
const counting = new Counting(), one: { click(): string } = counting, read = one.click;
console.log(counting.n, read(), read());
//= 1 2 a b
//= 5 6
//= 1 n1 n1

//# level 3 and so for an object of a library, and for one that a library reads
import { change, made, later, type Button } from "Buttons/buttons.ts";
const b: Button = made(), saved = b.click;
change(b);
console.log(saved(), b.click());
const own = { click: (): string => "own" };
console.log(later(own, () => { own.click = () => "other"; }), own.click());
//@ Buttons/buttons.ts
export interface Button { click(): string }
const source = { click: (): string => "old" };
export function made(): Button { return source; }
export function change(b: Button): void { source.click = () => "new"; }
export function later(b: Button, act: () => void): string { const read = b.click; act(); return read(); }
//= old new
//= own other

//# level 3 and so for a union, an absent object, a nested read, and a function that throws or waits
interface A { readonly k: "a"; run(n: number): number }
interface B { readonly k: "b"; run(n: number): number }
const one = { k: "a" as const, run: (n: number): number => n + 1 };
function take(x: A | B): (n: number) => number { return x.run; }
const run = take(one);
one.run = (n) => n + 100;
console.log(run(1), take(one)(1));
interface Job { act(): Promise<number>; fail(): never | string }
const job = { act: async (): Promise<number> => 1, fail: (): string => { throw new Error("first"); } };
const j: Job | undefined = [job as Job][0];
const act = j?.act, fail = j?.fail;
job.act = async () => 2; job.fail = () => "second";
console.log(await act?.(), await j?.act());
try { fail?.(); } catch (e) { console.log(e instanceof Error ? e.message : "?"); }
let made = 0;
function next(): Job { made++; return job; }
const once = next().fail;
console.log(once(), made);
//= 2 101
//= 1 2
//= first
//= second 1

//# level 2 Refused for assuming a spread of open types satisfies their intersection — { ...a, ...b } of two type parameters
function merge<A extends object, B extends object>(a: A, b: B): A & B { return { ...a, ...b }; }
function outer<A extends object, B extends object>(a: A, b: B): A & B { return merge(a, b); }
const m = merge({ x: 1 }, { y: "s" }); console.log(m.x, m.y, m, outer({ a: 1 }, { b: [2] }));
console.log(merge({ x: 1, y: 2 }, { y: 3, z: 4 }), merge({}, { a: 1 }), merge({ a: 1 }, {}), merge(merge({ x: 1 }, { y: "s" }), { z: true }));
const o: { p: number; q?: string } = { p: 1 }; console.log(merge({ a: 1 }, o), merge(o, { a: 1 }), merge({ a: 1 }, { ...o, q: "s" }));
type T = { x: number; y: number }; const t: T = { y: 1, x: 2 }; console.log(merge(t, { z: 1 }), merge({ z: 1 }, t), merge({ y: 5 }, t));
type U = { k: "a"; x: number } | { k: "b"; y: string };
const us: U[] = [{ k: "a", x: 1 }, { k: "b", y: "s" }]; for (const u of us) console.log(merge(u, { z: 1 }));
function late<A extends { n: number }, B extends object>(a: A, f: () => B): A & B { return { ...a, ...f() }; }
const a = { n: 1 }; console.log(late(a, () => { a.n = 9; return { z: 1 }; }), a);
//! Assuming a spread of open types satisfies their intersection is not in Caldril at level 2. Name the combined fields explicitly and resolve overlapping keys.
//! Assuming a spread of open types satisfies their intersection is not in Caldril at level 2. Name the combined fields explicitly and resolve overlapping keys.

//# level 2 Refused for assuming a spread of open types satisfies their intersection — a base object of a type parameter and what generic code made beside it
type Reads<T> = { readonly [K in keyof T]: () => T[K] };
function make<B extends object, T extends object>(base: B, reads: Reads<T>): B & T {
    const out: Partial<T> = {};
    for (const k in reads) out[k] = reads[k]();
    return { ...base, ...(out as T) };
}
const r = make({ id: 1, tags: ["a"] }, { a: () => "x", b: () => [1, 2] });
console.log(r, make(r, { c: () => true }));
//! Assuming a spread of open types satisfies their intersection is not in Caldril at level 2. Name the combined fields explicitly and resolve overlapping keys.

//# a member of both spreads has one type
function merge<A extends object, B extends object>(a: A, b: B): A & B { return { ...a, ...b }; }
merge({ v: 1, w: 1 }, { v: "s" });
//! Assuming a spread of open types satisfies their intersection is not in Caldril at level 4. Name the combined fields explicitly and resolve overlapping keys.

//# a member written beside the spread has the type that the object's own has
function withId<T extends object>(value: T): T & { id: number } { return { ...value, id: 7 }; }
withId({ id: "x", a: 1 });
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 2 Refused for assuming a spread of open types satisfies their intersection — a copy that is seen at a type without all its members keeps them beside another spread
function merge<A extends object, B extends object>(a: A, b: B): A & B { return { ...a, ...b }; }
const m = merge({ x: 1 }, { y: 2 }); const n: { x: number } = m;
const all = merge(n, { z: 1 }); console.log(all.x, all.z, Object.keys(all).join(), all);
//! Assuming a spread of open types satisfies their intersection is not in Caldril at level 2. Name the combined fields explicitly and resolve overlapping keys.

//# level 3 alone A class, a generic async function and a map use copies of a type parameter and tuples with its elements together
class Repo<T extends { id: number }> {
  rows: T[] = [];
  add(row: T): T { const kept: T = { ...row }; this.rows.push(kept); return kept; }
  stamped(): (T & { at: number })[] { return this.rows.map((row, i) => ({ ...row, at: i })); }
}
const repo = new Repo<{ id: number; tag?: string }>();
const given: { id: number; tag?: string } = { tag: "x", id: 1 };
repo.add(given); repo.add({ id: 2 }); given.id = 9;
for (const row of repo.stamped()) console.log(row.id, row.at, "tag" in row, Object.keys(row as { id: number; tag?: string }).join());
console.log(repo.rows[0]);
async function load<T extends object>(get: () => Promise<T>): Promise<T & { ok: boolean }> { const v = await get(); return { ...v, ok: true }; }
void load(async () => ({ n: 1 })).then(v => console.log(v, v.n + 1));
function tag<T extends unknown[]>(k: string, ...r: T): [string, ...T] { return [k, ...r]; }
const by = new Map([tag("a", 1), tag("b", 2)]); console.log(by.get("b"));
//= 1 0 true tag,id,at
//= 2 1 false id,at
//= { tag: "x", id: 1 }
//= 2
//= { n: 1, ok: true } 2

//# level 3 A value of an `A & B` is written through one part, and a tagged union of generic code gives way to nothing
function assign<A extends object, B extends object>(both: A & B, use: (v: A & B) => void): A { use(both); return both; }
const r = assign<{ a: number }, { b?: string }>({ a: 1 }, v => { v.b = "set"; }); console.log(r, (r as { a: number; b?: string }).b);
type Load<T> = { kind: "ok"; value: T } | { kind: "no"; why: string } | undefined;
function show<T>(l: Load<T>): string { const x = { kind: "none", ...l }; return Object.keys(x).join() + ":" + x.kind; }
console.log(show({ kind: "ok", value: 1 }), show<number>(undefined), show<string>({ kind: "no", why: "w" }));
//= { a: 1, b: "set" } set
//= kind,value:ok kind:none kind,why:no

//# level 3 an object rest of which no member is left is spread and copies nothing
const { a, b, ...r } = { a: 1, b: 2 }; console.log([{ ...r, k: 1 }, { ...r, k: 2 }], a, b);
const f = ({ cls, ...rest }: { cls: string }) => ({ ...rest, tag: cls }); console.log(f({ cls: "x" }));
const d: Record<string, number> = { ...r, q: 1 }; console.log(d);
//= [{ k: 1 }, { k: 2 }] 1 2
//= { tag: "x" }
//= { q: 1 }

//# an assignment pattern gives a variable the empty list as its default
type R = { t?: string[]; p?: { u?: number[] } }; let t: string[], u: number[]; const o: R = {};
({ t = [], p: { u = [] } = {} } = o); t.push("a"); u.push(1); console.log(t, u);
for ({ t = [] } of [o, { t: ["z"] } as R]) console.log(t); for (const { t: v = [] } of [o]) console.log(v);
//= ["a"] [1]
//= []
//= ["z"]
//= []

//# level 3 alone An object with known members is copied beside the value of a type parameter: a layer that adds to a context
type Base = { readonly path: string };
class Builder<Adds extends object> {
  constructor(private readonly adds: (context: Base) => Adds) {}
  handle(handler: (context: Base & Adds) => string): (context: Base) => string { return c => handler({ ...c, ...this.adds(c) }); }
}
const route = new Builder(c => ({ user: "ann", depth: c.path.split("/").length })).handle(c => `${c.user} at ${c.path}, depth ${c.depth} ${"user" in c}`);
console.log(route({ path: "/a/b" }));
const hidden = { path: "/h", secret: 1 };
console.log(route(hidden));
console.log(new Builder(() => ({ path: "own", n: 1 })).handle(c => c.path + c.n)({ path: "/a" }));
console.log(new Builder(() => ({})).handle(c => c.path)({ path: "/e" }));
const run = async <C extends object>(mw: (c: Base) => Promise<C>, handler: (c: Base & C) => string, c: Base): Promise<string> => handler({ ...c, ...(await mw(c)) });
console.log(await run(async c => ({ user: "bob" + c.path }), ({ user, path }) => user + " " + path, { path: "/x" }));
//= ann at /a/b, depth 3 true
//= ann at /h, depth 2 true
//= own1
//= /e
//= bob/x /x

//# level 2 Refused for declaring getters or setters in object literals — The object written last wins, its members are read once and after those of the first, and `{}` can be the argument
type Named = { readonly path: string; readonly n: number };
function under<A extends object>(c: Named, a: A): A & Named { return { ...a, ...c }; }
const r = under({ get path(): string { console.log("path"); return "g"; }, get n(): number { console.log("n"); return 4; } }, { get z(): number { console.log("z"); return 1; } });
console.log(r.z, r.path, r.n, "path" in r);
console.log(under({ path: "new", n: 2 }, { z: 1, path: "old" }));
function tag<T extends object>(item: T): T & { id: number } { return { ...item, id: 7 }; }
console.log(tag({}).id);
const plain: { id: number } = { id: 3 };
console.log(plain.id, tag(plain).id, tag({ name: "a" }).name);
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# level 3 The rest and the spread of one of two instantiations of an object type
type F<T> = { v: T; k: string; o?: T };
const rest = (x: F<number> | F<string>) => { const { k, ...r } = x; return r; };
console.log(rest({ v: 1, k: "" }).v, rest({ v: "s", k: "", o: "t" }).o, rest({ v: 2, k: "" }).o);
const spread = (x: F<number> | F<string>) => { const y = { ...x, z: 1 }; return y.v; };
console.log(spread({ v: 1, k: "" }), spread({ v: "s", k: "" }));
const placed = (x: F<number> | F<string>): { v: number | string; k: string; o?: number | string; z: number } => ({ ...x, z: 1 });
console.log(placed({ v: 1, k: "" }).v, placed({ v: "s", k: "" }).v);
//= 1 t undefined
//= 1 s
//= 1 s

//# level 3 The copy of an object without members is another one
function copy<T extends object>(item: T): T { return { ...item }; }
const none = {};
console.log(copy(none), copy(none) === none, copy({ a: 1 }).a);
//= {} false 1

//# The default of an assignment pattern is made for the variable that takes it
let b = true, x: unknown, n: string | undefined;
const make = (k: boolean) => { b = k; ({ x = b ? new Map([["k", 1]]) : "s" } = { x: n }); return x; };
console.log(make(true), make(false)); n = "given"; console.log(make(true));
//= Map(1) { "k" => 1 } s
//= given

//# a default for a member that the types of a union declare as different objects
type A = { k: 1; p?: { v: number } };
type B = { k: 2; p?: { v: number; z: string } };
const named = (w: A | B): number => { const { p = { v: 9 } } = w; return p.v; };
const nested = (w: A | B): number => { const { p: { v } = { v: 9 } } = w; return v; };
const assigned = (w: A | B): number => { let p: { v: number }; ({ p = { v: 9 } } = w); return p.v; };
for (const f of [named, nested, assigned])
    console.log(f({ k: 1 }), f({ k: 1, p: { v: 2 } }), f({ k: 2, p: { v: 3, z: "" } }));
//= 9 2 3
//= 9 2 3
//= 9 2 3

//# level 3 a rest without members is spread into an object
const tagged = ({ cls, ...rest }: { cls: string }) => ({ ...rest, tag: cls });
const { a, ...r } = { a: 1 };
const o = { b: 2, ...r };
console.log(tagged({ cls: "x" }).tag, Object.keys(tagged({ cls: "y" })).join(), a, o.b);
//= x tag 1 2

//# level 3 the rest of literals of two shapes, of which one has a list, an object or a function
for (const x of [{ a: 1 }, { a: 3, c: [1, 2] }]) { const { a, ...r } = x; console.log(a, r.c?.length, "c" in r); }
for (const x of [{ p: 1 }, { p: 3, q: { d: 1 } }]) { const { p, ...r } = x; console.log(p, r.q?.d); }
for (const x of [{ e: 1 }, { e: 3, f: () => 4 }]) { const { e, ...r } = x; console.log(e, "f" in r); }
//= 1 undefined false
//= 3 2 true
//= 1 undefined
//= 3 1
//= 1 false
//= 3 true

//# level 3 each value that a callback's rest tuple gets is held at the type of its own position
class P { x = 1; get(): number { return this.x; } }
console.log([new P()].map((...a: [{ readonly get: () => number }, number]) => a[0].get() + a[1]).join());
console.log([[new P()]].map((...[r, i]: [readonly { readonly x: number | string }[], number]) => r.map((e) => e.x).join() + i).join());
const fs = [(x: number) => x + 1]; console.log(fs.map((...[f, i]: [(x: 1) => number | string, number]) => `${f(1)}${i}`).join());
const vs = [{ a: 1, b: 2 }]; vs.forEach((...[o, i, all]: [{ readonly a: number | string }, number, readonly { readonly b: number }[]]) => console.log(o.a, i, all[0].b));
new Map<string, { a: number }>([["k", { a: 1 }]]).forEach((...[v, k]: [{ readonly a: number | string }, string]) => console.log(v.a, k));
//= 1
//= 10
//= 20
//= 1 0 2
//= 1 k

//# a type with a literal that a call infers, beside the same type with the literal's primitive
const v = <T>(o: { v: T } | undefined, d: T): T => { const { v: got = d } = o ?? {}; return got; };
type A = { k: 1; p?: { v: number } };
type B = { k: 2; p?: { v: number; z: string } };
const named = (w: A | B): number => { const { p = { v: 9 } } = w; return p.v; };
console.log(v(undefined, 1), named({ k: 1 }), named({ k: 1, p: { v: 2 } }), named({ k: 2, p: { v: 3, z: "" } }));
//= 1 9 2 3

//# level 2 Refused for asserting an object type without a distinguishing tag — a copy of an object that lacks a member, over members of the same and of another type
type Opts = { x: number; y: number };
const text = { x: "a", z: 1 }, opts: Opts = { x: 4, y: 5 }, part = {} as Opts;
const c = { ...text, ...opts };
console.log(c.x + c.z);
part.y = 7;
const base: { x: number; z: number } = { x: 3, z: 0 };
console.log({ ...base, ...part }, { ...opts, ...part }, { ...part, ...opts });
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 2 Refused for asserting an object type without a distinguishing tag — a copy of an object that lacks a member, over a member of another type, traps
const text = { x: "a", z: 1 }, part = {} as { x: number };
const c = { ...text, ...part };
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 3 a spread of a union is made for a place that takes any value
type U = { k: "a"; n: number } | { k: "b"; s: string };
const l: U[] = [{ k: "a", n: 1 }, { k: "b", s: "t" }];
for (const u of l) console.log({ ...u, c: 3 });
const show = (x: unknown): void => console.log(x);
const f = (b: boolean): { a: number } | { a: string } => b ? { a: 1 } : { a: "x" };
show({ ...f(false), c: 3 }); show({ c: 3, ...f(true) });
const w: unknown = { ...l[1]! };
if (typeof w === "object" && w !== null && "s" in w) console.log(w.s);
const m = new Map<string, unknown>([["a", { ...f(false) }]]); console.log(m.get("a"), [{ ...f(true) }]);
//= { k: "a", n: 1, c: 3 }
//= { k: "b", s: "t", c: 3 }
//= { a: "x", c: 3 }
//= { c: 3, a: 1 }
//= t
//= { a: "x" } [{ a: 1 }]

//# a default `{}` in a loop's pattern is made as the member that it stands for
type O = { a?: number; b?: string };
const l: { t?: O }[] = [{}, { t: { a: 1 } }];
for (const { t = {} } of l) console.log(t.a ?? "-", t.b ?? "-", t);
for (const { t: { a = 5 } = {} } of l) console.log(a);
const rows: [string, O?][] = [["x"], ["y", { b: "z" }]];
for (const [name, o = {}] of rows) console.log(name, o.b ?? "-");
const d: { t?: Record<string, number> }[] = [{}, { t: { a: 1 } }];
for (const { t = {} } of d) console.log(Object.keys(t).length);
let u: O; for ({ t: u = {} } of l) console.log(u.a ?? "-");
let t: O; for ({ t = {} } of l) console.log(t.a ?? "-");
//= - - {}
//= 1 - { a: 1 }
//= 5
//= 1
//= x -
//= y z
//= 0
//= 1
//= -
//= 1
//= -
//= 1

//# level 4 A union rest cannot assume the members of a different object type
interface R { a?: number; b?: string; z?: number }
function f(v: { q: number; a: number } | { q: number; b: string }): R { const { q, ...r } = v; return { z: q, ...r }; }
console.log(f({ q: 1, b: "x" }).b);
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 4 An assertion on an alias cannot make an undeclared field writable
// spec: CMP-HIL-006(1,12)
const s: { a: number; b: string } = { a: 2, b: "x" };
function f(v: { a: number } | { c: string }): number { return "a" in v ? v.a : 0; }
const o: { a: number } = { a: 1 }; const t = o as { a: number; b?: string }; t.b = "set"; console.log(f(s), t.a, t.b);
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is '{ a: number; }' and the destination is '{ a: number; b?: string | undefined; }' at 'b'. Write through the original type or make a separate copy.

//# level 4 An alias can set a field already declared as optional
// spec: CMP-HIL-006(1,12)
const s: { a: number; b: string } = { a: 2, b: "x" };
function f(v: { a: number } | { c: string }): number { return "a" in v ? v.a : 0; }
const o: { a: number; b?: string } = { a: 1 }; const t = o as { a: number; b?: string }; t.b = "set"; console.log(f(s), t.a, t.b);
//= 2 1 set

//# level 2 Refused for exposing a class accessor as a data property — a copy beside a value of a type parameter stops where only the object's class has a member that it must have
type Named = { readonly path: string };
class G { get path(): string { return "g"; } }
function under<A extends object>(c: Named, a: A): A & Named { return { ...a, ...c }; }
console.log(under(new G(), { z: 1 }).path);
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'G' and the destination is 'Named' at 'path'. Declare the accessor in the exposed type.

//# level 3 rest tuples of callbacks beside copies, untyped lists and members written step by step
const l = []; l.push({ a: 1, k: { z: 1 } }); const m = []; m.push({ k: { w: 2 } });
console.log([...l, ...m].map((...[o, i]: [{ readonly k?: { readonly z?: number; readonly w?: number } }, number]) => `${o.k?.z ?? "-"}${o.k?.w ?? "-"}${i}`).join());
class Tally<T> { n?: number; constructor(readonly v: T) {} add(): number { this.n ??= 0; this.n += 2; return this.n; } }
const t = new Tally("x"); const adds: { readonly add: () => number; readonly v: string } = t; const none: string[] = [].slice(); none.push(adds.v);
console.log(adds.add() + adds.add(), t.n, none, [{ v: t.v, n: t.n }].map((...a: [{ readonly n?: number; readonly v: string }]) => a[0].v + a[0].n));
//= 1-0,-21
//= 6 4 ["x"] ["x4"]

//# the names of a value of one of several classes are those of its own class
class Ant { legs = 6; wings?: number; }
class Bee extends Ant { hum = 1; }
class Box<T> { constructor(public held: T) {} }
const names = (v: Ant | Bee | Box<number> | Box<string>) => Object.keys(v).join();
console.log(names(new Ant()), names(new Bee()), names(new Box(1)), names(new Box("s")));
function each(o: Ant | Box<number>) { let r = ""; for (const k of Object.keys(o)) r += k; return r; }
console.log(each(new Ant()), each(new Box(2)));
//= legs,wings legs,wings,hum held held
//= legswings held

//# level 3 A copy that a place takes at fewer members than its literal has keeps them all
const wide = { b: 1, a: 2 }; let p: { a: number };
p = { ...wide }; console.log(p, Object.keys(p).join());
p = { ...{ c: 3 }, ...wide, a: 5 }; console.log(p, p.a);
const list: { a: number }[] = [{ ...wide }, { a: 1 }]; for (const one of list) { const again: { a: number; b?: number } = { ...one }; console.log(again); }
//= { b: 1, a: 2 } b,a
//= { c: 3, b: 1, a: 5 } 5
//= { b: 1, a: 2 }
//= { a: 1 }

//# level 3 `in` asks the object for a member that a list or a map gave another type
type A = { k: "a" }; type B = { k: "b"; m: string }; const s = { k: "b", m: "x" } as A | B, t = { k: "a" } as A | B;
const x = { ...s, z: 1 }; const y = new Map([[1, x], [2, t]]).get(1)!; console.log("m" in y, Object.keys(y).join(), y);
type S = { k: string; m?: string }; const o: S = { k: "a", m: "x" }; const on: boolean = [1].length === 1;
const e = [on ? { ...o, z: 2 } : { ...o }, { z: 2 }].at(0) ?? { z: 0 }; console.log("m" in e, "k" in e, Object.keys(e).join(), e);
//= true k,m,z { k: "b", m: "x", z: 1 }
//= true true k,m,z { k: "a", m: "x", z: 2 }

//# level 3 A copy has every member of the object, whatever its type names
interface Base { id: number }
interface Full extends Base { name: string }
const full: Full = { id: 1, name: "n" }, base: Base = full, exact: Base = { id: 3 };
console.log(Object.keys({ ...exact, id: 2 }).join(), Object.keys(base).join(), { ...full, id: 2 }.name);
const copy = { ...base, id: 2 };
console.log(copy.id);
//= id id,name n
//= 2

//# level 3 An object that has more members than its type names is copied whole, in its order, beside written members and through a union
interface Base { id: number } const full = { name: "n", id: 1 }, base: Base = full;
const made = { z: 0, ...base, id: 2, w: "s" }; let c: Base = made; console.log(c); for (let i = 0; i < 3; i++) c = { ...c, id: c.id + i }; console.log(c);
const w = { a: 1, q: 1 }, o: { a: number } = w; const f = () => { w.q = 9; w.a = 8; return 3; }; console.log({ ...o, z: f() }, w);
type A = { k: "a" }; type B = { k: "b"; m: string }; const s = { k: "b", m: "x" } as A | B;
for (const e of [{ a: 1, ...s }, { a: 4 }]) console.log(e, "m" in e ? e.m : "none");
//= { z: 0, name: "n", id: 2, w: "s" }
//= { z: 0, name: "n", id: 5, w: "s" }
//= { a: 1, q: 1, z: 3 } { a: 8, q: 9 }
//= { a: 1, k: "b", m: "x" } x
//= { a: 4 } none

//# level 3 An object rest has every member of the object, whatever its type names
interface Base { id: number; tag?: string }
const wide = { id: 1, name: "n" }, base: Base = wide;
const { id, ...known } = wide; console.log(id, known);
const { id: again, ...rest } = base;
console.log(again, rest);
//= 1 { name: "n" }
//= 1 { name: "n" }

//# level 3 A dictionary made of an object that has more members than its type names stops the program
const wide = { a: 1, b: "x" }, seen: { a: number } = wide, plain: { a: number } = { a: 2 };
const one: Record<string, number> = { ...plain }; console.log(one);
const two: Record<string, number> = { ...seen }; console.log(two);
//^ trap TypeMismatch: main.ts:3:37: expected Number

//# level 3 a rest over an enum with texts has the members left, and one with numbers has the names by value too, which a rest cannot hold
enum T { Z = "0", B = "2" } const { Z, ...r } = T; console.log(Z, r.B);
//= 0 2

//# level 3 Object rest retains other members of the enum.
enum N { Z = 0, B = 2 } const { Z, ...r } = N; console.log(Z, r.B);
//= 0 2

//# level 2 Refused for exposing a class accessor as a data property — a copy takes a member from the value of a type parameter where the object before it has an accessor of the name
type Named = { readonly path: string; readonly n: number | undefined };
class G { n = 1; get path(): string { console.log("not run"); return "g"; } }
function over<A extends object>(c: Named, a: A): Named & A { return { ...c, ...a }; }
const r = over(new G(), { path: "own" }); console.log(r.path, r.n, "path" in r);
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'G' and the destination is 'Named' at 'path'. Declare the accessor in the exposed type.

//# level 2 Refused for exposing a class accessor as a data property — a copy stops where neither the value of a type parameter nor the object before it has a member of its own
type Named = { readonly path: string };
class G { get path(): string { return "g"; } }
function over<A extends object>(c: Named, a: A): Named & A { return { ...c, ...a }; }
console.log(over(new G(), { z: 1 }).z);
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'G' and the destination is 'Named' at 'path'. Declare the accessor in the exposed type.

//# level 2 Refused for exposing a class accessor as a data property — a member of the value of a type parameter stays where the object after it has only an accessor of the name
interface Named { readonly path: string }
class G { get path(): string { return "g"; } }
function under<A extends object>(c: Named, a: A) { return { ...a, ...c }; }
console.log(under(new G(), { path: "t", z: 1 }).path, under({ path: "o" }, { path: "t", z: 1 }).path);
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'G' and the destination is 'Named' at 'path'. Declare the accessor in the exposed type.

//# level 2 Refused for assuming a spread of open types satisfies their intersection — Two spreads of type parameters: the later object's members replace the earlier one's
const join = <A extends object, B extends object>(a: A, b: B): A & B => ({ ...a, ...b });
type P = { x?: number; k: string }; const p: P = { k: "k" }; const q: P = { x: 5, k: "l" };
const r = join(p, q); console.log(r.x, r.k); const s = join(q, p); console.log(s.x, s.k, "x" in s);
console.log(Object.keys(join({ b: 1, a: 2 }, { c: 1, b: 9 })).join(), join({ b: 1, a: [2] }, { c: { d: 1 }, b: 9 }));
console.log(join({ f: 1 }, join({ g: 2 }, { h: 3 })), join({}, { y: "s" }).y);
let n = 0; const got = join({ get g() { n++; return n; } }, { h: 1 }); console.log(got.g, got.g, n);
function three<A extends object, B extends object, C extends object>(a: A, b: B, c: C): A & B & C { return { ...a, ...b, ...c }; }
const t = three({ x: 1 }, { y: "s" }, { z: [1], x: 4 }); console.log(t.x, t.y, t.z.length);
//! Assuming a spread of open types satisfies their intersection is not in Caldril at level 2. Name the combined fields explicitly and resolve overlapping keys.
//! Assuming a spread of open types satisfies their intersection is not in Caldril at level 2. Name the combined fields explicitly and resolve overlapping keys.

//# level 2 Refused for assuming a spread of open types satisfies their intersection — Two spreads of type parameters beside written members, and each object read before the next is made
const mid = <A extends object, B extends object>(a: A, b: B): { mid: number } => ({ ...a, mid: 1, ...b });
console.log(mid({ q: 1 }, { z: 2 }).mid, mid({ q: 1 }, { mid: 2 }).mid);
const ends = <A extends object, B extends object>(a: A, b: B): { first: string; last: string } => ({ first: "f", ...a, ...b, last: "l" });
console.log(ends({ first: "g" }, { last: "x", first: "h" }));
type S = { n: number }; const s: S = { n: 1 };
const bump = <B extends object>(b: B): B => { s.n = 100; return b; };
const m = <A extends object, B extends object>(a: A, b: B): A & B => ({ ...a, ...bump(b) });
console.log(m(s, { z: 1 }).n, s.n);
//! Assuming a spread of open types satisfies their intersection is not in Caldril at level 2. Name the combined fields explicitly and resolve overlapping keys.
//! Assuming a spread of open types satisfies their intersection is not in Caldril at level 2. Name the combined fields explicitly and resolve overlapping keys.
//! Assuming a spread of open types satisfies their intersection is not in Caldril at level 2. Name the combined fields explicitly and resolve overlapping keys.

//# level 2 Refused for assuming a spread of open types satisfies their intersection — A member of the later object that does not fit the type of the copy traps
const mid = <A extends object, B extends object>(a: A, b: B): { mid: number } => ({ ...a, mid: 1, ...b });
console.log(mid({ q: 1 }, { mid: "bad" }).mid);
//! Assuming a spread of open types satisfies their intersection is not in Caldril at level 2. Name the combined fields explicitly and resolve overlapping keys.

//# level 3 A fold over tuples that starts from an array literal, and whose result is only read
class Seq<T> {
    constructor(readonly items: T[]) {}
    reduce<A>(initial: A, step: (acc: A, item: T) => A): A { let acc = initial; for (const item of this.items) acc = step(acc, item); return acc; }
}
const pairs = new Seq<[number, number]>([[1, 5], [2, 3]]);
const widest = pairs.reduce([1, 0], (best, pair) => (pair[1] > best[1] ? pair : best));
pairs.items[0][1] = 9;
const [low, high] = pairs.reduce([1, 0], (best, pair) => { if (pair[1] < best[1]) return best; return pair; });
console.log(widest[0], widest[1], widest.length, low + high);
//= 1 9 2 10

//# level 4 Writing through a folded result could change the length of a tuple
function fold<T, A>(items: T[], initial: A, step: (acc: A, item: T) => A): A { let acc = initial; for (const item of items) acc = step(acc, item); return acc; }
const pairs: [number, number][] = [[1, 5]]; const last = fold(pairs, [1, 0], (best, pair) => pair); last.push(3);
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is '[number, number]' and the destination is 'number[]'. Write through the original type or make a separate copy.

//# level 4 A writable accumulator can receive a borrowed tuple on the next callback
function fold<T, A>(items: T[], initial: A, step: (acc: A, item: T) => A): A { let acc = initial; for (const item of items) acc = step(acc, item); return acc; }
const pairs: [number, number][] = [[1, 5]]; const last = fold(pairs, [1, 0], (best, pair) => { best.push(1); return pair; }); console.log(last[0]);
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is '[number, number]' and the destination is 'number[]'. Write through the original type or make a separate copy.
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.

//# level 4 Returning a fresh array preserves the length of each source tuple
function fold<T, A>(items: T[], initial: A, step: (acc: A, item: T) => A): A { let acc = initial; for (const item of items) acc = step(acc, item); return acc; }
const pairs: [number, number][] = [[1, 5]]; const last = fold(pairs, [1, 0], (best, pair) => { return [...best, ...pair]; }); console.log(last.join());
//= 1,0,1,5

//# level 4 A callback cannot grow the previous tuple even when the caller only reads
function fold<T, A>(items: T[], initial: A, step: (acc: A, item: T) => A): A { let acc = initial; for (const item of items) acc = step(acc, item); return acc; }
const pairs: [number, number][] = [[1, 5], [2, 7]]; const last = fold(pairs, [1, 0], (best, pair) => { best.push(1); return pair; }); console.log(last.at(0), pairs.at(0)?.length);
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is '[number, number]' and the destination is 'number[]'. Write through the original type or make a separate copy.

//# level 2 Refused for assuming a spread of open types satisfies their intersection — { ...a, ...b } of objects with an accessor and of literals out of a list
function merge<A extends object, B extends object>(a: A, b: B): A & B { return { ...a, ...b }; }
const p = { a: 1, get b(): number { return this.a + 1; } };
console.log(merge(p, { c: 1 }), merge({ c: 1 }, p));
const lists = [{ a: 1 }, { a: 2, b: "x" }];
for (const l of lists) console.log(merge(l, { z: 1 }), merge({ z: 1 }, l));
//! Assuming a spread of open types satisfies their intersection is not in Caldril at level 2. Name the combined fields explicitly and resolve overlapping keys.

//# a list of unlike objects beside other values, and an empty literal in an object
const mixed = [1, [{ a: 1 }, { b: "t" }]]; console.log(mixed.length, [null, [{ a: 1 }, { b: "t" }]].length);
const chosen = mixed.length > 5 ? 1 : [{ a: 1 }, { b: "t" }]; console.log(typeof chosen);
const h = { l: [null, {}] }; const l = h.l; console.log(l.length);
const g = { l: [1, {}] }; g.l.push("a"); console.log(g.l.length);
//= 2 2
//= object
//= 2
//= 3

//# an empty row beside rows of another type, given to a generic function
const id = <T,>(x: T): T => x;
console.log(id([[["a"]], [[], [1]]]), new Set([[[1]], [[], [{ a: 1 }]]]).size);
//= [[["a"]], [[], [1]]] 2

//# level 4 A pattern default cannot remove readonly from a shared field
const s: { readonly a: number } = { a: 1 };
const f = ({ p = s }: { p?: { a: number } }): void => { p.a = 2; };
f({});
//! Treating a readonly member as writable is not in Caldril at level 4. The source type is '{ readonly a: number; }' and the destination is '{ a: number; }' at 'a'. Make a writable copy first.

//# level 3 A list that later holds more, given to a function that only reads it
function total(list: number[]): number { let sum = 0; for (const item of list) sum += item; return sum; }
const x = []; x.push(1); x.push(2);
console.log(total(x)); x[0] = 5; x.push(total(x));
const size = (list: number[]): number => list.length;
const pair = ([a, b]: number[]): number => a * b;
console.log(size(x), pair(x), new Set(x).size); x.push("end"); console.log(x.length, x[3]);
//= 3
//= 3 10 3
//= 4 end

//# level 2 Refused for sharing the evolving array 'x' across incompatible element types — One that nothing uses after its new place has it
interface Rows { list: number[]; count: number }
class Box { list: number[] = []; take(list: number[]): this { this.list = list; return this; } }
function rows(asText: boolean): Rows | string {
    const x = []; x.push(1); x.push(2);
    if (asText) { x.push("t"); return x.join(); }
    return { list: x, count: x.length };
}
const made = rows(false); if (typeof made !== "string") { made.list.push(9); console.log(made.list, made.count); }
console.log(rows(true));
function kept(asText: boolean): number {
    const x = []; x.push(4);
    if (asText) { x.push("t"); return x.length; }
    const box = new Box().take(x); box.list.push(5); return box.list.length;
}
console.log(kept(false), kept(true));
//! Sharing the evolving array 'x' across incompatible element types is not in Caldril at level 2. Give the variable an explicit array type that includes every element.
//! Sharing the evolving array 'x' across incompatible element types is not in Caldril at level 2. Give the variable an explicit array type that includes every element.

//# level 2 Refused for sharing the evolving array 'x' across incompatible element types — One that is only read after a readonly place has it
function both(more: boolean): string {
    const x = []; x.push(1);
    if (more) { x.push("s"); return x.join(); }
    const seen: readonly number[] = x; return `${seen[0]}${x.length}${seen.length}`;
}
console.log(both(false), both(true));
//! Sharing the evolving array 'x' across incompatible element types is not in Caldril at level 2. Give the variable an explicit array type that includes every element.

//# Objects of such a list stay the same objects
interface P { a: number }
function clear(list: P[]): number { let sum = 0; for (const p of list) { sum += p.a; p.a = 0; } return sum; }
const p = { a: 3 }; const x = []; x.push(p); console.log(clear(x), p.a); x.push({ b: "t" }); console.log(x.length, x[0] === p);
//= 3 0
//= 2 true

//# A write that the two names would see differently keeps the refusal: through the first name
const x = []; x.push(1); const o = { list: x }; x.push("s"); console.log(o.list.length);
//! Sharing the evolving array 'x' across incompatible element types is not in Caldril at level 4. Give the variable an explicit array type that includes every element.

//# level 4 A completed call may append before the array acquires another item type
function grow(list: number[]): void { list.push(7); }
const x = []; x.push(1); grow(x); console.log(x.length); x.push("s");
//= 2

//# in a loop, which gives it twice
const lists: number[][] = [];
const x = []; x.push(1); for (let i = 0; i < 2; i++) lists.push(x); x.push("s");
//! Sharing the evolving array 'x' across incompatible element types is not in Caldril at level 4. Give the variable an explicit array type that includes every element.

//# level 4 A suspended generator can see later additions to an untyped array
function* items(list: number[]): Generator<number> { for (const item of list) yield item; }
const x = []; x.push(1); const later = items(x); x.push("s"); console.log([...later].length);
//! Sharing the evolving array 'x' across incompatible element types is not in Caldril at level 4. Give the variable an explicit array type that includes every element.

//# Comparing the two keeps it too
function same(k: boolean): boolean { const x = []; x.push(1); if (k) { x.push("s"); return false; } const y: readonly number[] = x; return y === x; }
console.log(same(false));
//! Sharing the evolving array 'x' across incompatible element types is not in Caldril at level 4. Give the variable an explicit array type that includes every element.

//# A parameter's pattern gives its default {} the members that have defaults of their own
function add(name: string, { priority = 0, delay = 0 } = {}): string { return `${name} ${priority} ${delay}`; }
console.log(add("a"), add("b", { priority: 2 }), add("c", { delay: 1, priority: 3 }), add("d", {}), add("e", undefined));
class Q<T> { sub(f: (x: T) => void, { replay = false, tag = "t" } = {}): string { return tag + replay; } }
class R extends Q<number> { override sub(f: (x: number) => void, { replay = true, tag = "r" } = {}): string { return "R" + super.sub(f, { replay, tag }); } }
console.log(new Q<string>().sub(() => {}), new R().sub(() => {}), new R().sub(() => {}, { tag: "k" }));
const deep = ({ a: { b = 1 } = {}, c = 2 } = {}, { x = 1, y = "z" } = { x: 5 }): string => `${b + c}${x}${y}`;
console.log(deep(), deep({ a: { b: 4 } }), deep({ c: 0 }, { x: 1, y: "w" }));
//= a 0 0 b 2 0 c 3 1 d 0 0 e 0 0
//= tfalse Rrtrue Rktrue
//= 35z 65z 11w

//# The default `{}` of a parameter without a type, whose pattern has a default for each member
const exponential = (base: number, { factor = 2, max = Infinity } = {}) => (attempt: number) => Math.min(max, base * factor ** (attempt - 1));
console.log(exponential(10)(3), exponential(10, { max: 25 })(5), exponential(10, {})(2), exponential(1, { factor: 3 })(3));
class A { constructor(readonly n: number, { scale = 1, name: label = "a", tags = ["t"] } = {}) { console.log(n * scale + label + tags.join()); }
  go({ deep: { by = 2 } = {}, on = true } = {}): string { return `${by}${on}`; } }
const a = new A(3); new A(2, { scale: 4, tags: [] }); console.log(a.go(), a.go({ on: false }), a.go({ deep: { by: 7 } }));
const f: (o?: { a?: number }) => number = ({ a = 1 } = {}) => a; console.log(f(), f({ a: 5 }));
function g<T>(x: T, { times = 2 } = {}): T[] { return Array.from({ length: times }, () => x); } console.log(g("q").join(), g(1, { times: 1 }).join());
//= 40 25 20 9
//= 3at
//= 8a
//= 2true 2false 7true
//= 1 5
//= q,q 1

//# The default of a pattern in a function whose expected type says that the parameter is optional
const f: (o?: { a?: number }) => number = ({ a = 1 } = { a: 3 }) => a; console.log(f(), f({ a: 5 }), f({}));
const g: (o?: [number, string?]) => string = ([a, b = "d"] = [7]) => a + b; console.log(g(), g([1, "x"]));
class W { on(f: (o?: { k: string }) => string): string { return f() + f({ k: "w" }); } } console.log(new W().on(({ k } = { k: "none" }) => k));
//= 3 5 1
//= 7d 1x
//= nonew

//# The spread of `b ? { body } : {}` that a constant holds, into an object whose members may be missing
interface R { url: string; body?: string; n?: number }
function f(k: number): R { const c = k === 0 ? { body: "x" } : k === 1 ? { n: 2 } : {}; const r: R = { url: "u", ...c }; return r; }
for (const k of [0, 1, 2]) console.log(f(k).body, f(k).n, Object.keys(f(k)).join());
//= x undefined url,body
//= undefined 2 url,n
//= undefined undefined url

//# level 2 Refused for writing or deleting a field through an incompatible type — The rest of a union whose telling member was changed through a wider type stops
type A = { k: "a"; x: number }; type B = { k: "b"; y: string };
const make = (n: number): A | B => n === 0 ? { k: "a", x: 1 } : { k: "b", y: "s" };
const o = make(0);
const wide: { k: string } = o; wide.k = "c";
const { k, ...rest } = o; console.log(k, JSON.stringify(rest));
//! Writing or deleting a field through an incompatible type is not in Caldril at level 2. The source type is 'A | B' and the destination is '{ k: string; }' at 'k'. Write through the original type or make a separate copy.

//# two objects joined by generic code, where the later one's member need not be of the earlier one's type
function merge<S extends object, E extends object>(s: S, e: E): S & E { return { ...s, ...e }; }
class Shape<S extends object> { constructor(readonly s: S) {} extend<E extends object>(e: E): Shape<S & E> { return new Shape<S & E>({ ...this.s, ...e }); } }
const p: { k: "a" | "b" } = { k: "a" }, q: { k: "b" | "c" } = { k: "c" };
const one: "b" = merge(p, q).k, two: "b" = new Shape(p).extend(q).s.k;
//! Assuming a spread of open types satisfies their intersection is not in Caldril at level 4. Name the combined fields explicitly and resolve overlapping keys.
//! Assuming a spread of open types satisfies their intersection is not in Caldril at level 4. Name the combined fields explicitly and resolve overlapping keys.

//# level 2 Refused for assuming a spread of open types satisfies their intersection — two objects joined by generic code, where the later one's member is of the earlier one's type too
function merge<S extends object, E extends object>(s: S, e: E): S & E { return { ...s, ...e }; }
const wide: { a: number | string } = { a: 1 };
console.log(merge({ a: 1, b: 2 }, { a: 3 }).a, merge(wide, { a: "x" }).a);
//! Assuming a spread of open types satisfies their intersection is not in Caldril at level 2. Name the combined fields explicitly and resolve overlapping keys.

//# two objects joined by generic code, where the later one's nested object lacks a member of the earlier one's
function merge<S extends object, E extends object>(s: S, e: E): S & E { return { ...s, ...e }; }
const x: number = merge({ at: { x: 1 } }, { at: { y: 2 } }).at.x;
//! Assuming a spread of open types satisfies their intersection is not in Caldril at level 4. Name the combined fields explicitly and resolve overlapping keys.
