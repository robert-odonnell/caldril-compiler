//# function identity, a nested function is one value per evaluation of its scope
function make(n: number): () => number {
  function inner(): number {
    return n;
  }
  const a = inner;
  const b = inner;
  console.log(a === b);
  return inner;
}
const first = make(1);
const second = make(2);
console.log(`${first === second} ${first()} ${second()}`);
//= true
//= true
//= false 1 2

//# function identity, a shorthand property can be the only value use
function handler(): number { return 42; }
function registry(): { handler: () => number } { return { handler }; }
console.log(registry().handler === registry().handler);
console.log(registry().handler());
//= true
//= 42

//# function identity, declared functions are map keys and set members
type Op = (a: number, b: number) => number;
function add(a: number, b: number): number {
  return a + b;
}
function mul(a: number, b: number): number {
  return a * b;
}
const names = new Map<Op, string>();
names.set(add, "add");
names.set(mul, "mul");
names.set(add, "plus");
const used = new Set<Op>();
for (const op of [add, mul, add, add]) used.add(op);
console.log(`${names.size} ${names.get(add)} ${names.get(mul)} ${names.has(add)}`);
console.log(`${used.size} ${used.has(mul)}`);
used.delete(add);
console.log(`${used.size} ${used.has(add)}`);
//= 2 plus mul true
//= 2 true
//= 1 false

//# function variance, a throwing function expression is built with its callers result
function attempt<T>(work: (index: number) => T): void {
  try { console.log(work(4) === work(5)); }
  catch (error) { if (error instanceof RangeError) console.log(error.message); }
}
function fail(): never { throw new RangeError("called"); }
attempt<number>(() => fail());
attempt<number>(function (): never { return fail(); });
attempt<number>(() => { throw new RangeError("arrow"); });
attempt<string>(function (index): never { throw new RangeError("function " + index); });
//= called
//= called
//= arrow
//= function 4

//# level 3 gap sweep expressions, a compound assignment evaluates its object once
class Counter { count = 0; }
interface Tally { total: number }
const counters = [new Counter(), new Counter()];
let calls = 0;
function pick(i: number): Counter { calls++; return counters[i]; }
pick(0).count += 5;
pick(1).count++;
pick(1).count -= 10;
console.log(counters[0].count, counters[1].count, calls);
const maybe: Counter | null = counters[0];
maybe!.count *= 3;
console.log(counters[0].count);
const tallies: Tally[] = [{ total: 1 }, { total: 2 }];
let at = 0;
tallies[at++].total += 10;
tallies[at].total++;
console.log(tallies[0].total, tallies[1].total, at);
function tally(): Tally { calls++; return tallies[1]; }
const was = tally().total++;
console.log(was, tallies[1].total, calls);
//= 5 -9 3
//= 15
//= 11 3 1
//= 3 4 4

//# gap sweep expressions, a function that uses a later declaration is created after it
function area(w: number): number {
  const h = 3;
  function compute(): number { return w * h * scale; }
  const scale = 2;
  return compute();
}
console.log(area(4));
//= 24

//# level 3 Plain calls of detached methods throw when they access this
// spec: CMP-HIL-014(1)
class Counter {
  count = 0;
  add(n: number): number { this.count += n; return this.count; }
  describe(): string { return "counter " + this.count; }
}
class Loud extends Counter {
  override describe(): string { return "LOUD " + this.count; }
}
interface Named { label(prefix: string): string }
class Item implements Named {
  readonly name: string;
  constructor(name: string) { this.name = name; }
  label(prefix: string): string { return prefix + this.name; }
}
const c = new Counter();
const add = c.add;
try { add(2); } catch (e) { console.log(e instanceof TypeError); }
c.add(2);
c.add(3);
console.log(c.count, [1, 2, 3].map(n => c.add(n)).join(","));
const loud: Counter = new Loud();
const say = loud.describe;
loud.count = 7;
try { say(); } catch (e) { console.log(e instanceof TypeError); }
console.log(loud.describe());
let made = 0;
function make(): Counter { made++; return new Counter(); }
const fresh = make().add;
try { fresh(1); } catch (e) { console.log(e instanceof TypeError); }
try { fresh(1); } catch (e) { console.log(e instanceof TypeError); }
console.log(made);
const named: Named = new Item("x");
const label = named.label;
try { label("item "); } catch (e) { console.log(e instanceof TypeError); }
console.log(`${named.label("item ")} ${["a", "b"].map(x => new Item("y").label(x)).join(" ")}`);
const { describe } = c;
try { describe(); } catch (e) { console.log(e instanceof TypeError); }
console.log(c.describe());
const handlers: (() => string)[] = [c.describe, loud.describe];
for (const h of handlers) { try { h(); } catch (e) { console.log(e instanceof TypeError); } }
console.log([c.describe(), loud.describe()].join("; "));
//= true
//= 5 6,8,11
//= true
//= LOUD 7
//= true
//= true
//= 1
//= true
//= item x ay by
//= true
//= counter 11
//= true
//= true
//= counter 11; LOUD 7

//# gap sweep expressions, a named function expression calls itself
const fact = function go(n: number): number { return n <= 1 ? 1 : n * go(n - 1); };
const fib: (n: number) => number = function fib(n: number): number { return n < 2 ? n : fib(n - 1) + fib(n - 2); };
console.log(fact(6), fib(10), [1, 2, 3].map(function sq(x: number): number { return x * x; }).join(","));
//= 720 55 1,4,9

//# gap sweep expressions, a shorthand property reads its variable
const x = 3;
const o = { x };
console.log(o.x);
let n = 0;
function f(): number { const read = () => ({ n }); n = 5; return read().n; }
console.log(f());
function g(): number { let m = 1; const read = () => ({ m }); m = 7; return read().m; }
console.log(g());
//= 3
//= 5
//= 7

//# gap sweep expressions, assignments are values
class Node {
  value: number;
  next: Node | null;
  constructor(value: number, next: Node | null) { this.value = value; this.next = next; }
}
class Cache { value = ""; fill(): string { return (this.value = "filled"); } }
let a = 0;
let b = 0;
a = b = 7;
console.log(a, b);
let total = 1;
const doubled = (total *= 2);
const joined = (total += 3);
console.log(doubled, joined, total);
let s = "x";
console.log(`${(s += "y") + "!"} ${s}`);
let list: Node | null = new Node(1, new Node(2, new Node(3, null)));
let sum = 0;
let current: Node | null;
while ((current = list) !== null) {
  sum += current.value;
  list = current.next;
}
console.log(sum);
const cache = new Cache();
console.log(`${cache.fill()} ${cache.value}`);
const xs = [0, 0];
const v = (xs[1] = 4);
console.log(v, xs.join(","));
//= 7 7
//= 2 5 5
//= xy! xy
//= 6
//= filled filled
//= 4 0,4

//# level 3 gap sweep expressions, for of heads and nested patterns
interface Point { x: number; y: number }
class Holder { last = ""; }
const points: Point[] = [{ x: 1, y: 2 }, { x: 3, y: 4 }];
let sum = 0;
for (const { x, y } of points) sum += x * y;
console.log(sum);
let p = 0;
for (p of [5, 6, 7]) { if (p === 6) continue; console.log(p); }
console.log(p);
const h = new Holder();
for (h.last of ["a", "b"]) console.log(`${h.last}`);
const slots = [0, 0];
let i = 0;
for (slots[i++] of [8, 9]) {}
console.log(`${slots.join(",")} ${i}`);
let a = 0;
let b = 0;
for ([a, b] of [[1, 10], [2, 20]]) console.log(a, b);
let c = "";
for (c of "hé") console.log(`${c}`);
interface Segment { from: Point; to: Point }
const segments: Segment[] = [{ from: { x: 0, y: 0 }, to: { x: 2, y: 1 } }];
for (const { from: { x: x0 }, to: { x: x1, y: y1 } } of segments) console.log(x0, x1, y1);
class Path { pts: number[] = [4, 5]; }
const { pts: [q0, q1] } = new Path();
console.log(q0, q1);
const [{ x: px }, { y: py }] = points;
console.log(px, py);
outer: for (const n of [1, 2, 3]) {
  for (const m of [10, 20]) {
    if (m === 20) continue outer;
    if (n === 3) break outer;
    console.log(n, m);
  }
}
//= 14
//= 5
//= 7
//= 7
//= a
//= b
//= 8,9 2
//= 1 10
//= 2 20
//= h
//= é
//= 0 2 1
//= 4 5
//= 1 4
//= 1 10
//= 2 10

//# gap sweep expressions, functions declared in a block are closures
function outer(base: number): number {
  const step = 2;
  return twice(base);
  function twice(n: number): number { return once(once(n)); }
  function once(n: number): number { return n + step; }
}
console.log(outer(1));
function fact(n: number): number {
  function go(k: number, acc: number): number { return k <= 1 ? acc : go(k - 1, acc * k); }
  return go(n, 1);
}
console.log(fact(5));
function isEven(n: number): boolean {
  function even(k: number): boolean { return k === 0 ? true : odd(k - 1); }
  function odd(k: number): boolean { return k === 0 ? false : even(k - 1); }
  return even(n);
}
console.log(isEven(10), isEven(7));
const makers: (() => number)[] = [];
for (let i = 0; i < 3; i++) {
  function make(): number { return i * 10; }
  makers.push(make);
}
console.log(makers.map(f => f()).join(","));
class Greeter {
  name: string;
  constructor(name: string) {
    function shout(s: string): string { return s + "!"; }
    this.name = shout(name);
  }
  greet(times: number): string {
    let text = "";
    function add(piece: string): void { text = text + piece; }
    for (let i = 0; i < times; i++) add(this.name);
    return text;
  }
}
console.log(new Greeter("hi").greet(2));
const run = (x: number): number => {
  function inc(): number { return ++x; }
  inc();
  return inc();
};
console.log(run(5));
function pick(k: number): string {
  switch (k) {
    case 1: {
      function one(): string { return "one"; }
      return one();
    }
    default:
      function other(): string { return "other " + k; }
      return other();
  }
}
console.log(`${pick(1)} ${pick(3)}`);
{
  let count = 0;
  function tick(): number { return ++count; }
  tick();
  console.log(tick(), count);
}
function withDefaults(): string {
  function label(n: number, unit: string = "cm", note?: string): string { return n + unit + (note ?? ""); }
  return label(3) + " " + label(4, "mm") + " " + label(5, "m", "!");
}
console.log(withDefaults());
//= 5
//= 120
//= true false
//= 0,10,20
//= hi!hi!
//= 7
//= one other 3
//= 2 2
//= 3cm 4mm 5m!

//# level 3 gap sweep expressions, increments and decrements are values
let counter = 10;
function next(): number { return counter++; }
function before(): number { return --counter; }
class Ids {
  last = 0;
  take(): number { return this.last++; }
  skip(): number { return ++this.last; }
}
function run(): void {
  let i = 0;
  const a = i++;
  const b = ++i;
  const c = i--;
  const d = --i;
  console.log(a, b, c, d, i);
  let n = 0;
  const bump = () => ++n;
  const late = () => n--;
  console.log(bump(), bump(), late(), n);
  console.log(next(), next(), before(), counter);
  const ids = new Ids();
  console.log(ids.take(), ids.take(), ids.skip(), ids.last);
  const other = new Ids();
  const box = { ids: other };
  console.log(box.ids.last++, ++box.ids.last, other.last);
  const xs = [5, 6, 7];
  let k = 0;
  console.log(xs[k++]++, xs[k++]--, ++xs[k], xs.join(","), k);
}
run();
//= 0 2 2 0 0
//= 1 2 2 1
//= 10 11 11 11
//= 0 1 3 3
//= 0 2 2
//= 5 6 8 6,5,8 2

//# level 3 alone gap sweep expressions, the phase two identity probes run
// I02: the child assigns one object it built to two bindings of the caller; they must alias.
class Box { value: number = 0; }
async function child(a: (b: Box) => void, c: (b: Box) => void): Promise<number> {
  const box = new Box();
  a(box); c(box);
  box.value = 7;
  return 0;
}
async function run(): Promise<string> {
  let left: Box | null = null;
  let right: Box | null = null;
  await child(b => { left = b; }, b => { right = b; });
  left!.value += 1;
  return `${left === right} ${right!.value}`;
}
console.log(await run());

export {};
//= true 8

//# gap sweep expressions, the phase two identity probes run
// L01: the owner's example. A binding outlives the call that declared it (no task involved).
function counter(): () => number {
  let n = 0;
  return () => ++n;
}
const next = counter();
const a = next();
const b = next();
console.log(`${a} ${b}`);

export {};
//= 1 2

//# An optional method on a generic base is present when the class implements it
// spec: CMP-HIL-004(7), CMP-HIL-014(1)
class B<T> { constructor(readonly v: T) {} m?(x: T): T; n?(): T { return this.v; } }
class D<T> extends B<T> { override m(x: T): T { return x; } }
class E extends B<string> { override m(x: string): string { return x + "!"; } }
class F extends B<number> {}
class G extends D<number> { override m(x: number): number { return x * 3; } }
function use<T>(b: B<T>, x: T): T {
  const m = b.m;
  const { m: taken } = b;
  return m !== undefined && taken !== undefined ? taken(m(x)) : b.v;
}
console.log(use(new B(1), 2), use(new D(1), 2), use(new E("q"), "z"), use(new F(3), 4), use(new G(1), 2));
const b: B<string> = new E("a");
console.log(b.m?.("w") ?? "no", new B("a").m?.("w") ?? "no", b.n?.() ?? "x", new F(9).n?.() ?? 0);
if (b.m) { const sure = b.m; console.log(sure("in"), b.m("out")); }
class A { m?(): number; }
class Over<T> extends A { constructor(readonly t: T) { super(); } override m(): number { return 5; } }
const a: A = new Over("s");
const am = a.m;
console.log(am?.() ?? -1, new A().m === undefined);
//= 1 2 z!! 3 18
//= w! no a 9
//= in! out!
//= 5 true

//# level 4 A fixed method through a base type is stable beside an unrelated write
// spec: CMP-HIL-004(7), CMP-HIL-014(1)
class Base { run?(): number }
class Ready extends Base { override run(): number { return 7; } }
const instance: Base = new Ready();
const other = { run: () => 0 };
if (instance.run) {
  const call = instance.run;
  other.run = () => 8;
  console.log(call(), instance.run(), other.run());
}
//= 7 7 8

//# method value, a generic classes optional method is tested through an interface
class B<T> { m?(x: T): T; }
class D<T> extends B<T> { override m(x: T): T { return x; } }
class E extends B<string> { override m(x: string): string { return x + "!"; } }
interface V { m?(x: string): string }
const views: V[] = [new B<string>(), new D<string>(), new E()];
console.log(views.map(v => v.m?.("v") ?? "-").join());
//= -,v,v!

//# level 3 A detached Set method has no implicit receiver
const set = new Set<string>();
const add = set.add;
add("x");
//^ trap Caldril.TypeScript.Runtime.Error: Expected Set

//# level 4 Taking a Set method without a receiver requires a wrapper
const set = new Set<string>();
const add = set.add;
add("x");
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.

//# level 3 Arrows and explicit array visitor receivers preserve library method calls
const set = new Set<string>();
const add = (s: string) => set.add(s);
add("x");
add("y");
console.log(set.size, ["x", "y", "z"].map(set.has, set).join());
const xs: number[] = [];
const push = (...items: number[]) => xs.push(...items);
console.log(push(1, 2), push(3), xs.join());
const map = new Map([["a", 1], ["b", 2]]);
console.log(["a", "b", "c"].map(map.get, map).map(x => x ?? -1).join());
const trim = () => " hi ".trim();
const slice = (start?: number, end?: number) => "hello".slice(start, end);
console.log(trim() + "|", slice(1), slice(1, 3), slice());
const date = new Date(0); const time = () => date.toISOString();
const pattern = /a+/; const test = (s: string) => pattern.test(s);
const fixed = (digits?: number) => (12.5).toFixed(digits);
const utc = Date.UTC;
console.log(time(), test("baa"), fixed(2), fixed(), utc(1970, 0));
const bytes = new Uint8Array(3);
const fill = (n: number) => bytes.fill(n);
fill(7);
console.log(bytes.join(), xs.push === xs.push, typeof xs.push);
//= 2 true,true,false
//= 2 3 1,2,3
//= 1,2,-1
//= hi| ello el hello
//= 1970-01-01T00:00:00.000Z true 12.50 13 0
//= 7,7,7 true function

//# level 3 alone method value, a library method takes the signature the context asks for
// spec: CMP-HIL-014(1)
const xs = [1, 2, 3];
const map: (f: (x: number) => string) => string[] = f => xs.map(f);
const filter: (f: (x: number) => boolean) => number[] = f => xs.filter(f);
console.log(map(x => "n" + x).join(), filter(x => x > 1).join());
console.log([3, 9].map((x, i) => xs.indexOf(x, i)).join(), ["he", "lo", "lo"].map((x, i) => "hello".indexOf(x, i)).join());
const replace: (from: string, to: string) => string = (from, to) => "a-b".replace(from, to);
const of: (a: number, b: number) => number[] = Array.of;
console.log(replace("-", "+"), of(4, 5).join());
const values: (d: Record<string, number>) => number[] = Object.values;
const same: (a: number, b: number) => boolean = Object.is;
console.log(values({ a: 1, b: 2 }).join(), same(0, -0));
function each(f: (text: string, index: number) => void): void { ["a", "b"].forEach((text, index) => f(text, index)); }
each(console.log);
const holder: { log: (text: string) => void } = { log: console.log };
holder.log("held");
const then: (f: (x: number) => void) => Promise<void> = f => Promise.resolve(3).then(f);
await then(x => console.log(x));
//= n1,n2,n3 2,3
//= 2,-1 0,3,3
//= a+b 4,5
//= 1,2 false
//= a 0
//= b 1
//= held
//= 3

//# level 3 alone Evaluating the receiver of a detached method does not bind it
let made = 0;
function make(): Set<number> { made++; return new Set([1, 2]); }
const has = make().has;
if (made !== 1) throw new Error("evaluation count");
has(1);
//^ trap Caldril.TypeScript.Runtime.Error: Expected Set

//# level 3 alone Capture a library object once when creating the callback
let made = 0;
function make(): Set<number> { made++; return new Set([1, 2]); }
function test(set: Set<number>): (x: number) => boolean { return x => set.has(x); }
const has = test(make());
console.log(has(1), has(3), made, [1, 2, 3].filter(test(make())).join(), made);
const table = new Map<string, number>();
const get = (k: string) => table.get(k), set = (k: string, n: number) => table.set(k, n);
set("k", 4);
let push = (x: number): number => x;
const xs = [1];
push = x => xs.push(x);
console.log(get("k") ?? 0, push(5), xs.join());
function trimmer(text: string | undefined): (() => string) | undefined { return text === undefined ? undefined : () => text.trim(); }
const trim = trimmer(" a ");
console.log(trim !== undefined ? trim() : "none", trimmer(undefined) === undefined);
class Bag<T> { items: T[] = []; adder(): (x: T) => number { return x => this.items.push(x); } }
const bag = new Bag<string>();
bag.adder()("q");
function swap<K, V>(m: Map<K, V>, key: K, value: V): V | undefined { m.set(key, value); return m.get(key); }
console.log(bag.items.join(), swap(new Map([[1, "a"]]), 1, "b") ?? "");
async function later(ys: number[]): Promise<number> { const p = (x: number) => ys.push(x); await Promise.resolve(0); return p(3); }
console.log(await later([1]));
//= true false 1 1,2 2
//= 4 2 1,5
//= a true
//= q b
//= 2

//# level 3 method value, a method is a tag or a tags argument
// spec: CMP-HIL-014(1)
class C { k = 10; tag(s: TemplateStringsArray, n: number = 1): string { return s.join("|") + (n + this.k); } static mark(s: TemplateStringsArray, n = 2): string { return s[0] + n; } add(n: number, by: number = 2): number { return n + by + this.k; } }
const c = new C();
function apply(s: TemplateStringsArray, f: (n: number) => number): number { return f(s.length); }
const seen = new Set<string>();
function put(s: TemplateStringsArray, f: (x: string) => void): void { f(s[0]); }
console.log(c.tag`a${5}b`, c.tag`x`, apply`p${(n: number) => c.add(n)}q`);
put`word${(x: string) => seen.add(x)}`;
const tag: (s: TemplateStringsArray, n: number) => string = (s, n) => c.tag(s, n);
console.log(seen.has("word"), tag`y${1}`, C.mark`z`);
//= a|b15 x11 14
//= true y|11 z2

//# level 3 Methods on a union need a receiver only on paths that use it
// spec: CMP-HIL-014(1)
class C { m(x: number): number { return x; } only?(): number; }
class D { k = 5; m(x: number): number { return x * this.k; } only(): number { return this.k; } }
let made = 0;
function make(): C | D { made++; return made === 1 ? new C() : new D(); }
function use(u: C | D): string {
  const m = u.m;
  const { m: n } = u;
  try { console.log(m(2), n(3)); } catch (e) { console.log(e instanceof TypeError); }
  return `${u.m(2)} ${u.m(3)} ${[1, 2].map(x => u.m(x)).join()} ${u.only !== undefined ? u.only() : -1}`;
}
console.log(use(make()), use(make()));
const once = make().m;
try { once(1); } catch (e) { console.log(e instanceof TypeError); }
try { once(1); } catch (e) { console.log(e instanceof TypeError); }
console.log(made);
interface A { kind: "a"; go(n: number): string }
interface B { kind: "b"; go(): number }
function go(u: A | B): string { const g: (n: number) => string | number = u.go; return `${g(1)}`; }
const a: A = { kind: "a", go(n: number): string { return "a" + n; } };
const b: B = { kind: "b", go(): number { return 7; } };
console.log(go(a), go(b));
function tail(xs: number[] | string): string { const s: (from: number) => number[] | string = from => xs.slice(from); const r = s(1); return typeof r === "string" ? r : r.join("+"); }
console.log(tail([1, 2, 3]), tail("abc"));
//= 2 3
//= true
//= 2 3 1,2 -1 10 15 5,10 5
//= true
//= true
//= 3
//= a1 7
//= 2+3 bc

