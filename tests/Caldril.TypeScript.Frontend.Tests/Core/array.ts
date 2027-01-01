//# The length of a new array may come from the spread of a tuple with one position.
const s: [number] = [3];
const a = new Array<number>(...s).fill(7);
console.log(a.length, a.join(), new Array<string>(...([2] as const)).fill("x").join());
//= 3 7,7,7 x,x

//# level 4 Spreading an empty tuple supplies no array length
function f(s: []): number[] { return new Array<number>(...s); }
console.log(f([]).length);
//= 0

//# A predicate that never tests its argument cannot narrow filtered elements.
function two(x: unknown): x is 2 { return true; } function f(a: {}[]): number { return a.filter(two)[0]; }
//! Narrowing filtered elements without testing them is not in Caldril at level 4. Test the element with typeof, instanceof or a discriminant comparison.

//# The start and the delete count of splice may come from a spread, and so may what it inserts.
const s: [number, number] = [1, 2];
const xs = [1, 2, 3, 4];
console.log(xs.splice(...s).join(), xs.join());
const all: [number, number, ...number[]] = [0, 1, 8, 9];
const args = [1, 0, 5, 6] as const;
console.log(xs.splice(...args).length, xs.join(), xs.toSpliced(...s, 7).join());
xs.splice(0, ...([1, 2] as const));
console.log(xs.join());
//= 2,3 1,4
//= 0 1,5,6,4 1,7,4
//= 2,5,6,4

//# array is array, an absent item of an open array is undefined
const x: unknown = [1]; if (Array.isArray(x)) { const y = x[0.5]; console.log(y === undefined); }
//= true

//# array is array, an absent item of an open array is undefined
const x: unknown = [1]; if (Array.isArray(x)) { const y = x[-1]; console.log(y === undefined); }
//= true

//# array is array, an empty array is an unknown value
function kind(x: unknown): string { return typeof x + (x == null ? "?" : "!"); }
function made(): unknown { return []; }
const u: unknown = [];
const o: { v: unknown } = { v: [] };
const xs: unknown[] = [[], 1];
console.log(kind([]), kind(made()), kind(u), kind(o.v), kind(xs[0]), u === o.v, u === u);
o.v = ([]);
console.log(kind(o.v));
const deep: unknown = [[[]], [1], "a"];
const ys: unknown[] = [[[]], [[], 2]];
console.log(kind([[]]), kind([[], 1]), kind(deep), kind(ys[1]), ys.length);
//= object! object! object! object! object! false true
//= object!
//= object! object! object! object! 2

//# array is array, an open array is the same array
function live(xs: number[]): string {
  const u: unknown = xs;
  if (!Array.isArray(u)) return "no";
  let t = "" + u.length;
  xs.push(9);
  t += " " + u.length + " " + (u[2] === 9) + " ";
  for (const e of u) { if (xs.length < 6) xs.push(0); t += typeof e === "number" ? e : "?"; }
  const c = [...u];
  xs.push(1);
  const d: unknown[] = ["a", ...u, "z"];
  return t + " " + c.length + " " + u.length + " " + d.length + " " + (u === xs);
}
function keep(x: unknown): unknown {
  if (!Array.isArray(x)) return 0;
  const u: unknown = x;
  const o: { v: unknown } = { v: x };
  o.v = x;
  const xs: unknown[] = [x, 1];
  if (u !== o.v || xs[0] !== x) return 1;
  return x;
}
const a = [1, 2];
console.log(live([1, 2]), keep(a) === a);
//= 2 3 true 129000 6 7 9 true true

//# array is array, arrays cross projects
import { Item, made, size } from "Lib/lib.ts";
class Own { a = 1; }
const m = made();
if (Array.isArray(m)) { const e = m[0]; console.log(m.length, e instanceof Item ? e.n : "other"); }
console.log(size([new Own(), new Own()]), size(new Own()));
//@ Lib/lib.ts
export class Item { constructor(public n: number) {} }
export function made(): unknown { return [new Item(4)]; }
export function size(x: unknown): number { return Array.isArray(x) ? x.length : -1; }
//= 1 4
//= 2 -1

//# level 3 array is array, each open type and reference narrows
function o(x: object): number { return Array.isArray(x) ? x.length : -1; }
function ne(x: {}): number { return Array.isArray(x) ? x.length : -1; }
function so(x: string | object): number { return Array.isArray(x) ? x.length : -1; }
function g<T>(x: T): number { return Array.isArray(x) ? x.length : -1; }
function gn<T>(x: T | null): number { return x !== null && Array.isArray(x) ? x.length : -1; }
function gu<T>(x: T | number): boolean { return Array.isArray(x); }
function each<T>(x: T): string { let t = ""; if (Array.isArray(x)) for (const y of x) t += typeof y + typeof x[0]; return t; }
console.log(o([1, 2]), o({}), ne([1]), ne(4), so(["a"]), so("a"), g([1, 2]), g("a"), gn([1]), gn<number>(null), gu<string[]>(["a"]), gu<string>("a"), each([1]));
interface Box { v: unknown }
class C { v: unknown = [1, "a"]; n(): number { return Array.isArray(this.v) ? this.v.length : 0; } }
const b: Box = { v: ["q"] };
const xs: unknown[] = [[1], 2];
const r: Record<string, unknown> = { a: [1, 2, 3] };
const k: unknown = [5];
const is = Array.isArray(k);
if (Array.isArray(b.v)) console.log(b.v.length, b.v[0] === "q");
if (Array.isArray(xs[0])) console.log(xs[0].length, Array.isArray(xs[1]));
if (Array.isArray(r["a"]) && Array.isArray(r.a)) console.log(r["a"].length, r.a.length);
if (is && typeof k === "object" && Array.isArray(k)) { const f = () => k.length; console.log(f(), typeof k, new C().n()); }
//= 2 -1 1 -1 1 -1 2 -1 1 -1 true false numbernumber
//= 1 true
//= 1 false
//= 3 3
//= 1 object 2

//# array is array, json values and members narrow
function depth(v: JsonValue | undefined): number {
  if (v == null) return -1;
  if (Array.isArray(v)) return 1 + Math.max(0, ...v.map(depth));
  if (typeof v === "object") return Array.isArray(v["list"]) ? v["list"].length : depth(v["next"]);
  return 0;
}
console.log(depth([[1], [[2]]]), depth({ list: [1, 2] }), depth({ next: [] }), depth({}), depth("s"));
const o: JsonObject = { list: [1, null] };
const { list, missing } = o;
console.log(Array.isArray(list) ? list.length : -1, Array.isArray(missing));
o.list = undefined;
console.log(Array.isArray(o.list), JSON.stringify(o));
function count(s: TemplateStringsArray, xs: readonly string[]): number { return s.length + xs.length; }
function f(x: string | readonly string[]): number { return Array.isArray(x) ? count`a${x}b` : 0; }
console.log(f(["p", "q", "r"]), f("p"));
//= 3 2 1 -1 0
//= 2 false
//= false {}
//= 5 0

//# array is array, loops over an open array suspend and assign
function* kinds(x: unknown): Generator<string> { if (Array.isArray(x)) for (const y of x) yield typeof y; }
async function sum(x: unknown): Promise<number> {
  let n = 0;
  if (Array.isArray(x)) for (const y of x) { await Promise.resolve(); if (typeof y === "number") n += y; }
  return n;
}
function last(x: unknown): string { let e: unknown; if (Array.isArray(x)) for (e of x) {} return typeof e; }
console.log([...kinds([1, "a"])].join(), last([1, "a"]));
await sum([1, 2, "a"]).then(n => console.log(n));
//= number,string string
//= 3

//# level 3 library declaration, a dictionarys function is called by name
const handlers: Record<string, (n: number) => number> = { twice: n => n * 2 };
console.log(handlers.twice(4), handlers["twice"](5));
//= 8 10

//# library declaration, a predicate may return what a condition tests
interface T { n: string; next?: T }
const a: T = { n: "a" }, b: T = { n: "b", next: a };
const xs = [a, b];
console.log(xs.filter(x => x.next).length, xs.some(x => x.next && x.next.n === "a"), xs.every(x => x.next), xs.findIndex(x => x.next), xs.find(x => x.next)?.n);
console.log(["a1", "b"].filter(s => s.match(/\d/)).join(), new Uint8Array([1, 2]).filter(x => x > 1 ? xs : undefined).length);
const pick = (ys: number[], test?: (y: number) => boolean) => ys.filter(test ?? (y => y > 1)).join();
console.log(pick([1, 2]), pick([1, 2], y => y < 2), [1].filter(() => null).length);
//= 1 true false 1 b
//= a1 1
//= 2 1 0

//# level 3 library declaration, a slot that may be null is written before it is read
const xs = new Array<string | null>(2).fill(null);
const ys = new Array<string | null>(2);
for (let i = 0; i < 2; i++) ys[i] = i === 0 ? null : "a";
console.log(xs[0] === null, ys.join("-"), ys[0]);
//= true -a null

//# level 3 library declaration, an array made by length is written before it is read
class A { x = 1 }
const make = <T>(n: number, value: T): T[] => new Array<T>(n).fill(value);
const shared = new Array<A>(2).fill(new A()); shared[0].x = 5;
const wide: (number | string)[] = new Array<number | string>(2).fill(1); wide.push("x");
console.log(shared[1].x, wide.join(), make(2, "a").join());
const n = 4;
const squares = new Array<number>(n);
for (let i = 0; i < n; i++) squares[i] = i * i;
const sums = new Array<number>(n + 1);
for (let i = 0; i < n + 1; ++i) { sums[i] = i; if (i > 0) sums[i] += 1; }
const flags = new Array<boolean>(2);
flags.fill(true);
console.log(squares.join(), sums.join(), flags.join());
console.log(new Array<string>(4).join("-"), [...new Array<number>(3).keys()].join(), new Array<number>(3).length);
const maybe = new Array<number | undefined>(2);
console.log(maybe[0] === undefined, maybe.length, new Array<number>(0).length);
//= 5 1,1,x a,a
//= 0,1,4,9 0,2,3,4,5 true,true
//= --- 0,1,2 3
//= true 2 0

//# library declaration, an element can be proved null
const xs: (string | null)[] = [null, "a"];
console.log(xs.find(x => x === null) == null, xs.findLast((x): x is null => x === null) == null, xs.filter(x => x === null).length);
const rows: ({ a: number } | null)[] = [{ a: 1 }, null];
console.log(rows.filter(x => x === null).length, rows.find(x => x !== null)?.a);
const inferred = [null, { a: 2 }];
for (const row of inferred) console.log(row && row.a);
console.log(xs.find(x => x === null) === null, xs.find(x => x === "b") === undefined);
const three: (string | null | undefined)[] = [undefined, null, "a"];
console.log(three.filter(x => x === null).length, three.filter(x => x !== undefined).length, three.findLast(x => x !== "a"));
//= true true 1
//= 1 1
//= null
//= 2
//= true true
//= 1 2 null

//# library declaration, boolean is a value
const test: (value: unknown) => boolean = Boolean;
console.log(test(0), Boolean("a"), globalThis.Boolean(""), typeof Boolean, Boolean === Boolean);
console.log([0, 1, 2].filter(Boolean).length, ["", "a"].map(Boolean).join());
//= false true false function true
//= 2 false,true

//# level 3 library declaration, find narrows by its guard
class A { a = 1 } class B extends A { b = 2 }
type S = { k: "c"; r: number } | { k: "s"; w: number };
const as: A[] = [new A(), new B()]; const shapes: S[] = [{ k: "s", w: 1 }, { k: "c", r: 2 }];
const mixed: (string | number | undefined)[] = [undefined, 4, "ab"];
console.log(as.find(x => x instanceof B)?.b, shapes.find(x => x.k === "c")?.r, shapes.findLast(x => x.k === "s")?.w);
console.log(mixed.find(x => typeof x === "string")?.length, mixed.find(x => typeof x === "number")! + 1);
const pick = <T, U extends T>(xs: readonly T[], g: (x: T) => x is U): U | undefined => xs.find(g);
console.log(pick(as, (x): x is B => x.a === 5) === undefined);
//= 2 2 1
//= 2 5
//= true

//# level 3 library declaration, iterators are consumed where they are made
const m = new Map<string, number>([["a", 1], ["b", 2]]);
const [[k, v], ...others] = m.entries();
const [first] = m.keys(); let last = ""; [, last] = m.keys();
const [[i, x]] = ["q"].entries();
const [none = ["z", 0]] = new Map<string, number>().entries();
console.log(k, v, others.length, first, last, i, x, none[0]);
function* pairs(): Generator<[string, number]> { yield ["g", 5]; }
console.log(Object.fromEntries(m)["b"], Object.fromEntries(m.entries())["a"], Object.fromEntries(pairs())["g"]);
const wide: Record<string, number | null> = Object.fromEntries(m);
wide["c"] = null; console.log(Object.keys(wide).join());
//= a 1 1 a b 0 q z
//= 2 1 5
//= a,b,c

//# level 3 library declaration, methods return their receivers type
const pair: [number, number] = [2, 1];
const sorted: [number, number] = pair.sort((a, b) => a - b);
console.log(sorted[0], sorted === pair, pair.reverse()[0], pair.fill(4)[1]);
function put<M extends Map<string, number>>(m: M): M { return m.set("a", 1); }
const m = new Map<string, number>();
console.log(put(m) === m, m.set("b", 2).set("c", 3).size);
function add<A extends Set<number>>(s: A): A { return s.add(4).add(6); }
console.log(add(new Set<number>()).size);
const flip = <A extends number[]>(xs: A): number[] => xs.reverse();
console.log(flip([1, 2]).join());
const wide: (number | string)[] = [...[2, 1].sort((a, b) => a - b)];
wide.push("x"); console.log(wide.join());
//= 1 true 2 4
//= true 3
//= 2
//= 2,1
//= 1,2,x

//# level 3 library declaration, promise all builds the array its result goes to
interface S { area(): number }
class C implements S { area() { return 1; } }
class D implements S { area() { return 2; } }
const task = async <T>(value: T): Promise<T> => value;
async function returned(): Promise<(number | string)[]> { return Promise.all([task(1), task("x")]); }
const count = (xs: (number | null)[]) => { xs.push(null); return xs.length; };
async function main() {
    const [a, b] = await Promise.all([task(1), task("x")]);
    console.log(a + 1, b.length);
    const numbers: number[] = await Promise.all([task(1), task(2)]);
    numbers.push(3); console.log(numbers.join());
    const shapes: S[] = await Promise.all([task(new C()), task(new D())]);
    shapes.push(new C()); console.log(shapes.map(s => s.area()).join());
    const wide: (number | string)[] = await Promise.all([task(1), task(2)]);
    wide[0] = "y"; console.log(wide.join());
    const mixed = await returned(); mixed.push("z"); console.log(mixed.join());
    const records: { a: number }[] = await Promise.all([{ a: 1 }, task({ a: 2 })]);
    records.push({ a: 3 }); console.log(records.map(r => r.a).join());
    console.log(count(await Promise.all([task(1), task(2)])));
}
await main();
//= 2 1
//= 1,2,3
//= 1,2,1
//= y,2
//= 1,x,z
//= 1,2,3
//= 3