//# level 3 Method values and callbacks preserve optional arguments and defaults
// spec: CMP-HIL-014(1)
class C {
  k = 10;
  pad(n: number, by: number = 1): number { return n + by + this.k; }
  opt(n: number, s?: string): string { return n + (s ?? "-"); }
  #own(n: number, by: number = 2): number { return n * by; }
  own(): (n: number) => number { return this.#own; }
}
class D extends C { override pad(n: number, by: number = 5): number { return n + by; } }
const c = new C();
const pad = (n: number, by?: number) => c.pad(n, by);
console.log(pad(1), pad(1, 2), [1, 2].map(pad).join(), c.own()(4));
const d: C = new D();
const { pad: over, opt } = d;
let late = (n: number): number => 0;
({ pad: late } = d);
console.log(over(1), over(1, 2), late(1), opt(1), opt(1, "z"));
interface I { m(x: number, y?: number): number }
const view: I = { m(x: number, y: number = 3): number { return x + y; } };
function first<T extends I>(t: T): number { const m = t.m; return m(1); }
console.log([1, 2].map(view.m).join(), first(view));
class Box<T> { constructor(readonly value: T) {} or(x?: T): T { return x ?? this.value; } }
function open<U>(u: U): U { return new Box(u).or(); }
const box = new Box("s");
const or = (x?: string) => box.or(x);
console.log(or(), or("t"), open(4));
//= 12 13 11,13 8
//= 6 3 6 1- 1z
//= 1,3 4
//= s t 4

//# level 3 method value, a method with several calls takes the signature the context asks for
// spec: CMP-HIL-014(1)
class C {
  calls = 0;
  over(a: number): number;
  over(a: string): string;
  over(a: number | string): number | string { return a; }
  pick<T>(xs: T[], n: number = 0): T { this.calls++; return xs[n]; }
}
const c = new C();
const text: (a: string) => string = c.over;
const count: (a: number) => number = c.over;
const pick: (xs: string[]) => string = xs => c.pick(xs);
console.log(text("x"), count(2), pick(["s"]), [[1], [2, 3]].map((xs, i) => c.pick(xs, i)).join(), c.calls);
//= x 2 s 1,3 3

//# level 3 method value, a parenthesised callee is the call without parentheses
class C {
  constructor(readonly n: number) {}
  static add(a: number, b = 5): number { return a + b; }
  static both(a: number): number;
  static both(a: string): string;
  static both(a: number | string): number | string { return typeof a === "number" ? a + 1 : a + "!"; }
  static #twice(a: number, by = 2): number { return a * by; }
  static twice(a: number): number { return (this.#twice)(a); }
  plus(a = 1): number { return this.n + a; }
}
class D extends C { override plus(a = 5): number { return (super.plus)() + a; } }
class E { plus(a = 2): number { return a; } }
function add(a: number, b = 3): number { return a + b; }
const of = (o: C | E): number => (o.plus)();
console.log((C.add)(1), ((C.add))(1, 1), (C["add"])(2), (C.both)(1), (C.both)("s"), C.twice(4));
console.log((new C(1).plus)(), (new D(1).plus)(), of(new C(4)), of(new E()), (add)(1), (C.add)?.(1));
//= 6 2 7 2 s! 8
//= 2 7 5 2 4 6

//# method value, a pattern takes static members of a class
abstract class C {
  static fixed(a: number): number { return a; }
  static add(a: number, b = 5): number { return a + b; }
  static both(a: number): number;
  static both(a: string): string;
  static both(a: number | string): number | string { return typeof a === "number" ? a + 1 : a + "!"; }
  static same<T>(x: T): T { return x; }
  static count = 1;
  static readonly at = { x: 3 };
  static limit?: number;
  static get first(): string { console.log("first"); return "f"; }
  static get second(): string { console.log("second"); return "s"; }
  static own(): number { const { add } = this; return add(1, 1); }
}
class D extends C {}
const { fixed, add: plus, same, count, at: { x }, limit = 9 } = C;
C.count = 2;
console.log(fixed(1), plus(1), plus(1, 1), same("t"), count, x, limit, C.own());
const { second, first } = C;
const { add } = D;
console.log(second, first, fixed === C.fixed, plus === C.add, add === plus);
let both: (a: string) => string = a => a;
let now = 0;
({ both, count: now } = C);
console.log(both("q"), now);
const K = C;
const { fixed: held } = K;
console.log(held === fixed);
//= 1 6 2 t 1 3 9 2
//= second
//= first
//= s f true true true
//= q! 2
//= true

//# a static function that a pattern takes of a class is adapted to the target's type
class C { static g = (a: number): number => a; }
let g: (a: number) => number | string = a => a; ({ g } = C); console.log(g(2), g === C.g);
//= 2 true

//# method value, a static method with several calls is a value
class C {
  static show(a: number, b?: number): string { return a + ":" + (b ?? "-"); }
  static add(a: number, b = 5): number { return a + b; }
  static #twice(a: number, by = 2): number { return a * by; }
  static both(a: number): number;
  static both(a: string): string;
  static both(a: number | string): number | string { return typeof a === "number" ? a + 1 : a + "!"; }
  static same<T>(x: T, n?: number): T { return x; }
  static all(xs: number[]): string { const own = this.#twice; return xs.map(this.show).join() + " " + own(4) + own(4, 3); }
  static held = C.add;
}
const show = C.show;
const add = C.add;
console.log(show(1), show(1, 2), add(1), add(1, 1), add(1, undefined), C.held(2));
const one: (a: number) => number = C.add;
const number: (a: number) => number = C.both;
console.log(one(1), [7, 8].map(C.add).join(), number(1), ["x", "y"].map<string>(C.both).join());
function each<T>(xs: T[]): T[] { const f = C.add; f(1); return xs.map(C.same); }
console.log(C.all([1, 2]), each(["a", "b"]).join());
//= 1:- 1:2 6 2 6 7
//= 6 7,9 2 x!,y!
//= 1:0,2:1 812 a,b

//# level 4 Overloaded static methods need their promised return types proved
class B { static m(a: number, b = 2): number { return a + b; } static o(a: number): number; static o(a: string): string; static o(a: number | string): number | string { return a; } }
class D extends B {}
const f = B.m;
const o: (a: number) => number = B.o;
const again: (a: number) => number = D.o;
console.log(f === B.m, f === D.m, new Set([B.m, D.m]).size, o === again);
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.

//# level 3 Overloaded static methods retain their identity
class B { static m(a: number, b = 2): number { return a + b; } static o(a: number): number; static o(a: string): string; static o(a: number | string): number | string { return a; } }
class D extends B {}
const f = B.m;
const o: (a: number) => number = B.o;
const again: (a: number) => number = D.o;
console.log(f === B.m, f === D.m, new Set([B.m, D.m]).size, o === again);
//= true true 1 true

//# level 4 A generic static method retains its identity across a subclass
class B { static m(a: number, b = 2): number { return a + b; } static o<T extends number | string>(a: T): T { return a; } }
class D extends B {}
const f = B.m;
const o: (a: number) => number = B.o;
const again: (a: number) => number = D.o;
console.log(f === B.m, f === D.m, new Set([B.m, D.m]).size, o === again);
//= true true 1 true

//# level 3 Optional methods with optional arguments are called only where present
// spec: CMP-HIL-014(1)
class C { v = 2; m?(x: number, y?: number): number; }
class E extends C { override m(x: number, y: number = 1): number { return x + y + this.v; } }
const c: C = new E();
const m = c.m;
const { m: none } = new C();
console.log(m !== undefined ? c.m?.(1) : -1, none === undefined, c.m?.(4) ?? 0, new C().m?.(4) ?? -1);
if (c.m) { console.log(c.m(1, 1)); }
interface I { m?(x: number, y?: number): number }
const i: I = { m(x: number, y?: number): number { return x + (y ?? 7); } };
const empty: I = {};
const im = i.m;
console.log(im?.(1) ?? 0, empty.m === undefined);
//= 4 true 7 -1
//= 4
//= 8 true

//# level 3 alone An overloaded generic method is called through two typed callbacks
// spec: CMP-HIL-014(1)
const text: (x: string) => Promise<string> = x => Promise.resolve(x);
const number: (x: number | Promise<number>) => Promise<number> = x => Promise.resolve(x);
await text("a").then(v => console.log(v));
await number(3).then(v => console.log(v));
//= a
//= 3

//# level 3 Calling a detached imported method loses its receiver
import { Sub, Many, Cell, Base, sized } from "Lib/lib.ts";
import type { Plain, Sized } from "Lib/lib.ts";
const p: Plain = new Sub(3);
const get = p.get;
const { add } = p;
let late = (): number => 0;
({ get: late } = p);
console.log(get(), add(1), add(1, 1), late(), [1, 2].map(p.add).join());
const text = new Cell("a").or;
const { get: held } = new Cell(5);
console.log(text(), text("z"), held());
const over: (a: string) => string = new Many().over;
const first: (xs: number[]) => number = new Many().first;
console.log(over("k"), first([8]));
const s: Sized = sized(3);
const name = s.name;
console.log([1, 2].map(s.size).join(), name === undefined);
class Mine extends Base { override get(): number { return this.n + 70; } both(): number { const g = this.get; return g(); } }
const mine: Base = new Mine(2);
const own = mine.get;
const both = new Mine(3).both;
console.log(own(), both());
class Other { get(): number { return 6; } }
function either(u: Plain | Other): number { const g = u.get; return g(); }
function within<P extends Plain>(x: P): number { const g = x.get; return g() + x.get(); }
console.log(either(p), either(new Other()), within(p));
//@ Lib/lib.ts
export class Plain {
  constructor(readonly n: number) {}
  get(): number { return this.n; }
  add(a: number, b: number = 10): number { return this.n + a + b; }
  static make(): Plain { return new Plain(1); }
}
export class Sub extends Plain { override get(): number { return this.n * 100; } }
export class Many {
  over(a: number): number;
  over(a: string): string;
  over(a: number | string): number | string { return a; }
  first<T>(xs: T[]): T { return xs[0]; }
}
export class Cell<T> { constructor(readonly value: T) {} get(): T { return this.value; } or(x?: T): T { return x ?? this.value; } }
export class Base { constructor(readonly n: number) {} get(): number { return this.n; } }
export interface Sized { size(scale: number): number; name?(): string }
export function sized(k: number): Sized { return { size(scale: number): number { return k * scale; } }; }
//^ trap Caldril.TypeScript.Runtime.Error: Cannot convert undefined to object

//# level 3 Arrows preserve the receiver when a method crosses a project boundary
import { Sub, Many, Cell, Base, sized } from "Lib/lib.ts";
import type { Plain, Sized } from "Lib/lib.ts";
const p: Plain = new Sub(3);
const get = () => p.get();
const add = (a: number, b?: number) => p.add(a, b);
let late = (): number => 0;
late = () => p.get();
console.log(get(), add(1), add(1, 1), late(), [1, 2].map((x, i) => p.add(x, i)).join());
const words = new Cell("a"); const text = (x?: string) => words.or(x);
const count = new Cell(5); const held = () => count.get();
console.log(text(), text("z"), held());
const many = new Many(); const over = (a: string) => many.over(a);
const first = (xs: number[]) => many.first(xs);
console.log(over("k"), first([8]));
const s: Sized = sized(3);
const missing = s.name === undefined;
console.log([1, 2].map(x => s.size(x)).join(), missing);
class Mine extends Base { override get(): number { return this.n + 70; } both(): number { const g = () => this.get(); return g(); } }
const mine: Base = new Mine(2);
const own = () => mine.get();
const second = new Mine(3); const both = () => second.both();
console.log(own(), both());
class Other { get(): number { return 6; } }
function either(u: Plain | Other): number { const g = () => u.get(); return g(); }
function within<P extends Plain>(x: P): number { const g = () => x.get(); return g() + x.get(); }
console.log(either(p), either(new Other()), within(p));
//@ Lib/lib.ts
export class Plain {
  constructor(readonly n: number) {}
  get(): number { return this.n; }
  add(a: number, b: number = 10): number { return this.n + a + b; }
  static make(): Plain { return new Plain(1); }
}
export class Sub extends Plain { override get(): number { return this.n * 100; } }
export class Many {
  over(a: number): number;
  over(a: string): string;
  over(a: number | string): number | string { return a; }
  first<T>(xs: T[]): T { return xs[0]; }
}
export class Cell<T> { constructor(readonly value: T) {} get(): T { return this.value; } or(x?: T): T { return x ?? this.value; } }
export class Base { constructor(readonly n: number) {} get(): number { return this.n; } }
export interface Sized { size(scale: number): number; name?(): string }
export function sized(k: number): Sized { return { size(scale: number): number { return k * scale; } }; }
//= 300 14 5 300 4,6
//= a z 5
//= k 8
//= 3,6 true
//= 72 73
//= 300 6 600

//# level 3 A detached imported optional method may be absent or callable
import { Plain, Full, Box } from "Opt/lib.ts";
const full: Plain = new Full();
const opt = full.opt;
const { opt: none } = new Plain();
console.log(opt?.() ?? -1, none === undefined, full.opt?.() ?? -1, new Plain().opt?.() ?? -1);
class Own extends Plain { override opt(): number { return 8; } }
console.log(new Own().run(), new Plain().run());
class Twice extends Box<number> { override peek(x: number): number { return x * 2; } }
class Same<T> extends Box<T> { override peek(x: T): T { return x; } }
const box: Box<number> = new Twice(1);
const peek = box.peek;
console.log(peek?.(4) ?? -1, box.seen(3), new Same("a").seen("b"), new Box("s").seen("t"), new Box("s").peek === undefined);
//@ Opt/lib.ts
export class Plain { opt?(): number; run(): number { return this.opt?.() ?? -1; } }
export class Full extends Plain { override opt(): number { return 6; } }
export class Box<T> { constructor(readonly v: T) {} peek?(x: T): T; seen(x: T): T { const p = this.peek; return p !== undefined ? p(x) : this.v; } }
//= 6 true 6 -1
//= 8 -1
//= 8 6 b s true

//# A published optional method can have a later override that uses its receiver
import { Box } from "Opt/lib.ts";
class Child extends Box<number> { override peek(x: number): number { return this.v + x; } }
console.log(new Child(1).seen(3));
//@ Opt/lib.ts
export class Box<T> { constructor(readonly v: T) {} peek?(x: T): T; seen(x: T): T { const p = this.peek; return p !== undefined ? p(x) : this.v; } }
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.

//# An arrow checks and calls each optional method on the same object
import { Plain, Full, Box } from "Opt/lib.ts";
const full: Plain = new Full();
const opt = () => full.opt?.();
const none = new Plain().opt === undefined;
console.log(opt() ?? -1, none, full.opt?.() ?? -1, new Plain().opt?.() ?? -1);
class Own extends Plain { override opt(): number { return 8; } }
console.log(new Own().run(), new Plain().run());
class Twice extends Box<number> { override peek(x: number): number { return x * 2; } }
class Same<T> extends Box<T> { override peek(x: T): T { return x; } }
const box: Box<number> = new Twice(1);
const peek = (x: number) => box.peek?.(x);
console.log(peek(4) ?? -1, box.seen(3), new Same("a").seen("b"), new Box("s").seen("t"), new Box("s").peek === undefined);
//@ Opt/lib.ts
export class Plain { opt?(): number; run(): number { return this.opt?.() ?? -1; } }
export class Full extends Plain { override opt(): number { return 6; } }
export class Box<T> { constructor(readonly v: T) {} peek?(x: T): T; seen(x: T): T { return this.peek?.(x) ?? this.v; } }
//= 6 true 6 -1
//= 8 -1
//= 8 6 b s true

//# level 3 overload row, a parameter supplied at a type parameter keeps its presence test
function pick<A>(a: A): (x: A) => A;
function pick<A, B>(a?: A, b?: B): (x: A & B) => A {
  return (x) => a === undefined ? x : a;
}
console.log(`${pick<number | undefined>(undefined)(5)} ${pick(3)(5)}`);
//= 5 3

//# level 3 overload row, each overload row holds a union result as the promised member
function pipe<A, B, C>(f: (a: A) => B, g: (b: B) => C): (a: A) => C;
function pipe<A, B, C, D>(f: (a: A) => B, g: (b: B) => C, h: (c: C) => D): (a: A) => D;
function pipe<A, B, C, D, E>(f: (a: A) => B, g: (b: B) => C, h: (c: C) => D, k: (d: D) => E): (a: A) => E;
function pipe<A, B, C, D, E>(f: (a: A) => B, g: (b: B) => C, h?: (c: C) => D, k?: (d: D) => E): (a: A) => C | D | E {
  return (a) => {
    const c = g(f(a));
    if (h === undefined) {
      return c;
    }
    const d = h(c);
    return k === undefined ? d : k(d);
  };
}
const length = (text: string): number => text.length;
const show = (x: number): string => `<${x}>`;
const positive = (x: number): boolean => x > 0;
console.log(`${pipe(length, show)("abc")} ${pipe(length, show, length)("abcd")} ${pipe(show, length, show, length)(12345)}`);
console.log(`${pipe(length, (x: number) => x - 2, positive)("a")}`);
//= <3> 3 3
//= false

//# level 3 overload row, each overload row holds its input at its last callbacks stamp
function compose<R, T1, T2>(f1: (x: T1) => R, f2: (x: T2) => T1): (x: T2) => R;
function compose<R, T1, T2, T3>(f1: (x: T1) => R, f2: (x: T2) => T1, f3: (x: T3) => T2): (x: T3) => R;
function compose<R, T1, T2, T3, T4>(f1: (x: T1) => R, f2: (x: T2) => T1, f3: (x: T3) => T2, f4: (x: T4) => T3): (x: T4) => R;
function compose<R, T1, T2, T3, T4>(f1: (x: T1) => R, f2: (x: T2) => T1, f3?: (x: T3) => T2, f4?: (x: T4) => T3): (x: T2 & T3 & T4) => R {
  return (x) => {
    if (f3 === undefined) {
      return f1(f2(x));
    }
    
    return f1(f2(f3(f4 === undefined ? x : f4(x))));
  };
}
const show = (x: number): string => `<${x}>`;
const double = (x: number): number => x * 2;
const add3 = (x: number): number => x + 3;
const two = compose(show, double);
const three = compose(show, double, add3);
const length = (text: string): number => text.length;
const asNumber = (flag: boolean): number => flag ? 1 : 0;
const isEmpty = (text: string): boolean => text === "";
const four = compose(length, show, asNumber, isEmpty);
console.log(`${two(4)} ${three(4)} ${four("")} ${four("x")}`);
console.log(`${two === two} ${compose(show, double) === two}`);
//= <8> <14> 3 3
//= true false

//# structural callback, a callback takes the array at its own element type
const f = (x: number | string, i: number, all: readonly number[]) => all.length + ":" + x;
function sizes<T>(xs: T[]) { return xs.map((x, i, all: readonly T[]) => all.length); }
console.log([1, 2].map(f).join(), sizes(["a"]).join(), [[1], [2, 3]].map((x: readonly number[]) => x.length).join());
//= 2:1,2:2 1 1,2

//# level 4 A call before a captured constant is initialized traps on the read
function area(w: number): number {
  const early = compute();
  const scale = 2;
  function compute(): number { return w * scale; }
  return early;
}
console.log(area(4));
//^ trap NullDeref: main.ts:4:39: FirstValue before declaration of scale

//# level 4 An early call in the same block checks a captured binding
{ console.log(h()); const y = 2; function h(): number { return y; } }
//^ trap NullDeref: main.ts:1:64: 'y' is read before its declaration has run (FirstValue)

//# level 4 A function declared in a switch checks its capture on the first call
function g(k: number): number { switch (k) { case 1: const r = f(); const x = 5; function f(): number { return x; } return r; default: return 0; } }
console.log(g(1));
//^ trap NullDeref: main.ts:1:105: FirstValue before declaration of x

//# level 4 An initialized capture can be read from a switch function
function g(k: number): number { switch (k) { case 1: const x = 5; const r = f(); function f(): number { return x; } return r; default: return 0; } }
console.log(g(1));
//= 5

//# It is created where the block starts, before its first statement
{
  console.log(inBlock());
  function inBlock(): number { return 1; }
}
function outer(): number { return inner(); function inner(): number { return 2; } }
console.log(outer());
switch (1 as number) { case 1: console.log(inCase()); function inCase(): number { return 3; } }
//= 1
//= 2
//= 3

//# level 4 An indirect early call checks the captured binding
{
  console.log(f());
  let a = 1;
  function f(): number { return a; }
  a = 2;
}
//^ trap NullDeref: main.ts:4:33: 'a' is read before its declaration has run (FirstValue)

//# it is then created just after the last such declaration
{
  const a = 1;
  const b = 2;
  console.log(f());
  function f(): number { return a + b; }
}
//= 3

//# A call passes an omitted argument as absent, and the function's defaults apply.
{
  function f(a?: number, b: number = 5): string { return `${a === undefined} ${b}`; }
  console.log(f());
}
//= true 5

//# Used as a value, it is its closure, one per evaluation of its block: every mention in one evaluation is the same value (`===` holds)
{
  function f(): number { return 1; }
  const a = f;
  const b = f;
  console.log(a === b);
}
//= true

//# a block's function with a default is a value, and its default applies where the type passes nothing
{
  let calls = 0;
  function parse(s: string, radix = 10): number { calls++; return Number.parseInt(s, radix); }
  const own = parse;
  const one: (s: string) => number = parse;
  const two: (s: string, radix: number) => number = parse;
  console.log(own("11"), own("11", 2), one("11"), two("11", 2), ["1", "2", "11"].map(parse).join(), calls);
}
//= 11 3 11 3 1,NaN,3 7

//# a block's function at one function type is one value in one evaluation, also from a closure and a generator
type Handler = (x: number) => void;
class Bus {
  private readonly handlers = new Set<Handler>();
  on(h: Handler): void { this.handlers.add(h); }
  off(h: Handler): boolean { return this.handlers.delete(h); }
  send(x: number): void { for (const h of this.handlers) h(x); }
}
function use(bus: Bus, name: string): () => boolean {
  function show(x: number, times?: number): void { console.log(name, x, times === undefined); }
  bus.on(show);
  bus.on(show);
  return () => bus.off(show);
}
function* steps(bus: Bus): Generator<boolean> {
  function show(x: number, text = "d"): void { console.log(text, x); }
  bus.on(show);
  yield true;
  bus.send(5);
  yield bus.off(show);
}
const bus = new Bus();
const stopA = use(bus, "a");
const stopB = use(bus, "b");
bus.send(1);
console.log(stopA(), stopA());
bus.send(2);
console.log(stopB(), [...steps(bus)].join());
//= a 1 true
//= b 1 true
//= true false
//= b 2 true
//= d 5
//= true true,true

//# a block's function with an optional parameter as a value in generic code
function each<T>(xs: T[], show: (x: T) => string): string {
  const seen: T[] = [];
  function put(x: T, i?: number): string { seen.push(x); return `${show(x)}${i ?? "-"}`; }
  const one: (x: T) => string = put;
  const again: (x: T) => string = put;
  return `${xs.map(put).join()} ${xs.map(x => one(x)).join()} ${one === again} ${seen.length}`;
}
console.log(each([1, 2], x => `n${x}`), each(["a"], x => x));
//= n10,n21 n1-,n2- true 4 a0 a- true 2

//# a file's function with a default gets the index that map passes, and the type rules let it
function parse(s: string, radix = 10): number { return Number.parseInt(s, radix); }
function label(x: number, prefix?: string): string { return (prefix ?? "none") + x; }
console.log(["1", "2", "11"].map(parse).join(), [1, 2].map(x => label(x)).join());
const own = label;
const one: (x: number) => string = label;
console.log(own(1), own(1, "p"), one(2), own === label, typeof parse);
//= 1,NaN,3 none1,none2
//= none1 p1 none2 true function

//# an optional parameter that the type passes at another type is refused by TypeScript
function label(x: number, prefix?: string): string { return (prefix ?? "none") + x; }
console.log([1, 2].map(label).join());
//! TS2345

//# a function with a default at one function type is one value, in a Set, in a field and by ===
function on(x: number, scale = 2): number { return x * scale; }
type Handler = (x: number) => number;
const handlers = new Set<Handler>([on]);
handlers.add(on);
const table: { h: Handler; o?: Handler } = { h: on };
const short: { on: Handler } = { on };
function same(h: Handler): boolean { return h === on; }
console.log(handlers.size, table.h === on, on !== table.h, same(on), same(short.on), table.h(4), table.o === on, handlers.delete(on), handlers.size);
//= 1 true false true true 8 false true 0

//# a function with a default in a case, and as the default of a pattern, a parameter and a tuple
type F = (x: number) => number;
function add(a: number, b = 1): number { return a + b; }
class Base { run(f: F): number { return f(1); } }
class Derived extends Base { override run(f: F = add): number { return super.run(f) + super.run(add); } }
const { f = add }: { f?: F } = {};
const [g = add]: F[] = [];
switch (f) { case add: console.log("same"); break; default: console.log("other"); }
console.log(new Derived().run(), f(3), g(4), g === add);
//= same
//= 4 4 5 true

//# level 4 A function with a default parameter keeps its identity through an unknown value
function add(a: number, b = 1): number { return a + b; }
const f: (a: number) => number = add;
const v: unknown = f;
console.log(v === add);
//= true

//# a default is evaluated at each call of the value that omits it, and null and an async result pass through
let next = 0;
function id(name: string, n = ++next): string { return name + n; }
async function later(x: number, plus = 1): Promise<number> { await Promise.resolve(); return x + plus; }
function first(xs: readonly string[] = ["d"], sep: string | null = "-"): string { return xs.join(sep ?? "+"); }
const make: (name: string) => string = id;
const wait: (x: number) => Promise<number> = later;
const none: () => string = first;
const both: (xs: string[], sep: null) => string = first;
console.log(make("a"), make("b"), await wait(1), (await Promise.all([1, 2].map(later))).join(), none(), both(["x", "y"], null));
//= a1 b2 2 1,3 d x+y

//# a value of a function with optional parameters returned, passed, chosen and stored in a union
function add(a: number, b = 1): number { return a + b; }
function mul(a: number, b?: number): number { return a * (b ?? 10); }
function pick(up: boolean): (a: number) => number { return up ? add : mul; }
function run(f: (a: number) => number, x: number): number { return f(x); }
const held: string | ((a: number) => number) = add;
const list: ((a: number) => number)[] = [add, mul];
let maybe: ((a: number) => number) | undefined = undefined;
maybe ??= mul;
console.log(pick(true)(1), pick(false)(1), run(add, 5), typeof held === "string" ? 0 : held(7), list.map(f => f(2)).join(), maybe(3));
console.log([3, 4].reduce(add), [3, 1, 2].sort((a, b) => add(a, -b)).join());
//= 2 10 6 8 3,20 30
//= 7 1,2,3

//# a predicate and a type guard with an optional parameter
function big(x: number, least = 1): boolean { return x > least; }
function isText(x: string | number, i?: number): x is string { return typeof x === "string"; }
const mixed: (string | number)[] = ["a", 1, "b"];
const texts: string[] = mixed.filter(isText);
console.log([3, 1, 2].filter(big).join(), texts.join(), [1, 2].some(big));
//= 3 a,b true

//# another project's function with a default is the value its library publishes
import { parse, held } from "Lib/lib.ts";
import * as L from "Lib/lib.ts";
const own = parse;
console.log(own("11"), own("11", 2), ["1", "11"].map(parse).join(), own === held, L.parse === held);
//@ Lib/lib.ts
export function parse(s: string, radix = 10): number { return Number.parseInt(s, radix); }
export const held = parse;
//= 11 3 1,NaN true true

//# another project's function with a default is stored as a type that leaves the default out
import { parse } from "Lib/lib.ts";
const f: (s: string) => number = parse;
console.log(f("1"));
//@ Lib/lib.ts
export function parse(s: string, radix = 10): number { return Number.parseInt(s, radix); }
//= 1

//# a function reached through a module object, and by another name
import * as M from "./lib.ts";
import parse, { scale as grow } from "./lib.ts";
const f: (x: number) => number = M.scale;
const g: (x: number) => number = grow;
const p: (s: string) => number = parse;
console.log(f(2), f === g, f === M.scale, p("12"), ["1", "11"].map(M.default).join());
//@ lib.ts
export function scale(x: number, by = 3): number { return x * by; }
export default function parse(s: string, radix = 10): number { return Number.parseInt(s, radix); }
//= 6 true true 12 1,NaN

//# level 3 an overloaded function takes the signature that the expected type asks for
function twice(x: number): number;
function twice(x: string): string;
function twice(x: number, times: number): number;
function twice(x: number | string, times = 2): number | string { return typeof x === "number" ? x * times : x + x; }
const n: (x: number) => number = twice;
const s: (x: string) => string = twice;
const again: (x: number) => number = twice;
function run(f: (x: string) => string): string { return f("r"); }
console.log(n(4), s("a"), run(twice), n === again, n === twice, ["a", "b"].map(x => twice(x)).join());
//= 8 aa rr true true aa,bb

//# level 4 An overload must account for the index a callback implementation consumes
function twice(x: number): number;
function twice(x: string): string;
function twice(x: number | string, times = 2): number | string { return typeof x === "number" ? x * times : x + x; }
console.log(["a", "b"].map<string>(twice).join());
//! Using a callback that cannot accept all supplied arguments is not in Caldril at level 4. Wrap it in an arrow that passes only the accepted arguments.

//# level 4 An explicit callback passes only the intended argument
function twice(x: number): number;
function twice(x: string): string;
function twice(x: number | string, times = 2): number | string { return typeof x === "number" ? x * times : x + x; }
console.log(["a", "b"].map<string>(x => twice(x)).join());
//= aa,bb

//# an overloaded function gets the index where the signature it takes has a parameter for it
function at(x: string): string;
function at(x: number, i: number): number;
function at(x: string | number, i?: number): string | number { return typeof x === "string" ? x : x * 10 + (i ?? 9); }
const f: (x: number, i: number) => number = at;
console.log([1, 2].map<number>(at).join(), f(1, 2));
//= 10,21 12

//# an overloaded function of a block as a value
{
  const suffix = "!";
  function show(x: number): string;
  function show(x: string): string;
  function show(x: number | string): string { return x + suffix; }
  const n: (x: number) => string = show;
  const s: (x: string) => string = show;
  console.log(n(1), s("a"), n === show);
}
//= 1! a! true

//# level 3 an overloaded function where no function type says which signature is called by each
function twice(x: number): number;
function twice(x: string): string;
function twice(x: number | string): number | string { return typeof x === "number" ? x * 2 : x + x; }
const t = twice;
console.log(typeof twice, t(2) + 1, t("s").length);
//= function 5 2

//# a function expression with more parameters than the type passes: they are undefined, or their defaults
type F = (x: number) => string;
const a: F = (x, y?: number) => `${x} ${y === undefined}`;
const b: F = function (x: number, y = x + 1, { z } = { z: y * 2 }): string { return `${x} ${y} ${z}`; };
const c: string | F = (x, y: string = "d") => { const inner = () => { y += "!"; return y; }; inner(); return y + x; };
const none: () => number = (n = 4) => n;
const o: { f: F } = { f: (x, y?: string) => y ?? `none${x}` };
console.log(a(1), b(2), typeof c === "string" ? "" : c(3), none(), o.f(5));
console.log(["p", "q"].map((s, i, all, last = "z") => s + i + all.length + last).join(), ["1", "11"].map((s, radix = 10) => Number.parseInt(s, radix)).join());
const wait: (x: number) => Promise<number> = async (x, y = 2) => { await Promise.resolve(); return x * y; };
console.log(await wait(4));
//= 1 true 2 3 6 d!3 4 none5
//= p02z,q12z 1,NaN
//= 8

//# such a function expression in generic code, and a named one
function wrap<T>(x: T): (y: T) => T[] { const f: (y: T) => T[] = (y, z: T = x) => [y, z]; return f; }
const named: (x: number) => number = function twice(x: number, by = 2): number { return x * by; };
console.log(wrap(1)(2).join(), wrap("a")("b").join(), named(4));
//= 2,1 b,a 8

//# a function expression whose own body calls it by name takes all of its parameters there
const sum: (n: number) => number = function add(n: number, so = 0): number { return n === 0 ? so : add(n - 1, so + n); };
console.log(sum(3));
//= 6

//# a required parameter beyond those of the expected type is TypeScript's error
const f: (x: number) => number = (x: number, y: number) => x + y;
//! TS2322

//# project export, an imported function is one value in every project
import half, { twice, make, read, count, later, isTwice, off, apply } from "Lib/lib.ts";
import * as L from "Lib/lib.ts";
import { twice as again, held } from "Middle/middle.ts";
const f = twice;
console.log(f(2), apply(twice, 4), [1, 2].map(twice).join(), apply(half, 3));
console.log(f === twice, L.twice === f, again === f, held === f, isTwice(f), isTwice(half));
console.log([1, 2].map(make).map(read).join(), off(L.twice), off(twice));
const o = { twice, g: (count) };
console.log(o.twice(5), o.g(1, 7, 8), await [later][0]!(1));
//@ Lib/lib.ts
export interface P { a: number }
export function twice(x: number): number { return x * 2; }
export default function half(x: number): number { return x / 2; }
export function make(a: number): P { return { a }; }
export function read(p: P): number { return p.a; }
export function count(x: number, ...rest: number[]): number { return x + rest.length; }
export async function later(x: number): Promise<number> { await Promise.resolve(); return x + 1; }
export function isTwice(f: (x: number) => number): boolean { return f === twice; }
const handlers = new Set<(x: number) => number>([twice]);
export function off(f: (x: number) => number): boolean { return handlers.delete(f); }
export function apply(f: (x: number) => number, x: number): number { return f(x); }
//@ Middle/middle.ts
import { twice } from "Lib/lib.ts";
export { twice } from "Lib/lib.ts";
export const held: (x: number) => number = twice;
//= 4 8 2,4 1.5
//= true true true true true false
//= 1,2 true false
//= 10 3 2

//# `f === f` holds
function f(): number { return 1; }
console.log(f === f);
//= true

//# a `Map` keyed by `f`…find it again
function f(): number { return 1; }
const m = new Map<() => number, number>();
m.set(f, 1);
console.log(m.get(f) ?? 0);
//= 1

//# Bind parameters from left to right at entry.
function say(s: string): string { console.log(s); return s; }
function f(a: string = say("a"), b: string = say("b")): void {}
f();
//= a
//= b

//# Object and array binding patterns.
function f({ a, b }: { a: number; b: number }, [c]: [number]): void { console.log(a, b, c); }
f({ a: 1, b: 2 }, [3]);
//= 1 2 3

//# level 3 class member form, direct overloads use the implementation and check results
class C {
  static id(x: number): number;
  static id(x: string): string;
  static id(x: number | string): number | string { return x; }
}
console.log(C.id(3) + 1, C.id("a") + "b");
//= 4 ab

//# One implementation executes them all.
function size(a: string): number;
function size(a: number[]): number;
function size(a: string | number[]): number { return a.length; }
console.log(size("abc"), size([1, 2]));
//= 3 2

//# level 3 a body that gives `any` is tested as the type the overload promises
function f(a: string): string;
function f(a: number): number;
function f(a: any): any { return 1; }
const s: string = f("a");
console.log(s);
//^ trap TypeMismatch: main.ts:4:19: OverloadHolds for string

//# level 3 An overloaded name is called directly. To pass one overload of a function as a value, wrap that call in an arrow function
function f(a: string): string;
function f(a: number): number;
function f(a: string | number): string | number { return a; }
const g = (a: string): string => f(a);
console.log(g("a"));
//= a

//# level 3 the implementation's type argument fits both the parameter and the result
function wrap(a: number): (number | string)[];
function wrap<A>(a: A): A[];
function wrap<X>(a: X): X[] { return [a]; }
const xs = wrap(1);
xs.push("z");
for (const x of xs) console.log(typeof x, x);
console.log(wrap("q").join());
//= number 1
//= string z
//= q

//# level 3 an implementation with a rest parameter and other type parameters
function last(a: number, b: number): number;
function last<T>(...xs: T[]): T | undefined;
function last<T>(...xs: T[]): T | undefined { return xs[xs.length - 1]; }
console.log(last(1, 2) + 1, last("a", "b", "c"));
//= 3 c

//# level 3 a promise of a narrower result, by a function and by an async one
function load(a: string): Promise<string>;
function load(a: number): Promise<number>;
function load(a: string | number): Promise<string | number> { return Promise.resolve(a); }
function wait(a: string): Promise<string>;
function wait(a: number): Promise<number>;
async function wait(a: string | number): Promise<string | number> { if (a === "bad") throw new Error("bad"); return a; }
console.log((await load("ab")).length, (await load(2)) + 1, (await wait("abc")).length);
try { await wait("bad"); } catch (e) { console.log((e as Error).message); }
//= 2 3 3
//= bad

//# level 3 alone a promise that settles with something else than the overload promises
function load(a: string): Promise<string>;
function load(a: number): Promise<number>;
function load(a: string | number): Promise<string | number> { return Promise.resolve(1); }
console.log((await load("ab")).length);
//^ trap TypeMismatch

//# level 3 an overloaded generic static method
class C {
  static m<T>(a: T): T;
  static m<T>(a: T, b: T): T;
  static m<T>(a: T, b?: T): T { return b ?? a; }
}
console.log(C.m(1), C.m("a", "b"));
//= 1 b

//# level 3 an overloaded generator static method, and one with overloads of other type parameters
class C {
  static g(a: number): Generator<number>;
  static g(a: number, b: number): Generator<number>;
  static *g(a: number, b?: number): Generator<number> { yield a; if (b !== undefined) yield b; }
  static p(a: string): string;
  static p<T>(a: T, n: number): T;
  static p<T>(a: T, n?: number): T { return a; }
}
console.log([...C.g(1)].join(), [...C.g(1, 2)].join(), C.p("q"), C.p(3, 4));
//= 1 1,2 q 3

//# level 3 alone overloads of a static method that need the implementation at types of their own
class P<Unused> {
  static pipe<A, B>(a: A, f: (a: A) => B): B;
  static pipe<A, B, C>(a: A, f: (a: A) => B, g: (b: B) => C): C;
  static pipe<A, B, C>(a: A, f: (a: A) => B, g?: (b: B) => C): B | C { const b = f(a); return g === undefined ? b : g(b); }
  static of(a: number): (number | string)[];
  static of<X>(a: X): X[];
  static of<X>(a: X): X[] { return [a]; }
  static last(a: number, b: number): number;
  static last<T>(...xs: T[]): T | undefined;
  static last<T>(...xs: T[]): T | undefined { return xs[xs.length - 1]; }
  static load(a: string): Promise<string>;
  static load<T>(a: T, b: T): Promise<T>;
  static async load<T>(a: T, b?: T): Promise<T> { return b ?? a; }
}
class Q extends P<string> {
  static twice(n: number): string { return super.pipe(n, x => x * 2, x => `${x}`) + this.pipe(n, x => x + 1); }
}
console.log(P.pipe(1, n => n + 1), P.pipe(1, n => n + 1, n => `<${n}>`), Q.twice(4), Q.pipe("ab", s => s.length));
const xs = P.of(1);
xs.push("z");
console.log(xs.join(), P.last(1, 2) + 1, P.last("a", "b"), (await P.load("abc")).length, await P.load(1, 2));
//= 2 <2> 85 2
//= 1,z 3 b 3 2

//# one signature of an overloaded generic static method, as a value
class C {
  static p(a: string): string;
  static p<T>(a: T, n: number): T;
  static p<T>(a: T, n?: number): T { return a; }
}
const f: (a: string) => string = C.p;
const g: (a: number, n: number) => number = C.p;
console.log(f("k"), g(1, 2));
//= k 1

//# A library can expose a concrete overload of an implementation with a related generic callback
// spec: CMP-HIL-006(12)
import { visit } from "L/visit.ts";
visit(41, n => console.log(n + 1));
visit("abc", s => console.log(s.length));
//@ L/visit.ts
export function visit(value: number, consume: (value: number) => void): void;
export function visit(value: string, consume: (value: string) => void): void;
export function visit<T>(value: T, consume: (value: T) => void): void { consume(value); }
//= 42
//= 3

//# level 4 A generic body cannot give a callback the wrong type from an overload
// spec: CMP-HIL-006(12)
function visit(value: number, consume: (value: string) => void): void;
function visit<T>(value: T, consume: (value: T) => void): void { consume(value); }
visit(41, value => console.log(value.length));
//! overload-implementation

//# level 4 An overload cannot give two independent types to a body whose parameters share one type
// spec: CMP-HIL-006(12)
function visit<A, B>(value: A, consume: (value: B) => void): void;
function visit<T>(value: T, consume: (value: T) => void): void { consume(value); }
visit<number, string>(41, value => console.log(value.length));
//! overload-implementation

//# A generic implementation may reorder the overload's type parameters
// spec: CMP-HIL-006(12)
function both<A, B>(x: A, y: B, consume: (x: A, y: B) => void): void;
function both<Y, X>(x: X, y: Y, consume: (x: X, y: Y) => void): void { consume(x, y); }
both(3, "ab", (n, s) => console.log(n + 1, s.length));
//= 4 2

//# level 4 An overload cannot widen a constrained implementation parameter
// spec: CMP-HIL-006(12)
class Worker {
  apply(x: number | string): void;
  apply<T extends number>(x: T): void { console.log(x.toFixed(2)); }
}
new Worker().apply("a");
//! overload-implementation

//# A concrete overload can prove the result of a generic body across a module boundary
// spec: CMP-HIL-004(4)
import { identity } from "L/identity.ts";
console.log(identity(41) + 1, identity("abc").length);
//@ L/identity.ts
export function identity(value: number): number;
export function identity(value: string): string;
export function identity<T>(value: T): T { return value; }
//= 42 3

//# level 4 An overload result cannot supply a type argument missing from the implementation inputs
// spec: CMP-HIL-004(4)
function choose(value: unknown): number;
function choose<T>(value: unknown): T { throw new Error(); }
console.log(choose("x") + 1);
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.

//# level 4 An interface's shorter overload cannot hide the implementation's extra callback parameter
// spec: CMP-HIL-012(6)
interface I { k(x: number): number; k(x: number, i: number): number; }
const o: I = { k(x: number, i?: number, suffix?: string): number { return x + (i ?? 0) + (suffix?.length ?? 0); } };
console.log([1, 2].map(o.k).join());
//! overload-implementation

//# an overload whose implementation cannot run it as a template of its own, or that needs carriers the selected overload does not provide
function pipe<A, B, C>(f: (a: A) => B, g: (b: B) => C): (a: A) => C;
function pipe<A, B, C, D>(f: (a: A) => B, g: (b: B) => C, h: (c: C) => D): (a: A) => D;
function pipe<A, B, C, D, E>(f: (a: A) => B, g: (b: B) => C, h: (c: C) => D, k: (d: D) => E): (a: A) => E;
function pipe<A, B, C, D, E>(f: (a: A) => B, g: (b: B) => C, h?: (c: C) => D, k?: (d: D) => E): (a: A) => C | D | E {
  return (a) => {
    const c = g(f(a));
    if (h === undefined) {
      return c;
    }
    const d = h(c);
    return k === undefined ? c : k(d);
  };
}
console.log(`${pipe((x: number) => x, (x: number) => x)(1)}`);
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.

//# level 3 an optional parameter that the overload lacks, kept in a constant
function compose<R, T1, T2>(f1: (x: T1) => R, f2: (x: T2) => T1): (x: T2) => R;
function compose<R, T1, T2, T3>(f1: (x: T1) => R, f2: (x: T2) => T1, f3: (x: T3) => T2): (x: T3) => R;
function compose<R, T1, T2, T3, T4>(f1: (x: T1) => R, f2: (x: T2) => T1, f3: (x: T3) => T2, f4: (x: T4) => T3): (x: T4) => R;
function compose<R, T1, T2, T3, T4>(f1: (x: T1) => R, f2: (x: T2) => T1, f3?: (x: T3) => T2, f4?: (x: T4) => T3): (x: T2 & T3 & T4) => R {
  return (x) => {
    if (f3 === undefined) {
      return f1(f2(x));
    }
    const last = f4;
    console.log(last === undefined);
    return f1(f2(f3(f4 === undefined ? x : f4(x))));
  };
}
console.log(`${compose((x: number) => x, (x: number) => x, (x: number) => x)(1)}`);
//= true
//= 1

//# an overload whose implementation cannot run it as a template of its own, or that needs carriers the selected overload does not provide
function compose<R, T1, T2>(f1: (x: T1) => R, f2: (x: T2) => T1): (x: T2) => R;
function compose<R, T1, T2, T3>(f1: (x: T1) => R, f2: (x: T2) => T1, f3: (x: T3) => T2): (x: T3) => R;
function compose<R, T1, T2, T3, T4>(f1: (x: T1) => R, f2: (x: T2) => T1, f3: (x: T3) => T2, f4: (x: T4) => T3): (x: T4) => R;
function compose<R, T1, T2, T3, T4>(f1: (x: T1) => R, f2: (x: T2) => T1, f3?: (x: T3) => T2, f4?: (x: T4) => T3): (x: T2 & T3 & T4) => R {
  return (x) => {
    if (f3 === undefined) {
      return f1(f2(x));
    }
    f2(x);
    return f1(f2(f3(f4 === undefined ? x : f4(x))));
  };
}
console.log(compose((x: number) => x, (x: number) => x)(1));
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.

//# an overload whose implementation cannot run it as a template of its own, or that needs carriers the selected overload does not provide
function choose<T>(x: T): () => number; function choose<A,B>(x: A, y?: B): () => string | number { return () => 'bad'; } console.log(choose(1)());
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.

//# level 3 An overloaded generic function declaration whose implementation signature contains an intersection of two or more of its type parameters
function compose<R, T1, T2>(f1: (x: T1) => R, f2: (x: T2) => T1): (x: T2) => R;
function compose<R, T1, T2, T3>(f1: (x: T1) => R, f2: (x: T2) => T1, f3: (x: T3) => T2): (x: T3) => R;
function compose<R, T1, T2, T3>(f1: (x: T1) => R, f2: (x: T2) => T1, f3?: (x: T3) => T2): (x: T2 & T3) => R {
  return x => f3 === undefined ? f1(f2(x)) : f1(f2(f3(x)));
}
const text = (n: number): string => `<${n}>`;
const double = (n: number): number => n * 2;
console.log(compose(text, double)(2));
console.log(compose(text, double, (s: string) => s.length)("a") === "<2>" ? "<3>" : "?");
//= <4>
//= <3>

//# level 3 a union of them that an overload with another number of type parameters cannot supply a carrier for (`(a: A) => C | D | E`), runs each public …
function pipe<A, B, C>(f: (a: A) => B, g: (b: B) => C): (a: A) => C;
function pipe<A, B, C, D>(f: (a: A) => B, g: (b: B) => C, h: (c: C) => D): (a: A) => D;
function pipe<A, B, C, D>(f: (a: A) => B, g: (b: B) => C, h?: (c: C) => D): (a: A) => C | D {
  return a => h === undefined ? g(f(a)) : h(g(f(a)));
}
const text = (n: number): string => `<${n}>`;
const double = (n: number): number => n * 2;
const length = (s: string): number => s.length;
console.log(pipe(length, text)("ab"));
console.log(pipe(length, text, length)("ab") + 1);
//= <2>
//= 4

//# level 3 an async implementation
function send<Q>(url: Q): Promise<Q>;
function send<Q, R>(url: Q, read: (body: Q) => R): Promise<R>;
async function send<Q, R>(url: Q, read?: (body: Q) => R): Promise<Q | R> {
  await Promise.resolve();
  return read === undefined ? url : read(url);
}
console.log(await send(1), await send(1, (x) => `<${x}>`));
try { await send("q", (s): number => { throw new Error("bad " + s); }); } catch (e) { console.log((e as Error).message); }
//= 1 <1>
//= bad q

//# level 4 A primitive assertion and an overload result each need proof
function pick<A>(a: A): Promise<A>;
function pick<A, B>(a: A, b: B): Promise<A>;
async function pick<A, B>(a: A, b?: B): Promise<A & B> { return a as A & B; }
console.log(await pick(1));
//! Asserting a primitive type without a check is not in Caldril at level 4. Check the primitive with typeof first.
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.

//# level 3 An intersection assertion and an overload result retain their level 3 checks
function pick<A>(a: A): Promise<A>;
function pick<A, B>(a: A, b: B): Promise<A>;
async function pick<A, B>(a: A, b?: B): Promise<A & B> { return a as A & B; }
console.log(await pick(1));
//= 1

//# level 3 a function declared in a block…not built this way yet.
{
function compose<R, T1, T2>(f1: (x: T1) => R, f2: (x: T2) => T1): (x: T2) => R;
function compose<R, T1, T2, T3>(f1: (x: T1) => R, f2: (x: T2) => T1, f3: (x: T3) => T2): (x: T3) => R;
function compose<R, T1, T2, T3>(f1: (x: T1) => R, f2: (x: T2) => T1, f3?: (x: T3) => T2): (x: T2 & T3) => R {
  calls++;
  return x => f3 === undefined ? f1(f2(x)) : f1(f2(f3(x)));
}
let calls = 0;
const text = (n: number): string => `<${n}>`;
const double = (n: number): number => n * 2;
console.log(compose(text, double)(2), compose(text, double, (s: string) => s.length)("abc"), calls);
}
//= <4> <6> 2

//# overloads in a block, one without type parameters, that call each other and use the function's type parameter
function outer<Z>(z: Z): Z[] {
  function f(n: number): Z[];
  function f<T>(n: number, t: T, g: (t: T) => Z): Z[];
  function f<T>(n: number, t?: T, g?: (t: T) => Z): Z[] {
    if (n <= 0) return [];
    if (g !== undefined && t !== undefined) return [g(t), ...f(n - 1)];
    return [z, ...f(n - 1, 5, () => z)];
  }
  return [...f(2), ...f(1, "s", () => z)];
}
console.log(outer("a").join(), outer(1).length);
//= a,a,a 3

//# level 4 A block function keeps its overloads when read as a value
{
function f(a: number): number;
function f<T>(a: T, b: T): T;
function f<T>(a: T, b?: T): T { return b === undefined ? a : b; }
const g = f; console.log(g("a", "b"));
}
//= b

//# level 3 an overloaded method: a class's own field, a class with a type parameter, and a call through super
class Box<E> {
  constructor(readonly v: E) {}
  map<B>(f: (e: E) => B): B;
  map<B, C>(f: (e: E) => B, g: (b: B) => C): C;
  map<B, C>(f: (e: E) => B, g?: (b: B) => C): B | C { const b = f(this.v); return g === undefined ? b : g(b); }
}
const o = new Box(3);
console.log(o.map((x) => x + 1), o.map((x) => x + 1, (x) => `<${x}>`), new Box("s").map((x) => x.length));
class A {
  f(a: number): number;
  f<T>(a: T, b: T): T[];
  f<T>(a: T, b?: T): T | T[] { return b === undefined ? a : [a, b]; }
}
class D extends A { g(): number { return super.f(3) + this.f(1, 2).length; } }
let u: A | undefined = new D();
console.log(new D().g(), new D().f("q", "r").join(), u?.f(7));
//= 4 <4> 1
//= 5 q,r 7

//# level 3 an overloaded method called on a union of classes that inherit it, and on a type parameter
class A { f(a: number): number; f<T>(a: T, b: T): T; f<T>(a: T, b?: T): T { return b === undefined ? a : b; } }
class P extends A { x = 1; }
class Q extends A { y = 1; }
function sum(z: P | Q): number { return z.f(1) + z.f(1, 2); }
function pick<Z extends A>(z: Z): string { return z.f("a", "b"); }
console.log(sum(new P()), sum(new Q()), pick(new Q()));
//= 3 3 b

//# level 3 overloads in the block of a loop, a generator and an async function
for (let i = 0; i < 2; i++) {
  function p(a: number): number;
  function p<T>(a: T, f: (t: T) => void): T;
  function p<T>(a: T, f?: (t: T) => void): T { if (f) f(a); return a; }
  console.log([1, 2].map((x) => p(x) + i).join(), p("s", (s) => console.log(s, i)));
}
function* two(): Generator<number> {
  function q(a: number): number;
  function q<T>(a: T, b: T): T;
  function q<T>(a: T, b?: T): T { return b === undefined ? a : b; }
  yield q(1);
  yield q(1, 2);
}
console.log([...two()].join());
async function later(): Promise<void> {
  let n = 1;
  function q(a: number): number;
  function q<T>(a: T, b: T): T;
  function q<T>(a: T, b?: T): T { n++; return b === undefined ? a : b; }
  await Promise.resolve();
  console.log(q(1), q("a", "b"), n);
}
await later();
//= s 0
//= 1,2 s
//= s 1
//= 2,3 s
//= 1,2
//= 1 b 3

//# level 3 a method that is async and has a rest parameter
class S {
  load(a: string): Promise<string>;
  load<T>(a: T, ...more: T[]): Promise<T[]>;
  async load<T>(a: T, ...more: T[]): Promise<T | T[]> { await Promise.resolve(); if (more.length === 0) return a; return [a, ...more]; }
}
console.log(await new S().load("x"), (await new S().load(1, 2, 3)).join());
//= x 1,2,3

//# level 3 an overload's narrower parameter enters the wider one
function show(a: string): string;
function show<T>(a: number, b: T): T;
function show<T>(a: string | number, b?: T): T | string { return typeof a === "string" ? "s" + a : b !== undefined ? b : "none"; }
console.log(show("x"), show(1, 2));
//= sx 2

//# level 3 arguments that the implementation has no parameter for
let n = 0;
const tick = (): number => { console.log("tick"); return ++n; };
function first<A>(a: A): A;
function first<A, B>(a: A, b: B, c: number): A;
function first<A>(a: A): A { return a; }
console.log(first("a"), first("b", tick(), tick()), n);
//= tick
//= tick
//= a b 2

//# level 3 a default where the overload lacks the parameter
function repeat<A>(f: (a: A) => A): (a: A) => A;
function repeat<A>(f: (a: A) => A, times: number): (a: A) => A;
function repeat<A, B>(f: (a: A) => A, times: number, g: (a: A) => B): (a: A) => B;
function repeat<A, B>(f: (a: A) => A, times: number = 2, g?: (a: A) => B): (a: A) => A | B {
  return (a) => { let v = a; for (let i = 0; i < times; i++) v = f(v); return g === undefined ? v : g(v); };
}
const inc = (x: number): number => x + 1;
console.log(repeat(inc)(1), repeat(inc, 5)(1), repeat(inc, 3, (x) => `<${x}>`)(1));
//= 3 6 <4>

//# an overload that leaves out a parameter the implementation requires (TypeScript refuses it too)
function both<A>(a: A): (x: A) => A;
function both<A, B>(a: A, b: B): (x: A) => A { return (x) => x; }
both(1);
//! TS2394

//# level 3 rest parameters in an overload and in the implementation
function join<A>(a: A, ...rest: A[]): A[];
function join<A, B>(f: (a: A) => B, a: A, ...rest: A[]): B[];
function join<A, B>(f: A | ((a: A) => B), ...rest: A[]): (A | B)[] { return []; }
console.log(join(1, 2, 3).length);
function count(a: string): number;
function count<T>(...xs: T[]): number;
function count<T>(...xs: T[]): number { return xs.length; }
console.log(count("a"), count(1, 2, 3), count(...[true, false]));
//= 0
//= 1 3 2

//# level 3 an optional parameter that the overload lacks, used in any way
function chain<A>(f: (a: A) => A): (a: A) => A;
function chain<A, B>(f: (a: A) => A, g: (a: A) => B): (a: A) => B;
function chain<A, B>(f: (a: A) => A, g?: (a: A) => B): (a: A) => A | B {
  const kept = g;
  console.log(typeof g, kept === undefined, [g].length);
  return (a) => { if (g) return g(f(a)); return f(a); };
}
console.log(chain((x: number) => x + 1)(1), chain((x: number) => x + 1, (x) => `<${x}>`)(1));
//= undefined true 1
//= function false 1
//= 2 <2>

//# its name is a constant binding
const f = function fact(n: number): number { return n <= 1 ? 1 : n * fact(n - 1); };
const g = function self(): boolean { return self === g; };
console.log(f(3), g());
//= 6 true

//# level 3 another project's function with a default is read through the module object and stored as a type that leaves the default out
import { add, over, one } from "Core/core.ts";
import * as L from "Core/core.ts";
const f: (x: number) => number = L.add;
console.log(f(add(1) + over(1) + one(1) + L.add(1)));
//@ Core/core.ts
export function add(x: number, y = 5): number { return x + y; }
export function over(x: number): number;
export function over(x: string): string;
export function over(x: number | string): number | string { return x; }
export function one(x: number): number;
export function one(x: number | string): number { return typeof x === "string" ? 0 : x; }
//= 19

//# level 3 A detached Promise.reject needs its constructor receiver.
class E extends Error {} const f: (e: E) => Promise<number> = Promise.reject; try { await f(new E("x")); } catch (e) { console.log(e instanceof E); }
//= false

//# A method with several signatures, or a library method with type parameters, read as a value where no function type it can be called through is …
const { filter } = [1];
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.

//# level 3 An overloaded method uses its receiver on one path and can be called detached on the other
// spec: CMP-HIL-014(1)
interface P { a: number; } interface R { b: string; }
class C { constructor(readonly k: number) { } m(a: number): P; m(a: string, b: number): R; m(a: number | string, b?: number): P | R { return typeof a === "number" ? { a: a * this.k } : { b: a + b }; } }
class D extends C { override m(a: number): P; override m(a: string, b: number): R; override m(a: number | string, b?: number): P | R { return typeof a === "number" ? { a: -a } : { b: "d" + a + b }; } }
const take = (c: C): string => { const f = c.m; const { m } = c; return `${c.m(2).a + 1} ${f("s", 4).b.length} ${m("t", 5).b}`; };
console.log(take(new C(3)), take(new D(3)));
//= 7 2 t5 -1 3 dt5

//# level 2 Refused for asserting that a value is callable — An overloaded method takes callbacks, arrays and optional parameters through each signature
class E { on(k: "n", f: (n: number) => void): void; on(k: "s", f: (s: string) => void): void; on(k: string, f: ((n: number) => void) | ((s: string) => void)): void { if (k === "n") (f as (n: number) => void)(1); else (f as (s: string) => void)("x"); } }
class C { m(a: number[]): number; m(a: string): string[]; m(a: number[] | string): number | string[] { return typeof a === "string" ? [a, a] : a.length; } n(a: number, b?: number): number; n(a: string): boolean; n(a: number | string, b?: number): number | boolean { return typeof a === "string" ? a === "t" : a + (b ?? 100); } }
const on = new E().on; on("n", n => console.log(n + 1)); on("s", s => console.log(s.length));
const c = new C(); const m = c.m; const { n } = c; console.log(m([1, 2, 3]) * 2, m("w").join("-"), n(1), n(1, 2), n("t") ? "yes" : "no", n("f") ? "yes" : "no");
//! Asserting that a value is callable is not in Caldril at level 2. Pass a function with a declared signature.
//! Asserting that a value is callable is not in Caldril at level 2. Pass a function with a declared signature.

//# The methods of a union may take different numbers of parameters and give different results
class A { m(x: number): number { return x; } } class B { m(x: number, y: string): string { return x + y; } } class X { m(): undefined { return undefined; } }
function f(u: A | B | X): string { const g = u.m; return `${g(1, "z")}`; }
console.log(f(new A()), f(new B()), f(new X()), [new A(), new B()].map(v => v.m).map(g => String(g(2, "w"))).join());
//= 1 1z undefined 2,2w

//# level 4 A stored method may have both void and value overloads
class C { m(a: number): void; m(a: string): string; m(a: number | string): string | undefined { return typeof a === "string" ? a : undefined; } } const f = new C().m;
console.log(f("ok"));
//= ok

//# level 3 A callback uses the method and result type of the selected union member
// spec: CMP-HIL-014(1)
interface P { a: number; }
class C { m(): number { return 1; } o(n: number): P { return { a: n }; } } class D { k = "d"; m(): string { return this.k; } o(n: number, s = "x"): string { return n + s + this.k; } }
function f(u: C | D): string { const g = () => u.m(); const o = (n: number) => u.o(n); const r = o(4); return `${typeof g()} ${g()} ${typeof r === "string" ? r : r.a + 1}`; }
console.log(f(new C()), f(new D()));
//= number 1 5 string d 4xd

//# level 4 A method that uses its receiver cannot be detached from a union
class C { map(n: number): number { return n; } } function f(u: C | number[]): void { const g = u.map; }
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.

//# level 3 An overloaded static method read where no function type is expected
class S { static m(x: number): number; static m(x: string): string; static m(x: number | string): number | string { return x; } } const f = S.m; const { m } = S;
console.log(f(1) + 1, f("s").length, m("t"));
//= 2 1 t

//# console.log read where no function type is expected takes what a direct call takes
class T { toString(): string { return "T!"; } }
const log = console.log; const xs = [1, 2]; let k = 0;
log(1, "a", true, undefined, null, 2n); log(...xs, "end"); log(new T(), new Error("bad")); log(++k, ++k);
const h = { print: console.log }; h.print("held", 5);
const pick = k > 1 ? console.log : console.error; pick("picked", new T());
const f = (l = console.log): void => l("default", 2); f(); f(log);
for (const l of [console.log, log]) l("each");
//= 1 a true undefined null 2n
//= 1 2 end
//= T! Error: bad
//= 1 2
//= held 5
//= picked T!
//= default 2
//= default 2
//= each
//= each

//# level 4 A console alias formats an object with its own toString method
class C { private toString(): string { return "c"; } }
const log = console.log; log(new C());
//= c

//# console.log through a constant writes what a direct call writes
function nothing(): void {}
const log = console.log; log([1, 2], nothing()); console.log(nothing());
//= [1, 2] undefined
//= undefined

//# Several call signatures are one function, called by each
// spec: CMP-HIL-004(4)
interface P { a: number; } interface Q { b: string; }
interface F { (n: number): P; (n: number, s: string): Q; (b: boolean): undefined }
function over(n: number): P; function over(n: number, s: string): Q; function over(b: boolean): undefined;
function over(n: number | boolean, s?: string): P | Q | undefined { return typeof n === "boolean" ? undefined : s === undefined ? { a: n } : { b: s + n }; }
const f: F = over; const own = over; const all: F[] = [over, own];
const use = (g: F): string => `${g(1).a + 1} ${g(2, "s").b.length} ${g(true)}`;
console.log(use(f), use(own), all.map(g => g(3, "q").b).join());
let u: F | undefined; console.log(u?.(1).a); u = f; console.log(u?.(1).a, f === u);
//= 2 2 undefined 2 2 undefined q3,q3
//= undefined
//= 1 true

//# level 4 An optional overload input cannot establish an unconditional result
// spec: CMP-HIL-004(4)
function value(key?: string): number;
function value(key?: string): number | string { return key === undefined ? 1 : key; }
console.log(value("a") + 1);
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.

//# level 4 A parameter default runs before an overload result is selected
// spec: CMP-HIL-004(4), CMP-HIL-012(8)
function value(): number;
function value(key = "nonempty"): number | string { return key === undefined ? 1 : key; }
console.log(value() + 1);
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.

//# An overloaded function read with every signature is one value
function over(n: number): number; function over(n: string): string; function over(n: number | string): number | string { return n; }
interface I { (n: number): number; (n: string): string }
const a = over; const i: I = over; const one = [over, over];
console.log(a === over, i === a, one[0] === one[1], new Set([a, over, i]).size);
//= true true true 1

//# level 4 A complete overload set used for identity leaves an independent proved function callable
// spec: CMP-HIL-004(4)
interface I { (n: number): number; (n: string): string }
function bad(n: number): number; function bad(n: string): string; function bad(n: number | string): number | string { return "abc"; }
function good(n: number): number; function good(n: string): string; function good<T>(n: T): T { return n; }
const f: I = bad;
const g: I = good;
console.log(f === f, g(1) + 1);
//= true 2

//# level 4 A call through a complete overload set still needs the result proof
// spec: CMP-HIL-004(4)
function over(n: number): number; function over(n: string): string; function over(n: number | string): number | string { return "abc"; }
interface I { (n: number): number; (n: string): string }
const f: I = over;
const alias: I = f;
console.log(alias(1).toFixed(1));
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.

//# level 3 A call through a complete overload set checks the actual result
// spec: CMP-HIL-004(4)
function over(n: number): number; function over(n: string): string; function over(n: number | string): number | string { return "abc"; }
interface I { (n: number): number; (n: string): string }
const f: I = over;
console.log(f(1).toFixed(1));
//^ trap TypeMismatch

//# level 4 A narrower overload used for a typed binding needs a result proof
function over(n: number): number; function over(n: string): string; function over(n: number | string): number | string { return n; }
const n: (x: number) => number = over; const u: unknown = n;
console.log(u === over);
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.

//# level 3 A checked overload binding preserves identity
function over(n: number): number; function over(n: string): string; function over(n: number | string): number | string { return n; }
const n: (x: number) => number = over; const u: unknown = n;
console.log(u === over);
//= true

//# compile An interface can describe both a call and a constructor
interface F { (n: string): number; new (n: number): Date } function f(x: F) {}

//# compile A rest signature can share an interface with a fixed signature
interface F { (n: string): number; (...n: number[]): number } function f(x: F) {}

//# compile An interface can declare a void overload alongside a value overload
interface F { (n: string): number; (n: number): void } function f(x: F) {}

//# A thisArg where the callback may be a method read from another object
class A { constructor(public k: number) { } m(x: number) { return x * this.k; } } const a = new A(1); const b = new A(2); const each = (f: (x: number) => number) => [1].map(f, b); each(a.m);
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.

//# A thisArg where the callback may be a method read from another object
class A { constructor(public k: number) { } m(x: number) { return x * this.k; } } const a = new A(1); const b = new A(2); const pair: [(x: number) => number, A] = [a.m, b]; [1].map(...pair);
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.

//# level 3 an overloaded function of another project at a function type
import { add, over, one } from "Core/core.ts";
import * as L from "Core/core.ts";
const f: (x: number) => number = over;
console.log(f(add(1) + over(1) + one(1) + L.add(1)));
//@ Core/core.ts
export function add(x: number, y = 5): number { return x + y; }
export function over(x: number): number;
export function over(x: string): string;
export function over(x: number | string): number | string { return x; }
export function one(x: number): number;
export function one(x: number | string): number { return typeof x === "string" ? 0 : x; }
//= 14

//# level 3 an overloaded function of another project as a value
import { add, over, one } from "Core/core.ts";
import * as L from "Core/core.ts";
const f = over;
console.log((add(1) + f(1) + one(1) + L.add(1)));
//@ Core/core.ts
export function add(x: number, y = 5): number { return x + y; }
export function over(x: number): number;
export function over(x: string): string;
export function over(x: number | string): number | string { return x; }
export function one(x: number): number;
export function one(x: number | string): number { return typeof x === "string" ? 0 : x; }
//= 14

//# level 3 Generic class methods retain identity and a plain call loses the receiver
// spec: CMP-HIL-014(1)
class Plain { n = 8; plain(): number { return this.n; } }
class Cell<T> extends Plain {
  constructor(readonly value: T) { super(); }
  get(): T { return this.value; }
  pair<U>(other: U): U { return other; }
  same(x: T): T { return x; }
  reader(): () => T { return () => this.get(); }
}
class Loud<T> extends Cell<T> { override get(): T { console.log("loud"); return super.get(); } }
const cell: Cell<number> = new Loud(3);
const f = cell.get;
console.log(cell.get(), typeof f, f === cell.get);
const { get, pair, plain } = cell;
console.log(cell.get(), pair("u"), cell.plain());
try { get(); } catch (e) { console.log(e instanceof TypeError); }
try { plain(); } catch (e) { console.log(e instanceof TypeError); }
let held = (): string => "";
({ get: held } = new Cell("s"));
try { held(); } catch (e) { console.log(e instanceof TypeError); }
console.log(new Cell("s").get(), new Cell(true).reader()());
function both<A, B>(a: Cell<A>, b: Cell<B>): [A, B] { const { same } = a; return [same(a.get()), b.get()]; }
const [x, y] = both(new Cell(1), new Cell("x"));
console.log(x, y);
//= loud
//= 3 function true
//= loud
//= 3 u 8
//= loud
//= true
//= true
//= true
//= s true
//= 1 x

//# level 3 Destructuring takes the method without binding its receiver
// spec: CMP-HIL-014(1)
interface Moves { m(x: number): number }
class Base implements Moves {
  constructor(readonly v: number) {}
  m(x: number): number { return x + this.v; }
  id<T>(x: T): T { return x; }
  extra?(x: number): number { return x * this.v; }
  none?(): number;
}
class Derived extends Base { override m(x: number): number { return x * 100 + this.v; } }
const c = new Base(5);
let made = 0;
function make(): Base { made++; return new Derived(2); }
let m = (x: number): number => 0;
({ m } = make());
try { m(1); } catch (e) { console.log(e instanceof TypeError); }
console.log(made);
const through: Moves = c;
({ m } = through);
try { m(1); } catch (e) { console.log(e instanceof TypeError); }
console.log(through.m(1), c.m === c.m);
const holder = { n: 3, m(x: number): number { return x + this.n; } };
({ m } = holder);
try { m(1); } catch (e) { console.log(e instanceof TypeError); }
function start<T>(x: T): T { return x; }
let id: <T>(x: T) => T = start;
({ id } = c);
console.log(id("s"), id(1));
let extra: ((x: number) => number) | undefined = undefined;
let none = (): number => 1;
({ extra, none = () => 9 } = c);
if (extra !== undefined) { try { extra(2); } catch (e) { console.log(e instanceof TypeError); } }
console.log(c.extra?.(2), none());
function read({ m }: Base): number { return m(1); }
try { read(c); } catch (e) { console.log(e instanceof TypeError); }
for ({ m } of [c, new Derived(1)]) { try { m(1); } catch (e) { console.log(e instanceof TypeError); } }
function bounded<T extends Moves>(x: T): number { let f = (y: number): number => 0; ({ m: f } = x); return f(1); }
try { bounded(c); } catch (e) { console.log(e instanceof TypeError); }
//= true
//= 1
//= true
//= 6 true
//= true
//= s 1
//= true
//= 10 9
//= true
//= true
//= true
//= true

//# level 3 Detached Error.toString requires an object
// spec: CMP-HIL-014(1)
const text = new Error("x").toString;
const { toString } = new RangeError("y");
try { text(); } catch (e) { console.log(e instanceof TypeError); }
try { toString(); } catch (e) { console.log(e instanceof TypeError); }
console.log(new Error("x").toString(), new RangeError("y").toString());
//= true
//= true
//= Error: x RangeError: y

//# level 3 type representations continued, a generic interfaces methods name its type parameters
interface Container<T> { get(): T; put(value: T): void; size: number }
class NumCell implements Container<number> {
  size = 1;
  constructor(private value: number) {}
  get(): number { return this.value; }
  put(value: number): void { this.value = value; }
}
class StrCell implements Container<string> {
  size = 2;
  constructor(private value: string) {}
  get(): string { return this.value; }
  put(value: string): void { this.value = value + "!"; }
}
function swap<T>(c: Container<T>, v: T): T { const old = c.get(); c.put(v); return old; }
const c = new NumCell(3);
console.log(swap(c, 4) + " " + c.get());
const k: Container<string> = new StrCell("a");
console.log(swap(k, "b") + " " + k.get() + " " + k.size);
interface Mapper<T, U> { apply(value: T, times: number): U }
class Doubler implements Mapper<number, string> { apply(value: number, times: number): string { return String(value * times); } }
function run<T, U>(m: Mapper<T, U>, v: T): U { return m.apply(v, 2); }
console.log(run(new Doubler(), 21));
interface Keyed<K extends string> { key(): K; same(other: K): boolean }
class Name implements Keyed<string> { key(): string { return "n"; } same(other: string): boolean { return other === "n"; } }
function check<K extends string>(x: Keyed<K>): boolean { return x.same(x.key()); }
console.log(check(new Name()));
function reader<T>(c: Container<T>): () => T { const get = () => c.get(); return get; }
console.log(reader(k)());
interface Batch<T> { replace(items: T[]): T[] }
class Append implements Batch<string> {
  replace(items: string[]): string[] { items.push("done"); return items; }
}
function runBatch<T>(batches: Batch<T>[], items: T[]): T[] { return batches[0].replace(items); }
const batches: Batch<string>[] = [new Append()];
console.log(runBatch(batches, ["start"]).join("-"));
//= 3 4
//= a b! 2
//= 42
//= true
//= b!
//= start-done

//# level 3 An instance method read from a class instance needs a receiver
// spec: CMP-HIL-014(1)
class C { name = "a"; m(): string { return this.name; } }
const c = new C();
const f = c.m;
try { console.log(f()); } catch (e) { console.log(e instanceof TypeError); }
console.log(c.m());
//= true
//= a

//# level 3 An instance method read through an interface needs a receiver
// spec: CMP-HIL-014(1)
interface I { m(): string }
class C implements I { name = "a"; m(): string { return this.name; } }
const i: I = new C();
const f = i.m;
try { console.log(f()); } catch (e) { console.log(e instanceof TypeError); }
console.log(i.m());
//= true
//= a

//# A native interface's methods can only be called.
/** @library audit.kernel
 * @grants model
 * @namespace Audit
 */
export interface IDocument { title(): string; }
export function f(d: IDocument): string { const t = d.title; return t(); }
//! native-method-value

//# callback and super form, a callback can take a rest parameter
console.log(Array.from(new Map([["a", 1]]).keys(), (...a: unknown[]) => a.length).join(), Array.from(new Uint8Array(2), (...a: number[]) => a.length).join());
//= 2 2,2

//# structural callback, fresh callback uses the only callable union arm
type Check = (s: string, n: number) => number | boolean;
interface Rule { validate: string | Check }
const rule: Rule = { validate: s => false };
const check = rule.validate;
if (typeof check === "function") console.log(check("x", 1));
//= false

//# A callback the runtime library calls (`map`, `forEach`, `filter`, `sort`, `reduce`, `reduceRight`, a `Map`'s or `Set`'s `forEach`) may take the …
const xs = [2, 1];
const kind = (x: number | string): string => typeof x;
console.log(xs.map(kind).join(" "));
const seen: string[] = [];
const note = (x: number | string): void => { seen.push("" + x); };
xs.forEach(note);
console.log(seen.join(" "));
const big = (x: number | string): boolean => typeof x === "number" && x > 1;
console.log(xs.filter(big).join());
const order = (a: number | string, b: number | string): number => typeof a === "number" && typeof b === "number" ? a - b : 0;
console.log([2, 1].sort(order).join());
const add = (sum: string, x: number | string): string => sum + x;
console.log([1, 2].reduce(add, "0"));
console.log([1, 2].reduceRight(add, "0"));
const pair = (value: string | number, key: number | string): void => { console.log(key + "" + value); };
new Map([[1, "a"]]).forEach(pair);
const one = (value: string | number): void => { console.log(value); };
new Set([1]).forEach(one);
//= number number
//= 2 1
//= 2
//= 1,2
//= 012
//= 021
//= 1a
//= 1

//# a view of a class's instances, a base class beside a number
interface Named { name: string; }
class Animal {}
class Dog extends Animal { name = "rex"; }
const dogs = [new Dog()];
const byView = (named: Named): string => named.name;
const byBase = (x: Animal | number): string => typeof x === "number" ? "number" : "animal";
console.log(dogs.map(byView).join());
console.log(dogs.map(byBase).join());
//= rex
//= animal

//# a call of one of several functions that return objects, or an object and a number
class A { a = 1; }
class B { b = 2; }
function objects(f: (() => A) | (() => B)): void {
  const made = f();
  console.log(made instanceof A ? `A ${made.a}` : `B ${made.b}`);
}
objects(() => new A());
objects(() => new B());
function mixed(f: (() => number) | (() => { n: number })): string {
  const r = f();
  return typeof r === "number" ? `number ${r}` : `object ${r.n}`;
}
console.log(mixed(() => 1), mixed(() => ({ n: 5 })));
//= A 1
//= B 2
//= number 1 object 5

//# a call of one of several functions that take different numbers of parameters evaluates every argument once
let count = 0;
function next(): number { count++; return count; }
function pick(first: boolean): (() => number[]) | ((x: number) => string) {
  console.log("pick");
  return first ? () => [7, 8] : (x: number) => "x" + x;
}
for (const first of [true, false]) {
  const got = pick(first)(next());
  console.log(typeof got === "string" ? got : got.join(), count);
}
//= pick
//= 7,8 1
//= pick
//= x2 2

//# each of several functions gets the arguments in its own form
function wide(f: ((x: number) => string) | ((x: number | string) => number[])): void {
  const r = f(4);
  console.log(typeof r === "string" ? r : r.length);
}
wide((x: number) => "n" + x);
wide((x: number | string) => typeof x === "number" ? [x, x] : []);
function rest(f: ((...xs: number[]) => number) | ((a: number, b: number) => string)): void { console.log(f(1, 2)); }
rest((...xs: number[]) => xs.length);
rest((a: number, b: number) => `${a}/${b}`);
function optional(f: ((x?: number) => string) | ((x: number, y?: string) => number)): void { console.log(f(2)); }
optional((x?: number) => "o" + x);
optional((x: number, y?: string) => y === undefined ? x : -1);
function view(f: ((x: { a: number }) => number) | ((x: { b: string }) => string)): void { console.log(f({ a: 1, b: "s" })); }
view((x: { a: number }) => x.a);
view((x: { b: string }) => x.b);
//= n4
//= 2
//= 2
//= 1/2
//= o2
//= 2
//= 1
//= s

//# one of several functions, held in a field, an element, an optional member and a static, is called where it is held
type Either = (() => number[]) | ((x: number) => string);
const show = (r: number[] | string | undefined): string => r === undefined ? "none" : typeof r === "string" ? r : `[${r.join()}]`;
class Held {
  static fixed: Either = () => [5, 6];
  constructor(readonly fn: Either) {}
  run(): string { return show(this.fn(1)); }
}
console.log(new Held(() => [3]).run(), new Held((x: number) => "h" + x).run(), show(Held.fixed(2)));
interface Options { on?: Either; }
const none: Options = {};
const some: Options = { on: (x: number) => "on" + x };
console.log(show(none.on?.(1)), show(some.on?.(1)));
const all: Either[] = [() => [1], (x: number) => "e" + x];
console.log(all.map(f => show(f(4))).join(" "));
//= [3] h1 [5,6]
//= none on1
//= [1] e4

//# a call of one of several functions, one of which returns nothing, is a statement
function effect(f: (() => void) | ((x: number) => number)): void { f(3); }
effect(() => console.log("void"));
effect((x: number) => { console.log("number", x); return x; });
//= void
//= number 3

//# level 4 A union of functions takes a spread argument
function f(g: ((x: number) => string) | (() => { n: number }), xs: [number]): void { console.log(g(...xs)); }
f(x => String(x), [3]);
//= 3

//# level 4 A union call preserves a value or undefined
function f(g: (() => void) | (() => number)): void { const r = g(); console.log(r); }
f(() => 1); f(() => {});
//= 1
//= undefined

//# one of several functions is given a function that it takes only through a conversion
type Plain = (k: (n: number) => number) => number;
type Wide = (k: (n: number) => number | string) => string;
function cb(h: Plain | Wide, f: (n: number) => number): void { console.log(h(n => n * 2), h(f)); }
const plain: Plain = k => k(4);
const wide: Wide = k => "s" + k(5);
cb(plain, n => n + 1);
cb(wide, n => n + 1);
//= 8 5
//= s10 s6

//# When all signatures agree on their fixed parameters and return primitive values or absence, the call uses the original closure's signature.
type Either = ((x: number) => number) | ((x: number) => string) | ((x: number) => undefined);
function call(f: Either): void { console.log(f(1)); }
call((x: number): number => x + 1);
call((x: number): string => "a" + x);
call((x: number): undefined => undefined);
//= 2
//= a1
//= undefined

//# Its result enters the checked union by the ordinary value conversion. The callee and arguments are each evaluated once.
function callee(): ((x: number) => number) | ((x: number) => string) { console.log("callee"); return (x: number): number => x; }
function argument(): number { console.log("argument"); return 1; }
const result: number | string = callee()(argument());
console.log(typeof result);
//= callee
//= argument
//= number

//# A function that takes a wider parameter is stored where a narrower one is passed, and stays one value
type Narrow = (x: number) => boolean;
const f = (x: number | string): boolean => typeof x === 'number';
function pick(src: { p?: Narrow }) { const { p = f } = src; return p(1); }
const g: Narrow = f;
const again: Narrow = f;
console.log(pick({}), pick({ p: x => x > 1 }), pick({ p: g }), g === f, f === g, g === again, g !== f);
//= true false true true true true false

//# An adapted function goes back to the function itself, and through a third type
type OfNumber = (x: number) => void;
type OfText = (x: string) => void;
const f = (x: number | string | null): void => console.log(typeof x, x);
const n: OfNumber = f;
const listeners = new Set<OfNumber>();
listeners.add(f); listeners.add(n); listeners.add(f);
console.log(listeners.size, listeners.has(f), listeners.delete(f), listeners.size);
function each(run: (listener: OfNumber) => void): void { run(f); }
each(l => { l(1); console.log(l === f, l === n); });
const t: OfText = f;
t("a");
const u: unknown = n;
console.log(u === f, f === u, u === ((x: number): void => {}));
switch (u) { case f: console.log("f"); break; default: console.log("other"); }
//= 1 true true 0
//= number 1
//= true true
//= string a
//= true true false
//= f

//# An adapted function in a union, a join, a tuple and a pattern
type Named = string | ((n: number) => void);
const s = (x: number | string): void => console.log("s", x);
const call = (u: Named): void => { if (typeof u === "function") u(1); else console.log(u); };
const list: Named[] = [s, "a"];
list.push(s);
list.forEach(call);
const pick = (b: boolean, w: ((x: number | string) => void) | null): Named => b ? s : w ?? "none";
call(pick(true, null)); call(pick(false, s)); call(pick(false, null));
const pair: [(n: number) => void, string] = [s, "b"];
pair[0](2);
let first: (n: number) => void = n => console.log(n);
[first] = [s];
first(3);
for (first of [s]) first(4);
console.log(first === s, list[0] === s);
//= s 1
//= a
//= s 1
//= s 1
//= s 1
//= none
//= s 2
//= s 3
//= s 4
//= true true

//# A function that gives a number is stored where a union with one is given
class A { x = 1; } const f = (a: A) => a.x; const g: (a: A) => number | string = f; console.log(g(new A()), g === f);
const none = (): null => null; const text: () => string | null = none; console.log(text());
//= 1 true
//= null

//# A function that gives a boolean is stored in a union with a function type that gives more
const check = () => false;
const rule: string | (() => number | boolean) = check;
console.log(rule(), rule === check);
//= false true

//# A function that a promise's callback gives is stored as the promise's type
type Narrow = (x: number) => boolean;
const f = (x: number | string): boolean => typeof x === 'number';
const kept = await Promise.resolve(1).then<Narrow>(() => f);
const later = await Promise.resolve(1).then<Narrow>(async () => { return f; });
console.log(kept(1), kept === f, later(1), later === kept);
//= true true true true

//# A function written with a narrower result than the place's type
const f: (x: number) => number | string = (x: number): number => x;
console.log(f(4));
//= 4

//# A function that takes a wider parameter is a member's value
const f = (x: number | string): boolean => typeof x === 'number';
type Member = (x: number) => boolean; type O = { p: Member };
const rows: O[] = [{ p: f }]; const o = rows[0];
console.log(o.p(1), o.p === f);
//= true true

//# A function that takes a wider parameter is a shorthand member beside a spread
const p = (v: number | string): boolean => typeof v === 'number'; const extra = { n: 1 }; const o: { p: (v: number) => boolean; n?: number } = { ...extra, p };
console.log(o.p(1), o.n);
//= true 1

//# A function that takes a wider parameter is a member with a computed name
const p = (v: number | string): boolean => typeof v === 'number'; const o: { p: (v: number) => boolean; n?: number } = { ['p']: p };
console.log(o.p(1), o.p === p);
//= true true

//# alone A named function, method or closure, synchronous or async, may return an expression of type `never` at any result type.
function fail(text: string): never { throw new Error(text); }
function named(): number { return fail("a"); }
class Tools { method(): string { return fail("b"); } }
const closure = (): boolean => fail("c");
async function later(): Promise<number> { return fail("d"); }
function show(run: () => unknown): void { try { run(); } catch (e) { if (e instanceof Error) console.log(e.message); } }
show(() => named());
show(() => new Tools().method());
show(() => closure());
try { await later(); } catch (e) { if (e instanceof Error) console.log(e.message); }
//= a
//= b
//= c
//= d

//# A fresh arrow or function expression with an inferred result can use its contextual result slot. Each return must satisfy that slot.
const f: () => number | string = () => 1;
const g: (flag: boolean) => number | string = function (flag) { if (flag) return 1; return "a"; };
console.log(typeof f(), typeof g(false));
//= number string

//# An existing closure of result type never is called through a type with a result
const fail = (): never => { throw new Error("x"); };
const f: () => number = fail;
f();
//^ trap Caldril.TypeScript.Runtime.Error: x

//# level 4 A deferred call reads its capture after initialization
{
  const later = () => f();
  const a = 1;
  function f(): number { return a; }
  console.log(later());
}
//= 1

//# level 3 variables and closures, each turn of a loop has a variable of its own
const up: (() => void)[] = [], get: (() => number)[] = [];
for (let i = 0; i < 4; i++) { up.push(() => { i += 10; }); get.push(() => i); i++; }
up[0]();
for (const n of [5, 6]) get.push(() => n);
let turn = 0;
while (turn < 2) { let own = turn; get.push(() => own); own += 7; turn++; }
console.log(get.map(f => f()).join());
//= 11,3,5,6,7,8

//# variables and closures, a captured variable is shared between closures and with its scope
let n = 0;
const add = () => { n++; }, read = () => n;
add(); add();
console.log(n, read());
n = 7;
console.log(read());
function pair(a: number): [() => void, () => number] { return [() => { a++; }, () => a]; }
const [more, now] = pair(1), [, other] = pair(1);
more();
console.log(now(), other());
//= 2 2
//= 7
//= 2 1

//# level 3 variables and closures, an arrow function has the this of the code around it
class C {
  n = 4;
  field = () => this.n;
  method(): number { const f = () => this.n; return f() + [1].map(() => this.n)[0]; }
}
const field = new C().field;
console.log(field(), new C().method());
//= 4 8

//# calling a union of functions, one held in a field that every class of a union declares
class A { constructor(readonly fn: (x: number) => number) {} }
class B { constructor(readonly fn: (x: number) => string) {} }
function call(e: A | B): void { console.log(e.fn(3)); }
call(new A(x => x + 1));
call(new B(x => "s" + x));
//= 4
//= s3

//# level 3 an overloaded method with a default as a value, beside a method with one body for each overload
class A { m<T>(a: T): T; m<T, U>(a: T, b: U): U; m<T, U>(a: T, b?: U): T | U { return b === undefined ? a : b; } }
class S { g(a: number): string; g(a: string, b?: number): string; g(a: number | string, b = 7): string { return `${a}/${b}`; } }
const s = new S(); const g1: (a: number) => string = s.g; const g2: (a: string, b?: number) => string = s.g;
console.log(g1(1), g2("a"), g2("a", 2));
type Two = { (a: number): string; (a: string, b?: number): string };
const t: Two = s.g; console.log(t(3), t("q"), t("q", 9));
const a = new A(); console.log(a.m(1), a.m(1, "z"));
//= 1/7 a/7 a/2
//= 3/7 q/7 q/9
//= 1 z

//# A union of functions holds an overloaded method that accepts both arguments
// spec: CMP-HIL-012(6)
type F = ((a: number) => number) | ((a: number, b: number) => void);
const log: string[] = []; const one: (a: number) => number = a => a + 1; const two: (a: number, b: number) => void = (a, b) => { log.push(`${a}${b}`); };
const fs: F[] = [one, two]; for (const f of fs) f(1, 2); console.log(log.join());
class H { m(a: number): number; m(a: number, b: number): number; m(a: number, b?: number): number { return b === undefined ? a : b + a; } }
const h = new H(); const w: ((a: number) => number) | null = h.m; console.log(w?.(6)); fs.push(w!); for (const f of fs) f(3, 4); console.log(log.join());
//= 12
//= 6
//= 12,34

//# level 4 A union of functions can supply an incompatible second argument to a held overloaded method
// spec: CMP-HIL-012(6)
type F = ((a: number) => number) | ((a: number, b: number) => void);
const log: string[] = []; const one: (a: number) => number = a => a + 1; const two: (a: number, b: number) => void = (a, b) => { log.push(`${a}${b}`); };
const fs: F[] = [one, two]; for (const f of fs) f(1, 2); console.log(log.join());
class H { m(a: number): number; m(a: number, b: string): string; m(a: number, b?: string): number | string { return b === undefined ? a : b + a; } }
const h = new H(); const w: ((a: number) => number) | null = h.m; console.log(w?.(6)); fs.push(w!); for (const f of fs) f(3, 4); console.log(log.join());
//! Using a callback that cannot accept all supplied arguments is not in Caldril at level 4. Wrap it in an arrow that passes only the accepted arguments.

//# the library's functions beside overloaded functions and unions of functions
const { log } = console;
const m = Math;
function over(n: number): string; function over(n: string): number; function over(n: number | string): number | string { return typeof n === "number" ? "o" + n : n.length; }
const text: (n: number) => string = String;
const fs: ((n: number) => string)[] = [text, over, String];
log(fs.map(f => f(7)).join());
type Either = ((n: number) => string) | ((n: number, radix: number) => number[]);
const either = (f: Either): void => { const r = f(m.max(1, 2), 10); log(typeof r === "string" ? r : r.length); };
either(text); either((n: number) => [n]);
const pick = (b: boolean): ((s: string) => number) | (() => { n: number }) => b ? parseFloat : () => ({ n: 3 });
for (const b of [true, false]) { const r = pick(b)("1.5"); log(typeof r === "number" ? r : r.n); }
interface Read { (n: number): string; (s: string): number }
const read: Read = over;
log(read(1), read("four"), over === read);
//= 7,o7,7
//= 2
//= 1
//= 1.5
//= 3
//= o1 4 true

//# level 3 the overloads of a generic function take the library's functions, and an implementation reads them by a pattern
const { log: say } = console;
function conv<T>(x: T): T;
function conv<T, U>(x: T, f: (x: T) => U): U;
function conv<T, U>(x: T, f?: (x: T) => U): T | U { const { abs } = Math; say(abs(-1)); return f === undefined ? x : f(x); }
say(conv(5) + 1, conv(5, String).length, conv("2.5", parseFloat) * 2);
//= 1
//= 1
//= 1
//= 6 1 5

//# A function in an array literal is adapted by itself where another element's type hides that it needs a conversion.
const a = (x: number): number => x;
const b = (x: number | null): number => (x === null ? 0 : 1);
const fs: ((x: number) => number)[] = [a, b];
console.log(fs[1](2), fs[1] === b);
//= 1 true

//# level 3 So it is in an array inside another literal, and where the array also holds undefined.
type F = (x: number) => number;
const a: F = x => x;
const b = (x: number | null): number => (x === null ? 0 : 1);
const nested: F[][] = [[a], [b]];
const held: Record<string, (F | undefined)[]> = { k: [a, b] };
console.log(nested[1][0](2), held["k"][1]?.(3), nested[1][0] === held["k"][1]);
//= 1 1 true

//# level 4 Copying and yielding collections of functions preserves their calls
type F = () => number | null;
const a: F = () => null;
const b = (): number => 1;
const bs = [b];
const spread: F[] = [a, ...bs];
const pushed: F[] = [a];
pushed.push(...bs);
const joined: F[] = pushed.concat(bs);
const copied: F[] = Array.from(new Set(bs));
const set = new Set<F>(bs);
const more = new Set<F>([a, ...bs]);
function* each(): Generator<F, void, unknown> { yield* bs; }
console.log(spread.length, joined.length, copied.length, set.size, more.size, [...each()].length);
//= 2 3 1 1 2 1

//# A function that a pattern, a loop or an async generator gives to another type is adapted there.
type F = (x: number) => number;
let f: F = x => x;
const b = (x: number | string): number => (typeof x === "string" ? 0 : x);
const held = { b };
[f] = [b];
for (f of [b]) console.log(f(1));
const { b: g }: { readonly b: F } = held;
async function* each(): AsyncGenerator<F, void, unknown> { yield b; }
for await (const h of each()) console.log(h(1), g(1), h === b, h === g);
//= 1
//= 1 1 true true

//# level 3 alone A generic function of a file that the library holds at a fixed signature.
type F = (x: number) => number;
const same = <T>(x: T): T => x;
const a: F = x => x;
const fs = Array.of<F>(a, same);
const g = await new Promise<F>(resolve => { resolve(same); });
console.log(fs.length, g(1), fs[1] === same, fs[1]!(2), g === same);
//= 2 1 true 2 true

//# A function whose result only loses the right to be written, also inside it, is one of the type with readonly members.
interface Point { x: number }
interface Line { from: Point; to: Point }
interface Fixed { readonly from: { readonly x: number }; readonly to: { readonly x: number } }
const line = (): Line => ({ from: { x: 1 }, to: { x: 2 } });
const first: () => Fixed = () => ({ from: { x: 3 }, to: { x: 4 } });
const f: () => Fixed = line;
const fs: (() => Fixed)[] = [first, line];
const length = (p: { readonly x: number }): number => p.x;
const g: (p: Point) => number = length;
console.log(f().to.x, fs[1]().from.x, f === line, g({ x: 5 }));
//= 2 1 true 5

//# level 4 A function cannot give the right to write a readonly member
const fixed = (): { readonly x: number } => ({ x: 1 });
const f: () => { x: number } = fixed;
f().x = 2;
//! Treating a readonly member as writable is not in Caldril at level 4. The source type is '{ readonly x: number; }' and the destination is '{ x: number; }' at 'x'. Make a writable copy first.

//# A class that a stored function gives as an interface has its slots where a tuple, a union or an object held the function.
interface Named { readonly name: string }
class Cat implements Named { name = "cat"; }
class Box<T> implements Named { name = "box"; constructor(readonly value: T) {} }
const cat = (): Cat => new Cat();
const box = (): Box<number> => new Box(1);
const pair: [number, () => Named] = [1, cat];
const mixed: ((() => Named) | string)[] = [cat, box, "none"];
const holder = { make: cat };
const seen: { readonly make: () => Named } = holder;
const made = mixed[1];
console.log(pair[1]().name, seen.make().name, typeof made === "string" ? made : made().name);
//= cat cat box

//# An object pattern's default can be of a wider type than the function, or the instance, that the pattern takes.
class Animal { legs = 4; }
class Bird extends Animal { wings = 2; }
const sum = (x: number, y: number): number => x + y;
function use(o: { f?: (x: number) => number; pet?: Bird }): string {
    const { f = sum, pet = new Animal() } = o;
    return `${f(1, 2)} ${pet.legs}`;
}
console.log(use({ f: x => x, pet: new Bird() }), use({}));
//= 1 4 3 4

//# level 3 a class overrides an overloaded generic method, and a call runs the value's own
class A { f(a: string): string; f<T>(a: T[], n: number): T; f<T>(a: string | T[], n?: number): string | T { return typeof a === "string" ? "A" + a : a[n!]!; } }
class B extends A { override f(a: string): string; override f<T>(a: T[], n: number): T; override f<T>(a: T[]): string; override f<T>(a: string | T[], n?: number): string | T { return typeof a === "string" ? "B" + a : n === undefined ? "none" : a[n + 1]!; } }
class C extends B { override f(a: string): string; override f<T>(a: T[], n: number): T; override f<T>(a: T[]): string; override f<T>(a: string | T[], n?: number): string | T { return typeof a === "string" ? "C" + a : n === undefined ? "C none" : a[0]!; } }
const xs: A[] = [new A(), new B(), new C()]; for (const x of xs) console.log(x.f("q"), x.f([1, 2, 3], 1) + 1, x.f(["a", "b", "c"], 1));
const b: B = new C(); console.log(b.f([1]), new B().f([1]));
const m: (a: string) => string = (new C() as A).f; console.log(m("z"));
//= Aq 3 b
//= Bq 4 c
//= Cq 2 a
//= C none none
//= Cz

//# level 3 overrides of an overloaded generic method below a generic class, and super
class Box<T> {
  constructor(protected v: T) {}
  pick(): T; pick<U>(f: (v: T) => U): U; pick<U>(f?: (v: T) => U): T | U { console.log("box"); return f ? f(this.v) : this.v; }
}
class Two<T> extends Box<T> {
  override pick(): T; override pick<U>(f: (v: T) => U): U; override pick<U>(f?: (v: T) => U): T | U { console.log("two"); return f ? f(this.v) : super.pick(); }
}
class Num extends Box<number> {
  override pick(): number; override pick<U>(f: (v: number) => U): U; override pick<U>(f?: (v: number) => U): number | U { console.log("num"); return f ? super.pick(f) : super.pick() + 1; }
}
class Deep extends Num { deep = true; }
class Deeper extends Deep {
  override pick(): number; override pick<U>(f: (v: number) => U): U; override pick<U>(f?: (v: number) => U): number | U { console.log("deeper"); return f ? f(100) : super.pick(); }
}
function use<T>(b: Box<T>): T { b.pick(v => 1); return b.pick(); }
const all: Box<number>[] = [new Box(1), new Two(2), new Num(3), new Deep(4), new Deeper(5)];
for (const b of all) { console.log(b.pick(), b.pick(v => "s" + v), b.pick(v => v * 2) + 1); }
console.log(use(new Two("x")), use<number>(new Num(9)));
const d: Deep = new Deeper(7); console.log(d.pick(), d.pick(v => [v]).length);
//= box
//= box
//= box
//= 1 s1 3
//= two
//= box
//= two
//= two
//= 2 s2 5
//= num
//= box
//= num
//= box
//= num
//= box
//= 4 s3 7
//= num
//= box
//= num
//= box
//= num
//= box
//= 5 s4 9
//= deeper
//= num
//= box
//= deeper
//= deeper
//= 6 s100 201
//= two
//= two
//= box
//= num
//= box
//= num
//= box
//= x 10
//= deeper
//= num
//= box
//= deeper
//= 8 1

//# level 3 an override of an overloaded generic method of a generic class at a number
class S<V> { constructor(public d: V) {} get(k: string): V; get<T>(k: string, f: (v: V) => T): T; get<T>(k: string, f?: (v: V) => T): T | V { return f === undefined ? this.d : f(this.d); } }
class X extends S<number> { override get(k: string): number; override get<T>(k: string, f: (v: number) => T): T; override get<T>(k: string, f?: (v: number) => T): T | number { return f === undefined ? this.d * 10 : f(this.d * 10); } }
const s: S<number> = new X(2); console.log(s.get("a") + 1, s.get("b", v => "v" + v), s.get("b", v => ({ v })).v);
const o: S<number> | undefined = [1].length > 0 ? s : undefined; console.log(o?.get("q"));
//= 21 v20 20
//= 20

//# level 3 alone an asynchronous overloaded generic method that a class below overrides
class P { m(a: number): Promise<number>; m<T>(a: T[]): Promise<T>; async m<T>(a: number | T[]): Promise<number | T> { return typeof a === "number" ? a : a[0]!; } }
class Q extends P { override m(a: number): Promise<number>; override m<T>(a: T[]): Promise<T>; override async m<T>(a: number | T[]): Promise<number | T> { return typeof a === "number" ? a + 1 : a[1]!; } }
const p: P = new Q(); console.log(await p.m(1), await p.m(["a", "b"]));
//= 2 b

//# level 3 a union whose members override an overloaded generic method
class S { get(k: string): string; get<T>(k: string, f: T): T; get<T>(k: string, f?: T): T | string { return f === undefined ? "S" + k : f; } }
class X extends S { x = 1; override get(k: string): string; override get<T>(k: string, f: T): T; override get<T>(k: string, f?: T): T | string { return f === undefined ? "X" + k : f; } }
class Y extends S { y = 1; override get(k: string): string; override get<T>(k: string, f: T): T; override get<T>(k: string, f?: T): T | string { console.log("Y"); return f === undefined ? "Y" + k : f; } }
class Z extends S { z = 1; }
function g(v: X | Y): string { return v.get("k"); }
function h(v: X | Y | Z): number { return v.get("k", 2) + 1; }
function o(v: X | Z | undefined): string | undefined { return v?.get("o"); }
console.log(g(new X()), g(new Y())); console.log(h(new X()), h(new Y()), h(new Z()), o(new Z()), o(undefined), o(new X()));
//= Y
//= Xk Yk
//= Y
//= 3 3 3 So undefined Xo

//# level 4 A generic method override must support its result promises
class Store { get(key: string): string; get<T>(key: string, fallback: T): T; get<T>(key: string, fallback?: T): T | string { return fallback === undefined ? key : fallback; } }
class Loud extends Store { override get<T>(key: string, fallback?: T): T & string { return "x" as T & string; } }
const s: Store = new Loud(); console.log(s.get("a"));
//! Asserting a primitive type without a check is not in Caldril at level 4. Check the primitive with typeof first.
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.

//# level 3 A checked override returns the selected primitive
class Store { get(key: string): string; get<T>(key: string, fallback: T): T; get<T>(key: string, fallback?: T): T | string { return fallback === undefined ? key : fallback; } }
class Loud extends Store { override get<T>(key: string, fallback?: T): T & string { return "x" as T & string; } }
const s: Store = new Loud(); console.log(s.get("a"));
//= x

//# an overloaded generic method called on a union of classes that share no class that declares it
class X { x = 1; get(k: string): string; get<T>(k: string, f: T): T; get<T>(k: string, f?: T): T | string { return f === undefined ? "X" + k : f; } }
class Y { y = 1; get(k: string): string; get<T>(k: string, f: T): T; get<T>(k: string, f?: T): T | string { return f === undefined ? "Y" + k : f; } }
function g(v: X | Y): string { return v.get("k"); }
console.log(g(new X()));
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.

//# an override that returns another value than its overload promises is refused where it is written
class S<V> { constructor(public d: V) {} get(k: string): V; get<T>(k: string, f: T): T; get<T>(k: string, f?: T): T | V { return f === undefined ? this.d : f; } }
class X extends S<number> { override get(k: string): number; override get<T>(k: string, f: T): T; override get<T>(k: string, f?: T): T | number { if (k === "no") return 5; return f === undefined ? 1 : f; } }
const s: S<number> = new X(1); console.log(s.get("no", "text").length);
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.

//# level 3 alone overrides of an overloaded generic method beside symbols, maps, unions and rests
const tag = Symbol("tag");
abstract class Shape {
  abstract readonly name: string;
  as(k: string): string;
  as<T>(k: string, f: (s: Shape) => T): T;
  as<T>(k: string, f?: (s: Shape) => T): string | T { return f ? f(this) : k + this.name; }
  get [tag](): string { return "[" + this.name + "]"; }
}
class Dot extends Shape { readonly name = "dot"; }
class Box extends Shape {
  readonly name = "box";
  override as(k: string): string;
  override as<T>(k: string, f: (s: Shape) => T): T;
  override as<T>(k: string, f?: (s: Shape) => T): string | T { return f ? super.as(k, f) : super.as(k).toUpperCase(); }
}
const shapes: Shape[] = [new Dot(), new Box()];
const by = new Map(shapes.map((s): [string, Shape] => [s.name, s]));
for (const [k, s] of by) console.log(k, s.as("a "), s.as("", x => x[tag]), s.as("", x => ({ n: x.name.length })).n);
const either: Dot | Box = by.size > 1 ? new Box() : new Dot(); console.log(either.as("z"), either.as("z", s => s === either));
const { as: _, ...rest } = { as: 1, more: [...shapes].map(s => s.as("")) }; console.log(rest.more.join());
//= dot a dot [dot] 3
//= box A BOX [box] 3
//= ZBOX true
//= dot,BOX

//# level 3 alone overloaded static methods beside the library's functions as values
class Conv {
  static to(a: string): number;
  static to<T>(a: T[]): Promise<T | undefined>;
  static to<T>(a: string | T[]): number | Promise<T | undefined> { return typeof a === "string" ? parseFloat(a) : Promise.resolve(a[0]); }
  static run(n: number): Generator<number | string>;
  static run(n: string, more: number[]): Generator<number | string>;
  static *run(n: number | string, more: number[] = []): Generator<number | string> { yield n; yield* more; }
}
const f: (a: string) => number = Conv.to;
console.log(["1.5", "2"].map(f).join(), (await Conv.to(["a"]))?.length, [...Conv.run(2), ...Conv.run("x", [5, 6])].join());
const { log } = console; const picked = [parseFloat, f]; log(picked.map(g => g("3.5")).join());
//= 1.5,2 1 2,x,5,6
//= 3.5,3.5

//# an overloaded function or method gets each argument that an array method passes and it takes
function f(x: number): number; function f(x: number, by: number): number; function f(x: number, by?: number): number { return x + (by ?? 10); }
function plain(x: number, by?: number): number { return x + (by ?? 10); }
console.log("map", [1, 2].map(f).join(), [1, 2].map(plain).join());
console.log("from", Array.from([1, 2], f).join(), "flat", [1, 2].flatMap(f).join());
function log(x: number): void; function log(x: number, i: number): void; function log(x: number, i?: number): void { console.log("each", x, i); }
[5, 6].forEach(log);
function ok(x: number): boolean; function ok(x: number, i: number): boolean; function ok(x: number, i?: number): boolean { return i === 1; }
console.log("filter", [5, 6].filter(ok).join(), [5, 6].find(ok), [5, 6].some(ok), [5, 6].findIndex(ok), [5, 6].every(ok));
function add(a: number, b: number): number; function add(a: number, b: number, c: number): number; function add(a: number, b: number, c?: number): number { return a + b + (c ?? 100); }
console.log("reduce", [1, 2, 3].reduce(add), [1, 2, 3].reduce(add, 0));
class C { static f(x: number): number; static f(x: number, by: number): number; static f(x: number, by?: number): number { return x + (by ?? 10); } m(x: number): number; m(x: number, by: number): number; m(x: number, by?: number): number { return x + (by ?? 10); } }
console.log("static", [1, 2].map(C.f).join(), "method", [1, 2].map(new C().m).join());
function own(cb: (x: number, i: number) => number): number { return cb(1, 5); }
console.log("own", own(f));
const g = f; console.log("held", [1, 2].map(g).join());
{ function b(x: number): number; function b(x: number, by: number): number; function b(x: number, by?: number): number { return x + (by ?? 10); } console.log("block", [1, 2].map(b).join()); }
//= map 1,3 1,3
//= from 1,3 flat 1,3
//= each 5 0
//= each 6 1
//= filter 6 6 true 1 false
//= reduce 9 9
//= static 1,3 method 1,3
//= own 6
//= held 1,3
//= block 1,3

//# level 3 an overloaded function gets an argument that only its implementation has a parameter for
function s(x: number): string; function s(x: string): string; function s(x: number | string, i?: number): string { return x + "/" + i; }
console.log([1, 2].map(s).join());
class C { static s(x: number): string; static s(x: string): string; static s(x: number | string, i?: number): string { return x + "/" + i; }
  m(x: number): string; m(x: string): string; m(x: number | string, i = 7): string { return x + "/" + i; } }
interface I { k(x: number): number; k(x: number, i: number): number; }
const o: I = { k(x: number, i?: number): number { return x * 10 + (i ?? 5); } };
console.log([1, 2].map(C.s).join(), [1, 2].map(new C().m).join(), [1, 2].map(o.k).join());
//= 1/0,2/1
//= 1/0,2/1 1/0,2/1 10,21

//# level 4 An overloaded callback must accept the index supplied by map
function s(x: number): string; function s(x: number, sep: string): string; function s(x: number, sep?: string): string { return x + (sep ?? "!"); }
console.log([1, 2].map(s).join());
//! Using a callback that cannot accept all supplied arguments is not in Caldril at level 4. Wrap it in an arrow that passes only the accepted arguments.

//# level 4 An overloaded callback can use the numeric index supplied by map
function s(x: number): string; function s(x: number, sep: number): string; function s(x: number, sep?: number): string { return String(x + (sep ?? 0)); }
console.log([1, 2].map(s).join());
//= 1,3

//# level 4 An explicit unary type cannot hide an incompatible index parameter
function s(x: number): string; function s(x: number, sep: string): string; function s(x: number, sep?: string): string { return x + (sep ?? "!"); }
const held: (n: number) => string = s;
console.log([1, 2].map(held).join());
//! Using a callback that cannot accept all supplied arguments is not in Caldril at level 4. Wrap it in an arrow that passes only the accepted arguments.

//# level 4 A method overload cannot hide an incompatible callback index
class C { static s(x: number): string; static s(x: number, sep: string): string; static s(x: number, sep?: string): string { return x + (sep ?? "!"); }
  m(x: number): string; m(x: number, sep: string): string; m(x: number, sep?: string): string { return x + (sep ?? "!"); } }
console.log([1].map(C.s).join());
console.log([1].map(new C().m).join());
//! Using a callback that cannot accept all supplied arguments is not in Caldril at level 4. Wrap it in an arrow that passes only the accepted arguments.
//! Using a callback that cannot accept all supplied arguments is not in Caldril at level 4. Wrap it in an arrow that passes only the accepted arguments.

//# level 4 An arrow keeps the array index out of an overloaded method
class C { static s(x: number): string; static s(x: number, sep: string): string; static s(x: number, sep?: string): string { return x + (sep ?? "!"); }
  m(x: number): string; m(x: number, sep: string): string; m(x: number, sep?: string): string { return x + (sep ?? "!"); } }
console.log([1].map(x => C.s(x)).join());
console.log([1].map(x => new C().m(x)).join());
//= 1!
//= 1!

//# a held overloaded function gets each argument that an array method passes
function f(x: number): number; function f(x: number, by: number): number; function f(x: number, by?: number): number { return x + (by ?? 10); }
function u(x: number): string; function u(x: string, i: number): string; function u(x: number | string, i?: number): string { return x + "/" + i; }
interface A { a: number } function o(x: A): number; function o(x: A, i: number): number; function o(x: A, i?: number): number { return x.a + (i ?? 9); }
const g = f, v = u, w = o; const s = new Set([4]); s.forEach(x => console.log(g(x)));
console.log([1, 2].map(g).join(), [1, 2].map(v).join(), ["a"].map(v).join(), [{ a: 1 }].map(w).join(), [1, 2].reduce(g), Array.from([1], g).join());
//= 14
//= 1,3 1/0,2/1 a/0 1 3 1

//# level 4 A function alias cannot hide an incompatible callback index
function s(x: number): string; function s(x: number, sep: string): string; function s(x: number, sep?: string): string { return x + (sep ?? "!"); }
const g = s; console.log([1, 2].map(g).join());
//! Using a callback that cannot accept all supplied arguments is not in Caldril at level 4. Wrap it in an arrow that passes only the accepted arguments.

//# level 4 An arrow keeps the array index out of a held function
function s(x: number): string; function s(x: number, sep: string): string; function s(x: number, sep?: string): string { return x + (sep ?? "!"); }
const g = s; console.log([1, 2].map(x => g(x)).join());
//= 1!,2!

//# level 3 a method and a function of which one signature has a rest parameter, read without a function type
// spec: CMP-HIL-014(1)
function sum(first: number): number;
function sum(first: string, ...more: number[]): string;
function sum(first: number, ...more: (number | string)[]): number;
function sum(first: number | string, ...more: (number | string)[]): number | string {
  return typeof first === "string" ? first + more.length + more.join("") : more.reduce<number>((a, b) => a + Number(b), first);
}
const f = sum;
console.log(f(1), f("a"), f("b", 1, 2), f(1, 2, "3"), f("c", ...[4, 5, 6]));
class K {
  static join(a: string): string;
  static join(a: string, ...more: string[]): string;
  static join(a: string, ...more: string[]): string { return [a, ...more].join("+"); }
  constructor(readonly p: string) {}
  m(...xs: number[]): string;
  m(...xs: string[]): string;
  m(...xs: (string | number)[]): string { return this.p + xs.map(x => typeof x).join(); }
}
const j = K.join;
console.log(j("a"), j("a", "b"), j("a", ...["b", "c"]));
const k = new K("p");
const { m } = k;
try { m(); } catch (e) { console.log(e instanceof TypeError); }
console.log(k.m(), k.m(1, 2), k.m("a"));
//= 1 a0 b212 6 c3456
//= a a+b a+b+c
//= true
//= p pnumber,number pstring

//# level 3 an interface with such a method, and a function type with such a signature
// spec: CMP-HIL-014(1)
interface Sink { add(line: string): number; add(first: string, ...more: string[]): number }
class Log implements Sink {
  n = 0;
  add(line: string): number;
  add(first: string, ...more: string[]): number;
  add(first: string, ...more: string[]): number { return this.n += 1 + more.length; }
}
function go(s: Sink): string { return `${s.add("a")} ${s.add("b", "c")} ${s.add("d")} ${s.add("e", "f", "g")} ${s.add("h", ...["i"])}`; }
const log = new Log();
console.log(go(log), log.n);
let made = 0;
const lit: Sink = { add: (first: string, ...more: string[]) => made += more.length };
console.log(go(lit));
type Emit = { (kind: "a"): string; (kind: "b", ...n: number[]): string };
function run(e: Emit | undefined): string { return `${e?.("a")} ${e?.("b", 1, 2)}`; }
console.log(run((k: string, ...n: number[]) => k + n.length), run(undefined));
//= 1 3 4 7 9 9
//= 0 1 1 3 4
//= a0 b2 undefined undefined

//# level 4 An overloaded method with incompatible rest positions cannot be converted
class Log {
  add(line: string): void;
  add(a: string, b: string, ...more: string[]): void;
  add(a: string, ...more: string[]): void { console.log(more.length); }
  put(line: string): void;
  put(a: string, ...more: string[]): void;
  put(a: string, b?: unknown, ...more: unknown[]): void { console.log(b, more.length); }
}
const add = new Log().add, put = new Log().put;
console.log(typeof add, typeof put);
//! = Caldril cannot yet compile using this function with a different parameter or return type. Write a function with the exact parameter and return types required here and call the original inside it.

//# level 4 A stored method with one rest position accepts trailing arguments
class Log { add(a: string, ...more: string[]): void { console.log(a, more.length); } }
const add = new Log().add; add("a", "b", "c");
//= a 2

//# a method with one overload whose body takes more parameters, as a value
class Log {
  add(line: string): string;
  add(first: string, ...more: string[]): string { return first + more.length; }
  put(line: string): string;
  put(first: string | number, n = 2): string { return `${first}${n}`; }
}
const { add } = new Log(), put = new Log().put, given: (a: string) => string = new Log().add;
console.log(add("a"), put("b"), given("c"), ["x", "y"].map(new Log().put).join());
//= a0 b2 c0 x0,y1

//# alone A function with an optional parameter cleans up after a promise.
function clean(x?: number): void { console.log(x); }
await Promise.resolve(1).finally(clean);
//= undefined

//# A function expression whose rest parameter its type does not pass, and a generator.
const f: (x: number) => string = (x, y?: number, ...rest: string[]) => `${x} ${y} ${rest.length}`;
const g: () => Generator<number> = function* (from = 3) { yield from; };
console.log(f(1), [...g()].join());
//= 1 undefined 0 3

//# alone A promise's cleanup has a rest parameter that nothing is passed for.
await Promise.resolve(1).finally((...xs: number[]) => { console.log(xs.length); });
//= 0

//# A function that returns an object of a class is a function that returns an interface that the class satisfies
interface Named { name: string; loud?(): string }
class Cat { name = "cat"; lives = 9; loud(): string { return this.name + "!"; } }
const only = new Cat();
const make = (): Cat => only;
const a: () => Named = make;
const b: () => Named | null = make;
const c: (() => Named | string)[] = [make];
const take = (f: () => { readonly name: string }): string => f().name;
a().name = "tom";
const held = c[0]();
console.log(only.name, a().loud?.(), b()?.name, typeof held === "string" ? held : held.name, take(make), a() === b(), a === make);
const maybe = (k: boolean): Cat | undefined => k ? only : undefined;
const d: (k: boolean) => Named | undefined = maybe;
console.log(d(true)?.name, d(false));
//= tom tom! tom tom tom true true
//= tom undefined

//# level 4 A function result cannot widen a shared writable field
class A { n = 1; }
const make = (): A => new A();
const wide: () => { n: number | string } = make;
console.log(wide().n);
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is 'A' and the destination is '{ n: string | number; }' at 'n'. Expose a readonly view or copy the fields.

//# level 4 A function may return a class instance through a discriminated interface union
interface P { k: "a"; n: number }
interface Q { k: "b"; s: string }
class C { k = "b" as const; s = "z"; }
const make = (): C => new C();
const f: () => P | Q | null = make;
console.log(f()?.k);
//= b

//# level 3 A function that returns an instance of a generic class is one that returns the base's
class Bag<T> { protected items: T[] = []; add(item: T): this { this.items.push(item); return this; } get size(): number { return this.items.length; } first(): T | undefined { return this.items[0]; } }
class Stack<T> extends Bag<T> { peek(): T | undefined { return this.items.at(-1); } override first(): T | undefined { return this.peek(); } }
class Names extends Stack<string> { join(): string { return this.items.join("+"); } }
const numbers = (): Stack<number> => new Stack<number>().add(1).add(2);
const names = (): Names => new Names().add("a").add("b");
const f: () => Bag<number> = numbers;
const g: () => Bag<string> | null = names;
const calls = new Map<string, () => Bag<string>>([["n", names]]);
const back = calls.get("n")!();
console.log(f().size, f().first(), g()?.first(), back.size, back instanceof Names && back.join(), f === numbers);
//= 2 2 b 2 a+b true

//# alone A function that returns a promise is one that returns a promise of a wider type
class A { n = 1; }
interface I { n: number }
const one = new A();
const count = async (k: string): Promise<number> => k.length;
const object = async (): Promise<A> => one;
const a: (k: string) => Promise<number | string> = count;
const b: (k: string) => Promise<unknown> = count;
const c: (k: string) => Promise<number | undefined> | null = count;
const d: () => Promise<I | null> = object;
const all = async <T>(fs: (() => Promise<T>)[]): Promise<T[]> => { const r: T[] = []; for (const f of fs) r.push(await f()); return r; };
console.log(await a("ab"), await b("abc"), await c("abcd"), (await d()) === one, a === count);
console.log((await all<number | string>([async () => 1, async () => "b"])).join());
console.log((await Promise.all(["x", "yy"].map(k => a(k)))).join("/"));
//= 2 3 4 true true
//= 1,b
//= 1/2

//# level 3 The promise that it gives is the function's own, which rejects and settles as it does
async function never(): Promise<never> { throw new RangeError("no"); }
const fails = async (k: number): Promise<number> => { if (k > 1) throw new Error("k" + k); return k; };
const a: () => Promise<string> = never;
const b: (k: number) => Promise<number | string> = fails;
try { await a(); } catch (e) { console.log((e as Error).name, (e as Error).message); }
try { await b(2); } catch (e) { console.log((e as Error).message); }
const first = b(1).then(x => { console.log("wide", x); });
const second = Promise.resolve().then(() => { console.log("one"); }).then(() => { console.log("two"); });
await first; await second;
//= RangeError no
//= k2
//= wide 1
//= one
//= two

//# level 3 The promise that it gives is the function's own: it rejects and settles as that does.
async function never(): Promise<never> { throw new RangeError("no"); }
const fails = async (k: number): Promise<number> => { if (k > 1) throw new Error("k" + k); return k; };
const a: () => Promise<string> = never;
const b: (k: number) => Promise<number | string> = fails;
try { await a(); } catch (e) { console.log((e as Error).name, (e as Error).message); }
try { await b(2); } catch (e) { console.log((e as Error).message); }
const first = b(1).then(x => { console.log("wide", x); });
const second = Promise.resolve().then(() => { console.log("one"); }).then(() => { console.log("two"); });
await first; await second;
//= RangeError no
//= k2
//= wide 1
//= one
//= two

//# level 3 The promise that it gives rejects as the function's own does, and settles in the same turn.
async function never(): Promise<never> { throw new RangeError("no"); }
const fails = async (k: number): Promise<number> => { if (k > 1) throw new Error("k" + k); return k; };
const a: () => Promise<string> = never;
const b: (k: number) => Promise<number | string> = fails;
try { await a(); } catch (e) { console.log((e as Error).name, (e as Error).message); }
try { await b(2); } catch (e) { console.log((e as Error).message); }
const first = b(1).then(x => { console.log("wide", x); });
const second = Promise.resolve().then(() => { console.log("one"); }).then(() => { console.log("two"); });
await first; await second;
//= RangeError no
//= k2
//= wide 1
//= one
//= two

//# level 3 A rejection that nobody takes stops the program.
const fails = async (): Promise<number> => { throw new Error("q"); };
const f: () => Promise<number | string> = fails;
void f();
console.log("x");
//^ trap Caldril.TypeScript.Runtime.Error: q

//# level 3 A generic function is a function of a fixed type wherever one is wanted, one value for each type
interface Options { pick: (items: string[]) => string; test?: (x: number) => boolean }
function first<T>(items: T[]): T { return items[0]; }
function same<T>(x: T): T { return x; }
function none<T>(): T[] { return []; }
function all<T>(...items: T[]): T[] { return items; }
function or<T>(x: T, y?: T): T { return y ?? x; }
function len<T extends { length: number }>(x: T): number { return x.length; }
const options: Options = { pick: first };
const f: (x: number) => number = same;
const g: ((x: number) => number) | null = same;
const made: () => number[] = none;
const own = made(); own.push(4);
const list: ((x: number) => number)[] = [same, x => x + 1, same];
const table = new Map<string, (x: string) => string>([["same", same]]);
const both: (a: number, b: number) => number[] = all;
const one: (x: number) => number = or;
const two: (x: number, y: number) => number = or;
const size: (x: string) => number = len;
const twice = (run: (x: number) => number, x: number): number => run(run(x));
class Holder { constructor(readonly run: (x: number) => number = same) {} }
console.log(options.pick(["a", "b"]), f(1), g(2), own.join(), made().length, list.map(run => run(3)).join(), table.get("same")!("t"));
console.log(both(1, 2).join(), one(1), two(1, 2), size("abc"), twice(same, 6), new Holder().run(7));
console.log(f === same, f === g, list[0] === list[2], new Holder().run === f, list.includes(same));
function name(run: (x: number) => number): string { switch (run) { case same: return "same"; default: return "other"; } }
console.log(name(same), name(x => x));
//= a 1 2 4 0 3,4,3 t
//= 1,2 1 2 3 6 7
//= true true true true true
//= same other

//# level 3 At a type of generic code it is one function for each type argument, which `===` tells
function same<T>(x: T): T { return x; }
const kept = <T>(x: T): T => x;
class C { static id<T>(x: T): T { return x; } }
const f: (x: number) => number = same;
function get<U>(): (x: U) => U { return same; }
function use<U>(u: U): U { const h: (x: U) => U = same; return h(u); }
function pair<U, V>(): [(x: U) => U, (x: V) => V] { return [same, same]; }
class Box<V> { run: (v: V) => V = kept; id: (v: V) => V = C.id; }
function* twice<U>(): Generator<(x: U) => U> { yield same; yield same; }
const [p, q] = pair<number, string>();
const [a, b] = [...twice<number>()];
console.log(get<number>() === get<number>(), get<number>() === f, f === p, a === b, get<string>() === q);
console.log(new Box<number>().run === new Box<number>().run, new Box<number>().id === new Box<number>().id);
console.log(use(3), use("a"), use({ a: 1 }).a, get<number | null>()(null), q("s"), new Box<string>().run("r"));
//= true true true true true
//= true true
//= 3 a 1 null s r

//# level 3 Such a function reads each argument at its own type
function first<T extends { a: number }>(x: T): number { return x.a; }
function wrap<T>(x: T): T[] { return [x]; }
function read<U extends { a: number }>(): (x: U) => number { return first; }
function make<U>(): (x: U) => U[] { return wrap; }
class A { a = 1; }
class B { z = "z"; a = 9; }
console.log(read<A>()(new A()), read<B>()(new B()), read<{ q: string; a: number }>()({ q: "q", a: 6 }), read<A>()(new A()));
const ns = make<number>()(1); ns.push(2);
const us = make<number | string>()("a"); us.push(3);
console.log(ns.join(), us.join(), make<unknown>()(5).length, make<{ b: string }>()({ b: "x" })[0]!.b);
//= 1 9 6 1
//= 1,2 a,3 1 x

//# Generic code finds the value of a fixed type only at that type
class P { x = 1; toString(): string { return "P" + this.x; } }
class Q { s = "q"; }
function count<T>(x: T): number { const xs: T[] = [x]; xs.push(x); return xs.length; }
const f: (x: P) => number = count;
const g: (x: { a: number }) => number = count;
const h: (x: { b: string }) => number = count;
function get<U>(): (x: U) => number { return count; }
console.log(get<string>()("a"), get<Q>()(new Q()), get<number | string>()(3), get<unknown>()(3), get<string[]>()(["s"]));
console.log(get<P>() === f, get<{ a: number }>() === g, get<{ b: string }>() === h, get<{ c: boolean }>()({ c: true }));
const written: (value: P) => string = String;
function texts<T extends number | string>(xs: T[]): string { const f: (x: T) => string = String; return xs.map(f).join("|"); }
console.log(written(new P()), texts([1, 2]), texts(["a"]));
//= 2 2 2 2 2
//= true true true 2
//= P1 1|2 a

//# level 4 A generic local function keeps its identity within one scope
function run(): void {
  function same<T>(x: T): T { return x; }
  function get<U>(): (x: U) => U { return same; }
  console.log(get<number>() === get<number>());
}
run();
//= true

//# An async one, of a promise of a wider type
async function later<T>(x: T): Promise<T> { return x; }
const wide: (x: number) => Promise<number | string> = later;
const o: { load: (x: string) => Promise<string> } = { load: later };
console.log(await wide(5), await o.load("s"));
//= 5 s

//# So is a static method, and a comparison reads it at the other value's type
class A {
  static of<T>(x: T): T[] { return [x]; }
  static none<T>(): T[] { return []; }
  static show(a: number): string; static show(a: string): string; static show(a: number | string): string { return "" + a; }
  static add(a: number, b = 2): number { return a + b; }
}
const f: (x: number) => number[] = A.of;
const g: () => string[] = A.none;
const h: (a: number) => string = A.show;
const i: (a: number) => number = A.add;
const o: { make: (x: string) => string[] } = { make: A.of };
console.log(f(1).join(), g().length, h(2), i(3), o.make("m").join());
console.log(f === A.of, h === A.show, A.add === i, i !== A.add);
const which = (run: (a: number) => number): string => { switch (run) { case A.add: return "add"; default: return "other"; } };
console.log(which(A.add), which(x => x));
//= 1 0 2 5 m
//= true true true false
//= add other

//# level 4 A generic function keeps its identity when compared through unknown
function same<T>(x: T): T { return x; }
const f: (x: number) => number = same;
const u: unknown = f;
console.log(u === same);
//= true

//# level 4 A static method with a default parameter keeps its identity through unknown
class A { static add(a: number, b = 2): number { return a + b; } }
const f: (x: number) => number = A.add;
const u: unknown = f;
console.log(u === A.add);
//= true

//# level 3 A promise in an object or array literal is a promise of the wider type that is wanted there
class A { n = 1; }
interface I { n: number }
interface Job { name: string; result: Promise<number | undefined>; other?: Promise<number | null> | null }
const load = async (): Promise<number> => 7;
const fails = async (): Promise<number> => { throw new Error("b"); };
const loading = load();
const one = new A();
const job: Job = { name: "size", result: loading, other: load() };
const { result, other } = job;
const short: { loading: Promise<number | string> } = { loading };
const view: { made: Promise<I> } = { made: Promise.resolve(one) };
const list: Promise<number | string>[] = [loading, Promise.resolve("a"), load()];
const held: { p: unknown } = { p: loading };
console.log(await result, await other, await short.loading, (await view.made) === one, (await Promise.all(list)).join(), held.p === loading);
const bad: Job = { name: "bad", result: fails() };
try { await bad.result; } catch (e) { console.log((e as Error).message); }
console.log((await Promise.all([loading, Promise.resolve("b")])).join());
//= 7 7 7 true 7,a,7 true
//= b
//= 7,b

//# A variable of a wider promise type holds the promise that it is given.
const p = Promise.resolve(1);
const wide: Promise<number | string> = p;
console.log(await wide, wide === p);
//= 1 true

//# level 3 A promise in an object or array literal is the same promise at the wider type that is wanted there
class A { n = 1; }
interface I { n: number }
interface Job { name: string; result: Promise<number | undefined>; other?: Promise<number | null> | null }
const load = async (): Promise<number> => 7;
const fails = async (): Promise<number> => { throw new Error("b"); };
const loading = load();
const one = new A();
const job: Job = { name: "size", result: loading, other: load() };
const { result, other } = job;
const short: { loading: Promise<number | string> } = { loading };
const view: { made: Promise<I> } = { made: Promise.resolve(one) };
const list: Promise<number | string>[] = [loading, Promise.resolve("a"), load()];
const held: { p: unknown } = { p: loading };
console.log(await result, await other, await short.loading, (await view.made) === one, (await Promise.all(list)).join(), held.p === loading);
const bad: Job = { name: "bad", result: fails() };
try { await bad.result; } catch (e) { console.log((e as Error).message); }
console.log((await Promise.all([loading, Promise.resolve("b")])).join());
//= 7 7 7 true 7,a,7 true
//= b
//= 7,b

//# A variable of a wider promise type has the same promise
const p = Promise.resolve(1);
const wide: Promise<number | string> = p;
const held: { p: Promise<number | string> } = { p };
const get: () => Promise<number | string> = (): Promise<number> => p;
const same: unknown = p;
console.log(await wide, wide === same, held.p === same, get() === same);
//= 1 true true true

//# level 2 A function written with parameters of its own takes the arguments that its type passes as a list, and the other way round.
// spec: CMP-HIL-006(12)
type Native = (...args: (number | string)[]) => number | string;
const natives = new Map<string, Native | { readonly value: number }>([["len", text => String(text).length], ["join", (a, b) => `${a}${b}`], ["all", (...rest) => rest.length], ["none", () => 0]]);
for (const [name, native] of natives) if (typeof native === "function") console.log(name, native("abc", 4, 5));
const first: (...args: unknown[]) => void = value => { console.log(typeof value); };
first(1, "b");
const most: (a: number, b: number) => number = (...all) => Math.max(...all);
console.log(most(3, 8));
//= len 3
//= join abc4
//= all 3
//= none 0
//= number
//= 8

//# level 2 An existing function takes the first of the arguments there, and not the list of them
// spec: CMP-HIL-006(12)
function first(value: unknown): void { console.log(typeof value, value); }
const listener: (...args: unknown[]) => void = first;
listener(1, 2); listener("a"); listener();
//= number 1
//= string a
//= undefined undefined

//# A function with a result and an optional parameter goes where a function without a result is expected
const shown: string[] = [];
const f = (x?: number): string => { shown.push(`${x ?? "none"}`); return "ignored"; };
const g: () => void = f; g();
const h: (x: number) => void = f; h(2);
const later = async (x?: number): Promise<number> => { shown.push(`async ${x ?? "none"}`); return 1; };
const k: () => void = later; k();
console.log(shown.join());
//= none,2,async none

//# level 3 A function that takes an object or another value is used where a narrower object is given
interface R { readonly n: number | null }
class C { constructor(readonly n: number) {} }
const show = (x: R | string): string => typeof x === "string" ? x : String(x.n);
const g: (x: { n: number }) => string = show; const h: (x: C) => string = show;
console.log(g({ n: 1 }), h(new C(2)));
const m = new Map<string, (x: { n: number }) => string>([["k", show]]); console.log(m.get("k")!({ n: 3 }));
class B { on: ((x: { n: number } | string) => string) | null = show; } console.log(new B().on!({ n: 4 }), new B().on!("s"));
//= 1 2
//= 3
//= 4 s

//# alone A function that may give no promise is a function that may give none of a wider type
class A { n = 1; }
interface I { readonly n: number }
interface Loader { load?: (k: string) => Promise<string | null> | undefined }
const kept = Promise.resolve(4);
const one = new A();
const maybe = (k: number): Promise<number> | null | undefined => k > 1 ? kept : k > 0 ? null : undefined;
const wide: (k: number) => Promise<number | string> | null | undefined = maybe;
const same: unknown = kept;
console.log(await wide(2), wide(1), wide(0), wide(2) === same);
const cache = (k: string): Promise<string> | undefined => k === "a" ? Promise.resolve("A") : undefined;
const loader: Loader = { load: cache };
console.log(await loader.load?.("a") ?? "none", await loader.load?.("b") ?? "none");
const made = (k: boolean): Promise<A> | undefined => k ? Promise.resolve(one) : undefined;
const seen: (k: boolean) => Promise<I> | undefined = made;
console.log((await seen(true)) === one, seen(false));
//= 4 null undefined true
//= A none
//= true undefined

//# level 3 alone A function stored where its arguments are together a rest parameter, and the other way round
type Two = (...args: [number, string]) => string;
const show = (n: number, s: string): string => `${n}${s}`;
const two: Two = show; const few: Two = (n) => `only ${n}`; const all: Two = (...args) => `${args.length}:${args[0]}:${args[1]}`;
console.log(two(1, "a"), few(2, "b"), all(3, "c"));
const back: (n: number, s: string) => string = all; const same: (n: number, s: string) => string = two;
console.log(back(4, "d"), same(5, "e"), same === show, two === show, few === two);
const list: Two[] = [show, all, (n, s) => s + n]; console.log(list.map((f) => f(6, "f")).join());
const holder: { run: Two; later?: Two } = { run: show }; holder.later = (n, s) => s.repeat(n); console.log(holder.run(7, "g"), holder.later(2, "h"));
let maybe: Two | undefined; console.log(maybe?.(1, "x")); maybe = show; console.log(maybe(8, "i"));
const pick = (flag: boolean): Two => flag ? show : show; console.log(pick(true)(9, "j"));
const given = (f: Two = show): string => f(0, "k"); console.log(given(), given((n, s) => s));
//= 1a only 2 2:3:c
//= 2:4:d 5e true true false
//= 6f,2:6:f,f6
//= 7g hh
//= undefined
//= 8i
//= 9j
//= 0k k

//# level 2 Refused for assigning a function that requires more arguments than callers supply — A rest parameter and an array as an argument of its own are told apart, whatever their storage
const kind: (...args: [unknown]) => string = (x: unknown) => typeof x; const each: (...args: unknown[]) => string = (x: unknown) => typeof x;
console.log(kind(1), kind([1]), each("a"), each(), each([], 2));
const size = (xs: unknown[]): number => xs.length; const one: (...x: [unknown[]]) => number = size; const rows: (...x: string[][]) => number = (xs: string[]) => xs.length;
console.log(one([1, 2, 3]), rows(["a", "b"], []));
const count = (...xs: unknown[]): number => xs.length; const fixed: (x: string) => number = count; const none: () => number = count; console.log(fixed("a"), none());
const sum = (first: number, ...rest: number[]): number => rest.reduce((a, b) => a + b, first * 100);
const three: (a: number, b: number, c: number) => number = sum; const spread: (...n: [number, number, ...number[]]) => number = sum; const any: (...n: number[]) => number = sum;
console.log(three(1, 2, 3), spread(1, 2), spread(1, 2, 3, 4), any(5));
const optional: (...a: [number, number?]) => number = (a: number, b?: number) => a + (b ?? 10); console.log(optional(1), optional(1, 2), optional(1, undefined));
const mixed: (...a: [string, ...number[]]) => string = (s: string, ...n: number[]) => s + n.join("+"); console.log(mixed("x"), mixed("x", 1, 2));
const wide: (...a: [number, number]) => string = (...a: (number | string)[]) => a.map((x) => typeof x).join(); console.log(wide(1, 2));
//! Assigning a function that requires more arguments than callers supply is not in Caldril at level 2. The source type is '(xs: string[]) => number' and the destination is '(...x: string[][]) => number'. Make the extra parameters optional or supply defaults.
//! Assigning a function that requires more arguments than callers supply is not in Caldril at level 2. The source type is '(first: number, ...rest: number[]) => number' and the destination is '(...n: number[]) => number'. Make the extra parameters optional or supply defaults.

//# level 4 An omitted optional parameter contributes no item to a rest array
const count = (...xs: (number | undefined)[]): number => xs.length;
const f: (a: number, b?: number) => number = count;
console.log(f(1));
//= 1


//# A variable of a wider promise type is given the same promise.
const p = Promise.resolve(1);
const wide: Promise<number | string> = p;
console.log(await wide);
//= 1

//# a function that an overload takes or gives is converted where the implementation has it at another type
function f(a: number): (x: number) => number;
function f(a: string): (x: number) => number | string;
function f(a: number | string): (x: number) => number { return x => x; }
console.log(f("a")(1), f(1)(2));
function g(a: number): (x: number) => number;
function g(a: string): ((x: 1) => number) | null;
function g(a: number | string): (x: number | string) => number { return x => typeof x === "number" ? x + 1 : 0; }
console.log(g("a")?.(1), g(1)(2));
function h(x: () => number): number;
function h(x: () => string): number;
function h(x: () => number | string): number { console.log(x()); return 1; }
console.log(h(() => 1) + h(() => "s"));
class K {
  m(a: number): (x: number) => number;
  m(a: string): (x: number) => number | string;
  m(a: number | string): (x: number) => number { return x => x + 1; }
}
const k = new K(); const held = k.m("a"); console.log(held(1), k.m(1)(2), held === held);
//= 1 2
//= 2 3
//= 1
//= s
//= 2
//= 2 3 true

//# level 3 A promise that is read at a wider type is the same promise, and settles in the same turn.
const order: string[] = [];
const p = Promise.resolve(1);
const wide: Promise<number | string> = p;
const held: { p: Promise<number | string> } = { p };
const give = (): Promise<number> => p;
const given: () => Promise<number | string> = give;
void held.p.then(() => { order.push("held"); });
void given().then(() => { order.push("given"); });
void p.then(() => { order.push("p"); });
void Promise.resolve().then(() => { order.push("next"); }).then(() => { order.push("after"); });
console.log(await wide, wide === p, held.p === p);
await new Promise<void>(done => { setTimeout(done, 1); });
console.log(order.join());
//= 1 true true
//= held,given,p,next,after

//# a function that an implementation gives is converted to what its overload promises
function f(a: number): (x: number) => number;
function f(a: string): (x: number) => number | string;
function f(a: number | string): (x: number) => number { return x => x + 1; }
const wide = f("a"), exact = f(1);
console.log(wide(1), exact(2));
function g(a: number): (x: number) => number;
function g(a: string): (x: 1) => number;
function g(a: number | string): (x: number | string) => number { return x => typeof x === "number" ? 10 : 20; }
console.log(g("a")(1), g(1)(2));
//= 2 3
//= 10 10

//# a callback that an overload takes is converted to what the implementation calls
function f(x: () => number): number;
function f(x: () => string): number;
function f(x: () => number | string): number { const v = x(); console.log(typeof v, v); return 1; }
const named = (): string => "s";
console.log(f(() => 1), f(named));
//= number 1
//= string s
//= 1 1

//# level 3 the function that an implementation gives is held as the overload says, and is one value
class C {
  m(a: number): (x: number) => number;
  m(a: string): ((x: number) => number | string) | undefined;
  m(a: number | string): ((x: number) => number) | undefined { return a === "" ? undefined : x => x * 2; }
}
const c = new C();
console.log(c.m(1)(2), c.m("a")?.(3), c.m("")?.(3));
const kept = (x: number): number => x + 1;
function g(a: string): (x: number) => number | string; function g(a: number): (x: number) => number;
function g(a: number | string): (x: number) => number { return kept; }
console.log(g("a") === g("a"), g(1) === kept, g("a")(1));
//= 4 6 undefined
//= true true 2

//# level 4 Check overload result promises and reject a discarded promise
// spec: CMP-HIL-004(4), CMP-HIL-006(1)
function pipe<A, B>(a: A, f: (a: A) => B): B; function pipe<A, B, C>(a: A, f: (a: A) => B, g: (b: B) => C): C; function pipe(a: unknown, ...fs: ((x: unknown) => unknown)[]): unknown { return fs.reduce((v, f) => f(v), a); }
function* g(xs: Iterable<number>): Generator<number> { for (const x of xs) yield x * 2; }
console.log([...pipe([1, 2], g)].join(), [...pipe([1, 2], g, g)].join(), [...pipe([1], (xs): Iterable<number> => xs)].join());
const add = pipe(1, x => (y: number) => x + y); console.log(add(2)); const h = (n: number): string => `${n}`; console.log(pipe(1, () => h) === h);
const u = pipe(1, x => x > 0 ? g([x]) : undefined); console.log(u === undefined ? "" : [...u].join()); const o = pipe(1, x => ({ x, run: () => x + 1, it: g([x]) })); console.log(o.run(), [...o.it].join());
const nest = pipe(1, x => (y: number) => (z: number) => x + y + z); console.log(nest(1)(2));
async function main() { const p = pipe(1, async function* (x) { yield x; }); for await (const y of p) console.log(y); await pipe(1, async () => {}); console.log("d"); } main();
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.
//! Ignoring a promise without handling it is not in Caldril at level 4. Await the promise or use void to mark an intentional discard.

//# level 3 Checking an Iterable overload result does not start iteration
// spec: CMP-HIL-004(4), CMP-HIL-005(3)
let opened = 0;
class Values {
  [Symbol.iterator]() { opened++; return [1, 2].values(); }
}
const source = new Values();
function values(): Iterable<number>;
function values(): unknown { return source; }
const first = values();
console.log(opened, first === source);
console.log([...first].join(), opened);
//= 0 true
//= 1,2 1

//# level 3 An Iterable overload result may be an array, a string or a set
// spec: CMP-HIL-004(4), CMP-HIL-005(3)
function read(x: unknown): Iterable<string>;
function read(x: unknown): unknown { return x; }
console.log([...read(["a"])].join(), [...read("bc")].join(), [...read(new Set(["d"]))].join());
//= a b,c d

//# level 3 An Iterable overload result checks its declared items at consumption
// spec: CMP-HIL-005(3), CMP-HIL-005(8)
function values(): Iterable<number>;
function values(): unknown { return ["x"]; }
for (const n of values()) console.log(n.toFixed(1));
//^ trap TypeMismatch

//# level 3 A dictionary cannot satisfy an Iterable overload result
// spec: CMP-HIL-004(4), CMP-HIL-005(8)
const d: Record<string, number> = { key: 1 };
function values(): Iterable<number>;
function values(): unknown { return d; }
console.log([...values()].join());
//^ trap TypeMismatch

//# level 3 A non-iterable primitive cannot satisfy an Iterable overload result
// spec: CMP-HIL-004(4), CMP-HIL-005(8)
function values(): Iterable<number>;
function values(): unknown { return 42; }
console.log([...values()].join());
//^ trap TypeMismatch

//# level 3 A synchronous generator cannot satisfy an async generator overload result
// spec: CMP-HIL-004(4), CMP-HIL-005(8), CMP-HIL-018(6)
function* sync() { yield 42; }
function values(): AsyncGenerator<number>;
function values(): unknown { return sync(); }
for await (const x of values()) console.log(x);
//^ trap TypeMismatch

//# level 3 Await the pipeline and check each overload result at its use
// spec: CMP-HIL-004(4), CMP-HIL-006(1)
function pipe<A, B>(a: A, f: (a: A) => B): B; function pipe<A, B, C>(a: A, f: (a: A) => B, g: (b: B) => C): C; function pipe(a: unknown, ...fs: ((x: unknown) => unknown)[]): unknown { return fs.reduce((v, f) => f(v), a); }
function* g(xs: Iterable<number>): Generator<number> { for (const x of xs) yield x * 2; }
console.log([...pipe([1, 2], g)].join(), [...pipe([1, 2], g, g)].join(), [...pipe([1], (xs): Iterable<number> => xs)].join());
const add = pipe(1, x => (y: number) => x + y); console.log(add(2)); const h = (n: number): string => `${n}`; console.log(pipe(1, () => h) === h);
const u = pipe(1, x => x > 0 ? g([x]) : undefined); console.log(u === undefined ? "" : [...u].join()); const o = pipe(1, x => ({ x, run: () => x + 1, it: g([x]) })); console.log(o.run(), [...o.it].join());
const nest = pipe(1, x => (y: number) => (z: number) => x + y + z); console.log(nest(1)(2));
async function main() { const p = pipe(1, async function* (x) { yield x; }); for await (const y of p) console.log(y); await pipe(1, async () => {}); console.log("d"); } await main();
//= 2,4 4,8 1
//= 3
//= true
//= 2
//= 2 2
//= 4
//= 1
//= d

//# level 3 an implementation that returns another generator or function than the callback's, 1
function lie<A, B>(a: A, f: (a: A) => B): B; function lie(a: unknown, f: (x: unknown) => unknown): unknown {  function* s(): Generator<string> { yield "s"; } return s(); }
for (const x of lie(1, function* (n) { yield n; })) console.log(x + 1);
//^ trap TypeMismatch

//# level 3 an implementation that returns another generator or function than the callback's, 2
function lie<A, B>(a: A, f: (a: A) => B): B; function lie(a: unknown, f: (x: unknown) => unknown): unknown {  return (y: number) => (z: string) => z.length; }
const f = lie(1, () => (y: number) => (z: number) => y + z); console.log(f(1)(2));
//^ trap TypeMismatch

//# level 4 A literal return type on an overload needs an implementation proof
function pipe<A, B>(a: A, f: (a: A) => B): B; function pipe<A, B, C>(a: A, f: (a: A) => B, g: (b: B) => C): C; function pipe(a: unknown, ...fs: ((x: unknown) => unknown)[]): unknown { return fs.reduce((v, f) => f(v), a); }
function* g(xs: Iterable<number>): Generator<number> { for (const x of xs) yield x * 2; }
const lit = pipe(1, () => (): "a" | "b" => "a"); console.log(lit());
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.

//# level 3 A checked literal result preserves its value
function pipe<A, B>(a: A, f: (a: A) => B): B; function pipe<A, B, C>(a: A, f: (a: A) => B, g: (b: B) => C): C; function pipe(a: unknown, ...fs: ((x: unknown) => unknown)[]): unknown { return fs.reduce((v, f) => f(v), a); }
function* g(xs: Iterable<number>): Generator<number> { for (const x of xs) yield x * 2; }
const lit = pipe(1, () => (): "a" | "b" => "a"); console.log(lit());
//= a

//# level 3 one function that is given as two function types, and each as one that takes unknown, 1
function pipe<A, B>(a: A, f: (a: A) => B): B; function pipe<A, B, C>(a: A, f: (a: A) => B, g: (b: B) => C): C; function pipe(a: unknown, ...fs: ((x: unknown) => unknown)[]): unknown { return fs.reduce((v, f) => f(v), a); }
const show = (x: string | number): string => `<${x}>`; console.log(pipe(1, show), pipe("a", show), pipe(2, show, show));
//= <1> <a> <<2>>

//# level 3 one function that is given as two function types, and each as one that takes unknown, 2
const seen: ((x: unknown) => unknown)[] = []; function reg<A>(f: (a: A) => void): boolean; function reg(f: (x: unknown) => unknown): boolean { const had = seen.includes(f) || seen.some(g => g === f); seen.push(f); return had; }
const show = (x: string | number): void => {}; const a: (x: string) => void = show, b: (x: number) => void = show; console.log(reg(a), reg(b), reg(show), reg((x: number) => {}), seen.indexOf(seen[1]!), new Set(seen).size);
//= false true true false 0 2

//# one function that is given as two function types, and each as one that takes unknown, 3
function on<A>(f: (a: A) => void): (x: unknown) => void; function on(f: (x: unknown) => void): (x: unknown) => void { return f; }
const show = (x: string | number): void => { console.log(x); }; const a: (x: string) => void = show, b: (x: number) => void = show; const p = on(a), q = on(b); console.log(p === q, p !== q); p("s"); q(1);
//= true false
//= s
//= 1

//# level 4 A stored function receives the index when passed to map
function add(x: number, by = 100): number { return x + by; }
const g: (x: number) => number = add; console.log(g(1)); console.log([1, 2].map(g).join());
//= 101
//= 1,3

//# level 4 A callback forwarded to map receives the index
function add(x: number): number; function add(x: number, by: number): number; function add(x: number, by = 100): number { return x + by; }
function each<T, R>(l: T[], f: (x: T) => R): R[] { return l.map(f); } console.log(each([1, 2], add).join());
//= 1,3

//# a stored function that takes what its type names is called with more, and one that takes more is called with what its type names
function add(x: number, by = 100): number { return x + by; } const twice = (x: string): string => x + x;
const g: (x: number) => number = add; const h: (x: string) => string = twice; console.log([1, 2].map(x => g(x)).join(), ["a", "b"].map(h).join());
const less: (a: number, b: number) => number = (a, b, c = 5) => a - b + c - 5; console.log([3, 1, 2].sort(less).join());
function each<T, R>(l: T[], f: (x: T) => R): R[] { return l.map(x => f(x)); } console.log(each([1, 2], add).join());
//= 101,102 aa,bb
//= 1,2,3
//= 101,102

//# level 4 A default parameter and a compatible object view preserve the argument
class P { a = 1; b = "u"; } function f(x: { a: number; b?: string }, y = 1): string { return x.a + (x.b ?? "") + y; }
const g: (x: P) => string = f; console.log(g(new P()));
//= 1u1

//# a stored function that takes a further argument is found through the member of an object that holds it, and only there
function add(x: number, by = 100): number { return x + by; } interface Held { f: (x: number) => number }
const one: Held = { f: add }; const two: { g: (x: number) => number } = { g: x => x }; console.log([1, 2].map(two.g).join(), one.f(1));
//= 1,2 101

//# level 4 A callback taken through a pattern receives the index
function add(x: number, by = 100): number { return x + by; } interface Held { f: (x: number) => number }
const one: Held = { f: add }; const { f } = one; console.log([1, 2].map(f).join());
//= 1,3

//# level 4 An array callback receives an index omitted from its stored type
const f = (x: number, y?: number): number => y === undefined ? x : x + y;
const g: (x: number) => number = f;
console.log([1, 2].map(g));
//= [1, 3]

//# level 4 A forwarded array callback receives an index omitted from its parameter type
const f = (x: number, y?: number): number => y === undefined ? x : x + y;
function each(g: (x: number) => number): number[] { return [1, 2].map(g); }
console.log(each(f));
//= [1, 3]

//# a function value stored at a type without its last parameter is called with what the type names
const f = (x: number, y?: number): number => y === undefined ? x : x + y;
const g: (x: number) => number = f;
console.log(g(3), [1, 2].map(x => g(x)).join(), [1, 2].map(f).join());
//= 3 1,2 1,3

//# level 4 A callback copied through a shorthand member and a pattern receives the index
function add(x: number, by = 100): number { return x + by; }
const f = add; const o: { f: (x: number) => number } = { f };
const h = ({ f }: { f: (x: number) => number }): string => [1, 2].map(f).join(); console.log(h(o));
//= 1,3

//# level 3 an object gives one function for each of its methods, whatever type a place reads it at
class Bus {
  private readonly all = new Set<(x: number) => void>();
  on(f: (x: number) => void): void { this.all.add(f); }
  off(f: (x: number) => void): void { this.all.delete(f); }
  emit(x: number): void { for (const f of this.all) f(x); }
}
interface Hears { hear(x: number): void }
class Listener implements Hears { hear(x: number): void { console.log("heard", x); } id<T>(x: T): T { return x; } #p(): void {} same(): boolean { return this.#p === this.#p; } }
const bus = new Bus(), l = new Listener(), seen: Hears = l;
bus.on(l.hear); bus.on(seen.hear); bus.emit(1); bus.off(l.hear); bus.emit(2);
console.log(l.hear === l.hear, l.hear === seen.hear, l.id === l.id, l.same());
const list = [l.hear]; console.log(list.includes(l.hear), list.indexOf(l.hear), new Map([[l.hear, 1]]).get(l.hear));
const o = { n: 1, m(): number { return this.n; } }; const { m } = o; console.log(m === o.m, o.m());
//= heard 1
//= true true true true
//= true 0 1
//= true 1

//# a method of generic code and of a generic class, and one that a property stands behind
class Box<T> { constructor(readonly v: T) {} get(): T { return this.v; } }
function same<T>(b: Box<T>): boolean { return b.get === b.get; }
function alike<T extends { m(): number }>(a: T): boolean { return a.m === a.m; }
console.log(same(new Box(1)), same(new Box("a")), alike({ m() { return 1; } }));
interface I { m(): number }
const f = (): number => 3; const held = { m: f }; const i: I = held;
console.log(i.m === f, i.m === i.m, i.m());
held.m = () => 4;
console.log(i.m === f, i.m === held.m, i.m());
//= true true true
//= true true 3
//= false true 4

//# A receiver-free imported method retains its identity
import { Source } from "Lib/lib.ts";
const s = new Source(); const m = s.m; console.log(m === s.m, s.isMine(s.m), s.isMine(() => 1));
//@ Lib/lib.ts
export class Source { m(): number { return 1; } isMine(f: () => number): boolean { return f === this.m; } }
//= true true false

//# A local method with a known receiver-free body can be detached
class Base { get(): number { return 1; } }
class Derived extends Base { n = 4; override get(): number { return this.n; } }
const object = new Base();
const detached = object.get;
const other: Base = new Derived();
const invoke = () => other.get();
console.log(detached(), detached === object.get, invoke());
//= 1 true 4

//# A local override may depend on the receiver even through a base type
class Base { get(): number { return 1; } }
class Derived extends Base { n = 4; override get(): number { return this.n; } }
const object: Base = new Derived();
const detached = object.get;
console.log(detached());
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.

//# An imported override may depend on the receiver even through a base type
import { Base, Derived } from "Lib/lib.ts";
const object: Base = new Derived();
const detached = object.get;
console.log(detached());
//@ Lib/lib.ts
export class Base { get(): number { return 1; } }
export class Derived extends Base { n = 4; override get(): number { return this.n; } }
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.

//# A later override of a published method can require its receiver
import { Base } from "Lib/lib.ts";
class Child extends Base { n = 4; override get(): number { return this.n; } }
console.log(new Child().run());
//@ Lib/lib.ts
export class Base { get(): number { return 1; } run(): number { const f = this.get; return f(); } }
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.

//# level 3 A later override of a published method can require its receiver
import { Base } from "Lib/lib.ts";
class Child extends Base { n = 4; override get(): number { return this.n; } }
console.log(new Child().run());
//@ Lib/lib.ts
export class Base { get(): number { return 1; } run(): number { const f = this.get; return f(); } }
//^ trap Caldril.TypeScript.Runtime.Error: Cannot convert undefined to object

//# A receiver captured before publication sees later overrides
import { Base } from "Lib/lib.ts";
class Child extends Base { n = 4; override get(): number { return this.n; } }
console.log(new Child().run());
//@ Lib/lib.ts
export class Base { get(): number { return 1; } run(): number { const f = () => this.get(); return f(); } }
//= 4

//# An exact allocation in a library can prove a virtual method receiver-free
import { Base, run } from "Lib/lib.ts";
class Child extends Base { n = 4; override get(): number { return this.n; } }
console.log(run(), new Child().get());
//@ Lib/lib.ts
export class Base { get(): number { return 1; } }
export function run(): number { const target = new Base(); const f = target.get; return f(); }
//= 1 4

//# level 4 Two instances read the same prototype method
class A { m(): number { return 1; } }
const a = new A(), b = new A();
console.log(a.m === b.m);
//= true

//# a method of super is one function, and another than the override
class A { m(): number { return 1; } }
class B extends A {
  override m(): number { return 2; }
  t(): boolean { return this.m === super.m; }
  u(): string { const own = this.m, base = super.m; const all = [own, base]; return [base === super.m, all.indexOf(super.m), all.indexOf(this.m), own(), base()].join(); }
}
console.log(new B().t(), new B().u());
//= false true,1,0,2,1

//# level 4 An inherited method equals the same method read through super
class A { m(): number { return 1; } }
class B extends A { t(): boolean { return this.m === super.m; } }
console.log(new B().t());
//= true

//# A call takes a tuple that may lack positions, or that ends in what the rest parameter takes
function f(a: number, b?: string, c = 5): string { return a + (b ?? "-") + c; }
type A = Parameters<typeof f>;
const x: A = [1], y: A = [1, "z"], z: A = [1, undefined, 7];
const again = (...args: A): string => f(...args);
console.log(f(...x), f(...y), f(...z), again(3), again(4, "q", 9));
function log(level: string, n?: number, ...parts: string[]): string { return [level, n, ...parts].join(); }
const w = (...a: Parameters<typeof log>): string => log(...a);
console.log(w("i"), w("i", 1), w("i", 1, "x", "y"));
class P { constructor(readonly x: number, readonly y?: number) {} m(k: string, o?: { n: number }): number { return k.length + (o?.n ?? 0); } }
class Q extends P { constructor(...a: ConstructorParameters<typeof P>) { super(...a); } }
const m = (...a: Parameters<P["m"]>): number => new P(1).m(...a);
console.log(new Q(3), new Q(3, 4), m("ab"), m("ab", { n: 5 }));
let n = 0; const made = (): [number, string?] => { n++; return [n]; };
console.log(f(...made()), n, f(2, ...([] as [string?, number?])));
//= 1-5 1z5 1-7 3-5 4q9
//= i, i,1 i,1,x,y
//= Q { x: 3, y: undefined } Q { x: 3, y: 4 } 2 7
//= 1-5 1 2-5

//# level 4 A trailing argument follows the actual length of a spread tuple
function f(a: number, b?: number, c?: number): void { console.log(a, b, c); }
const t: [number, number?] = [1]; f(...t, 5);
//= 1 5 undefined

//# level 3 A generic function kept as a value reads the member that one of some named keys selects
interface V { a: number; b: string; c: { n: number } }
const v: V = { a: 1, b: "x", c: { n: 3 } };
const get = <P extends "a" | "b">(p: P): V[P] => v[p];
const put = <P extends "a" | "b">(p: P, x: V[P]): void => { console.log(p, x); };
const on = <P extends "a" | "b">(p: P, f: (x: V[P]) => void): void => { f(v[p]); };
const later = async <P extends "a" | "c">(p: P): Promise<V[P]> => v[p];
console.log(get("a") + 1, get("b").length, (await later("c")).n, await later("a"));
put("a", 4); put("b", "z"); on("a", x => { console.log(x + 1); }); on("b", x => { console.log(x.length); });
const kept = new Map<string, <P extends "a" | "b">(p: P) => V[P]>([["k", get]]); console.log(kept.get("k")!("a"));
//= 2 1 3 1
//= a 4
//= b z
//= 2
//= 1
//= 1

//# alone a rest tuple of a callback, named keys in a generic class, methods of an empty list and a fold from an absent start
interface V { a: number; b: string }
class S<T extends V> { constructor(readonly v: T) {} readonly get = <P extends "a" | "b">(p: P): V[P] => { const w: V = this.v; return w[p]; }; }
const s = new S({ a: 1, b: "z", c: true });
console.log(s.get("a") + 1, s.get("b").length, [].concat().length);
const max = (m: number | undefined, n: number): number => m === undefined || n > m ? n : m;
const d: Record<string, number> = { x: 2, y: 5 }, e: Record<string, number> = { ...d, z: 1 };
console.log(Object.values(e).reduce<number | undefined>(max, undefined));
type A = [n: number, s: string]; const f = (n: number, s: string, ...more: number[]): string => n + s + more.length;
const wrap = (cb: (...a: A) => string) => (...a: A): string => cb(...a);
const twice = (...a: Parameters<typeof f>): string => f(...a) + f(...a);
console.log(wrap((...r) => r[1] + r.length)(1, "q"), twice(1, "x"), twice(1, "x", 5, 6));
//= 2 1 0
//= 5
//= q2 1x01x0 1x21x2

//# level 4 A generic key selects the corresponding member of each item
interface V { a: number; b: string }
const v: V = { a: 1, b: "x" };
function all<P extends "a" | "b">(p: P): V[P][] { return [v[p]]; }
const xs: number[] = all("a");
console.log(xs.join(), all("b").join());
//= 1 x

//# An array of the member that a key of the whole type selects
interface V { a: number; b: string }
const v: V = { a: 1, b: "x" };
function all<P extends keyof V>(p: P): V[P][] { return [v[p]]; }
const xs: number[] = all("a"); xs.push(2); console.log(xs, all("b"));
//= [1, 2] ["x"]

//# level 3 Layers that add to a context, now or later, are joined and run
type Base = { readonly path: string };
type Middleware<Adds extends object> = (context: Base) => Adds | Promise<Adds>;
type Handler<C extends object> = (context: Base & C) => string | Promise<string>;
const defineMiddleware = <Adds extends object>(mw: Middleware<Adds>) => mw;
const withUser = defineMiddleware(async () => ({ user: "ann" }));
const withDb = defineMiddleware(() => ({ db: "main" }));
const both = <A extends object, B extends object>(a: Middleware<A>, b: Middleware<B>): Middleware<A & B> =>
  async c => ({ ...(await a(c)), ...(await b(c)) });
const run = async <C extends object>(mw: Middleware<C>, handler: Handler<C>, c: Base): Promise<string> => handler({ ...c, ...(await mw(c)) });
console.log(await run(both(withUser, withDb), ({ user, db, path }) => `${user} ${db} ${path}`, { path: "/x" }));
const all = both(both(withUser, withDb), c => ({ size: c.path.length }));
const made = await all({ path: "/xy" }); console.log(made.user, made.db, made.size);
const store = { both, one: withUser }; console.log((await store.both(store.one, withDb)({ path: "" })).db);
for (const f of [withUser, withDb]) { const r = await f({ path: "/" }); console.log("user" in r ? r.user : r.db); }
const count = async (c: Base, ...ms: Middleware<object>[]): Promise<number> => { let n = 0; for (const m of ms) if ("user" in (await m(c))) n++; return n; };
console.log(await count({ path: "/" }, withUser, withDb, async () => ({ user: 1 })));
//= ann main /x
//= ann main 3
//= main
//= ann
//= main
//= 2

//# level 2 Refused for assuming a spread of open types satisfies their intersection — A layer may give a problem instead, and one may need what another adds
type Base = { readonly path: string };
type Problem = { kind: "problem"; status: number };
type Ok<A> = { kind: "ok"; adds: A };
type Layer<A extends object> = (c: Base) => Ok<A> | Problem | Promise<Ok<A> | Problem>;
const both = <A extends object, B extends object>(a: Layer<A>, b: Layer<B>): Layer<A & B> => async c => {
  const x = await a(c); if (x.kind === "problem") return x;
  const y = await b(c); if (y.kind === "problem") return y;
  return { kind: "ok", adds: { ...x.adds, ...y.adds } };
};
const layers = both(async () => ({ kind: "ok", adds: { user: "ann" } }), c => c.path === "/" ? { kind: "ok", adds: { db: 1 } } : { kind: "problem", status: 500 });
for (const path of ["/", "/q"]) { const r = await layers({ path }); console.log(r.kind === "ok" ? r.adds.user + r.adds.db : r.status); }
type Needs<I extends object, A extends object> = (c: Base & I) => A | Promise<A>;
const then = <A extends object, B extends object>(a: Needs<{}, A>, b: Needs<A, B>): Needs<{}, A & B> => async c => { const x = await a(c); const y = await b({ ...c, ...x }); return { ...x, ...y }; };
const r = await then(async () => ({ user: "ann" }), (c: Base & { user: string }) => ({ hi: "hi " + c.user + c.path }))({ path: "/x" });
console.log(r.user, r.hi);
//! Assuming a spread of open types satisfies their intersection is not in Caldril at level 2. Name the combined fields explicitly and resolve overlapping keys.

//# level 4 Spreading an open parameter into a callback argument needs known fields
type Needs<I extends object, A extends object> = (c: { p: string } & I) => A | string;
function f<A extends object, B extends object>(a: A, bs: Needs<A, B>[]): number { for (const b of bs) b({ p: "x", ...a }); return bs.length; }
console.log(f({ user: "ann" }, [c => ({ hi: c.user + c.p })]));
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 3 alone Generic code gives a function on at a type that names its type parameters
type M<A> = (c: string) => A | Promise<A>;
function later<A>(a: (c: string) => Promise<A>): M<A> { return a; }
function now<A>(a: (c: string) => A): M<A> { return a; }
function listed<A>(a: M<A>): M<A[]> { const g = async (c: string) => [await a(c)]; return g; }
const size = async (c: string) => c.length;
const x = later(size), y = later(size);
console.log(x === y, new Set([x, y]).size, await x("ab"), await now(c => c + "!")("k"), (await listed(x)("abc"))[0]);
function orNull<A>(a: (c: A | null) => A): (c: A) => A | null { return a; }
console.log(orNull<number>(c => c ?? 0)(3), orNull<string>(c => c ?? "")("s"));
class Hub<T> { fs: M<T>[] = []; add(f: (c: string) => Promise<T>): this { this.fs.push(f); return this; } has(f: (c: string) => Promise<T>): boolean { return this.fs.includes(f); } }
const hub = new Hub<number>().add(size); console.log(hub.has(size), await hub.fs[0]!("abcd"));
//= true 1 2 k! 3
//= 3 s
//= true 4

//# A function whose object may come later or as a text is given on at a type with fewer members
type User = { name: string; n: number }; type Named = { name: string };
const text = (n: number): User | string => n > 0 ? { name: "a", n } : "s";
const g: (n: number) => Named | string = text; const r = g(1); console.log(typeof r === "string" ? r : r.name, g(0));
const maybe = (n: number): User | Promise<User> => n > 0 ? { name: "b", n } : Promise.resolve({ name: "c", n });
const h: (n: number) => Named | Promise<Named> = maybe; console.log((await h(1)).name, (await h(0)).name);
const o: (n: number) => object | Promise<object> = maybe; console.log("n" in (await o(1)), "x" in (await o(0)));
const w: (n: number) => Named | Promise<Named> = async n => ({ name: "d" + n }); console.log((await w(1)).name);
//= a s
//= b c
//= true false
//= d1

//# level 3 The rest of an assignment pattern is a new array, and its functions are converted
type Once = (x: number) => bigint;
const further = (x: number, y?: string): bigint => BigInt(x + (y === undefined ? 1 : 2));
const all = [further, further]; let some: Once[] = []; [, ...some] = all; console.log(some.length, some[0]!(1));
const holder: { fs: Once[]; gs: (Once | undefined)[] } = { fs: [], gs: [] }; const gaps: (typeof further | undefined)[] = [further, undefined, further];
[...holder.fs] = [further]; [, ...holder.gs] = gaps; console.log(holder.fs[0]!(5), holder.gs.length, holder.gs[0] === undefined, holder.gs[1]!(2));
({ all: [, ...some] } = { all }); console.log(some[0]!(7));
//= 1 2n
//= 6n 2 true 3n
//= 8n

//# A generic function in a member beside another type is called after a test
interface Same { x: (<T>(x: T) => T) | number }
function told(i: Same): string { return typeof i.x === "number" ? "n" + i.x : i.x("s") + i.x(2); }
function same<T extends { readonly length: number }>(x: T): T { return x; } const stored = same;
console.log(told({ x: 3 }), told({ x: y => y }), stored("ab"), stored([1, 2]).length);
//= n3 s2 ab 2

//# level 3 an arrow without a result type gives the object at the result that its place names, async, in a list and with absence
type Result<T> = { readonly ok: true; readonly data: T } | { readonly ok: false; readonly why: string };
const num = (n: number): Result<number> => n > 0 ? { ok: true, data: n } : { ok: false, why: "low" };
const f: (n: number) => Result<number | string> | undefined = n => { if (n === 9) return undefined; if (n === 8) return { ok: true, data: "eight" }; return num(n); };
console.log([1, 0, 8, 9].map(n => { const r = f(n); return r === undefined ? "none" : r.ok ? r.data : r.why; }));
const g: (n: number) => Promise<Result<number | string>> = async n => num(n);
const h: (n: number) => Promise<Result<number | string>> = async n => { if (n > 5) return { ok: true, data: "big" }; const r = await Promise.resolve(num(n)); return r; };
for (const p of [g(1), h(7), h(2), h(0)]) { const r = await p; console.log(r.ok ? r.data : r.why); }
const many: readonly ((n: number) => Result<number | string>)[] = [n => num(n), function (n) { return num(-n); }, n => { throw new Error("x" + n); }];
for (const m of many) try { const r = m(2); console.log(r.ok ? r.data : r.why); } catch (e) { console.log((e as Error).message); }
function pass<T>(run: () => Result<T>): Result<T> { return run(); }
const w = pass<number | string>(() => num(4)); console.log(w.ok ? w.data : w.why); const v = pass(() => num(4)); console.log(v.ok ? v.data + 1 : v.why);
//= [1, "low", "eight", "none"]
//= 1
//= big
//= 2
//= low
//= 2
//= low
//= x2
//= 4
//= 5

//# an arrow in generic code gives a Result<A> as a Result<A | B>, in a list too
type Result<T> = { readonly success: true; readonly data: T } | { readonly success: false; readonly issues: string[] };
const num = (v: unknown): Result<number> => typeof v === "number" ? { success: true, data: v } : { success: false, issues: ["n"] };
const str = (v: unknown): Result<string> => typeof v === "string" ? { success: true, data: v } : { success: false, issues: ["n"] };
function k<A, B>(a: () => Result<A>, b: () => Result<B>): () => Result<A | B> { const f: (() => Result<A | B>)[] = [() => a(), () => b()]; return f[1]!; } console.log(k<number, string>(() => num(1), () => str("s"))().success);
//= true