//# library declaration, symbol calls have type scripts types
const key = Symbol(); const other = (Symbol)("x");
class K { [key]: number = 1 }
console.log(new K()[key], typeof other);
//= 1 symbol

//# library declaration, yield star over built in iterators follows the iterator protocol
function* twice(s: Set<number>): Generator<number, string> { for (let i = 0; i < 2; i++) yield* s.values(); return "end"; }
console.log([...twice(new Set([1, 2]))].join());
const it = twice(new Set([1]));
console.log(it.next().value, it.return("stop").value, it.next().done);
function* indexes(xs: string[]) { yield* xs.keys(); for (const [i, x] of xs.entries()) yield* [i, x]; }
console.log([...indexes(["p", "q"])].join());
async function* later(m: Map<string, number>) { yield* m.keys(); yield* m.values(); }
async function main() { for await (const x of later(new Map([["a", 1]]))) console.log(x); }
await main();
//= 1,2,1,2
//= 1 stop true
//= 0,1,0,p,1,q
//= a
//= 1

//# library declaration, yield star walks the live collection
const m = new Map<string, number>([["a", 1], ["b", 2]]);
const s = new Set<string>(["a", "b"]);
function* all() { yield* s; }
const seen: (string | number)[] = [];
for (const k of all()) {
    if (seen.length === 0) { m.delete("b"); m.set("c", 3); s.delete("b"); s.add("c"); }
    seen.push(k);
}
console.log(seen.join(" "));
//= a c

//# walking skeleton, console log prints through std on the native vm
console.log("hello");
console.log("from the new compiler");
//= hello
//= from the new compiler

//# walking skeleton, escapes in a string literal are resolved
console.log("a\tb \"q\" \\ end");
//= a	b "q" \ end

//# `reduceRight` on a mutable or readonly array follows the overloads of `reduce`.
const xs = ["a", "b", "c"];
const ro: readonly string[] = xs;
console.log(xs.reduceRight((a, b) => a + b), ro.reduceRight((a, b) => a + b, "").concat("!"), [1, 2, 3].reduceRight<number>((n, x) => n + x, 0));
//= cba cba! 6

//# follows the overloads of `reduce`.
console.log([1, 2, 3].reduceRight((s, x) => s + "." + x, ""));
//= .3.2.1

//# `reverse` and `fill` mutate and return their receiver.
const xs = [1, 2, 3];
const r = xs.reverse();
console.log(r === xs, xs.join(), xs.fill(0) === xs, xs.join());
//= true 3,2,1 true 0,0,0

//# `shift` removes the first element and returns it.
const xs = [1, 2, 3];
console.log(xs.shift(), xs.join());
//= 1 2,3

//# it has the type `T | undefined` and gives `undefined` for an empty array.
const xs: number[] = [];
const a: number | undefined = xs.shift(), b: number | undefined = xs.pop();
console.log(a, b);
//= undefined undefined

//# level 3 `pop()!` … trap there
const xs: number[] = [];
console.log(xs.pop()!);
//^ trap TypeMismatch: main.ts:2:13: expected a value of type number

//# `unshift` prepends in argument order and returns the new length.
const xs = [3, 4];
console.log(xs.unshift(1, 2), xs.join());
//= 4 1,2,3,4

//# Range endpoints for `splice` and `fill` truncate toward zero, count from the end when negative, and clamp to the array.
function cut(start: number, count: number): string { return [1, 2, 3].splice(start, count).join(); }
console.log(cut(1.9, 1.9), cut(-1, 5), cut(-9, 9), [1].splice(9, 1).length);
//= 2 3 1,2,3 0

//# `fill` truncate toward zero, count from the end when negative, and clamp to the array.
function fill(from: number, to: number): string { return [1, 2, 3].fill(0, from, to).join(); }
console.log(fill(1.9, 2.9), fill(-1, 9), fill(-9, 9), fill(-0.5, -2));
//= 1,0,3 1,2,0 0,0,0 0,2,3

//# A filter predicate on 'unknown' No test when the program runs tells whether
function f(xs: unknown[]): number { return xs.filter((x): x is { a: number } => true).length; }
//! filter-unknown-test

//# A filter predicate on 'unknown' No test when the program runs tells whether
const xs: unknown[] = [1, 2]; const ones = xs.filter((x): x is 1 => true);
//! filter-unknown-test

//# `filter` creates a fresh mutable array, including on a readonly receiver.
const xs: readonly number[] = [1, 2];
const ys = xs.filter(() => true);
ys.push(3);
console.log(ys.join(), xs.join());
//= 1,2,3 1,2

//# level 3 A callback with the type predicate `value is S` gives an `S[]`.
const xs: (number | string)[] = [1, "a", 2];
const ys: number[] = xs.filter((x): x is number => typeof x === "number");
console.log(ys[0] + ys[1]);
//= 3

//# level 4 Checking the length of a filtered list makes no claim about its item types
interface P { a: number }
const xs: unknown[] = [1];
const ys: P[] = xs.filter((x): x is P => typeof x === "object");
console.log(ys.length);
//= 0

//# `find`, `findLast` and `findIndex` capture the initial length
function run(visit: (xs: number[], see: (x: number) => boolean) => void): string { const xs = [1, 2]; let t = ""; visit(xs, x => { t += x; xs.push(9); return false; }); return t; }
console.log(run((xs, see) => { xs.find(see); }), run((xs, see) => { xs.findLast(see); }), run((xs, see) => { xs.findIndex(see); }));
//= 12 21 12

//# stop at the first successful predicate in traversal order
const xs = [1, 2, 3, 4];
let a = "", b = "", c = "";
console.log(xs.find(x => { a += x; return x > 1; }), xs.findLast(x => { b += x; return x < 4; }), xs.findIndex(x => { c += x; return x > 1; }), a, b, c);
//= 2 3 1 12 43 12

//# level 3 A read of an index removed by the callback traps under Q2.
const xs = [1, 2, 3];
xs.find(() => { xs.length = 1; return false; });
//^ trap InvalidArray: The callback made the array shorter, so the next element is gone. Walk a copy, as in '[...a]'.

//# level 4 A generic join converts numbers and ordinary objects to text
class Base { show<U>(tag: U): string { return ""; } }
class Child<T> extends Base {
    constructor(readonly xs: T[]) { super(); }
    override show<U>(tag: U): string { return this.xs.join(); }
}
console.log(new Child([1]).show(0));
const other: Base = new Child([{x: 1}]);
console.log(other.show(0));
//= 1
//= [object Object]

//# level 4 A stored generic join converts mixed items to text
function j<T>(a: T[]) { return a.join(); } j<number | undefined>([1]); j<number | {n:number}>([1]);
console.log(j<number | undefined>([1, undefined]), j<number | {n:number}>([{n:1}]));
//= 1, [object Object]

//# generic array method, join at primitive and absent arguments
class Items<T> { line(xs: T[]): string { return xs.join(); } }
class Derived<T> extends Items<T> {}
const other = new Derived<{n: number}>();
console.log(new Derived<number>().line([1,2]));
//= 1,2

//# object text, join writes absent and present union members
class Label { toString(): string { return "label"; } }
const mixed: (Label | number | undefined)[] = [new Label(), undefined, -0];
const flags: (boolean | undefined)[] = [false, undefined];
const names: (string | null)[] = [null, "x", null];
const none: undefined[] = [undefined, undefined];
console.log(mixed.join(":") + " " + flags.join() + " " + names.join("-") + " " + none.join() + ` ${flags[1]}`);
//= label::0 false, -x- , undefined

//# `join` evaluates its receiver and separator once, then visits the initial index range in order.
let t = "";
function xs(): number[] { t += "r "; return [1, 2, 3]; }
function sep(): string { t += "s "; return "-"; }
const joined = xs().join(sep());
console.log(t + joined);
//= r s 1-2-3

//# visits the initial index range in order.
class T { constructor(readonly n: string) {} toString(): string { if (xs.length < 3) xs.push(new T("c")); return this.n; } }
const xs: T[] = [new T("a"), new T("b")];
console.log(xs.join(), xs.length);
//= a,b 3

//# level 3 alone A position removed by an earlier conversion contributes an empty string to join.
class T { toString(): string { xs.length = 1; return "a"; } }
const xs: T[] = [new T(), new T()];
console.log(xs.join());
//= a,

//# level 4 A generic join uses a class instance's toString method
class P { toString(): string { return "P"; } }
function all<T>(xs: T[]): string { return xs.join(); }
console.log(all([new P()]));
//= P

//# level 4 A mixed array sorts by text and keeps the original elements
interface H { xs: (number | string)[] }
function f(h: H) { return h.xs.toSorted(); }
const h: H = { xs: [2, "10"] };
const sorted = f(h);
console.log(sorted.join(), typeof sorted[0], h.xs.join());
//= 10,2 string 2,10

//# level 4 Sorting numbers without a comparator uses their text
function f(xs: number[], cmp?: (a: number, b: number) => number) { xs.sort(cmp); }
const xs = [2, 10]; f(xs); console.log(xs.join()); f(xs, (a, b) => a - b); console.log(xs.join());
//= 10,2
//= 2,10

//# Without a comparator, `sort()` orders strings by UTF-16 code unit.
console.log(["😀", "Ａ", "é", "a"].sort().join("|"));
//= a|é|😀|Ａ

//# including at the constraint in generic code.
function order<T extends string>(xs: T[]): T[] { return xs.sort(); }
console.log(order<string>(["b", "a"]).join());
//= a,b

//# level 4 An optional receiver can flatten an array to infinite depth
interface H { xs: number[][] } function f(h?: H) { return h?.xs.flat(Infinity); } console.log(typeof f);
console.log(f({xs:[[1],[2]]})?.join());
//= function
//= 1,2

//# An element of a type parameter is flattened when it is an array.
function count<T>(xs: T[]): number { return xs.flat().length; }
function sum<T extends number | number[]>(xs: T[]): number { let s = 0; for (const x of xs.flat()) s += x; return s; }
function list<T>(xs: (T | T[])[]): T[] { return xs.flatMap(x => x); }
console.log(count([1, 2]), count([[1, 2], [3]]), count<number | number[]>([1, [2, 3]]));
console.log(sum([1, 2]), sum<number | number[]>([1, [2, 3]]), list<number>([1, [2, 3]]).join(), list<string>(["a", ["b"]]).join());
//= 2 3 3
//= 3 6 1,2,3 a,b

//# level 4 A generic array can be flattened before use
function flatten<T>(xs: T[]) { return xs.flat(); }
console.log(flatten([[1, 2], [3]]).join());
//= 1,2,3

//# A constraint with an array type of several element types is flattened as the array that is there.
function rows<T extends readonly (number | string)[]>(xs: T[]) { return xs.flat(); }
function each<T extends readonly (number | string)[]>(xs: T[]) { return xs.flatMap(x => x); }
const a: number[][] = [[1], [2]];
console.log(rows(a).join(), rows([["a", 1]]).join(), each(a).join(), each([["a", 1]]).join());
//= 1,2 a,1 1,2 a,1

//# level 3 `flat()` copies one level.
const xs = [[[1], [2]], [[3]]].flat();
console.log(xs.length, xs[0].length, xs[1][0]);
//= 3 1 2

//# An explicit depth must have a statically known nonnegative integer value
const xs: number[] = [[[1], [2]], [[3]]].flat(2);
console.log(xs.join());
//= 1,2,3

//# Arrays and other values may be mixed in what flat and flatMap flatten.
const xs: (number | number[] | undefined)[] = [1, [2, 3], undefined, []];
const r = xs.flat();
console.log(r.length, r[1], r[3]);
const deep: (string | (string | string[])[])[] = ["a", ["b", ["c"]]];
console.log(deep.flat(2).join("-"), deep.flat().length);
console.log([1, 2, 3].flatMap(x => x === 2 ? [x, x] : x).join(), [1, 2].flatMap(x => x === 1 ? undefined : [x]).length);
const mixed: (number | string)[] = [1, "a"];
console.log(mixed.flatMap(x => [x, x]).length, mixed.flatMap((x): (number | string)[] => [x]).length);
const letters: ("a" | "b")[] = [1, 2].flatMap(x => x === 1 ? "a" : ["b", "a"]);
console.log(letters.join());
//= 4 2 undefined
//= a-b-c 3
//= 1,2,2,3 2
//= 4 2
//= a,b,a

//# Express the input as `T[][]` to flatten using the actual element witness.
function f<T>(xs: T[][]): T[] { return xs.flat(); }
console.log(f([[1], [2]]).join(), f([["a"]]).join());
//= 1,2 a

//# Returning an explicit array such as `x => [x]` fixes the level for `flatMap`.
function f<T>(xs: T[]): T[] { return xs.flatMap(x => [x]); }
console.log(f([1, 2]).length, f([[1, 2]]).length);
//= 2 1

//# `findLastIndex` uses the reverse visit order of `findLast` and returns the matching index or −1.
let t = "";
console.log([1, 2, 3].findLastIndex(x => { t += x; return x < 3; }), t, [1].findLastIndex(x => x > 1));
//= 1 32 -1

//# `toReversed`, `toSorted` and `toSpliced` apply the corresponding mutation to a fresh shallow copy and return it.
const xs = [3, 1, 2];
console.log(xs.toReversed().join(), xs.toSorted((a, b) => a - b).join(), xs.toSpliced(1, 2, 9).join(), xs.join());
//= 2,1,3 1,2,3 3,9 3,1,2

//# An out-of-range index given to with throws an error.
console.log([1, 2].with(2, 9).join());
//^ trap Caldril.TypeScript.Runtime.Error: Invalid index

//# The source with a length may be any object that has one.
class Source { [i: number]: unknown; reads = 0; get length() { this.reads++; return 3; } }
interface Sized { [i: number]: unknown; readonly length: number; name: string }
function count(s: Sized): string { return Array.from(s, (_, i) => i * 2).join(); }
const s = new Source();
console.log(Array.from(s, (_, i) => i).join(), s.reads, count({ length: 2, name: "x" }));
//= 0,1,2 1 0,2

//# A function's length is not read yet.
const f = (x: number): number => x;
console.log(Array.from(f, (_, i) => i).length);
//! TS2769

//# Array.from needs no mapper for an array-like object.
console.log(Array.from({ length: 3 }).length);
//= 3

//# `Array.of(...items)` constructs a fresh dense array.
console.log(Array.of(7, 8).join(), Array.of(7).length);
//= 7,8 1

//# `Array.from` copies an array, a string's code points, a Set, Map keys or values, a generator
function* g(): Generator<number> { yield 1; yield 2; }
const m = new Map([["a", 5]]);
console.log(Array.from([1, 2]).join(), Array.from("😀b").join(), Array.from(new Set([1, 1])).join(), Array.from(m.keys()).join(), Array.from(m.values()).join(), Array.from(g()).join());
//= 1,2 😀,b 1 a 5 1,2

//# A slot of new Array<T>(n) holds no value until it is written
class C {} const a = new Array<C>(3);
//! An array operation that can leave a hole is not in Caldril at level 4. Initialize every item. Use push to append or write an existing index.

//# A slot of new Array<T>(n) holds no value until it is written
console.log(new Array<number>(3).fill(7, 1).join());
//! An array operation that can leave a hole is not in Caldril at level 4. Initialize every item. Use push to append or write an existing index.

//# A slot of new Array<T>(n) holds no value until it is written
const f = (n: number) => { const a = new Array<number>(n); for (let i = 0; i < n; i++) { a[i] = 1; n = 2; } return a; };
//! An array operation that can leave a hole is not in Caldril at level 4. Initialize every item. Use push to append or write an existing index.
//! An array operation that can leave a hole is not in Caldril at level 4. Initialize every item. Use push to append or write an existing index.

//# A slot of new Array<T>(n) holds no value until it is written
const a = new Array<number | undefined>(3).map((_, i) => i);
//! An array operation that can leave a hole is not in Caldril at level 4. Initialize every item. Use push to append or write an existing index.

//# A slot of new Array<T>(n) holds no value until it is written
const xs = new Array<string | null>(2); console.log(xs[0] === null);
//! An array operation that can leave a hole is not in Caldril at level 4. Initialize every item. Use push to append or write an existing index.

//# An invalid JavaScript array length raises a catchable RangeError
function f(n: number): string { try { new Array<number>(n).fill(0); return "ok"; } catch (e) { return e instanceof RangeError ? "RangeError" : "other"; } }
console.log(f(-1), f(1.5), f(NaN), f(4294967296));
//= RangeError RangeError RangeError RangeError

//# alone A valid JavaScript array length outside the VM range traps before allocation
function f(n: number): string { try { new Array<number>(n).fill(0); return "ok"; } catch (e) { return "caught"; } }
console.log(f(2147483648));
//^ trap InvalidArray: main.ts:1:39: InRange for a VM array length

//# Array.from clamps a negative length to zero.
const n: number = -1;
console.log(Array.from({ length: n }, () => 0).length);
//= 0

//# Otherwise reading a slot before it is written is refused at compile time
const xs = new Array<number>(2);
console.log(xs[0]);
//! An array operation that can leave a hole is not in Caldril at level 4. Initialize every item. Use push to append or write an existing index.
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.

//# readonly array parameter, recursive loops keep the element witness
function visit<A, T extends (A | A[])[]>(xs: T): A[] {
  let out: A[] = [];
  for (let i = 0; i < xs.length; i++) { const item = xs[i];
    if (Array.isArray(item)) out = out.concat(visit(item));
    else out.push(item);
  }
  return out;
}
const xs: (number | number[])[] = [1, [2, 3], 4];
console.log(visit<number, (number | number[])[]>(xs).join(","));
//= 1,2,3,4

//# readonly array parameter, recursive loops keep the element witness
function visit<A, T extends (A | A[])[]>(xs: T): A[] {
  let out: A[] = [];
  for (const item of xs) {
    if (Array.isArray(item)) out = out.concat(visit(item));
    else out.push(item);
  }
  return out;
}
const xs: (number | number[])[] = [1, [2, 3], 4];
console.log(visit<number, (number | number[])[]>(xs).join(","));
//= 1,2,3,4

//# walking skeleton, console error uses its own stream and evaluates each argument once
let n = 0;
function next(): number { n += 1; return n; }
class Logger { error(text: string): string { return text + "!"; } }
function local(console: Logger): string { return console.error("local"); }
console.log("start");
console.error("%d", next(), next(), false, undefined);
console.log(local(new Logger()), n);
console.error();
//= start
//= local! 2

//# `Array.isArray` evaluates its argument once.
let n = 0;
function f(): number[] | string { n++; return [1]; }
console.log(Array.isArray(f()), n);
//= true 1

//# level 3 For a union it tests the explicit array members' exact VM element types.
function f(x: number[] | string): string | number { return Array.isArray(x) ? x[0] + 2 : x; }
console.log(f([1]), f("a"));
//= 3 a

//# level 3 A method on an array found in an open type reads its elements as unknown values, as they are when a callback sees them.
function text(x: unknown): string {
  if (!Array.isArray(x)) return "none";
  return x.map(e => typeof e).join() + x.some(e => e === 1) + x.indexOf("a") + x.slice(1).length + x.concat([1]).length + (x.at(-1) === 2);
}
function sum(x: object): number { return Array.isArray(x) ? x.reduce<number>((a, e, i) => a + (typeof e === "number" ? e : i), 0) : -1; }
function live(x: unknown, xs: number[]): string { return Array.isArray(x) ? x.map((e, i) => { if (i === 0) xs[1] = 9; return e === 9; }).join() : ""; }
const isText = (e: unknown): e is string => typeof e === "string";
function texts(x: unknown): string[] { return Array.isArray(x) ? x.filter(isText) : []; }
const xs = [1, 2];
console.log(text([1, 2]), text(["b", "a"]), text(3));
console.log(sum([1, 2]), sum(["a", "b"]), sum({}), live(xs, xs), texts(["a", 1]).join());
//= number,numbertrue-113true string,stringfalse113false none
//= 3 1 -1 false,true a

//# An array found in an open type may be a member of an object literal whose type is not written, and is the same array there.
function f(x: unknown): string {
  if (!Array.isArray(x)) return "none";
  const o = { x, n: 1 };
  const p = { a: x, b: { c: x } };
  let s = "";
  for (const e of p.b.c) s += typeof e;
  const { x: y } = o;
  return s + o.x.length + p.a.map(e => 1).length + (o.x === x) + y.length;
}
function g(o: { x: unknown }): number { return Array.isArray(o.x) ? o.x.length : 0; }
function h(x: unknown): number { if (Array.isArray(x)) { const o = { x }; return g(o); } return -1; }
console.log(f([1, "a"]), f(2), h([1]), h(1));
//= numberstring22true2 none 1 -1

//# level 4 An optional member is read when present
function f(x: unknown) { if (Array.isArray(x)) return { x }; return undefined; }
console.log(f([1])?.x.length);
//= 1

//# level 3 The argument may have the type of a type parameter with an array type in its constraint.
function first<T extends number | number[]>(xs: T[]): boolean { return Array.isArray(xs[0]); }
function count<T extends number | number[]>(x: T): number { return Array.isArray(x) ? x.length : -1; }
function join<T extends string | readonly string[]>(x: T): string { return Array.isArray(x) ? x.join("+") : "one"; }
function kinds<T extends string | readonly (string | number)[]>(x: T): string {
  if (!Array.isArray(x)) return "none";
  let s = x.length + ":";
  for (const e of x) s += typeof e;
  return s;
}
const numbers: number[] = [1, 2];
console.log(first([1]), first([[1]]), count(1), count([1, 2]), join("a"), join(["a", "b"]));
console.log(kinds("a"), kinds(["a", 2]), kinds(numbers));
//= false true -1 2 one a+b
//= none 2:stringnumber 2:numbernumber

//# A pattern may take an array found in an open type out of its object, and a variable may take it by itself.
function f(o: { v: unknown; n: number }): number { if (Array.isArray(o.v)) { const { v, n } = o; return v.length + n; } return -1; }
function g<T>(o: { p: { v: T } }): string { if (Array.isArray(o.p.v)) { const { p: { v: w } } = o; return w.map(e => typeof e).join(); } return "none"; }
function h(x: unknown): boolean { if (Array.isArray(x)) { const y = x; const z = () => y.length; return y === x && z() === 2; } return false; }
console.log(f({ v: [1, 2], n: 3 }), f({ v: 1, n: 3 }), g({ p: { v: ["a"] } }), g({ p: { v: 1 } }), h([1, 2]));
//= 5 -1 string none true

//# level 3 array is array, closed unions narrow both arms
function sum(x: number | number[]): number { return Array.isArray(x) ? x[0] + x.length : x; }
function add<T>(x: T | T[], y: T): T[] { if (Array.isArray(x)) { x.push(y); return x; } return [x, y]; }
function kind(x: number[] | string[] | null | undefined): string { return Array.isArray(x) ? "array " + x.length : "none"; }
interface Box { v: number | number[] }
function read(b: Box): number { if (Array.isArray(b.v)) return b.v[0]; return b.v; }
const flag = (x: number | number[]): number => { const is = Array.isArray(x); return is ? x[0] : x; };
console.log(sum([5]), sum(3), add<number>([1], 2).join(), add<string>("a", "b").join());
console.log(kind([1]), kind(["a", "b"]), kind(null), kind(undefined));
console.log(read({ v: [4] }), read({ v: 2 }), flag([8]), flag(9));
console.log(Array.isArray([1]), Array.isArray("x"), Array.isArray(null), Array.isArray(3));
//= 6 3 1,2 a,b
//= array 1 array 2 none none
//= 4 2 8 9
//= true false false false

//# level 3 array is array, readonly arrays keep their declared elements
function text(x: string | readonly string[]): string {
  if (typeof x === "string") return x.toUpperCase();
  const [first, ...rest] = x;
  return first.toUpperCase() + rest.length + x.slice(1).join("-") + x.concat("z").length;
}
function total(x: number | readonly number[]): number {
  return typeof x !== "number" ? x.map((y, i, all) => y + all.length).reduce((a, b) => a + b, 0) : x;
}
function list<T extends string | number>(x: T | readonly T[]): T[] { return typeof x === "object" ? [...x] : [x]; }
function mixed(x: number | number[] | readonly string[]): string {
  if (typeof x !== "number") { const y = x[0]; return typeof y === "string" ? y : "n" + y; }
  return "num" + (x + 1);
}
function only(x: readonly string[]): string { return Array.isArray(x) ? x[0] : "none"; }
console.log(text(["a", "b"]), text("q"), total([4, 5]), total(1));
console.log(list<number>([1, 2]).join(), list<string>("q").join(), mixed([1]), mixed(["s"]), mixed(4), only(["o"]));
//= A1b3 Q 13 1
//= 1,2 q n1 s num5 o

//# level 3 exercism gap, generic inner array keeps its element
function first<T>(item: T | T[][], fallback: T): T {
  return Array.isArray(item) ? item[0][0] : item;
}
console.log(first<number>([[7]], 1), first<string>("ok", ""));
//= 7 ok

//# In a generic union such as `A | A[]`, the true arm is the declared array alternative and the false arm retains the other alternatives.
function list<A>(x: A | A[]): A[] { return Array.isArray(x) ? x : [x]; }
console.log(list(1).length, list([1, 2]).length, list("a").join());
//= 1 2 a

//# Array.isArray sees the original array even when A is an array type.
function list<A>(x: A | A[]): A[] { return Array.isArray(x) ? x : [x]; }
const one: number[][] = list<number[]>([1, 2]);
console.log(one.length);
//= 2

//# The argument's type may join unknown, object or {} with array types, and every array is found.
function f(x: object | number[]): string { return Array.isArray(x) ? x.length + x.map(e => typeof e).join() : "object"; }
function g(x: {} | string[] | null): string { return Array.isArray(x) ? "array" + x.length : typeof x; }
console.log(f([1]), f(["a", 2]), f({}), g(["a"]), g([1, 2]), g(3), g(null));
//= 1number 2string,number object array1 array2 number object

//# An unknown array cannot be asserted to have a particular element type.
const ns = [1];
const xs: unknown[] = [ns];
console.log((xs[0] as number[]) === ns);
const ys = xs[0] as unknown[];
//! Accessing an object through `any` or `unknown` is not in Caldril at level 4. Check the fields and construct a typed object.
//! Accessing an object through `any` or `unknown` is not in Caldril at level 4. Check the fields and construct a typed object.

//# constraints and local generics, concat reads an array held as a type parameter
class Animal { kind = "animal"; }
class Dog extends Animal { name = "rex"; }
function numbers<T extends readonly number[]>(xs: T): number[] { return [0].concat(xs, [9], xs); }
console.log(numbers([1, 2]).join(), numbers([]).join());
function animals<T extends readonly Animal[]>(xs: T): Animal[] { return [new Animal()].concat(xs); }
console.log(animals([new Dog()]).length);
function mixed<T extends readonly (number | string)[]>(xs: T): (number | string)[] { const all: (number | string)[] = []; return all.concat(xs); }
console.log(mixed([1, "a"]).length);
function grown<T extends number[]>(xs: T): T { console.log([0].concat(xs).length); xs.push(1); return xs; }
console.log(grown([1]).length);
//= 0,1,2,9,1,2 0,9
//= 2
//= 2
//= 2
//= 2

//# The single-item overload of `concat` appends one element when the array overload does not apply.
console.log([1].concat(2).join());
//= 1,2

//# when the array overload does not apply.
console.log([1].concat([2], [3]).join(), [1].concat().join());
//= 1,2,3 1

//# level 3 readonly array parameter, callbacks can read their array without widening it
const xs: number[] = [1, 2, 3];
function show(x: number | string, i: number, source: (number | string)[]): string {
  return String(source[i]) + String(x);
}
function named<T extends (number | string)[]>(p: T): string { return p.map(show).join(","); }
function render<T extends (number | string)[]>(p: T): string {
  return p.map((x, i, source) => {
    if (i === 0) xs[1] = 8;
    return String(source[i]) + String(x);
  }).filter(x => x !== "33").join(",");
}
function keep<T extends (number | string)[]>(p: T): string {
  return p.filter(((x, i, source) => i < source.length - 1)).join(",");
}
function fold<T extends (number | string)[]>(p: T): number {
  return p.reduceRight((n: number, x, i, source) => n + source.length, 0);
}
console.log(render(xs), keep(xs), fold(xs), named(xs));
//= 11,88 1,8 9 11,88,33

//# may carry the actual element type if the compiler proves every use of that parameter is read-only.
class Animal { constructor(readonly name: string) {} }
class Dog extends Animal { bark(): string { return "w"; } }
function names<T extends Animal[]>(xs: T): number { let n = 0; for (const x of xs) n += x.name.length; return n; }
const dogs: Dog[] = [new Dog("ab")];
console.log(names(dogs));
//= 2

//# may carry the actual element type
function show<T extends (number | string)[]>(xs: T): string { return xs.join(); }
const ns: number[] = [1, 2];
console.log(show(ns));
//= 1,2

//# cannot assign to 'length' because it is a read-only property
const r: readonly number[] = [1]; r.length = 0;
//! TS2540

//# property 'push' does not exist on type 'readonly number[]'
const r: readonly number[] = [1]; r.push(2);
//! TS2339

//# level 3 numeric element reads, reading `length`, iterating with `for…of`, spreading into a new array or an argument list, and calls to non-mutating …
function count(...xs: (number | string)[]): number { return xs.length; }
function f<T extends (number | string)[]>(xs: T): string { let t = ""; for (const x of xs) t += x; return `${xs[0]} ${xs.length} ${t} ${[...xs].length} ${count(...xs)} ${xs.slice(1).length}`; }
const ns: number[] = [1, 2];
console.log(f(ns));
//= 1 2 12 2 2 1

//# These include `at`, `includes`, `indexOf`, `lastIndexOf`, `join`, `slice`, `concat`, `flat`, `with`, `toReversed`, `toSorted`, `toSpliced`
function f<T extends (number | string)[]>(xs: T): string {
    return [xs.at(0), xs.includes(1), xs.indexOf(1), xs.lastIndexOf(1), xs.join(), xs.slice().length, xs.concat([]).length, xs.flat().length, xs.with(0, "a").length, xs.toReversed().length, xs.toSorted(() => 0).length, xs.toSpliced(0, 0).length].join(" ");
}
const ns: number[] = [1, 2];
console.log(f(ns));
//= 1 true 0 0 1,2 2 2 2 2 2 2 2

//# Passing the array to another parameter requires a declared read-only array type
function size(xs: readonly (number | string)[]): number { return xs.length; }
function f<T extends (number | string)[]>(xs: T): number { return size(xs); }
const ns: number[] = [1, 2];
console.log(f(ns));
//= 2

//# or the same proof for the receiving parameter.
function size<U extends (number | string)[]>(xs: U): number { return xs.length; }
function f<T extends (number | string)[]>(xs: T): number { return size(xs); }
const ns: number[] = [1, 2];
console.log(f(ns));
//= 2

//# unproved forwarding
function add(xs: (number | string)[]): void { xs.push("a"); }
function f<T extends (number | string)[]>(xs: T): void { add(xs); }
const ns: number[] = [1];
f(ns);
//! profile-assignability

//# level 3 visiting methods, map stops where its callback has removed an element
const xs = [1, 2, 3];
xs.map((x, i) => { if (i === 0) xs.length = 2; return x; });
//^ trap InvalidArray: The callback made the array shorter, so the next element is gone. Walk a copy, as in '[...a]'.

//# visiting methods, some and every stop early, and an empty array answers without a call
let seen = "";
console.log([1, 2, 3].some(x => { seen += x; return x > 1; }), [4, 5, 6].every(x => { seen += x; return x < 5; }), seen);
const none: number[] = [];
console.log(none.some(() => true), none.every(() => false));
//= true false 1245
//= false true

//# level 3 folding, one element without a starting value is the result, and a removed index is skipped
const one = [7]; let calls = 0;
console.log(one.reduce((a, b) => { calls++; return a + b; }), one.reduceRight((a, b) => { calls++; return a + b; }), calls);
const xs = [1, 2, 3, 4]; let at = "";
xs.reduce((n, x, i) => { at += i; if (i === 1) xs.length = 3; return n; }, 0);
console.log(at);
//= 7 7 0
//= 012

//# range positions, an empty range, a count past the end and positions written as undefined
const xs = [1, 2, 3];
console.log(xs.slice(undefined, undefined).join(), xs.slice(2, 1).length, xs.slice(9).length, xs.slice(0, NaN).length);
console.log(xs.splice(1, 1.9).join(), xs.splice(1, 9).join(), xs.join());
//= 1,2,3 0 0 0
//= 2 3 1

//# An open array in an object of a join, a spread length, flattening and iterators held as values work together.
function f(x: unknown, k: boolean): string {
  if (!Array.isArray(x)) return "none";
  const o = k ? { x, n: 1 } : { x: [0], n: 2 };
  const { x: y, n } = o;
  const flat = [...y].flat();
  const it = flat.values();
  it.next();
  const cut: [number, number] = [0, n];
  return flat.length + ":" + [...it].length + ":" + flat.toSpliced(...cut).length;
}
console.log(f([1, [2, 3]], true), f([1], false), f(1, true));
//= 3:2:2 1:0:0 none

//# A member that flat reads in generic code comes from either literal of a join.
function count<T>(k: boolean, t: T[]): number { const r = k ? { a: 1, t } : { b: 1, t }; return r.t.flat().length; }
console.log(count(true, [[1, 2], [3]]), count(false, ["a"]));
//= 3 1

//# an array that Array.isArray found goes where a readonly array of unknown values is written, and is the same array there
interface Point { readonly x: number }
class At { constructor(public x: number) {} }
class Held { readonly items: readonly unknown[]; constructor(x: object) { this.items = Array.isArray(x) ? x : []; } }
function show(x: unknown): string { return Array.isArray(x) ? "[" + all(x) + "]" : typeof x; }
function all(xs: readonly unknown[]): string { return xs.map(show).join(" "); }
function open(x: unknown): readonly unknown[] | null { return Array.isArray(x) ? x : null; }
function size<T>(x: T, n: (xs: readonly unknown[]) => number): number { return Array.isArray(x) ? n(x) : -1; }
const points: Point[] = [new At(1), { x: 2 }];
console.log(show(points), show([1, "a", [true, [null, undefined]]]), show([() => 1]));
const numbers = [1];
const same = open(numbers);
numbers.push(2);
console.log(same?.length, same === numbers, open(1), new Held([5]).items[0], new Held({ x: 1 }).items.length);
console.log(size([1, 2], xs => xs.length), size("a", xs => xs.length));
//= [object object] [number string [boolean [object undefined]]] [function]
//= 2 true null 5 0
//= 2 -1

//# a callback takes the array that Array.isArray found, and its iterators walk it
function f(x: unknown): string {
  if (!Array.isArray(x)) return "";
  let s = x.map((v, i, all) => all.length + i).join() + x.some((v, i, all) => all === x) + x.reduce((n: number, v, i, all) => n + all.length, 0);
  for (const [i, v] of x.entries()) s += i + typeof v;
  const walk = x.values();
  const first = walk.next();
  const o: { x: readonly unknown[] } = { x };
  s += o.x.length;
  return s + [...x.keys()].join() + typeof first.value + Array.from(x.values()).length;
}
console.log(f([1, 2]), f(["a"]));
//= 2,3true40number1number20,1number2 1true10string10string1

//# a member whose type is a type argument that names a readonly array of unknown values is that array
class Box<T> { constructor(readonly v: T) {} }
interface Slot<T> { readonly v: T }
const numbers: readonly number[] = [1, 2];
const b = new Box<readonly unknown[]>(numbers);
const s: Slot<readonly unknown[]> = { v: numbers };
const [first] = b.v;
console.log(b.v.length, b.v[1], first, b.v.map(x => typeof x).join(), s.v.length, b.v === numbers);
function f(x: unknown): number { if (!Array.isArray(x)) return 0; const c = new Box(x); return c.v.length; }
console.log(f([1, 2, 3]));
//= 2 2 1 number,number 2 true
//= 3

//# A loop bounded by its own counter does not write the slots of new Array<T>(n)
const n = 3; const a = new Array<number>(n); for (let n = 0; n < n; n++) a[n] = 1;
//! An array operation that can leave a hole is not in Caldril at level 4. Initialize every item. Use push to append or write an existing index.
//! An array operation that can leave a hole is not in Caldril at level 4. Initialize every item. Use push to append or write an existing index.

//# level 3 a list of objects of two types is read as a readonly list of what both have
interface HasA { readonly a: number }
const l = [{ a: 1 }, { a: 2, b: "x" }];
const v: readonly { a: number }[] = l;
const sum = (xs: readonly HasA[]): number => xs.reduce((s, x) => s + x.a, 0);
l.push({ a: 5 });
console.log(v.length, v[1].a, sum(l), v.filter(x => x.a > 1).map(x => x.a), v[0] === l[0], v.slice(1)[0].a);
for (const { a } of v) console.log(a);
class A { a = 7; } class B { a = 8; b = "x"; }
const m = [new A(), new B(), undefined];
const w: readonly (HasA | undefined)[] = m;
console.log(sum([new A(), new B()]), w[1]?.a, w[2]?.a);
//= 3 2 8 [2, 5] true 2
//= 1
//= 2
//= 5
//= 15 8 undefined

//# an assertion to a readonly list asks of each object what a variable of the type asks
interface A { a: number }
const l = [{ a: 2, b: 5 }];
const v: readonly A[] = l;
const w = v as readonly { a: number; b?: string }[];
//! Keeping a narrowed object type while another reference can change it is not in Caldril at level 4. The source type is 'readonly A[]' and the destination is 'readonly { a: number; b?: string | undefined; }[]' at '[]'. Use a readonly view with stable member types.

//# the function given to flatMap may give lists of objects of two types
const xs = [0, 1].flatMap(i => i === 0 ? [{ a: 1 }] : [{ a: 2, b: "x" }]);
const q = [{ a: 3, b: "y" }];
const ys = [0, 1].flatMap(i => { if (i === 0) return { a: 4 }; return q; });
ys.push({ a: 5 });
console.log(xs.map(x => x.a), ys.map(x => x.a), q.length, ys[1] === q[0]);
//= [1, 2] [4, 3, 5] 1 true

//# level 3 a list enters a union as the readonly list that the union has
const f = (v: readonly { a: number }[] | { a: number } | null): number => v === null ? 0 : Array.isArray(v) ? v.length : 1;
const g = (v: readonly { a: number }[] | string): string => typeof v === "string" ? v : v.map(x => x.a).join();
const l = [{ a: 2, b: "x" }, { a: 3, b: "y" }];
const h: { readonly v: readonly { a: number }[] | string } = { v: l };
console.log(f(l), f(l[0]!), f(null), g(l), g("q"), typeof h.v === "string" ? 0 : h.v[1]!.a);
//= 2 1 0 2,3 q 3

//# level 3 flat and flatMap over lists of two object types keep what each object has
const o = { x: [{ a: 1 }], w: [{ a: 2, b: "x" }] };
const l = Object.values(o).flat(); l[1]!.a = 9; console.log(l, o.w[0]!.a);
for (const e of l) if ("b" in e) console.log(e.b);
console.log((await Promise.all([Promise.resolve([{ a: 1 }]), Promise.resolve([{ a: 2, b: "x" }])])).flat());
const pair: [{ a: number }[], { a: number; b: string }[]] = [[{ a: 1 }], [{ a: 2, b: "x" }]];
console.log(pair.flat(), pair.flatMap(e => e).map(e => e.a), Object.entries(o).flatMap(([k, v]) => v.map(e => k + e.a)));
class C { a = 1; }
console.log(Object.values({ x: [new C()], w: [{ a: 2, b: "x" }] }).flat().map(e => e.a));
//= [{ a: 1 }, { a: 9, b: "x" }] 9
//= x
//= [{ a: 1 }, { a: 2, b: "x" }]
//= [{ a: 1 }, { a: 2, b: "x" }] [1, 2] ["x1", "w9"]
//= [1, 2]

//# level 3 A named function that never gives undefined folds from a start that is absent, or of a wider type
type T = { v: number; l?: T; r?: T };
const ins = (t: T | undefined, v: number): T => !t ? { v } : v < t.v ? { ...t, l: ins(t.l, v) } : { ...t, r: ins(t.r, v) };
console.log([3, 1].reduce<T | undefined>(ins, undefined), ([] as number[]).reduce<T | undefined>(ins, undefined));
const add = (t: number | null, v: number): number => (t ?? 5) + v;
console.log([3, 1].reduce<number | null>(add, null), [3, 1].reduceRight<number | null>(add, null), new Uint8Array([1, 2]).reduce<number | null>(add, null));
interface R { readonly n: number | null }
const f = (r: R, v: number): { n: number } => ({ n: (r.n ?? 0) + v });
console.log([1, 2].reduce<R>(f, { n: null }));
//= { v: 3, l: { v: 1 } } undefined
//= 9 9 8
//= { n: 3 }

//# level 3 a readonly view of a list is read out of a list of type parameter elements
const held = [2, 1];
const view: readonly (number | string)[] = held;
const first = <X>(l: X[]): X => l[0]!;
const last = <X>(l: X[]): X | undefined => l.pop();
console.log(first([view])[1], last([view])?.[0]);
//= 1 2

//# level 4 A spread can supply a set as an iterable array item
const sets = [new Set([1])];
const l: Iterable<number>[] = [];
l.push(...sets);
for (const row of l) console.log([...row].join());
//= 1

//# level 4 A checked postfix index uses the value before the increment
// spec: CMP-HIL-005(6)
function next(a: number[]): number { let i = 0; return i < a.length ? a[i++] : -1; }
console.log(next([7]), next([]));
//= 7 -1

//# level 4 A second postfix index cannot use the old check
function next(a: number[]): number { let i = 0; if (i < a.length) { i++; return a[i++]; } return -1; }
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.

//# level 4 A prefix index does not use the checked position
function next(a: number[]): number { let i = 0; return i < a.length ? a[++i] : -1; }
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.

//# level 3 An incomplete initialization loop must not manufacture a last item
const a = new Array<number>(3);
for (let i = 0; i < 2; ++i) a[i] = i;
console.log(a.length);
//^ trap InvalidArray: main.ts:1:11: NoHoles

//# level 3 An initialization loop must not expose the list to a callback
const a = new Array<number>(2);
function inspect(): number { return a.length; }
for (let i = 0; i < 2; ++i) a[i] = inspect();
console.log(a);
//^ trap InvalidArray: main.ts:1:11: NoHoles
