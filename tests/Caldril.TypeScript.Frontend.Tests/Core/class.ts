//# member-modifier: A class member with a modifier its kind of member does not support
class A { async constructor() { } }
//! TS1089

//# member-modifier: A class member with a modifier its kind of member does not support
class A { static abstract x: number; }
//! TS1253

//# callback and super form, a callback can take a rest parameter
function g<T>(xs: T[]): void { xs.forEach((...a: unknown[]) => { console.log(a.length); }); xs.forEach((x, ...a: (number | T[])[]) => { console.log(a.length); }); } g(["p"]); g([1]);
//= 3
//= 2
//= 3
//= 2

//# alone callback and super form, a reaction handler can have parameters of its own
await Promise.reject(new Error("e")).catch((e: unknown, y?: number) => { console.log(y === undefined); });
//= true

//# alone callback and super form, a reaction handler can have parameters of its own
await Promise.resolve("s").then((x, y?: number) => x + (y ?? 1)).then((s) => { console.log(s); });
//= s1

//# callback and super form, an optional method of an imported base is called through super
import { A, G } from "lib/index.ts";
function arg(): number { console.log("evaluated"); return 1; }
class B extends A {
  override f(x: number): number { return (super.f?.(arg()) ?? 5) + x; }
  override g(): number { return (super.g?.() ?? 7) + 1; }
  override n(): void { super.n?.(); console.log("n"); }
}
class C extends B { override f(x: number): number { return (super.f?.(x) ?? 0) + 100; } }
class M extends A { }
class D extends M { override f(x: number): number { return super.f?.(arg()) ?? 9; } override g(): number { return super.g?.() ?? 9; } }
class H extends G<number> { override f(): number { return super.f?.() ?? 3; } override g(): number { return super.g?.() ?? 3; } }
const b = new B();
b.n();
console.log(b.f(1), b.g(), new C().f(1), new D().f(1), new D().g(), new H(4).f(), new H(4).g());
//@ lib/index.ts
export class A { f?(x: number): number; g?(): number { return 2; } n?(): void; }
export class G<T> { v: T; constructor(v: T) { this.v = v; } f?(): T; g?(): T { return this.v; } }
//= n
//= 6 3 106 9 2 3 4

//# class sweep, a librarys private member is not overridden
import { A } from "first/a.ts";
class B extends A { get #q(): number { return 2; } s(): number { return this.#q; } }
class C extends B { #q(): number { return 3; } t(): number { return this.#q(); } override r(): number { return super.r(); } }
const b = new B(); const c = new C();
console.log(b.r(), b.s()); console.log(c.r(), c.s(), c.t());
//@ first/a.ts
export class A { get #q(): number { return 1; } r(): number { return this.#q; } }
//= 1 2
//= 1 2 3

//# class sweep, a librarys private member is not overridden
import { A } from "first/a.ts";
class B extends A { #n = 5; get #q(): number { return this.#n; } set #q(v: number) { this.#n = v + 1; } s(): number { this.#q = 1; return this.#q; } }
class C extends B { #q(): number { return 3; } t(): number { return this.#q(); } override r(): number { return super.r(); } }
const b = new B(); const c = new C();
console.log(b.r(), b.s()); console.log(c.r(), c.s(), c.t());
//@ first/a.ts
export class A { #n = 0; get #q(): number { return this.#n; } set #q(v: number) { this.#n = v; } r(): number { this.#q = 1; return this.#q; } }
//= 1 2
//= 1 2 3

//# class sweep, an abstract setter has its implementation
abstract class A { abstract get v(): number; abstract set v(x: number); bump(): number { this.v++; return this.v; } }
class B extends A { #v = 1; get v(): number { return this.#v; } set v(x: number) { this.#v = x * 2; } }
class C extends B { override get v(): number { return super.v; } override set v(x: number) { super.v = x + 1; } }
const b: A = new B(); const c: A = new C(); console.log(b.bump(), c.bump()); c.v = 5; console.log(c.v);
//= 4 6
//= 12

//# class sweep, an abstract setter has its implementation
abstract class A<T> { abstract set v(x: T); abstract get v(): T; put(x: T): T { this.v = x; return this.v; } }
class B extends A<number> { n = 0; get v(): number { return this.n; } set v(x: number) { this.n = x + 1; } }
class C<T> extends A<T[]> { l: T[] = []; get v(): T[] { return this.l; } set v(x: T[]) { this.l = [...x, ...x]; } }
console.log(new B().put(4), new C<string>().put(["a", "b"]).join());
//= 5 a,b,a,b

//# class syntax, auto accessor crosses a library boundary
import { Gauge } from "Gauge/gauge.ts";
const g = new Gauge();
g.level *= 4;
console.log(g.level);
//@ Gauge/gauge.ts
export class Gauge { accessor level: number = 3; }
//= 12

//# level 3 class syntax, auto accessor read early traps
class A { accessor a: string = this.read(); accessor b = "b"; read(): string { return this.b; } }
console.log(new A().a);
//^ trap NullDeref: main.ts/A.Getter.b: FirstValue of b

//# level 2 Refused for exposing a class accessor as a data property — class syntax, auto accessors are accessor pairs
interface HasY { y: number; }
class A implements HasY {
  accessor y = 1;
  accessor label: string;
  constructor() { this.label = "a"; }
  show(): number { return this.y; }
}
class B extends A {
  override get y(): number { return 30; }
  override set y(v: number) { console.log(`set ${v}`); }
}
class C extends A { override accessor y = 2; }
const a = new A();
a.y++;
a.y += 10;
a.label += "b";
const b: A = new B();
b.y = 5;
const v: HasY = new C();
v.y = v.y + 1;
console.log(a.y, a.label, b.show(), new C().show(), v.y);
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'C' and the destination is 'HasY' at 'y'. Declare the accessor in the exposed type.

//# level 3 class syntax, literal named members
class Row {
  "first name": string;
  0 = "zero";
  0x10 = true;
  "m"(): number { return 2; }
  "add one"(n: number): number { return n + 1; }
  get "full label"(): string { return `${this["first name"]}/${this[0]}`; }
  static "max size" = 10;
  static "scaled"(n: number): number { return n * Row["max size"]; }
  constructor(name: string) { this["first name"] = name; }
}
function pick(r: Row, k: "first name" | "full label"): string { return r[k]; }
const r = new Row("Ada");
r[0] += "!";
Row["max size"]++;
console.log(r.m(), r["add one"](4), r["full label"], r[16], pick(r, "first name"), Row["scaled"](2));
//= 2 5 Ada/zero! true Ada 22

//# class syntax, optional method through a view
interface Plugin { start?(): string; }
class Quiet implements Plugin { start?(): string; }
class Loud extends Quiet { override start(): string { return "loud"; } }
function boot(p: Plugin): string { return p.start?.() ?? "skip"; }
console.log(`${boot(new Quiet())} ${boot(new Loud())}`);
//= skip loud

//# class syntax, optional methods test presence
class Handler { m?(n: number): number; }
class Doubler extends Handler { override m(n: number): number { return n * 2; } }
class Plain extends Handler {}
class Own { m?(n: number): number { return n + 1; } }
function run(h: Handler): string { const r = h.m?.(21); return r === undefined ? "none" : `${r}`; }
function guarded(h: Handler): string { if (h.m) { return `${h.m(1)}`; } return "-"; }
const f = new Doubler().m;
const g = new Plain().m;
console.log(`${run(new Handler())} ${run(new Doubler())} ${run(new Plain())} ${guarded(new Handler())} ${guarded(new Doubler())} ` +
  `${f(4)} ${g === undefined ? "u" : g(4)} ${new Own().m?.(1)}`);
//= none 42 none - 2 8 u 2

//# class syntax, private brand check is the class test
class P {
  #v: number;
  constructor(v: number) { this.#v = v; }
  static value(o: P | Q): number { return #v in o ? o.#v : -1; }
}
class Sub extends P {}
class Q { w = 5; }
console.log(P.value(new P(7)), P.value(new Sub(8)), P.value(new Q()));
//= 7 8 -1

//# level 3 class syntax, private field read early traps
class A { #a = this.read(); #b = 2; read(): number { return this.#b; } }
new A();
//^ trap NullDeref: main.ts:1:61: FirstValue of A.#b

//# class syntax, private members are the classes own
class Counter {
  #count = 0;
  #step: number;
  constructor(step: number) { this.#step = step; }
  #bump(): void { this.#count += this.#step; }
  get #doubled(): number { return this.#count * 2; }
  set #doubled(v: number) { this.#count = v / 2; }
  tick(): number { this.#bump(); this.#count++; return this.#count; }
  twice(): number { this.#doubled = this.#doubled + 4; return this.#doubled; }
  static #made = 0;
  static make(step: number): Counter { Counter.#made++; return new Counter(step); }
  static get made(): number { return Counter.#made; }
  same(other: Counter): boolean { return other.#step === this.#step; }
}
const c = Counter.make(3);
console.log(c.tick(), c.tick(), c.twice(), c.same(Counter.make(3)), Counter.made);
//= 4 8 20 true 2

//# class syntax, private names are lexical
class A {
  #x = "a";
  #m(): string { return "A.m"; }
  readA(): string { return `${this.#x} ${this.#m()}`; }
  static peek(o: B): string { return o.#x; }
}
class B extends A {
  #x = "b";
  #m(): string { return "B.m"; }
  readB(): string { return `${this.#x} ${this.#m()}`; }
}
const b = new B();
console.log(`${b.readA()} | ${b.readB()} | ${A.peek(b)}`);
//= a A.m | b B.m | a

//# class syntax, private names cross a library boundary
import { Tally } from "Tally/tally.ts";
class Mine extends Tally { #n = 10; mine(): number { return this.#n + this.bump(); } }
const m = new Mine();
console.log(m.mine(), m.mine());
//@ Tally/tally.ts
export class Tally {
  #n = 0;
  #add(k: number): void { this.#n += k; }
  bump(): number { this.#add(2); return this.#n; }
}
//= 12 14

//# computed member key, constant names share layout and dispatch
const field = "unit-price";
const count = "count";
enum Keys { Method = "total", Label = "label" }
class Base {
    [field] = 4;
    [Keys.Method](): number { return this["unit-price"]; }
    static [count] = 2;
}
class Derived extends Base {
    override ["total"](): number { return super.total() + Base["count"]; }
    get [Keys.Label](): number { return this.total(); }
    set label(v: number) { this["unit-price"] = v; }
}
const d: Base = new Derived();
const changed = new Derived();
changed.label = 9;
console.log(d.total(), changed.label);
//= 6 11

//# computed member key, finite record checks its key before the value
function key(): "x" { console.log("key"); return "x"; }
function value(): number { console.log("value"); return 7; }
const r: Record<"x", number> = { [key()]: value() };
console.log(r.x);
//= key
//= value
//= 7

//# computed member key, library exports the resolved name
import { Row, Numeric } from "Rows/row.ts";
const row = new Row();
const k: keyof Numeric = 16;
console.log(Row.read(row), new Numeric()[k]);
//@ Rows/row.ts
const field = "value";
const method = "read";
export class Row {
    [field] = 7;
    static [method](r: Row): number { return r.value; }
}
export class Numeric { [16] = 3; }
//= 7 3

//# computed member key, object keys select the checked properties
enum NumberKey { Index = 0x10 }
const key = "read-me";
const o = { [NumberKey.Index]: 3, [key](): number { return 5; } };
console.log(o[16], o["read-me"]());
//= 3 5

//# computed member key, spread overrides in source order
const key = "score" as const;
function mark(n: number): number { console.log(n); return n; }
const source = { [key]: mark(1) };
const result = { ...source, [key]: mark(2), next: mark(3) };
console.log(source.score, result.score, result.next);
//= 1
//= 2
//= 3
//= 1 2 3

//# gap sweep classes, a callback of another shape is called through an adapter
const nums = [3, 1, 2];
nums.forEach((x: number | string) => console.log(typeof x));
nums.sort((a: number | string, b: number | string) => (typeof a === "number" && typeof b === "number" ? a - b : 0));
console.log(nums.join(","));
interface Named { name: string }
class Pet implements Named { name: string; constructor(name: string) { this.name = name; } }
const pets = [new Pet("x"), new Pet("y")];
console.log(pets.map((n: Named) => n.name).join(","));
console.log(pets.filter((n: Named) => n.name === "y").length);
const lengths = pets.map((p: Pet): number | string => p.name.length);
console.log(typeof lengths[0]);
class Animal { name(): string { return "animal"; } }
class Dog extends Animal { override name(): string { return "dog"; } }
const dogs: Dog[] = [new Dog(), new Dog()];
console.log(dogs.reduce((total: number, a: Animal) => total + a.name().length, 0));
const m = new Map<string, number>([["a", 1]]);
m.forEach((v: number | string) => console.log(typeof v));
//= number
//= number
//= number
//= 1,2,3
//= x,y
//= 1
//= number
//= 6
//= number

//# gap sweep classes, abstract classes and members are implemented below
abstract class Shape {
  abstract readonly kind: string;
  abstract area(): number;
  abstract get sides(): number;
  describe(): string { return this.kind + " " + this.area() + " " + this.sides; }
}
class Square extends Shape {
  readonly kind = "square";
  side: number;
  constructor(side: number) { super(); this.side = side; }
  area(): number { return this.side * this.side; }
  get sides(): number { return 4; }
}
class Triangle extends Shape {
  readonly kind: string = "triangle";
  override area(): number { return 0.5; }
  override get sides(): number { return 3; }
}
abstract class Source<T> { abstract get current(): T; abstract next(): T; peek(): T { return this.current; } }
class Counter extends Source<number> {
  private n = 0;
  get current(): number { return this.n; }
  next(): number { this.n = this.n + 1; return this.n; }
}
const shapes: Shape[] = [new Square(3), new Triangle()];
for (const s of shapes) console.log(s.describe());
const c: Source<number> = new Counter();
c.next();
console.log(c.next());
console.log(c.peek());
//= square 9 4
//= triangle 0.5 3
//= 2
//= 2

//# gap sweep classes, accessors of a generic class are templates
class Cell<T> {
  private v: T;
  constructor(v: T) { this.v = v; }
  get value(): T { return this.v; }
  set value(x: T) { this.v = x; }
  get described(): string { return "cell"; }
}
const c = new Cell<number>(1);
c.value = c.value + 41;
console.log(c.value);
c.value += 1;
console.log(c.value);
const s = new Cell<string>("a");
s.value = s.value + "b";
console.log(s.value);
console.log(s.described);
class Named<T> extends Cell<T> { override get described(): string { return "named"; } }
const n: Cell<number> = new Named<number>(5);
console.log(n.described);
class Numbers extends Cell<number> { get doubled(): number { return this.value * 2; } }
const k = new Numbers(4);
console.log(k.doubled);
console.log(k.value);
function read<T>(cell: Cell<T>): T { return cell.value; }
console.log(read(new Cell<boolean>(true)));
//= 42
//= 43
//= ab
//= cell
//= named
//= 8
//= 4
//= true

//# gap sweep classes, an override field initializes the base field again
class A { kind: string = "a"; n = 1; show(): string { return this.kind + this.n; } }
class B extends A { extra = 10; override kind = "b" + this.extra; }
class C extends B { override n = 5; }
console.log(new A().show());
console.log(new B().show());
console.log(new C().show());
//= a1
//= b101
//= b105

//# gap sweep classes, an override with other slot types is called through a bridge
class Animal { name(): string { return "animal"; } }
class Dog extends Animal { override name(): string { return "dog"; } bark(): string { return "woof"; } }
class Puppy extends Dog { override name(): string { return "puppy"; } }
class Maker { make(): Animal { return new Animal(); } }
class DogMaker extends Maker { override make(): Dog { return new Dog(); } }
class PuppyMaker extends DogMaker { override make(): Puppy { return new Puppy(); } }
const makers: Maker[] = [new Maker(), new DogMaker(), new PuppyMaker()];
for (const m of makers) console.log(m.make().name());
const d: DogMaker = new PuppyMaker();
console.log(d.make().bark());
class Keeper { feed(d: Dog): string { return "keeper " + d.name(); } }
class AnyKeeper extends Keeper { override feed(a: Animal): string { return "any " + a.name(); } }
const k: Keeper = new AnyKeeper();
console.log(k.feed(new Puppy()));
class A {
  describe(): string { return "a"; }
  count(x: number): number { return x; }
  note(x: number, y: number): string { return "" + (x + y); }
  scale(x: number): number { return x; }
}
class B extends A {
  override describe(prefix?: string): string { return (prefix ?? "") + "b"; }
  override count(x: number | string): number { return typeof x === "number" ? x * 2 : -1; }
  override note(x: number): string { return "only " + x; }
  override scale(x: number = 1): number { return x * 3; }
}
class C extends B { override describe(prefix?: string): string { return "c" + (prefix ?? "!"); } }
const a: A = new B();
console.log(a.describe());
console.log(new B().describe("> "));
console.log(a.count(4));
console.log(new B().count("s"));
console.log(a.note(1, 2));
console.log(a.scale(2));
console.log(new B().scale());
const c: A = new C();
console.log(c.describe());
interface Named { name: string }
class Pet implements Named { name = "rex"; }
class Shelter { adopt(): Named { return { name: "anon" }; } }
class PetShelter extends Shelter { override adopt(): Pet { return new Pet(); } }
const s: Shelter = new PetShelter();
console.log(s.adopt().name);
class Base { get v(): Animal { return new Animal(); } }
class Derived extends Base { override get v(): Dog { return new Dog(); } }
const b: Base = new Derived();
console.log(b.v.name());
//= animal
//= dog
//= puppy
//= woof
//= any puppy
//= b
//= > b
//= 8
//= -1
//= only 1
//= 6
//= 3
//= c!
//= rex
//= dog

//# alone gap sweep classes, async generic functions and methods run as templates
class Box<T> { value: T; constructor(value: T) { this.value = value; } }
async function first<T>(x: T, y: T): Promise<T> { return x; }
async function wrap<T>(x: T): Promise<Box<T>> { return new Box<T>(x); }
async function later<T>(x: T): Promise<T> { const b = await wrap(x); return b.value; }
async function noop<T>(x: T): Promise<void> { console.log("noop"); }
async function fails<T>(x: T): Promise<T> { throw new Error("boom"); }
class Store<T> {
  private item: T;
  constructor(item: T) { this.item = item; }
  async load(): Promise<T> { return this.item; }
  async swap(next: T): Promise<T> { const old = this.item; this.item = next; return old; }
}
class Tagged<T> extends Store<T> { override async load(): Promise<T> { console.log("tagged"); return super.load(); } }
async function run(): Promise<void> {
  console.log(await first<number>(7, 8));
  console.log(await first("a", "b"));
  console.log(await first(true, false));
  console.log((await wrap<number>(3)).value);
  const p = later<number>(-0.5);
  console.log("started");
  console.log(await p);
  await noop(1);
  try { await fails(1); } catch (e) { if (e instanceof Error) console.log("caught " + e.message); }
  const s = new Store<number>(1);
  console.log(await s.swap(2));
  console.log(await s.load());
  const t: Store<string> = new Tagged<string>("x");
  console.log(await t.load());
}
await run();
//= 7
//= a
//= true
//= 3
//= started
//= -0.5
//= noop
//= caught boom
//= 1
//= 2
//= tagged
//= x

//# level 2 Refused for treating a readonly member as writable — gap sweep classes, declared error cause checks the inherited value
class E extends Error { declare readonly cause: number; }
const e = new E("wrapped", { cause: 4 });
console.log(e.cause);
const base: Error = e;
base.cause = "changed";
console.log(e.cause);
//! Treating a readonly member as writable is not in Caldril at level 2. The source type is 'E' and the destination is 'Error' at 'cause'. Make a writable copy first.

//# gap sweep classes, parameter properties overloads and private constructors
class P {
  total: number;
  doubled = 2 * 2;
  constructor(private x: number, public readonly y: number, z: number) { this.total = x + y + z; }
  sum(): number { return this.x + this.y; }
}
class Q extends P { constructor(public label: string) { super(4, 5, 6); } }
const p = new P(1, 2, 3);
console.log(p.sum());
console.log(p.y);
console.log(p.total);
console.log(p.doubled);
const q = new Q("q");
console.log(q.label);
console.log(q.sum());
class Single { private constructor(readonly id: number) {} static make(): Single { return new Single(7); } }
console.log(Single.make().id);
class Fmt {
  constructor();
  constructor(prefix: string);
  constructor(prefix?: string) { this.prefix = prefix ?? "v"; }
  prefix: string;
  show(x: number): string;
  show(x: string): string;
  show(x: number | string): string { return this.prefix + x; }
}
console.log(new Fmt().show(1));
console.log(new Fmt("s=").show("t"));
//= 3
//= 2
//= 6
//= 4
//= q
//= 9
//= 7
//= v1
//= s=t

//# signature object, signature only values keep identity
class Holder { f: { (): number; (i: number): number } = () => 4; }
const h = new Holder();
const f = h.f;
console.log(f(), f(2), f === h.f);
//= 4 4 true

//# signature object, signature only values keep identity
interface Gen<T> { (): T }
class Holder { constructor(public gen: Gen<number>) {} }
function call<T>(gen: Gen<T>): T { return gen(); }
const f = () => 42;
const h = new Holder(f);
console.log(call(h.gen), h.gen === f);
//= 42 true

//# an override takes over its base's accessor
class B { get v(): string { return "B"; } set v(s: string) { console.log(`B set ${s}`); } }
class D extends B { override get v(): string { return "D"; } override set v(s: string) { console.log(`D set ${s}`); } }
const b: B = new D();
console.log(b.v); b.v = "x";
//= D
//= D set x

//# level 2 Refused for exposing a class accessor as a data property — a view of the class (an interface or type literal) reaches them
class C { private n = 1; get v(): number { return this.n; } set v(x: number) { this.n = x; } }
interface I { v: number }
const i: I = new C();
console.log(i.v); i.v = 2; console.log(i.v);
const t: { v: number } = new C();
t.v = 3; console.log(t.v);
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'C' and the destination is 'I' at 'v'. Declare the accessor in the exposed type.
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'C' and the destination is '{ v: number; }' at 'v'. Declare the accessor in the exposed type.

//# a setter without a getter receives the assigned value
class C { set v(x: number) { console.log(x); } }
new C().v = 1;
//= 1

//# a getter and a setter of different types
class Gear { #n = 1; get size(): number { return this.#n; } set size(x: number | string) { this.#n = Number(x); } }
const g = new Gear();
g.size = "5";
console.log(g.size);
//= 5

//# level 2 Refused for exposing a class accessor as a data property — a setter that takes more than its getter gives: compound writes, patterns, views, overrides, statics, generics
class Temp {
  private v = 0; static #s = 1; log: string[] = [];
  get x(): number { return this.v; }
  set x(n: number | string) { this.log.push(typeof n); this.v = Number(n); }
  static get s(): number { return Temp.#s; }
  static set s(n: number | string | undefined) { Temp.#s = n === undefined ? -1 : Number(n); }
  bump(): void { this.x = "10"; }
}
const a = new Temp(); a.x = "5"; console.log(a.x + 1);
function more(t: Temp): void { t.x += 2; t.x++; ++t.x; t["x"] = "20"; t["x"] += 1; } more(a);
console.log(a.x, a.log.join()); a.bump(); console.log(a.x);
Temp.s = "7"; console.log(Temp.s); function st(): void { Temp.s++; Temp.s *= 2; } st(); console.log(Temp.s); Temp.s = undefined; console.log(Temp.s);
[a.x] = ["31"]; console.log(a.x); ({ p: a.x } = { p: "32" }); console.log(a.x); for (a.x of ["1", 2]) console.log(a.x);
const y = (a.x = "44"); console.log(y + 1, a.x); const { x } = a; console.log(x);
interface V { x: number } const v: V = a; v.x = 9; v.x += 1; console.log(v.x, a.x, a.log.at(-1)); const r: { readonly x: number | string } = a; console.log(r.x);
class Sub extends Temp { override get x(): number { return super.x + 100; } override set x(n: number | string | boolean) { super.x = typeof n === "boolean" ? 1 : n; } inc(): void { super.x++; } }
const s = new Sub(); s.x = true; console.log(s.x); const t: Temp = s; t.x = "3"; console.log(t.x, s.x); s.inc(); console.log(s.x);
class Items { private list: string[] = []; get tags(): readonly string[] { return this.list; } set tags(v: readonly string[] | string) { this.list = typeof v === "string" ? v.split(" ") : [...v]; } }
const i = new Items(); i.tags = "a b"; console.log(i.tags.length); i.tags = ["q"]; console.log(i.tags.join());
class Gen<T> { constructor(private held: T) {} get v(): T { return this.held; } set v(n: T | undefined) { if (n !== undefined) this.held = n; } }
const g = new Gen(3); g.v = undefined; console.log(g.v + 1); g.v = 8; console.log(g.v); const gv: { v: number } = g; gv.v = 12; console.log(g.v);
class D2 { #d = new Date(0); get at(): Date { return this.#d; } set at(v: Date | number) { this.#d = typeof v === "number" ? new Date(v) : v; } } const d = new D2(); d.at = 5; console.log(d.at.getTime()); d.at = new Date(6); console.log(d.at.getTime());
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'Temp' and the destination is 'V' at 'x'. Declare the accessor in the exposed type.
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'Temp' and the destination is '{ readonly x: string | number; }' at 'x'. Declare the accessor in the exposed type.
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'Gen<number>' and the destination is '{ v: number; }' at 'v'. Declare the accessor in the exposed type.

//# a setter that takes more than its getter gives: a type parameter, ??=, a local class, an abstract accessor
class P { #n: number | undefined; get x(): number | undefined { return this.#n; } set x(v: number | string | undefined) { this.#n = v === undefined ? undefined : Number(v); } }
class Q { #n = 0; get x(): number { return this.#n; } set x(v: number | string) { this.#n = Number(v) * 2; } }
function put<T extends Q>(t: T): number { t.x = "4"; return t.x; }
console.log(put(new Q()));
function later(p: P): void { p.x ??= "8"; } const p = new P(); later(p); later(p); console.log(p.x); p.x = undefined; console.log(p.x);
class L { #i: number[] = []; get items(): number[] { return this.#i; } set items(v: Iterable<number>) { this.#i = [...v]; } }
const l = new L(); l.items = new Set([1, 2]); l.items.push(3); console.log(l.items.join());
let n = 0;
  class I { #a = 1; get v(): number { return this.#a; } set v(n: string | number) { this.#a = Number(n); } static get w(): number { return n; } static set w(v: string | number) { n = Number(v); } }
function local(): void {
  function up(): void { I.w++; } const i = new I(); i.v = "3"; I.w = "4"; up(); console.log(i.v, I.w);
}
local();
abstract class Ab { abstract get z(): number; abstract set z(v: number | string); twice(): void { this.z = "2"; } more(): void { this.z *= 2; } }
class Im extends Ab { #z = 0; override get z(): number { return this.#z; } override set z(v: number | string) { this.#z = Number(v); } }
const im = new Im(); im.twice(); im.more(); console.log(im.z);
//= 8
//= 8
//= undefined
//= 1,2,3
//= 3 5
//= 4

//# level 4 a getter and setter cannot be exposed as a data property
class A { get x(): number | string { return 1; } set x(v: number) {} }
const v: { x: number | string } = new A();
class B { get x(): number { return 1; } set x(v: number | string) {} }
class C extends B { override get x(): number { return 1; } override set x(v: number) {} }
class G<T> { get x(): number { return 1; } set x(v: number | string) {} }
class H<T> extends G<T> { override get x(): number { return 1; } override set x(v: number) {} }
interface Two { get x(): number; set x(v: number | string) }
//! Exposing a class accessor as a data property is not in Caldril at level 4. The source type is 'A' and the destination is '{ x: string | number; }' at 'x'. Declare the accessor in the exposed type.

//# level 2 Refused for defining a class inside a function — the getter and the setter have the same type
class C { n = 1; private p = 1; }
function f(): void {
    type Outer = typeof c;
    class C { n = 2; private q = 2; }
    class A { get x(): Outer { return c; } set x(v: C) {} }
    new A().x = new C();
    console.log(new A().x.n);
}
const c = new C();
f();
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# Two type literals of the same structure are the same type
class C { private p: { x: number } = { x: 1 }; get v(): { x: number } { return this.p; } set v(q: { x: number }) { this.p = q; } }
const c = new C(); c.v = { x: 2 }; console.log(c.v.x);
//= 2

//# level 4 overriding a getter hides the inherited setter
class A { private v = 0; get x(): number { return this.v; } set x(v: number) { this.v = v; } }
class B extends A { override get x(): number { return 1; } }
const b = new B(); const a: A = b; a.x = 2;
//! Treating a readonly member as writable is not in Caldril at level 4. The source type is 'B' and the destination is 'A' at 'x'. Make a writable copy first.

//# a getter can shadow a getter and setter in a base class
class B { get v(): number { return 1; } set v(x: number) {} }
class D extends B { override get v(): number { return 2; } }
console.log(new D().v);
//= 2

//# a getter can supply a read of an abstract data member
abstract class B { abstract v: number; }
class D extends B { get v(): number { return 2; } }
console.log(new D().v);
//= 2

//# level 2 Refused for exposing a class accessor as a data property — an accessor implements an abstract field, beside classes that implement it with a field
abstract class A {
  abstract v: number; abstract readonly name: string; abstract opt?: string;
  show(): string { return `${this.name}=${this.v} ${this.opt}`; }
  add(): void { this.v += 1; this.v++; }
}
class Field extends A { v = 3; readonly name = "field"; opt: string | undefined = "o"; }
class Ctor extends A { v: number; readonly name: string; opt?: string; constructor(n: string) { super(); this.name = n; this.v = 1; } }
class Param extends A { constructor(public v: number, readonly name: string) { super(); } opt: string | undefined = undefined; }
class Acc extends A { #n = 10; get v(): number { return this.#n * 2; } set v(x: number) { this.#n = x; } get name(): string { return "acc"; } get opt(): string { return "?"; } set opt(_: string | undefined) {} }
class Auto extends A { accessor v = 7; accessor name = "auto"; accessor opt: string | undefined; }
class Below extends Acc { override get v(): number { return super.v + 1000; } override set v(x: number) { super.v = x; } }
class Again extends Field { override v = 30; }
for (const a of [new Field(), new Ctor("c"), new Param(5, "p"), new Acc(), new Auto(), new Below(), new Again()]) { a.add(); console.log(a.show(), a.v, "v" in a); a.v = 1; console.log(a.v); const { v, name } = a; console.log(v, name); }
interface HasV { v: number; readonly name: string }
function put(h: HasV): void { h.v = 50; h.v += 1; console.log(h.v, h.name); }
put(new Field()); put(new Acc()); put(new Auto()); put(new Ctor("z"));
abstract class S0 { abstract v: number; } class S1 extends S0 { v = 1; w = 2; } class S2 extends S0 { get v(): number { return 5; } set v(n: number) {} w = 3; } const { ...rest } = new S1(); console.log(rest.v, { ...new S1() }.v, { ...new S1(), v: 9 }.v, { ...new S2() }.w, "v" in new S2());
abstract class G<T> { abstract item: T; abstract readonly size: number; get(): T { return this.item; } set(t: T): void { this.item = t; } }
class GF<T> extends G<T> { constructor(public item: T) { super(); } readonly size = 1; }
class GA<T> extends G<T[]> { private all: T[] = []; get item(): T[] { return this.all; } set item(t: T[]) { this.all = [...this.all, ...t]; } get size(): number { return this.all.length; } }
class GN extends G<number> { #x = 1; get item(): number { return this.#x; } set item(n: number) { this.#x = n * 10; } get size(): number { return 2; } }
const gf = new GF("s"); gf.set("t"); console.log(gf.get(), gf.item, gf.size);
const ga = new GA<number>(); ga.set([1]); ga.item = [2, 3]; console.log(ga.get().join(), ga.size);
const gn: G<number> = new GN(); gn.set(4); console.log(gn.get(), gn.item + 1); gn.item += 1; console.log(gn.item);
class Box<T> { accessor v: T; constructor(t: T) { this.v = t; } twice(): T[] { return [this.v, this.v]; } }
class SBox extends Box<string> { override get v(): string { return super.v + "!"; } override set v(s: string) { super.v = s.trim(); } }
const b = new Box(3); b.v += 2; b.v++; console.log(b.v, b.twice().join()); const sb: Box<string> = new SBox("q"); sb.v = " w "; console.log(sb.v, sb.twice().join());
abstract class AA { abstract accessor q: number; more(): number { return ++this.q; } }
class AB extends AA { accessor q = 4; } class AC extends AA { get q(): number { return 1; } set q(n: number) { console.log("set", n); } }
console.log(new AB().more(), new AC().more());
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'Acc' and the destination is 'HasV' at 'v'. Declare the accessor in the exposed type.
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'Auto' and the destination is 'HasV' at 'v'. Declare the accessor in the exposed type.
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'GN' and the destination is 'G<number>' at 'item'. Declare the accessor in the exposed type.

//# level 2 Refused for exposing a class accessor as a data property — an accessor implements an abstract field: functions, unions, keys, readonly, local classes, class expressions
abstract class A { abstract f: (n: number) => number; abstract s: string | undefined; go(): number { return this.f(1); } len(): number { return this.s?.length ?? -1; } }
class B extends A { k = 5; f = (n: number) => n + this.k; s: string | undefined; }
class C extends A { get f(): (n: number) => number { return n => n * 100; } set f(_: (n: number) => number) {} get s(): string { return "abc"; } set s(_: string | undefined) {} }
for (const a of [new B(), new C()] as A[]) { console.log(a.go(), a.f(2), a.len(), a.s?.toUpperCase(), a.s === undefined); if (a.s !== undefined) console.log(a.s.length); a.s ??= "x"; console.log(a.s); }
abstract class E { abstract readonly k: number | string; constructor() { this.init(); } init(): void {} }
class E1 extends E { get k(): number { return 3; } override init(): void { console.log("i", this.k); } }
class E2 extends E { readonly k: number | string = "e2"; }
class E3 extends E { readonly k: string | number; constructor() { super(); this.k = 8; } }
for (const e of [new E1(), new E2(), new E3()]) console.log(e.k); console.log(new E1().k + 1);
type U = { t: 1; v: number } | A0; abstract class A0 { abstract v: number; t = 2 as const; } class A1 extends A0 { v = 1; } class A2 extends A0 { #v = 1; get v(): number { return this.#v; } set v(n: number) { this.#v = -n; } }
function u(x: U): number { x.v = 6; return x.v; } console.log(u({ t: 1, v: 2 }), u(new A1()), u(new A2()));
function key(a: A0, k: "v" | "t"): number { return a[k]; } console.log(key(new A2(), "v"), key(new A1(), "v")); 
function loc(): A0 { const base = 3; class L extends A0 { get v(): number { return base; } set v(n: number) {} } return new L(); } console.log(loc().v);
function gen<T extends A0>(a: T): number { a.v = 2; return a.v; } console.log(gen(new A1()), gen(new A2()));
const X = class extends A0 { accessor v = 12; }; console.log(new X().v); const { v, ...others } = new A1() as A0; console.log(v, others.t);
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'C' and the destination is 'A' at 'f'. Declare the accessor in the exposed type.
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'A2' and the destination is 'U' at 'v'. Declare the accessor in the exposed type.
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'A2' and the destination is 'A0' at 'v'. Declare the accessor in the exposed type.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'L' and the destination is 'A0' at 'v'. Declare the accessor in the exposed type.

//# level 4 a narrowed accessor cannot replace an abstract data field in a writable view
// spec: CMP-HIL-007(2)
abstract class F { abstract v: number | string; } class F1 extends F { get v(): number { return 1; } set v(n: number) {} }
class F2 extends F { accessor v = 1; }
abstract class G<T> { abstract v: T | string; } class G1<T> extends G<T> { get v(): string { return "1"; } set v(n: string) {} }
abstract class H { abstract v: number[]; } class H1 extends H { get v(): never[] { return []; } set v(n: number[]) {} }
const c:F = new F2(); c.v='x'; console.log(c.v);
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is 'F2' and the destination is 'F' at 'v'. Write through the original type or make a separate copy.

//# level 2 Refused for declaring getters or setters in object literals — an accessor in an object literal runs when the property is read or written
let log = "";
const o = { held: 1, get size(): number { log += "r"; return this.held; }, set size(v) { log += "w"; this.held = v; } };
o.size = 4; o.size += 2; o.size++;
console.log(o.size, o.held, log);
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# level 4 object literals cannot declare setters
const o = { set x(v: number) { console.log(v); } };
//! Declaring getters or setters in object literals is not in Caldril at level 4. Use a class getter or an explicit method.

//# level 4 object literals cannot declare accessor pairs
const o = { get x(): number { return 1; }, set x(v: number | string) { console.log(v); } };
//! Declaring getters or setters in object literals is not in Caldril at level 4. Use a class getter or an explicit method.

//# level 3 Spreading an instance copies its fields, not its accessors
class C { n = 1; get v(): number { return 2; } }
const o = { ...new C() };
console.log(o.n);
//= 1

//# `abstract` classes, methods, accessors and fields are in.
abstract class Shape {
    abstract name: string;
    abstract area(): number;
    abstract get size(): number;
    abstract set size(value: number);
    describe(): string { return this.name + " " + this.area(); }
}
class Circle extends Shape {
    name = "circle";
    private held = 5;
    area(): number { return 12; }
    get size(): number { return this.held; }
    set size(value: number) { this.held = value; }
}
const shape: Shape = new Circle();
console.log(shape.describe());
console.log(shape.size);
shape.size = 7;
console.log(shape.size);
//= circle 12
//= 5
//= 7

//# An abstract field is laid out in its class, and the class that implements it initializes it.
abstract class Base {
    abstract size: number;
    grow(): void { this.size += 1; }
}
class Box extends Base { size = 3; }
const box: Base = new Box();
console.log("size" in box);
box.grow();
console.log(box.size);
//= true
//= 4

//# level 4 subclassing Map with an override requires a library base
class B extends Map<string, number> { override get(k: string): number | undefined { return (super.get(k) ?? 0) + 1; } } const b = new B(); b.set("a", 1); console.log(b.get("a"));
//! = Caldril cannot yet compile a class that extends the library's Map. Hold an instance of Map in a field instead.

//# `class C extends null`.
class C extends null {}
console.log(1);
//! Choosing a base class at run time is not in Caldril at level 4. Extend a named class or a const alias of it.

//# level 4 subclassing Map to store entries requires a library base
class B extends Map<string, number> { } const b = new B(); b.set("a", 1); console.log(b.get("a"));
//! = Caldril cannot yet compile a class that extends the library's Map. Hold an instance of Map in a field instead.

//# an overload whose implementation cannot run it as a template of its own, or that needs carriers the selected overload does not provide
class A { x = 1 } class D extends A { y = 2 } class C { static update(xs: D[]): void; static update(xs: A[]): void { xs.push(new A()); } } const ds: D[] = [new D()]; C.update(ds);
//! overload-implementation

//# constructor implementation is missing
class A { constructor(); }
//! TS2390

//# a declared optional field in a derived class emits no initializer
class A { x?: number; } class B extends A { declare x: number | undefined; }
console.log(new B().x);
//= undefined

//# level 4 an erased declaration cannot initialize a field to a narrower literal
class A { x: number = 2; } class B extends A { declare x: 1; }
const c = new B(); const v:1=c.x; console.log(v);
//! Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read.

//# A class can extend the library's error classes.
class A extends Error {}
class B extends RangeError {}
class C extends TypeError {}
class D extends SyntaxError {}
class E extends AggregateError {}
class F extends SuppressedError {}
console.log(new A("a").message, new A() instanceof Error);
console.log(new B("b").message, new B() instanceof RangeError);
console.log(new C("c").message, new C() instanceof TypeError);
console.log(new D("d").message, new D() instanceof SyntaxError);
const e = new E([1], "e");
console.log(e.message, e.errors.length, e instanceof AggregateError);
const f = new F(1, 2, "f");
console.log(f.message, f instanceof SuppressedError);
//= a true
//= b true
//= c true
//= d true
//= e 1 true
//= f true

//# level 4 subclassing Map to observe size requires a library base
class Names extends Map<string, number> {}
console.log(new Names().size);
//! = Caldril cannot yet compile a class that extends the library's Map. Hold an instance of Map in a field instead.

//# alone An alias cannot introduce a typed array base
const View = Uint8Array;
class Bytes extends View {}
//! = Caldril cannot yet compile a class that extends the library's Uint8Array. Hold an instance of Uint8Array in a field instead.

//# alone An imported user class can share the name of a typed array
import { Uint8Array } from "Lib/a.ts";
class Bytes extends Uint8Array {}
console.log(new Bytes().n);
//@ Lib/a.ts
export class Uint8Array { n = 3; }
//= 3

//# hold one in a field of the class
class Names {
    private readonly held = new Map<string, number>();
    add(name: string): void { this.held.set(name, name.length); }
    get(name: string): number | undefined { return this.held.get(name); }
}
const names = new Names();
names.add("ab");
console.log(names.get("ab"));
//= 2

//# class sweep, a librarys override field is its bases field
import { B, C, Q } from "second/b.ts";
class D extends C { override f = 8; }
const c = new C(); const q = new Q();
console.log(new B().f, c.f, new D().f, new D().g());
c.f = 3; c.f++;
const { f } = c;
console.log(c.f, c.g(), f, q.name, q.text());
//@ first/a.ts
export class A { f = 1; g(): number { return this.f; } }
export abstract class P { abstract name: string; text(): string { return this.name; } }
//@ second/b.ts
import { A, P } from "first/a.ts";
export class B extends A { override f = 6; }
export class C extends B { override f = 7; }
export class Q extends P { name = "q"; }
//= 6 7 8 8
//= 4 4 4 q q

//# a derived parameter property can initialize the public base property
class Animal { constructor(public name: string) {} }
class Dog extends Animal { constructor(public name: string) { super(name); } }
console.log(new Dog("rex").name);
//= rex

//# an abstract class can repeat an abstract method declaration
abstract class Animal { abstract speak(): string; }
abstract class Pet extends Animal { abstract speak(): string; }
class Dog extends Pet { speak(): string { return "woof"; } }
console.log(new Dog().speak());
//= woof

//# level 3 except for a type-only `declare` field
class Animal { constructor(public name: string) {} }
class Dog extends Animal { declare name: string; }
console.log(new Dog("rex").name);
//= rex

//# refused elsewhere (noImplicitOverride, TS4112 to TS4117)
class Animal { speak(): string { return "?"; } }
class Dog extends Animal { override speek(): string { return "woof"; } }
console.log(new Dog().speak());
//! TS4117

//# Implementing an abstract member needs no `override`, as in TypeScript
abstract class Animal { abstract speak(): string; }
class Dog extends Animal { speak(): string { return "woof"; } }
class Cat extends Animal { override speak(): string { return "meow"; } }
const animals: Animal[] = [new Dog(), new Cat()];
for (const animal of animals) console.log(animal.speak());
//= woof
//= meow

//# level 3 a method takes and gives other types than the interface asks for
interface I { a(x: number): number | string; b(x: string | undefined): void; c(): number | undefined; d(x: number, y: string): string | null; e(cb: (n: number) => void): number | string }
class C implements I { a(x: number | string | undefined): number { return typeof x === "number" ? x + 1 : 0; } b(x: string | number | undefined): void { console.log(x ?? "none"); } c(): number { return 3; } d(x: number | boolean): string { return `${x}`; } e(cb: (n: number) => void): number { cb(4); return 5; } }
const i: I = new C(); console.log(i.a(1), i.c(), i.d(2, "z"), i.e((n) => console.log(n))); i.b(undefined); i.b("s"); const f = i.a; console.log(f(8)); const [j] = [new C()] as I[]; console.log(j!.a(9)); const v: number | string = i.a(2); console.log(typeof v === "number" ? v * 2 : "no"); const u = i.c(); console.log(u === undefined, (u ?? 0) + 1);
//= 4
//= 2 3 2 5
//= none
//= s
//= 9
//= 10
//= 6
//= false 4

//# such a method in generic classes and code, an object literal, and an optional method
interface Src<T> { get(k: string | number): T | undefined; put(k: string, v: T): number | T } class Mem<T> implements Src<T> { v?: T; get(k: string | number | boolean): T | undefined { return this.v; } put(k: string | number, v: T): T { this.v = v; return v; } } class NM implements Src<number> { get(k: string | number): number { return 7; } put(k: string | number, v: number): number { return v * 2; } }
const xs: Src<number>[] = [new Mem<number>(), new NM()]; for (const x of xs) console.log(x.put("a", 5), x.get("a")); function g<T>(s: Src<T>, v: T): T | undefined { s.put("k", v); return s.get(1); } console.log(g(new Mem<string>(), "q"), g(new NM(), 3));
const lit: { m(x: number): number | string } = { m(x: number | string): number { return typeof x === "number" ? x : 0; } }; console.log(lit.m(6));
class Shape0 { n = 1; } class Sq extends Shape0 { s = 2; } interface Mk { make(x: Sq): Shape0 | undefined; opt?(x: number): number | string } class MkC implements Mk { make(x: Shape0): Sq { return new Sq(); } opt(x: number | string): string { return "o" + x; } } const mk: Mk = new MkC(); console.log(mk.make(new Sq())?.n, mk.opt?.(3));
//= 5 5
//= 10 7
//= q 7
//= 6
//= 1 o3

//# level 3 a method gives an object where the interface gives it, text or nothing
interface Item { readonly id: number; name(): string | undefined }
interface Store { find(id: number): Item | undefined; any(k: string): Item | string; first(): Item | null; each(f: (i: Item) => void): number | undefined }
class Real implements Item { constructor(readonly id: number, private n: string) {} name(): string { return this.n; } }
class Better extends Real { override name(): string { return "better " + super.name(); } }
class Mem implements Store {
  all: Real[] = [new Real(1, "a"), new Better(2, "b")];
  find(id: number): Real | undefined { return this.all.find((r) => r.id === id); }
  any(k: string | number): Real { return this.all[0]!; }
  first(): Real { return this.all[1]!; }
  each(f: (i: Item) => void): number { this.all.forEach((r) => f(r)); return this.all.length; }
}
class Text implements Store { find(id: number): undefined { return undefined; } any(k: string): string { return k + "!"; } first(): null { return null; } each(f: (i: Item) => void): undefined { return undefined; } }
const stores: Store[] = [new Mem(), new Text()];
for (const s of stores) {
  console.log(s.find(2)?.name(), s.find(9) === undefined);
  const a = s.any("k"); console.log(typeof a === "string" ? a : `${a.name()}${a.id}`);
  console.log(s.first()?.name() ?? "null"); s.each((i) => console.log(i.id, i.name()));
}
//= better b true
//= a1
//= better b
//= 1 a
//= 2 better b
//= undefined true
//= k!
//= null

//# level 3 such a method with classes in its unions
class An { constructor(readonly n: string) {} } class Do extends An { bark(): string { return this.n; } } class Ca extends An { mew(): string { return "m"; } }
interface K { pick(d: boolean): Do | Ca; one(a: Do): An | string; two(a: Do | Ca): string | undefined }
class KK implements K { pick(d: boolean): Do { return new Do("d"); } one(a: An | string): Do { return new Do(typeof a === "string" ? a : a.n + "1"); } two(a: An): string { return a.n; } }
const k: K = new KK(); const p = k.pick(true); console.log(p instanceof Do ? p.bark() : p.mew()); const o = k.one(new Do("z")); console.log(o instanceof An ? o.n : o, k.two(new Ca("c")));
function each<T extends K>(x: T): string | undefined { return x.two(new Do("e")); } console.log(each(new KK()), each(k));
const held: unknown = k; console.log(held instanceof KK && held.one("s").bark());
const m = new Map<string, K>([["a", new KK()]]); console.log(m.get("a")!.two(new Ca("mm")));
type S = { f(x: "a"): string | null }; const arr: S[] = [{ f(x: string): string { return x + x; } }]; console.log(arr[0]!.f("a"));
interface Opt { f?(x: number): number | undefined } class O1 implements Opt { f(x: number | null): number { return x ?? 0; } } class O2 implements Opt { f?: (x: number) => number; } for (const z of [new O1(), new O2()] as Opt[]) console.log(z.f?.(4));
//= d
//= z1 c
//= e e
//= s
//= mm
//= aa
//= 4
//= undefined

//# level 3 such a method after a second view, and with functions and promises
interface A { p(): Promise<number | undefined>; q(x: (n: number) => number): (() => number) | undefined; z(x?: number): number | undefined; d(x: Date | string): string | undefined }
class B implements A { async p(): Promise<number | undefined> { return 3; } q(x: ((n: number) => number) | undefined): () => number { return () => x!(2); } z(x?: number | string): number { return typeof x === "number" ? x : 7; } d(x: Date | string | number): string { return typeof x === "string" ? x : "d"; } }
const a: A = new B(); console.log(a.q((n) => n * 3)?.(), a.z(), a.z(2), a.d("s"));
console.log(await a.p());
interface M1 { f(x: number): string | number } interface M2 { f(x: number): string | number | undefined }
class X { f(x: number | string): number { return 1; } } const m1: M1 = new X(); const m2: M2 = m1; console.log(m2.f(1));
const lit = { f(x: number): string { return "l" + x; } }; const m3: M1 = lit; const m4: M2 = m3; console.log(m4.f(2)); const list: M2[] = [new X(), lit, m1]; console.log(list.map((m) => m.f(3)).join());
//= 6 7 2 s
//= 3
//= 1
//= l2
//= 1,l3,1

//# alone a class may provide narrower promise and readonly list results
interface A { p(): Promise<number | undefined>; } class B implements A { async p(): Promise<number> { return 3; } }
interface L { list(): readonly (number | string)[] } class M implements L { list(): number[] { return [1]; } }
const a: A = new B(); const l: L = new M();
console.log(await a.p(), l.list().length);
//= 3 1

//# a class result can be read through an optional readonly interface result
class D { readonly id = 5; } interface Item { readonly id: number } interface Q { get(): Item | undefined }
class U { get(): D { return new D(); } }
const q: Q = new U();
console.log(q.get()?.id);
//= 5

//# A view of an object as an object type whose method has other parameter or result types than the object's own method
interface V { readonly length: number }
type F = (n: number) => number | undefined;
const xs: number[] = [1], one = (n: number): number => n;
class C { m(): number { return 1; } } const c = new C(); const i: Iterable<{ m(): number | undefined }> = [c]; for (const v of i) console.log(v.m());
//= 1

//# level 4 calling a method through a detached generic reference loses its receiver
interface Rows<A, B> { read(): readonly [A, B]; }
function first<A, B, C extends Rows<A, B>>(v: C): unknown {
  const get = v.read;
  return get()[0];
}
class Items { read(): [number, number] { return [1, 2]; } }
console.log(first<unknown, unknown, Items>(new Items()) === undefined);
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.

//# level 4 a detached generic method and an unchecked indexed read each need a guard
interface Rows<T> { read(): readonly T[]; }
function first<T, C extends Rows<T>>(v: C): T { const get = v.read; return get()[0]; }
function wider<T>(v: Rows<T>): unknown { return first<unknown, Rows<T>>(v); }
const numbers: Rows<number> = { read() { return [1]; } };
console.log(wider(numbers) === 1);
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.

//# The method can ignore trailing arguments.
interface Listener { on(topic: string, payload: number): string; }
class First implements Listener { on(topic: string): string { return topic; } }
const listener: Listener = new First();
console.log(listener.on("a", 1));
//= a

//# This includes a derived instance returned as its base
class Animal { speak(): string { return "?"; } }
class Dog extends Animal { override speak(): string { return "woof"; } }
interface Kennel { take(): Animal; }
class Dogs implements Kennel { take(): Dog { return new Dog(); } }
const kennel: Kennel = new Dogs();
console.log(kennel.take().speak());
//= woof

//# a constructor default can call a method on its initialized receiver
class C{v:4=4;m():4{return this.v;}constructor(x:4=this.m()){console.log(x);}}new C();new C(4);
//= 4
//= 4

//# a method with type parameters of its own overrides one without them, and the other way round
class A { m(x: number): number { return 1; } go(x: number): number { return this.m(x); } }
class B extends A { override m<T>(x: T): number { return typeof x === "number" ? 2 : 3; } }
class C extends B { override m<U>(x: U, more?: string): number { return more === undefined ? 4 : 5; } }
const as: A[] = [new A(), new B(), new C()]; console.log(as.map((a) => a.go(1)).join(), new B().m("s"), new C().m(true, "z"), (new C() as B).m("q"));
class I0 { id(x: number): number { return x; } } class I1 extends I0 { override id<T>(x: T): T { return x; } }
const i: I0 = new I1(); console.log(i.id(5) + 1, new I1().id("s"));
//= 1,2,4 3 5 4
//= 6 s

//# overrides with and without type parameters of their own, one over the other
class A { m(x: number): number { return 1; } } class B extends A { override m<T>(x: T): number { return 2; } }
class C extends B { override m(x: unknown): number { return 3; } }
class D extends C { override m<Z>(x: Z): number { return super.m(x) + 10; } }
const xs: A[] = [new A(), new B(), new C(), new D()]; console.log(xs.map((x) => x.m(1)).join());
const ys: B[] = [new B(), new C(), new D()]; console.log(ys.map((x) => x.m("a")).join());
const zs: C[] = [new C(), new D()]; console.log(zs.map((x) => x.m("a")).join());
class P<T> { f<U extends string>(t: T, u: U): string { return u; } } class Q<T> extends P<T> { override f(t: T, u: string): string { return "Q" + u; } } class R<T> extends Q<T> { override f<K>(t: T, u: K): string { return "R" + typeof u; } }
const ps: P<number>[] = [new P<number>(), new Q<number>(), new R<number>()]; console.log(ps.map((p) => p.f(1, "u")).join());
class S { rest<T>(...xs: T[]): number { return xs.length; } } class S1 extends S { override rest<T>(...xs: T[]): number { return -xs.length; } } console.log((new S1() as S).rest(1, 2));
interface R0 { a: number; b: string }
class H0 { pick<K extends keyof R0>(r: R0, k: K): R0[K] { return r[k]; } } class H1 extends H0 { override pick<K extends keyof R0>(r: R0, k: K): R0[K] { console.log(k); return r[k]; } } console.log((new H1() as H0).pick({ a: 1, b: "x" }, "b"));
class Growing<T> { g<U>(x: U): number { return 1; } } class Growing1<T> extends Growing<T> { override g<U>(x: U | T): number { return 2; } } console.log((new Growing1<string>() as Growing<string>).g(1));
//= 1,2,3,13
//= 2,3,13
//= 3,13
//= u,Qu,Rstring
//= -2
//= b
//= x
//= 2

//# An override that takes a function giving more is passed one adapted to it
class Gear { f(x: () => number): void {} }
class Small extends Gear { override f(x: () => number | string): void { console.log(x()); } }
new Small().f(() => 1);
const base: Gear = new Small();
base.f(() => 2);
//= 1
//= 2

//# accepted forms, a closed class overrides a generic base at other types
class Base<T> { m(x: T): T { return x; } v(x: T): void { console.log("Base"); } }
class Zero extends Base<number | undefined> {
  override m(x: number | undefined): number { return x ?? 7; }
  override v(x: number | undefined): number { return 1; }
}
const b: Base<number | undefined> = new Zero();
console.log(b.m(undefined), new Zero().m(3) + 1);
class Finder<T> { find(x: T, n?: number): T | undefined { return x; } }
class Text extends Finder<string> { override find(x: string, n?: number): string | undefined { return `${x}x${n}`; } }
class Deep extends Text { override find(x: string): string { return "D" + super.find(x, 3); } }
const finders: Finder<string>[] = [new Finder<string>(), new Text(), new Deep()];
console.log(finders.map(f => f.find("a", 2)).join(" "));
b.v(1);
console.log("D", new Zero().v(1));
//= 7 4
//= a ax2 Dax3
//= D 1

//# release safety, early field read
class C{v:4=4;m():4{return this.v;}constructor(){console.log((() => this.m())());}}new C();
//= 4

//# An override may take wider parameters
class Base { m(x: number): string { return "base " + x; } }
class Wide extends Base { override m(x: number | string): string { return "wide " + x; } }
const wide = new Wide();
const base: Base = wide;
console.log(base.m(1));
console.log(wide.m("a"));
//= wide 1
//= wide a

//# fewer parameters
class Base { m(x: number, y: number): number { return x + y; } }
class Fewer extends Base { override m(x: number): number { return x * 2; } }
const fewer = new Fewer();
const base: Base = fewer;
console.log(base.m(1, 9));
console.log(fewer.m(1));
//= 2
//= 2

//# level 3 a readonly field overrides one with a wider type, and the object has one field
class Event { readonly source: string | number = "unknown"; text(): string { return `from ${this.source}`; } }
class PortEvent extends Event { override readonly source: number = 80; next(): number { return this.source + 1; } }
const event = new PortEvent(); console.log(event.text(), event.next());
class Wide extends PortEvent { constructor() { super(); } twice() { return this.source * 2; } } class Own extends PortEvent { override readonly source = 90 as number; } console.log(new Wide().twice(), new Own().next(), new Own().text());
const list: Event[] = [new Event(), event, new Own()]; for (const e of list) { console.log(e.source, typeof e.source); if (e instanceof PortEvent) console.log(e.source - 1); }
const v: { readonly source: number } = event; const w: { readonly source: number | string } = event; console.log(v.source + 1, w.source); const { source } = event; console.log(source / 2); const k = "source"; console.log(event[k] + 1);
class D0 { readonly s: string | number = "d"; readonly z: number = 1; } class D1 extends D0 { override readonly s: number = 5; readonly y: number = 2; }
const d = new D1(); console.log(Object.keys(d).join(), Object.values(d).join()); const c = { ...d }; console.log(c.s + 3); const { y, ...rest } = d; console.log(rest.s * 2, y); for (const k of Object.keys(d)) console.log(k);
const u: D0 | { readonly s: number } = d as D0 | { readonly s: number }; console.log(u.s); const e1: D1 | PortEvent = [d, event][0]!; console.log("s" in e1 ? e1.s + 1 : e1.source);
//= from 80 81
//= 160 91 from 90
//= unknown string
//= 80 number
//= 79
//= 90 number
//= 89
//= 81 80
//= 40
//= 81
//= s,z,y 5,1,2
//= 8
//= 10 2
//= s
//= z
//= y
//= 5
//= 6

//# such a field for an abstract one, one of a class or an interface, one that may be absent, and a parameter property
class P { p = 1; } class Q extends P { q = 2; } interface I { readonly a: number } interface J extends I { readonly b: string }
abstract class A { abstract readonly n: number | undefined; readonly o: P = new P(); readonly i: I = { a: 1 }; readonly u: unknown = null; readonly m: P | string | undefined = undefined; readonly x?: number; sum(): string { return `${this.n} ${this.o.p} ${this.i.a} ${this.u} ${this.m instanceof P ? this.m.p : this.m} ${this.x}`; } }
class B extends A { readonly n: number = 5; override readonly o: Q = new Q(); override readonly i: J = { a: 7, b: "bb" }; override readonly u: string = "uu"; override readonly m: Q = new Q(); override readonly x: number = 8; own(): string { return `${this.n * 2} ${this.o.q} ${this.i.b} ${this.u.length} ${this.m.q} ${this.x + 1}`; } }
const b = new B(); console.log(b.sum()); console.log(b.own()); const a: A = b; console.log(a.sum());
class C extends A { constructor(readonly n: number, override readonly i: J, override readonly x: number = 4) { super(); } } const c = new C(1, { a: 2, b: "x" }); console.log(c.sum(), c.n + 1, c.i.b, c.x + 1);
//= 5 1 7 uu 1 8
//= 10 2 bb 2 2 9
//= 5 1 7 uu 1 8
//= 1 1 2 null undefined 4 2 x 5

//# such a field over and in a generic class, and one that holds a function
class Box<T extends string | number> { readonly v: T | string; constructor(v: T | string) { this.v = v; } } class N extends Box<number> { override readonly v: number = 3; plus(): number { return this.v + 1; } }
class G<T> { readonly k: string | number = "k"; readonly t: T | undefined = undefined; } class H<T> extends G<T> { override readonly k: number = 4; add(): number { return this.k + 1; } } class HH extends H<string> { more(): number { return this.k + 2; } }
const n = new N("q"); console.log(n.plus()); const h = new H<string>(); console.log(h.add(), h.k + 5, new HH().more(), new HH().k * 2); const g: G<string> = h; console.log(g.k);
function f<T extends H<number>>(x: T): number { return x.k + 1; } console.log(f(new H<number>())); const vv: { readonly k: number } = h; console.log(vv.k + 1);
class L { readonly cb: (() => number) | undefined = undefined; run(): number { return this.cb?.() ?? 0; } } class L2 extends L { override readonly cb: () => number = () => 6; } console.log(new L2().run(), new L2().cb()); const lv: { cb(): number } = new L2(); console.log(lv.cb());
class Lits { readonly kind: string | null = null; readonly xs: readonly number[] | undefined; } class Lits2 extends Lits { override readonly kind: "a" | "b" = "a"; override readonly xs: readonly number[] = [1, 2]; len(): number { return this.xs.length + this.kind.length; } } console.log(new Lits2().len());
//= 4
//= 5 9 6 8
//= 4
//= 5
//= 5
//= 6 6
//= 6
//= 3

//# level 3 such a field is written by its constructor, and read in every kind of member
class S { readonly r: string | number = "s"; } class Q extends S { override readonly r: number = 1; set2(): void {} constructor(n: number) { super(); this.r = n; this.r += 1; } } console.log(new Q(4).r + 1);
class Z extends S { readonly #r = 1; override readonly r: number = this.#r + 1; f = () => this.r + 1; static of(z: Z): number { return z.r * 3; } get half(): number { return this.r / 2; } } console.log(new Z().f(), Z.of(new Z()), new Z().half);
class O1 { readonly o?: { a: number } | string; } class O2 extends O1 { override readonly o: { a: number } = { a: 3 }; } const o2 = new O2(); o2.o.a++; console.log(o2.o.a, (o2 as O1).o === o2.o);
class Lt extends S { override readonly r: number = 1; } const a1: S[] = [new Lt()]; const f1 = a1.filter((x): x is Lt => x instanceof Lt).map((x) => x.r + 1); console.log(f1[0]);
class In extends S { override readonly r: number = 12; dbl() { return this.r * 2; } } function mk() { return new In().dbl(); } console.log(mk());
//= 6
//= 3 6 1
//= 4 true
//= 2
//= 24

//# level 3 a method that the base's constructor calls finds the base's value, which does not fit
class Early { constructor() { this.init(); } readonly v: string | number = "base"; init(): void {} }
class Later extends Early { override readonly v: number = 1; override init(): void { console.log(this.v + 1); } }
new Later();
//^ TypeMismatch

//# such a field across projects
import { Base, Narrow, Q } from "Lib/lib";
class Mine extends Base { override readonly v: number = 5; plus(): number { return this.v + 1; } }
class Deeper extends Narrow { minus(): number { return this.v - 1; } }
const m = new Mine(), n = new Narrow(), d = new Deeper(); const all: Base[] = [m, n, d];
console.log(m.plus(), m.v + 2, n.v + 2, d.minus(), d.v * 2, all.map((b) => b.text()).join());
class R extends Q { r = 3; } class Third extends Base { override readonly w: R = new R(); sum(): number { return this.w.r + this.w.q + this.w.p; } }
const { v } = n; const key = "v"; const either: Narrow | { readonly v: string } = [n][0]!;
console.log(new Third().sum(), v + 1, n[key] + 1, d[key] + 1, either.v, n.w.q + d.w.q, n.w === (n as Base).w, m.w.p);
//@ Lib/lib.ts
export class P { p = 1; } export class Q extends P { q = 2; }
export class Base { readonly v: string | number = "b"; readonly w: P = new P(); text(): string { return `t${this.v}`; } }
export class Narrow extends Base { override readonly v: number = 9; override readonly w: Q = new Q(); }
//= 6 7 11 8 18 t5,t9,t9
//= 6 10 10 10 9 4 true 1

//# level 4 a mutable base field cannot expose a readonly derived field for writing
class M { readonly v: readonly (string | number)[] = []; w: string | number = 1; }
class M2 extends M { override readonly v: readonly number[] = [1]; override readonly w: number = 1; }
const c:M=new M2();c.w='x'; console.log(c.w);
//! Treating a readonly member as writable is not in Caldril at level 4. The source type is 'M2' and the destination is 'M' at 'w'. Make a writable copy first.

//# A field, a parameter property included, does not override a method or an accessor of the base class
class A { get m(): number { return 1; } } class B extends A { override m: number = 2; }
//! TS2610

//# level 4 a base reference cannot write undefined to a required override
class A { f: number | undefined = 1; } class B extends A { override f = 2; } console.log(new B().f);
const c:A=new B();c.f=undefined;console.log(c.f);
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is 'B' and the destination is 'A' at 'f'. Write through the original type or make a separate copy.

//# `override x = …` … is the base's field, initialized again by the class.
class Base {
    x = this.first("base");
    first(who: string): number { console.log(who, 1); return 1; }
    read(): number { return this.x; }
}
class Derived extends Base { override x = this.first("derived") + 1; }
const derived = new Derived();
console.log(derived.x, derived.read());
//= base 1
//= derived 1
//= 2 2

//# a derived function field supplies calls through the base method
class Base { m(): number { return 1; } }
class Derived extends Base { override m = (): number => 2; }
const base: Base = new Derived();
console.log(base.m());
//= 2

//# override it with a method, or declare it in the base as a field of a function type
class Base { m(): number { return 1; } f: () => number = () => 1; }
class Derived extends Base { override m(): number { return 2; } override f = () => 3; }
const base: Base = new Derived();
console.log(base.m());
console.log(base.f());
//= 2
//= 3

//# level 3 alone A read checks the declared type, including absence when permitted.
class Disk extends Error { declare readonly cause: string; }
const disk = new Disk("x", { cause: 5 });
console.log("stored");
console.log(disk.cause.length);
//^ trap TypeMismatch: main.ts:4:13: expected String

//# a declared error cause preserves the built-in message
interface Code { n: number; }
class Coded extends Error { declare readonly cause: Code; }
console.log(new Coded("x").message);
//= x

//# a class can initialize its own writable error cause
class Coded extends Error { override cause: string = "a"; }
console.log(new Coded("x").cause);
//= a

//# TypeScript checks whether a declaration without an initializer would overwrite the base property (TS2612)
class Base { x?: number; }
class Derived extends Base { override x: number | undefined; }
console.log(new Derived().x);
//! TS2612

//# level 3 It reuses a concrete inherited field … It emits no storage or initializer. Reads and writes use the inherited field and its initialization checks.
class Base { x = 5; read(): number { return this.x; } }
class Derived extends Base { declare x: number; }
const derived = new Derived();
console.log(derived.x);
derived.x = 6;
console.log(derived.read());
//= 5
//= 6

//# level 3 alone Reads and writes use the inherited field and its initialization checks.
class Base { constructor() { this.start(); } start(): void {} x = 5; }
class Middle extends Base { y = 1; override start(): void { console.log(this.y); } }
class Derived extends Middle { declare y: number; override start(): void { console.log(this.y); } }
new Derived();
//^ trap NullDeref: main.ts:3:88: FirstValue of y

//# level 3 A readonly declaration of `Error.cause` may narrow the inherited unknown cell under the checked-read rule in “Override fields”.
class Coded extends Error { declare readonly cause: number; }
console.log(new Coded("x", { cause: 3 }).cause);
//= 3

//# an erased field declaration leaves the base initializer intact
class Base { x = 5; }
class Derived extends Base { declare y: number; }
console.log(new Derived().x);
//= 5

//# cannot … run an initializer
class Base { x = 1; }
class Derived extends Base { declare x: number = 5; }
console.log(new Derived().x);
//! TS1039

//# a constructor checks and prepares before super(...)
function say(s: string): string { console.log(s); return s; }
class Shape { constructor(readonly area: number) { console.log("base", area); } }
class Area extends Shape {
  unit = say("field");
  constructor(w: number, private h: number) {
    if (w < 0) throw new RangeError("width");
    const size = w * h;
    h = h + 1;
    note(size);
    super(size);
    console.log("body", this.unit, this.h, this.area, size);
    function note(n: number) { console.log("note", n); }
  }
}
new Area(2, 3);
try { new Area(-1, 1); } catch (e) { if (e instanceof RangeError) console.log(e.message); }
//= note 6
//= base 6
//= field
//= body field 4 6 6
//= width

//# alone statements before super(...) with a generic base, an error class and a resource
class Box<T> { constructor(readonly v: T) { } }
class Twice<T> extends Box<T[]> { constructor(x: T) { const all = [x, x]; super(all); } }
class Coded extends Error { constructor(readonly code: number) { const text = `code ${code}`; super(text); } }
class Handle { constructor(readonly n: string) { } [Symbol.dispose]() { console.log("close", this.n); } }
class Held extends Box<string> { constructor() { using h = new Handle("h"); super(h.n); console.log("made", this.v); } }
console.log(new Twice("a").v.length, new Coded(4).message, new Held().v);
//= made h
//= close h
//= 2 code 4 h

//# statements before super(...) with a library's class as the base
import { A } from "lib/lib.ts";
class B extends A { z = 3; constructor() { const n = 5; super(n); console.log(this.x, this.z); } }
new B();
//@ lib/lib.ts
export class A { constructor(readonly x: number) { console.log("lib", x); } }
//= lib 5
//= 5 3

//# a derived constructor may call super in either branch
class A { x = 1; }
class B extends A { constructor(b: boolean) { if (b) { super(); } else { super(); } } }
console.log(new B(true).x, new B(false).x);
//= 1 1

//# a derived constructor may call super inside try
class A { x = 1; }
class B extends A { constructor() { try { super(); } finally { } } }
console.log(new B().x);
//= 1

//# level 4 a second super call cannot initialize the same derived constructor
class A { x = 1; }
class B extends A { constructor() { super(); super(); } }
try { new B(); } catch (error) { console.log(error instanceof ReferenceError); }
//! = Caldril cannot yet compile this base constructor call. Call super(...) once directly in the constructor body.

//# level 4 returning before super leaves a derived instance uninitialized
class A { x = 1; }
class B extends A { constructor(b: boolean) { if (b) return; super(); } }
try { new B(true); } catch (error) { console.log(error instanceof ReferenceError); }
//! = Caldril cannot yet compile this base constructor call. Call super(...) once directly in the constructor body.

//# a statement before super(...) uses no this
class A { x = 1; }
class B extends A { constructor() { this.x = 3; super(); } }
//! TS17009

//# an arrow capturing this before super may run after construction starts
class A { x = 1; }
class B extends A { constructor() { const f = () => this.x; super(); console.log(f()); } }
new B();
//= 1

//# an arrow capturing super before construction may run afterward
class A { m() { return 1; } }
class B extends A { constructor() { const f = () => super.m(); super(); console.log(f()); } }
new B();
//= 1

//# a callback passed to super may read this after the constructor returns
class A { constructor(readonly f: () => number) {} }
class B extends A { size = 1; constructor() { super(() => this.size); } }
console.log(new B().f());
//= 1

//# class sweep, fields come before the defaults of a class with no base
let line = ""; function t(n: number): number { line += `${n} `; return n; }
class A { f = t(1); constructor({ p }: { p: number } = { p: t(2) }) { t(p + 1); } } new A();
console.log(line);
//= 1 2 3 

//# class sweep, fields come before the defaults of a class with no base
let line = ""; function t(n: number): number { line += `${n} `; return n; }
class A<T> { f = t(1); constructor(readonly v: T, p = t(2)) { } } new A<string>("a");
console.log(line);
//= 1 2 

//# A constructor runs the base constructor, then the class's field initializers in declaration order, then its body, whose first statements store the …
function say(text: string): string { console.log(text); return text; }
class Base { constructor() { say("base"); } }
class Derived extends Base {
    a = say("a");
    b = say("b");
    constructor(private x: number) { super(); say("body " + this.x); }
}
new Derived(7);
//= base
//= a
//= b
//= body 7

//# level 3 then its body, whose first statements store the parameter properties (`constructor(private x: number)`), as TypeScript orders class fields
class Late {
    early = this.read();
    constructor(private x: number) {}
    read(): number { return this.x; }
}
new Late(7);
//^ trap NullDeref: main.ts:4:29: FirstValue of x

//# In a class with no base, the fields come before the constructor's parameter defaults and patterns are evaluated.
function say(text: string): string { console.log(text); return text; }
class Plain {
    a = say("field");
    constructor(x: string = say("default"), { y = say("pattern") }: { y?: string } = {}) { say("body"); }
}
new Plain();
//= field
//= default
//= pattern
//= body

//# an arrow used as a parameter default retains its receiver
class Plain { m = 1; constructor(readonly f: () => number = () => this.m) {} }
console.log(new Plain().f());
//= 1

//# return with a value other than this in a constructor, which replaces the object new created
class A { x = 1; constructor(o: A) { try { return (o); } finally { this.x = 2; } } }
//! constructor-result

//# return with a value other than this in a constructor, which replaces the object new created
class A { x = 1; constructor(o?: A) { if (o !== undefined) return o; } } console.log(new A().x);
//! constructor-result

//# `return` with a value other than `this` is refused: `new` gives the object it created.
class Item { constructor(other: Item | undefined) { if (other !== undefined) return other; } }
new Item(undefined);
//! constructor-result

//# `return` with a value other than `this` is refused
class Item { n = 1; constructor(early: boolean) { if (early) return; return this; } }
console.log(new Item(true).n, new Item(false).n);
//= 1 1

//# Write a static method or a function that returns the object.
class Item {
    private static readonly only = new Item();
    static get(): Item { return Item.only; }
}
console.log(Item.get() === Item.get());
//= true

//# 'super' must be called before accessing a property of 'super' in the constructor of a derived class
import { A } from "Base/base.ts";
class B extends A { constructor(){super(super.m());} }
new B();
//@ Base/base.ts
export class A{x:number=4;constructor(v:number){}m():number{return this.x;}}
//! TS17011

//# release safety, early field read across projects
import { A } from "Base/base.ts";
class B extends A { constructor(){super(4);console.log(super.m());} }
new B();
//@ Base/base.ts
export class A{x:number=4;constructor(v:number){}m():number{return this.x;}}
//= 4

//# level 3 release safety, early initializer read
class C{first=this.m();v:4=4;m():4{return this.v;}}console.log(new C().first);
//^ trap NullDeref: main.ts:1:43: FirstValue of v

//# level 3 "'C.x' is read before its initializer has run (a.ts:3:5)"
class C {
    y = this.read();
    x = 5;
    read(): number { return this.x; }
}
new C();
//^ trap NullDeref: main.ts:4:29: FirstValue of x

//# A field is initialized once anything has stored it: … or any other assignment, a method's included.
class C {
    y = this.fill();
    x = 5;
    fill(): number { this.x = 9; return this.x; }
}
const c = new C();
console.log(c.y);
console.log(c.x);
//= 9
//= 5

//# A field declared without an initializer whose type holds the absent value (`note?: string`) holds it until assigned, and an early read reads …
class C {
    early = this.read();
    note?: string;
    other: string | undefined;
    constructor() { this.note = "a"; this.other = "b"; }
    read(): string { return this.note + " " + this.other; }
}
const c = new C();
console.log(c.early);
console.log(c.read());
//= undefined undefined
//= a b

//# level 3 alone `this` is let out by any use but a direct read or write of one of its fields … `super.m()`
class Base { m(): number { return this.n(); } n(): number { return 0; } }
class Derived extends Base {
    y = super.m();
    x = 5;
    override n(): number { return this.x; }
}
new Derived();
//^ trap NullDeref: main.ts:5:35: FirstValue of x

//# An arrow function stored whole into a field (`onClick = () => this.label`, or a top-level `this.f = () => …` in the constructor) lets nothing out …
class Button {
    onClick = () => this.label;
    f: () => number;
    label = "ok";
    n = 5;
    constructor() { this.f = () => this.n; }
}
const button = new Button();
console.log(button.onClick(), button.f());
//= ok 5

//# level 3 `x!: T` declares a field that may be assigned after construction.
class C { x!: number; open(): void { this.x = 5; } }
const c = new C();
c.open();
console.log(c.x);
//= 5

//# level 3 A read before the field's first write traps `NullDeref`, naming the field and its declaration: "'C.x' is read before it is assigned (a.ts:3:5)".
class C {
    y = 1;
    x!: number;
}
console.log(new C().x);
//^ trap NullDeref: main.ts:5:13: FirstValue of x

//# level 3 The field is present from the start, so `"x" in o` is true and does not trap.
class C { x!: number; }
console.log("x" in new C());
//= true

//# a class index signature has no runtime fields
class Names { [key: string]: number; }
console.log(new Names() instanceof Names);
//= true

//# Keep the entries in a `Map` field
class Names { readonly entries = new Map<string, number>(); }
const names = new Names();
names.entries.set("a", 1);
console.log(names.entries.get("a"));
//= 1

//# A class instance can be indexed by a closed set of its accessible property names.
class Point { x = 1; y = 2; }
const point = new Point();
const keys: ("x" | "y")[] = ["x", "y"];
for (const key of keys) console.log(point[key]);
function set(p: Point, key: keyof Point, value: number): void { p[key] = value; }
set(point, "x", 5);
console.log(point.x);
//= 1
//= 2
//= 5

//# 'super' must be called before accessing a property of 'super' in the constructor of a derived class
class A{get x():4{return 4;}constructor(v:4){}m():4{return this.x;}}class B extends A{constructor(){super(super.x);}}new B();
//! TS17011

//# A method of `super` read as a value (`super.m`)
class Gear { m(): number { return 1; } }
class Small extends Gear { f(): number { const g = super.m; return g(); } }
console.log(new Small().f());
//= 1

//# level 3 Reading super.m selects the base implementation without binding this
// spec: CMP-HIL-014(1)
class Gear { k = 10; m(): number { return this.k; } add(a: number, b = 2, ...r: number[]): number { return this.k + a + b + r.length; } o(x: number): number; o(x: string): string; o(x: number | string): number | string { return x; } id<T>(x: T): T { return x; } self(): this { return this; } }
class Small extends Gear { override k = 20; override m(): number { return -1; } override add(a: number): number { return -a; }
  f(): number { const g = super.m; try { g(); } catch (e) { console.log(e instanceof TypeError); } return super.m(); } g() { return (a: number, b?: number, ...rest: number[]) => super.add(a, b, ...rest); } h(): () => number { return () => { return super.m() + this.m(); }; } j(xs: number[]): number[] { return xs.map(super.id); }
  oo(): string { const f: (x: string) => string = super.o; const i: (x: number) => number = super.id; return f("a") + i(4); } same(): boolean { const s = super.self; return s() === this; } }
const s = new Small(); console.log(s.f(), s.g()(1), s.g()(1, 5, 6, 7), s.h()(), s.j([1, 2]).join(), s.oo(), s.same());
class Held<T> { constructor(protected v: T) {} get(d: T): T { return this.v ?? d; } all(): T[] { return [this.v]; } }
class N extends Held<number> { override get(): number { return 0; } r(): (d: number) => number { return d => super.get(d); } }
class G<T> extends Held<T> { override get(d: T): T { return d; } r(): (d: T) => T { return d => super.get(d); } q(): () => T[] { return () => super.all(); } }
console.log(new N(5).r()(1), new G("x").r()("y"), new G("z").q()().join(), new G(3).r()(9) + 1);
class A { constructor(readonly n: number) {} m(): number { return this.n; } } class B extends A { override m(): number { return 0; } t(): number { return super.m(); } } function local(n: number): number { return new B(n).t(); } console.log(local(8));
class V extends Gear { log: string[] = []; w(): void { this.log.push("w"); } } class W extends V { override w(): void { super.w(); super.w(); console.log(this.log.length); } } new W().w();
//= true
//= 20 23 28 19 1,2 a4 false
//= 5 x z 4
//= 8
//= 2

//# level 4 taking a base method as a value can detach it from its receiver
class A { m?(): number; }
class B extends A { f(): void { const m = super.m; } }
class E extends Error { f(): () => string { return super.toString; } }
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.

//# accepted forms, a generic class is constructed without arguments and its accessors are reached through super
class List<T> { items: T[] = []; }
const empty: List<number> = new List;
console.log(empty.items.length);
class Held<T> { constructor(private held: T) {} get v(): T { return this.held; } set v(x: T) { this.held = x; } }
class Counted extends Held<number> {
  override get v(): number { return super.v + 1; }
  override set v(x: number) { super.v = x * 2; super.v += 1; }
}
class Same<T> extends Held<T> { override get v(): T { return super.v; } override set v(x: T) { super.v = x; } }
const c = new Counted(1); c.v = 4;
const s = new Same<string>("a"); s.v = "q";
console.log(c.v);
console.log(s.v);
//= 0
//= 10
//= q

//# level 3 gap sweep classes, declare fields preserve inherited values and accept later stores
class Base { value = 17; extra: number = 1; note?: string; }
class Derived extends Base {
  declare value: number;
  first = this.readValue();
  readValue(): number { return this.value; }
  declare extra: number;
  declare note?: string;
}
const d = new Derived();
const b: Base = d;
b.value = 23;
d.extra = 8;
console.log(d.first, d.value, d.extra, d.note ?? "absent");
d.value = 31;
console.log(b.value);
//= 17 23 8 absent
//= 31

//# release safety, early super argument
class A{get x():4{return 4;}constructor(v:4){}m():4{return this.x;}}class B extends A{constructor(){super(4);console.log((() => super.m())());}}new B();
//= 4

//# `super` reaches the base class's methods and accessors by name (`super.m()`, `super.value`)
class Base {
    private held = 1;
    m(): string { return "base"; }
    get value(): number { return this.held; }
    set value(v: number) { this.held = v; }
}
class Derived extends Base {
    override m(): string { return super.m() + " derived"; }
    override get value(): number { return super.value + 10; }
    override set value(v: number) { super.value = v; }
    plain(): number { return super.value; }
}
const derived = new Derived();
console.log(derived.m());
console.log(derived.value);
derived.value = 7;
console.log(derived.plain());
//= base derived
//= 11
//= 7

//# a call through it needs a base implementation
abstract class Base { abstract m(): number; }
class Derived extends Base { m(): number { return super.m(); } }
console.log(new Derived().m());
//! TS2513

//# a literal indexed super call uses the base method
class Base { m(): number { return 1; } }
class Derived extends Base { n(): number { return super["m"](); } }
console.log(new Derived().n());
//= 1

//# Refused: merging an interface into a class would declare fields or methods that no instance stores or implements.
class Item { a = 1; }
interface Item { b: number; }
console.log(new Item().a);
//! interface-class-merge

//# Give the interface its own name and implement it on the class.
interface HasB { b: number; }
class Item implements HasB { a = 1; b = 2; }
const item = new Item();
console.log(item.a, item.b);
//= 1 2

//# Interfaces still merge with one another.
interface Item { a: number; }
interface Item { b: number; }
const item: Item = { a: 1, b: 2 };
console.log(item.a, item.b);
//= 1 2

//# level 3 a static method of a linked class is read as a value
import { Plain } from "Lib/lib.ts"; const p = new Plain(3); const f = Plain.make; console.log(f().n, p.n);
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
//= 1 3

//# Every read of the same static method yields one ordinary function per isolate.
class Maths { static double(x: number): number { return x * 2; } }
const f = Maths.double;
const g = Maths.double;
console.log(f === g, f(3));
//= true 6

//# A receiver-independent method can also be read by its inherited name.
class Maths { static double(x: number): number { return x * 2; } }
class More extends Maths {}
const f = More.double;
console.log(f === Maths.double, f(3));
//= true 6

//# level 3 a static method of another project is a value
import { Maths } from "Lib/lib.ts";
const f = Maths.double;
console.log(f(3));
//@ Lib/lib.ts
export class Maths { static double(x: number): number { return x * 2; } }
//= 6

//# Overload signatures of a method or constructor lay nothing out: the implementation that follows them is the member
class Tools {
    readonly made: string;
    constructor(x: number);
    constructor(x: string);
    constructor(x: number | string) { this.made = typeof x === "number" ? "n" + x : "s" + x; }
    kind(x: number): string;
    kind(x: string): string;
    kind(x: number | string): string { return typeof x; }
}
const tools = new Tools(1);
console.log(tools.kind(1), tools.kind("a"));
console.log(tools.made, new Tools("a").made);
//= number string
//= n1 sa

//# an array can hold a library namespace as a value
const alias = [Math];
console.log(alias.at(0) === Math);
//= true

//# level 4 taking the global Array constructor as a value requires a library implementation
const alias = globalThis.Array;
//! = Caldril cannot yet compile `Array`. Use the same explicit element type at both sites. A loop can convert items into a new array if a copy is intended.

//# `private` and `protected` constructors are in
class Single { private constructor(readonly n: number) {} static make(): Single { return new Single(1); } }
class Base { protected constructor(readonly n: number) {} }
class Open extends Base { constructor() { super(2); } }
console.log(Single.make().n, new Open().n);
//= 1 2

//# `new` outside the class is TypeScript's error (TS2673, TS2674)
class Single { private constructor() {} }
new Single();
//! TS2673

//# `new` outside the class is TypeScript's error (TS2673, TS2674)
class Base { protected constructor() {} }
new Base();
//! TS2674

//# class member form, static auto accessor uses ordered class storage
class C {
  static accessor count = 2;
  static { C.count += 1; }
  static get next(): number { return C.count + 1; }
}
console.log(C.next);
C.count = 8;
console.log(C.count);
//= 4
//= 8

//# `accessor x: T = v` is a getter and a setter of the class over a field that only they reach.
class Box { accessor x: number = 1; }
const box = new Box();
console.log(box.x);
box.x = 5;
console.log(box.x);
//= 1
//= 5

//# a derived class's accessor or auto-accessor takes it over
class Box { accessor x = 1; read(): number { return this.x; } }
class Ten extends Box { override get x(): number { return 10; } override set x(value: number) {} }
class Two extends Box { override accessor x = 2; }
console.log(new Ten().read());
console.log(new Two().read());
//= 10
//= 2

//# level 3 a read before the field is stored traps, naming the accessor
class Box { y = this.read(); accessor x = 1; read(): number { return this.x; } }
new Box();
//^ trap NullDeref: main.ts/Box.Getter.x: FirstValue of x

//# `readonly` and `?` do not apply (TypeScript's TS1243 and TS1276)
class Box { accessor x?: number; }
console.log(new Box().x);
//! TS1276
//! TS2564

//# `abstract accessor`
abstract class Box { abstract accessor x: number; }
class One extends Box { accessor x = 1; }
console.log(new One().x);
//= 1

//# static auto-accessor backing slots belong to the declaring class
class C { static accessor x = 1; static accessor n: string | undefined; static up(): number { this.x += 1; return this.x; } }
class D extends C { static get2(): number { return super.x + this.x; } static set2(v: number): void { this.x = v; } }
function fails(f: () => void): boolean { try { f(); } catch (error) { return error instanceof TypeError; } return false; }
C.n = "q"; console.log(C.x, C.up(), C.n);
const K = D; console.log(fails(() => { K.x = 3; }), fails(() => D.get2()), fails(() => D.set2(7)), fails(() => D.up()));
class G<T> { static accessor made = 0; static accessor names: string[] = []; constructor(public v: T) { G.made++; } }
class H extends G<number> { x(): number { return H.made; } }
new G("a"); const h = new H(2); G.names.push("k"); console.log(G.made, G.names.length, fails(() => h.x()), fails(() => { H.made = 9; }));
class E2 extends D { static override accessor x = 100; } E2.x++; console.log(E2.x, C.x, G.made);
//= 1 2 q
//= true true true true
//= 2 1 true true
//= 101 2 2

//# static auto-accessors in a library check the original constructor as receiver
import { Box, More, Gen } from "Lib/lib";
Box.x = 4; Box.up(); Box.names.push("a");
class Own extends Box {}
function fails(f: () => void): boolean { try { f(); } catch (error) { return error instanceof TypeError; } return false; }
console.log(Box.x, Box.names.length, fails(() => More.x), fails(() => More.read()), fails(() => Own.x));
new Gen("a"); new Gen(1); console.log(Gen.made);
console.log(fails(() => { Own.x = 8; }), fails(() => { More.x++; }), Box.x);
//= 5 1 true true true
//= 2
//= true true 5
//@ Lib/lib.ts
export class Box { static accessor x = 1; static accessor names: string[] = []; static up(): void { Box.x++; } }
export class More extends Box { static read(): number { return this.x; } }
export class Gen<T> { static accessor made = 0; constructor(public v: T) { Gen.made++; } }

//# other `static accessor` declarations are not built yet
function make(): number { class Box { static accessor x = 1; } return Box.x; }
console.log(make());
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.

//# callback and super form, an optional method is called through super
class P { x = 4; } class A { f?(): P; g?(): P { return new P(); } } class B extends A { override f(): P { return new P(); } h(): void { const k = () => super.f?.().x; const l = () => super.g?.().x; console.log(k() === undefined, l()); } } new B().h();
//= true 4

//# callback and super form, an optional method is called through super
class A<T> { v: T; constructor(v: T) { this.v = v; } f?(): T { return this.v; } g?(x: T): T; } class B<U> extends A<U> { override f(): U { return super.f?.() ?? this.v; } override g(x: U): U { return super.g?.(x) ?? x; } } console.log(new B(1).f(), new B("q").g("z"));
//= 1 z

//# an object has it when its class, or a class it derives from, implements it (`m?() { … }` implements it too)
class Base { m?(): number; }
class One extends Base { override m(): number { return 1; } }
class Two { m?(): number { return 2; } }
class Three extends One {}
const base = new Base();
const one: Base = new One();
const two = new Two();
const three: Base = new Three();
console.log(base.m?.());
console.log(one.m?.());
console.log(two.m?.());
console.log(three.m?.());
//= undefined
//= 1
//= 2
//= 1

//# An object literal can write `m: undefined`: the method then reads as absent, while `"m" in o` is true
interface Part { m?(): number; }
const written: Part = { m: undefined };
const left: Part = {};
console.log("m" in written, written.m === undefined);
console.log("m" in left, left.m === undefined);
//= true true
//= false true

//# A member may be named by a string or a numeric literal, instance or static: it is the member its text names (`"x"` is `x`, `0x10` is `16`, as …
class Odd {
    "x" = 1;
    0x10 = 2;
    "first name" = 3;
    static "max size" = 4;
    "add one"(n: number): number { return n + 2; }
}
const odd = new Odd();
console.log(odd.x);
console.log(odd[16], odd["16"]);
console.log(odd["first name"]);
console.log(Odd["max size"]);
console.log(odd["add one"](4));
//= 1
//= 2 2
//= 3
//= 4
//= 6

//# overridden and laid out as any member is
class Base { "my name"(): string { return "base"; } "a-b" = 1; }
class Derived extends Base { override "my name"(): string { return "derived"; } override "a-b" = 2; }
const base: Base = new Derived();
console.log(base["my name"](), base["a-b"]);
//= derived 2

//# a computed method name can be supplied by a literal-returning function
let calls = 0; function key(): 'x' { calls++; return 'x'; } class C { [key()]() {} }
console.log(calls);
//= 1

//# A computed member key is a string or number literal, a template literal without substitutions, a negative numeric literal, a constant enum member …
const obj = { [0, 1]: 0 };
//! TS2695
//! TS1171

//# A computed member key that reads a later const is refused
class C { [later]() {} } const later = 'x';
//! computed-key-before-initialization

//# The key may be a string or number literal, a template literal without substitutions, a negative numeric literal, a constant enum member read by …
const enum Key { A = "alpha" }
enum Plain { B = "beta" }
const name = "from const";
class Box {
    ["text"] = 1;
    [12] = 2;
    [`template`] = 3;
    [-1] = 4;
    [Key.A] = 5;
    [Plain.B] = 6;
    [name] = 7;
}
const box = new Box();
console.log(box.text, box[12], box.template, box[-1], box.alpha, box.beta, box["from const"]);
//= 1 2 3 4 5 6 7

//# In a class or fixed-shape object literal, `[k]` names the property given by the checker's string or number literal value for `k`.
enum Plain { B = "beta" }
const name = "from const";
const box = { ["text"]: 1, [12]: 2, [`template`]: 3, [-1]: 4, [Plain.B]: 5, [name]: 7, [("in parentheses")]: 8 };
console.log(box.text, box[12], box.template, box[-1], box.beta, box["from const"], box["in parentheses"]);
//= 1 2 3 4 5 7 8

//# a computed key returned by a function can name an object field
function key(): "a" { return "a"; }
const box = { [key()]: 1 };
console.log(box.a);
//= 1

//# a class field can have an empty name
class Box { [""] = 1; }
console.log(new Box()[""]);
//= 1

//# `#x` fields, methods, accessors and static members are in.
class Box {
    #field = 1;
    #method(): number { return 2; }
    get #value(): number { return this.#field + 2; }
    set #value(v: number) { this.#field = v; }
    static #count = 4;
    static #next(): number { return Box.#count + 1; }
    show(): void { console.log(this.#field, this.#method(), this.#value, Box.#count, Box.#next()); }
}
new Box().show();
//= 1 2 3 4 5

//# alone it names the member of the class whose body declares it, on any object of that class or of a class derived from it
class Box { #n: number; constructor(n: number) { this.#n = n; } same(other: Box): boolean { return this.#n === other.#n; } }
class More extends Box {}
console.log(new Box(1).same(new More(1)));
//= true

//# level 3 A private field is laid out, initialized and checked as any field is, so a read before its store traps
class Box { y = this.read(); #x = 5; read(): number { return this.#x; } }
new Box();
//^ trap NullDeref: main.ts:1:62: FirstValue of Box.#x

//# level 3 `in` is false for an optional method that no class of the object implements
class A { m?(): number; k = 1; here(): boolean { return "m" in this; } }
class B extends A { override m(): number { return 1; } }
class C extends A { }
class G<T> { m?(t: T): T; v!: T; }
class H extends G<number> { override m(t: number): number { return t; } }
const a: A = new A(); const b: A = new B(); const c: A = new C(); const g: G<number> = new G<number>(); const h: G<number> = new H();
console.log("m" in a, "m" in b, "m" in c, "m" in g, "m" in h, a.here(), b.here());
function has<T extends A>(t: T, key: "m" | "k"): boolean { return key in t; }
console.log(has(a, "m"), has(b, "m"), has(a, "k"));
//= false true false false true false true
//= false true true

//# An optional method read by a quoted name or a symbol is absent where no class implements it
const key: unique symbol = Symbol("key");
class A { m?(): number; [key]?(): number; }
class B extends A { override m(): number { return 1; } override [key](): number { return 2; } }
const a: A = new A(); const b: A = new B();
console.log(a["m"]?.(), b["m"]?.(), a["m"] === undefined, b["m"] === undefined, a[key]?.() ?? -1, b[key]?.() ?? -1);
//= undefined 1 true false -1 2

//# base-by-name, which no rule states: a class does not extend a variable whose type only says what it constructs
class A { hi(): string { return "A"; } }
class B extends A { override hi(): string { return "B"; } }
let k: new () => A = A; k = B;
const f: new () => A = B;
class C extends k { }
class D extends f { }
//! Choosing a base class at run time is not in Caldril at level 4. Extend a named class or a const alias of it.

//# no rule states it: a class extends the class that a constant names
class A { hi(): string { return "A"; } }
const k = A;
class C extends k { }
console.log(new C().hi(), new C() instanceof A);
//= A true

//# A method that returns a class where the interface's method returns an interface that the class implements
interface P { m(): number } interface Q { p(): P } interface Later { p(): () => P } interface Chain { next(): Chain; v(): number }
class A implements P { m(): number { return 3; } } class D extends A {} class G<T> implements P { constructor(readonly t: T) {} m(): number { return 5; } }
class B { p(): A { return new A(); } } class E { p(): D { return new D(); } } class H { p(): G<string> { return new G("a"); } } class L { p(): () => A { return () => new A(); } }
class N implements Chain { next(): N { return new N(); } v(): number { return 8; } } class W { next(): N { return new N(); } v(): number { return 1; } }
const all: Q[] = [new B(), new E(), new H()]; const later: Later = new L(); const chain: Chain = new W();
console.log(all.map(q => q.p().m()).join(" "), later.p()().m(), chain.next().next().v());
//= 3 3 5 3 8

//# whitespace and empty names identify distinct class methods
class A { "\t"(): number { return 2; } static " "(): number { return 3; } ""(): number { return 1; } }
const a = new A(); console.log(a["\t"](), A[" "](), a[""]());
//= 2 3 1

//# A field and an accessor may have an empty or a blank name
class A { " " = 1; static "" = 3; get ""(): number { return this[" "] + 1; } }
class B extends A { override " " = 5; }
const a = new A(); const b: A = new B();
console.log(a[" "], a[""], A[""], b[" "], b[""]);
//= 1 2 3 5 6

//# methods, a method and a base constructor call the override of the object's class
class A { constructor() { console.log(this.name()); } name(): string { return "A"; } hello(): string { return "I am " + this.name(); } }
class B extends A { override name(): string { return "B"; } }
const a: A = new B();
console.log(a.hello(), a.name());
//= B
//= I am B B

//# accessors, a compound assignment calls the getter once and then the setter once
class Meter {
  #n = 1;
  get n(): number { console.log("get"); return this.#n; }
  set n(v: number) { console.log("set " + v); this.#n = v; }
}
const m = new Meter();
m.n += 2;
m.n++;
//= get
//= set 3
//= get
//= set 4

//# an override in a generic class differs in its types
class A<T> {
  m(x: T): number { return 1; } all(x: T): T | string { return "a"; } opt(x: T): string { return "A"; }
  get v(): T | undefined { return undefined; } set v(x: T | undefined) {}
  run(x: T): string { return this.m(x) + "/" + typeof this.all(x) + "/" + this.opt(x) + "/" + typeof this.v; }
}
class C<U> extends A<U> {
  k: U; constructor(k: U) { super(); this.k = k; }
  override m(x: U | string): number { return x === "s" ? 2 : 3; } override all(x: U): U { return this.k; }
  override opt(x: U, more?: number, ...r: string[]): string { return "C" + more + r.length; }
  override get v(): U { return this.k; } override set v(x: U | string | undefined) { console.log("set", typeof x); }
}
class D<V> extends C<V[]> { override m(x: V[] | string | number): number { return typeof x === "number" ? 8 : 9; } override opt(): string { return "D"; } }
class E extends C<number> { override all(): number { return 77; } override m(x: number | string | boolean): number { return super.m("s") + 40; } }
function show<T>(a: A<T>, x: T): void { a.v = x; console.log(a.run(x), a.m(x), typeof a.all(x), a.opt(x)); }
show(new A<number>(), 1); show<number>(new C(5), 5); show<string>(new C("s"), "s"); show<number[]>(new D<number>([1, 2]), [3]); show<number>(new E(4), 4);
const an: A<number> = new C(8); console.log(an.m(1), an.all(3), an.v); an.v = 4; const c8 = new C(8); c8.v = "q"; console.log(c8.m("s"), c8.all(1) + 1, c8.v + 1);
class Animal { name = "animal"; } class Dog extends Animal { override name = "dog"; bark(): string { return "woof"; } }
class P { take(d: Dog): string { return "P"; } make(): Animal { return new Animal(); } call(): string { return this.take(new Dog()) + this.make().name; } }
class Q<T> extends P { constructor(readonly t: T) { super(); } override take(d: Animal): string { return "Q" + d.name; } override make(): Dog { return new Dog(); } }
const p: P = new Q(1); console.log(p.call(), p.take(new Dog()), p.make().name, new Q("x").make().bark());
abstract class Src<T> { abstract next(): T | undefined; abstract put(x: T): void; first(): T | undefined { return this.next(); } }
class Num<K> extends Src<number> { n = 0; next(): number { return ++this.n; } put(x: number | K): void { this.n = typeof x === "number" ? x : -1; } }
const s: Src<number> = new Num<string>(); s.put(10); console.log(s.first(), s.next());
interface Has { m(x: number | string): number; } const h: Has = new C(1); console.log(h.m(2), h.m("s"));
interface Al { all(x: number): number; } const al: Al = new C(1); console.log(al.all(2));
class It<T> { constructor(readonly xs: T[]) {} each(f: (x: T) => void): void { for (const x of this.xs) f(x); } get size(): number | undefined { return this.xs.length; } }
class It2<T> extends It<T> { override each(f: (x: T, i: number) => void): void { let i = 0; for (const x of this.xs) f(x, i++); } override get size(): number { return 100; } }
const it: It<string> = new It2(["a", "b"]); it.each((x) => console.log(x)); console.log(it.size);
//= 1/string/A/undefined 1 string A
//= set number
//= 3/number/Cundefined0/number 3 number Cundefined0
//= set string
//= 2/string/Cundefined0/string 2 string Cundefined0
//= set object
//= 9/object/D/object 9 object D
//= set number
//= 42/number/Cundefined0/number 42 number Cundefined0
//= 3 8 8
//= set number
//= set string
//= 2 9 9
//= Qdogdog Qdog dog woof
//= 11 12
//= 3 2
//= 1
//= a
//= b
//= 100

//# an override that differs in its types from a method of another project's class
import { Box, Plain } from "Lib/lib.ts";
class Own<T> extends Box<T> { override m(x: T | string): T | undefined { console.log("own", typeof x); return this.v; } }
class Own2<T> extends Own<T> { override m(x: T | string | boolean): T { console.log("own2"); return this.v; } }
class Num extends Box<number> { override m(x: number | string): number { return 7; } }
class Over<T> extends Plain { constructor(readonly t: T) { super(); } override p(x: number | string): number { return 9; } }
console.log(new Box(1).run(1), new Own<number>(2).run(1), new Own2<number>(3).run(1), new Num(1).run(1), new Over("a").run());
//@ Lib/lib.ts
export class Box<T> { constructor(readonly v: T) {} m(x: T): T | undefined { return undefined; } run(x: T): T | undefined { return this.m(x); } }
export class Plain { p(x: number): number | string { return "p"; } run(): number | string { return this.p(1); } }
//= own number
//= own2
//= undefined 2 3 7 9

//# a chain of overrides that differ, through generic classes and classes over them
class E0<T> { m(x: T): number { return 1; } n(x: T): number { return 1; } }
class E1<T> extends E0<T> { override m(x: T | string): number { return 2; } }
class E2<T> extends E1<T> { override m(x: T | string | boolean): number { return super.m("a") + 1; } override n(x: T | string): number { return 5; } }
class E3 extends E2<number> { }
class E4 extends E3 { override m(x: number | string | boolean | bigint): number { return super.m(1) * 10; } }
class E5 extends E4 { override m(x: number | string | boolean | bigint, y?: number): number { return y ?? 7; } }
const all: E0<number>[] = [new E0<number>(), new E1<number>(), new E2<number>(), new E3(), new E4(), new E5()];
console.log(all.map((e) => e.m(1)).join(), all.map((e) => e.n(1)).join());
const e1: E1<number>[] = [new E1<number>(), new E2<number>(), new E3(), new E4(), new E5()]; console.log(e1.map((e) => e.m("a")).join());
const e2: E2<number>[] = [new E2<number>(), new E3(), new E4(), new E5()]; console.log(e2.map((e) => e.m(true)).join());
class Opt<T> { m?(x: T): number; go(x: T): number { return this.m ? this.m(x) : 0; } }
class Opt1<T> extends Opt<T> { override m(x: T | string): number { return 4; } }
console.log(new Opt<number>().go(1), new Opt1<number>().go(1));
//= 1,2,3,3,30,7 1,1,5,5,5,5
//= 2,3,3,30,7
//= 3,3,30,7
//= 0 4

//# an override of a method with type parameters of its own differs in its types
class G { m<T>(x: T): number { return 1; } n<T, U>(x: T, y: U): T | undefined { return x; } w<T>(xs: T[]): number { return xs.length; } }
class H extends G { override m(x: unknown): number { return typeof x === "string" ? 7 : 8; } override n<T>(x: T, y: unknown): T { return x; } override w<T>(xs: readonly T[], k?: number): number { return xs.length * 10 + (k ?? 0); } }
class J extends H { override m(x: unknown): number { return super.m(x) * 2; } override n<P>(x: P): P { console.log("J"); return x; } }
const gs: G[] = [new G(), new H(), new J()]; for (const g of gs) console.log(g.m("a"), g.m(1), g.n(3, "b"), g.n("c", 4), g.w([1, 2]));
class K<S> { m<T>(s: S, x: T): T | undefined { return undefined; } plain(s: S): string { return "K"; } }
class L<R> extends K<R[]> { override m<T>(s: R[], x: T): T { return x; } override plain<Q>(s: Q): string { return "L" + typeof s; } }
class M extends L<string> { override m<T>(s: string[], x: T, z = 3): T { console.log(s.length, z); return x; } }
const ks: K<string[]>[] = [new K<string[]>(), new L<string>(), new M()]; for (const k of ks) console.log(k.m(["a"], 4), k.plain(["b"]));
class Base<T> { m<U>(x: T, u: U): T | undefined { return undefined; } } class D extends Base<number> { override m<U>(x: number, u: U): number { return x; } }
const b: Base<number> = new D(); console.log(b.m(1, "a"), new D().m(2, 3) + 1);
abstract class V { abstract visit<R>(f: (n: number) => R): R; twice<R>(f: (n: number) => R): R[] { return [this.visit(f), this.visit(f)]; } }
class W extends V { visit<R>(f: (n: number) => R, extra = 1): R { return f(extra); } } console.log(new W().twice((n) => n + 1).join(), new W().visit((n) => `${n}`, 9));
function open<T>(k: K<T>, t: T): string { return k.plain(t) + typeof k.m(t, 1); } console.log(open<number[]>(new L<number>(), [1]));
//= 1 1 3 c 2
//= 7 8 3 c 20
//= J
//= J
//= 14 16 3 c 20
//= undefined K
//= 4 Lobject
//= 1 3
//= 4 Lobject
//= 1 3
//= 2,2 9
//= Lobjectnumber

//# auto accessors, a generic class has an accessor field
class Box<T> { accessor x: T; constructor(x: T) { this.x = x; } }
console.log(new Box(1).x);
//= 1

//# level 3 an abstract method may have overloads
abstract class A { abstract m(x: number): number; abstract m(x: string): string; abstract k(): number; abstract k(a: boolean, b?: string): string; both(): string { return this.m(1) + this.m("q") + this.k() + this.k(true); } }
class B extends A { m(x: number): number; m(x: string): string; m(x: number | string): number | string { return typeof x === "number" ? x + 1 : x + "!"; } k(): number; k(a: boolean, b?: string): string; k(a?: boolean, b = "d"): number | string { return a === undefined ? 5 : `${a}${b}`; } }
class C extends B { override m(x: number): number; override m(x: string): string; override m(x: number | string): number | string { return typeof x === "number" ? -x : "C" + x; } }
const as: A[] = [new B(), new C()]; for (const a of as) console.log(a.m(1) + 1, a.m("s").length, a.k(), a.k(false), a.k(true, "z"), a.both()); console.log(new C().m(4), new C().m("x"));
abstract class G<T> { abstract get(i: number): T; abstract get(k: string, d: T): T | undefined; abstract put(x: T): undefined; abstract put(x: T[]): number; first(): T { return this.get(0); } }
class L<T> extends G<T> { xs: T[] = []; get(i: number): T; get(k: string, d: T): T | undefined; get(i: number | string, d?: T): T | undefined { return typeof i === "number" ? this.xs[i] : d; }
  put(x: T): undefined; put(x: T[]): number; put(x: T | T[]): number | undefined { if (Array.isArray(x)) { this.xs.push(...x); return x.length; } this.xs.push(x); return undefined; } }
const g: G<number> = new L<number>(); g.put(3); console.log(g.put([4, 5]), g.get(1) + 1, g.get("k", 9), g.first());
class N extends G<string> { get(i: number): string; get(k: string, d: string): string | undefined; get(i: number | string, d?: string): string { return `${i}${d}`; } put(x: string): undefined; put(x: string[]): number; put(x: string | string[]): any { return x.length; } }
const n: G<string> = new N(); console.log(n.get(1), n.get("a", "b"), n.put(["a"]));
abstract class Mid extends A { abstract override m(x: number): number; abstract override m(x: string): string; k(): number; k(a: boolean, b?: string): string; k(a?: boolean): any { return a === true ? "y" : 1; } } class E extends Mid { m(x: number): number; m(x: string): string; m(x: any): any { return x; } } const e: A = new E(); console.log(e.m(3) + 1, e.m("e"), e.k(true));
class Shape1 { a = 1; } class Shape2 { b = "2"; } abstract class Vis { abstract visit(s: Shape1): number; abstract visit(s: Shape2): string; }
class Vis1 extends Vis { visit(s: Shape1): number; visit(s: Shape2): string; visit(s: Shape1 | Shape2): number | string { return s instanceof Shape1 ? s.a : s.b; } } const vs: Vis = new Vis1(); console.log(vs.visit(new Shape1()), vs.visit(new Shape2()));
//= 3 2 5 falsed truez 2q!5trued
//= 0 2 5 falsed truez -1Cq5trued
//= -4 Cx
//= 2 5 9 3
//= 1undefined ab 1
//= 4 e y
//= 1 2

//# level 4 abstract overloads with a rest signature require a supported representation
abstract class B { abstract m<T>(x: T): number; abstract m(x: string, y: number): number; }
abstract class C { abstract m(...x: number[]): number; abstract m(x: string): number; }
//! = Caldril cannot yet compile an overloaded abstract method with rest arguments. Write a function with the exact parameter and return types required here and call the original inside it.

//# an abstract method with an overload that gives no value beside one that does
abstract class A { abstract m(x: number): void; abstract m(x: string): number; }
class B extends A { m(x: number): void; m(x: string): number; m(x: number | string): number | void { if (typeof x === "string") return x.length; console.log("num", x); } }
const a: A = new B(); a.m(1); console.log(a.m("abc"));
//= num 1
//= 3

//# level 2 Refused for a `for...in` loop — forms of classes used with functions as elements, member order, statements before super and object rests
abstract class S0 { abstract v: number; u = "u"; } class S1 extends S0 { v = 1; w = 2; } class S2 extends S0 { get v(): number { return 5; } set v(n: number) {} w = 3; }
console.log(Object.keys(new S1()).join(), Object.values(new S1()).join(), Object.entries(new S1()).length, Object.keys(new S2()).join());
const { u, ...rest } = new S1(); console.log(u, rest.v, rest.w, Object.keys(rest).join()); const s: S0 = new S1(); for (const k in new S1()) console.log(k);
class A { m(x: number, y = 2): number { return x * y; } } class B extends A { override m(x: number): number { return -x; } f(xs: number[]): number[] { return xs.map(super.m); } g(): ((n: number) => number)[] { return [super.m, this.m, (n) => n]; } }
console.log(new B().f([1, 2, 3]).join(), new B().g().map((f) => f(4)).join());
function mk<T extends string>(v: T) { class Box<U extends number> { constructor(public t: T, public u: U) {} get both(): string { return `${this.t}${this.u}`; } } return { get box() { return new Box<number>(v, 1); }, made: 0 }; } const made = mk("q"); console.log(made.box.both, made.box.u);
class Early extends A { k: number; constructor(n: number) { const twice = n * 2; super(); this.k = twice; } } class P<T> { constructor(public a: T, public b = 3, ...r: T[]) { this.c = r.length; } c: number; } class Q extends P<string> { constructor() { const s = "z"; super(s, undefined, s, s); } } console.log(new Early(2).k, new Q().b, new Q().c);
const ctor: new (a: number) => P<number> = P; console.log(new ctor(7).a, new ctor(7).b); let last; last = new Q(); console.log(last.a);
abstract class V { abstract on(x: number): string; abstract on(x: string): string; } class W extends V { on(x: number): string; on(x: string): string; on(x: number | string): string { return `${typeof x}`; } } const v: V = new W(); const fs: ((x: number) => string)[] = [v.on]; console.log(fs[0]!(1), v.on("a"));
class C0 { static accessor n = 1; static base(): number { return 1; } static run(): number { return this.base() + this.n; } } class C1 extends C0 { static override base(): number { return 10; } } const r: Record<string, () => number> = { a: C0.run, b: C1.run }; console.log(r["a"]!(), r["b"]!());
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# level 2 Refused for a `for...in` loop — an abstract field is listed where the class that implements it declares it, and not where an accessor implements it
abstract class S0 { abstract v: number; u = "u"; } class S1 extends S0 { v = 1; w = 2; } console.log(Object.keys(new S1()).join());
abstract class T0 { u = "u"; abstract v: number; x = 1; } class T1 extends T0 { w = 2; v = 1; } console.log(Object.keys(new T1()).join());
class U0 { a = 1; b = 2; } class U1 extends U0 { c = 3; override a = 4; } console.log(Object.keys(new U1()).join());
abstract class R0 { abstract v: number; abstract w: string; q = 1; } abstract class R1 extends R0 { z = 0; w = "w"; } class R2 extends R1 { constructor(public v: number, public n = 2) { super(); } } console.log(Object.keys(new R2(1)).join(), Object.keys({ ...new R2(1) }).join()); const r0: R0 = new R2(3); for (const k in r0) console.log(k);
class S4 extends T0 { get v(): number { return 1; } set v(n: number) {} accessor zz = 2; } const t0s: T0[] = [new S4(), new T1()]; for (const t of t0s) console.log(Object.keys(t).join(), Object.values(t).join(), Object.entries(t).length); console.log(Object.keys(new S4()).join());
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'S4' and the destination is 'T0' at 'v'. Declare the accessor in the exposed type.

//# level 2 Refused for exposing a class accessor as a data property — a spread and a rest of an object that is seen through its abstract class copy its fields in its order, and no accessor
abstract class Part { a = 1; abstract m: number; abstract n: number; }
class Field extends Part { n = 5; m = 2; }
class Reads extends Part { n = 6; get m(): number { console.log("ran"); return 9; } set m(value: number) {} }
class Auto extends Part { n = 7; accessor m = 3; }
const parts: Part[] = [new Field(), new Reads(), new Auto()];
for (const part of parts) {
    const { a, ...rest } = part;
    const copy = { ...part };
    console.log(copy, rest, Object.keys({ ...copy }), { z: 0, ...part, a: 8 });
}
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'Reads' and the destination is 'Part' at 'm'. Declare the accessor in the exposed type.
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'Auto' and the destination is 'Part' at 'm'. Declare the accessor in the exposed type.

//# level 2 Refused for exposing a class accessor as a data property — a copy of an object that is seen through an interface has no member that its class has as an accessor
interface Point { x: number; label: string }
class Fixed implements Point { x = 1; get label(): string { console.log("ran"); return "l"; } set label(text: string) {} }
class Held implements Point { x = 2; label = "h"; }
const points: Point[] = [new Fixed(), new Held(), { label: "o", x: 3 }];
for (const point of points) { const { x, ...rest } = point; const copy = { ...point }; console.log(copy, rest); copy.label = "set"; console.log(copy, copy.label); }
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'Fixed' and the destination is 'Point' at 'label'. Declare the accessor in the exposed type.

//# level 2 Refused for exposing a class accessor as a data property — a read of the member that a copy does not have
abstract class Sized { abstract size: number; }
class Counted extends Sized { get size(): number { return 9; } set size(value: number) {} }
const sized: Sized = new Counted();
const copied = { ...sized };
console.log(copied.size + 1);
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'Counted' and the destination is 'Sized' at 'size'. Declare the accessor in the exposed type.

//# alone a member whose type holds 'this', called and read on an object of a derived class
class Tree {
    readonly name: string;
    kids: this[] = [];
    constructor(name: string) { this.name = name; }
    add(...names: string[]): this { this.log(names.length); return this; }
    log(count: number): void { }
    each(visit: (node: this, index: number) => string): string { return visit(this, 0) + this.kids.map((kid, index) => kid.each(visit)).join(""); }
    all(): this[] { return [this, ...this.kids]; }
    async later(): Promise<this> { return this; }
}
class Leaf extends Tree { size = 3; }
class Tagged<T> extends Tree { readonly tag: T; constructor(name: string, tag: T) { super(name); this.tag = tag; } }
const leaf = new Leaf("a");
leaf.kids = [new Leaf("b")];
leaf.kids.push(new Leaf("c"));
console.log(leaf.each((node, index) => node.name + node.size + index), leaf.all().map(node => node.size).join(), leaf.kids[1]?.size, (await leaf.later()).size);
const tagged = new Tagged<number>("t", 7);
tagged.kids.push(new Tagged<number>("u", 8));
console.log(tagged.each(node => node.name + node.tag), tagged.all().reduce((sum, node) => sum + node.tag, 0));
//= a30b30c30 3,3,3 3 3
//= t7u8 15

//# a field of type this[] follows the derived receiver
class Tree { kids: this[] = []; }
class Leaf extends Tree { size = 3; }
const kids: Leaf[] = new Leaf().kids;
kids.push(new Leaf()); console.log(kids.at(0)?.size);
//= 3

//# level 3 an override below two generic classes takes a function whose parameter is 'this'
class Tree<T> { items: T[] = []; each(visit: (node: this) => number): number { return visit(this); } }
class Named<T> extends Tree<number> { name: T | null = null; }
class Leaf extends Named<string> { size = 3; override each(visit: (node: this) => number): number { return visit(this) + 1; } }
const leaf = new Leaf();
leaf.items.push(5, 6);
console.log(leaf.each(node => node.size));
const asNamed: Named<string> = leaf;
const asTree: Tree<number> = leaf;
console.log(asNamed.each(node => node.items.length), asTree.each(node => node.items[1]));
function run<T>(t: Tree<T>): number { return t.each(n => n.items.length * 10); }
console.log(run(leaf), run(new Tree<string>()), run(new Named<boolean>()));
const f = (n: Tree<number>): number => n.items[0];
console.log(leaf.each(f), asNamed.each(f), asTree.each(n => n === leaf ? 1 : 0));
//= 4
//= 3 7
//= 21 0 0
//= 6 6 2

//# level 3 parameter properties come first among the fields of their class, in every list, copy and object rest
class A { x = 1; constructor(public k: string, readonly z = 4) {} }
class B extends A { y = 2; constructor(public q: number) { super("s"); } w = 3; }
class G<T> { a = 1; b = 2; constructor(public t: T) {} }
const a = new A("a"), b = new B(5);
console.log(Object.keys(a).join(), Object.keys(b).join(), { ...b });
const { x, ...r } = a; const { y, ...s } = b; const { a: first, ...g } = new G("t");
console.log(r, s, g);
const { z, ...known } = b as A; console.log(known);
for (const m of Object.keys(a)) console.log(m);
//= k,z,x k,z,x,q,y,w { k: "s", z: 4, x: 1, q: 5, y: 2, w: 3 }
//= { k: "a", z: 4 } { k: "s", z: 4, x: 1, q: 5, w: 3 } { t: "t", b: 2 }
//= { k: "s", x: 1, q: 5, y: 2, w: 3 }
//= k
//= z
//= x

//# level 2 Refused for exposing a class accessor as a data property — 'in' on a copy of an object that has an accessor
class A { v = 1; held = 2; get m(): number { return this.held; } set m(value: number) { this.held = value; } }
interface S { v: number; m: number }
const s: S = new A(), p: S = { v: 1, m: 3 };
const c = { ...s }; const { v, ...r } = s; const { v: other, ...q } = p;
console.log("m" in s, "m" in c, "v" in c, "m" in { ...p }, "m" in r, "m" in q, v, other);
const us: (S | { other: string })[] = [c, p, { other: "o" }];
console.log(us.map(u => "m" in u ? 1 : 0).join(), "m" in (c as object), "m" in (p as object));
c.m = 7; console.log("m" in c, c.m);
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'A' and the destination is 'S' at 'm'. Declare the accessor in the exposed type.

//# alone overrides that give less than the generic method they override, called through the base class
class A<T> { m(x: T): T | undefined { return x; } gone(x: T): boolean { return this.m(x) === undefined; } }
class B<U> extends A<U[]> { override m(x: U[]): U[] { return [...x, ...x]; } }
class C2 extends A<number> { override m(x: number): number { return x + 1; } }
const a: A<number[]> = new B<number>(); console.log(a.m([1, 2])?.length, a.gone([1]), new B<string>().m(["a"]).join());
const c: A<number> = new C2(); console.log(c.m(3), c.gone(4), new C2().m(1) + 1, new A<string>().m("q"));
abstract class P { abstract get<T extends string>(x: T): T | Promise<T>; async both(): Promise<string> { return (await this.get("p")) + "!"; } }
abstract class Q extends P { abstract override get<T extends string>(x: T): T; }
class Z extends Q { override get<T extends string>(x: T): T { return x; } }
const z = new Z(); const p: P = z; console.log(z.get("k"), await p.both(), await p.get("w"));
//= 4 false a,a
//= 4 false 3 q
//= k p! w

//# an override in a generic class whose types are stored otherwise than the overridden method's
abstract class Reader<T> {
    abstract read(text: string): T | undefined;
    list(): Reader<T[]> { return new List(this); }
    twice(text: string): (T | undefined)[] { return [this.read(text), this.read(text)]; }
}
class List<T> extends Reader<T[]> {
    constructor(readonly item: Reader<T>) { super(); }
    override read(text: string): T[] | undefined { const read = this.item.read(text); return read === undefined ? undefined : [read, read]; }
}
class Length extends Reader<number> { override read(text: string): number | undefined { return text === "" ? undefined : text.length; } }
class Ending extends List<number> { override read(text: string): number[] | undefined { const read = super.read(text); read?.push(7); return read; } }
class Longer<T> extends List<T> { override read(text: string): T[] | undefined { return super.read(text + "!"); } }
const readers: Reader<number[]>[] = [new List(new Length()), new Ending(new Length()), new Longer(new Length()), new Length().list()];
for (const reader of readers)
    console.log(reader.read("abc")?.join(), reader.twice("ab").map(read => read?.length).join(), reader.read("") === undefined);
console.log(new Length().list().list().read("a")?.map(read => read.join("+")).join());
class Base { make(text: string): object { return { text }; } }
class Made { constructor(readonly size: number) {} }
class Maker<T> extends Base { constructor(readonly value: T) { super(); } override make(text: string, other?: T): Made { return new Made(text.length + (other === undefined ? 0 : 1)); } }
const base: Base = new Maker(1);
console.log(base.make("abc") instanceof Made, new Maker("x").make("abc", "y").size);
//= 3,3 2,2 true
//= 3,3,7 3,3 true
//= 4,4 2,2 false
//= 3,3 2,2 true
//= 1+1,1+1
//= true 4

//# compile recursive generic declarations are finite when never instantiated
abstract class Reader<T> { abstract read(): T; list(): Reader<T[]> { return new List(this); } }
class List<T> extends Reader<T[]> {
    constructor(readonly item: Reader<T>) { super(); }
    override read(): T[] { return [this.item.read()]; }
    override list(): Reader<T[][]> { return new List(this); }
}

//# a `declare readonly` field for a type parameter is of the type only
class K<T> { declare readonly _type?: T; n = 1; }
console.log(new K<string>().n);
//= 1

//# a field that only names a type parameter
class K<T> { readonly _type?: T; n = 1; }
console.log(new K<string>().n, new K<string>()._type);
//= 1 undefined

//# an instance of a class over a generic base goes where the base may be absent or is one of several
abstract class Sc<T> { abstract get(): T; } class Bool extends Sc<boolean> { get(): boolean { return true; } } class Num extends Sc<number> { get(): number { return 1; } } class Deep extends Num {}
class Wrap<T> extends Sc<T[]> { constructor(readonly v: T) { super(); } get(): T[] { return [this.v]; } }
const l: (Sc<number> | Sc<boolean> | null)[] = [new Num(), new Bool(), null, new Deep()]; console.log(l.map(x => x?.get()), l[0] instanceof Num);
const w: Sc<string[]> | string = new Wrap("a"); console.log(typeof w === "string" ? w : w.get()); let m: Sc<number> | undefined; m = new Deep(); console.log(m.get(), m instanceof Deep);
const map = new Map<string, Sc<number> | undefined>(); map.set("a", new Num()); console.log(map.get("a")?.get()); function r(b: boolean): Sc<number> | null { return b ? new Num() : null; } console.log(r(true)?.get(), r(false));
const o: { s?: Sc<number> } = { s: new Num() }; console.log(o.s?.get());
class Holder<T> { s: Sc<T> | undefined; constructor(s?: Sc<T>) { this.s = s; } } console.log(new Holder(new Num()).s?.get(), new Holder<number>().s);
//= [1, true, undefined, 1] true
//= ["a"]
//= 1 true
//= 1
//= 1 null
//= 1
//= 1 undefined

//# such an instance keeps its identity, and a closed base of a generic class
abstract class Sc<T> { abstract get(): T; } class Bool extends Sc<boolean> { get(): boolean { return true; } }
const b = new Bool(); const s: Sc<boolean> | undefined = b; console.log(s === b, [s].includes(b)); if (s instanceof Bool) console.log("bool");
{ class Root { n = 1 } class Mid<T> extends Root { constructor(readonly v: T) { super(); } } const r: Root | undefined = new Mid("a"); console.log(r.n); const x: Root | string = new Mid(1); console.log(typeof x === "string" ? x : x.n); }
//= true true
//= bool
//= 1
//= 1

//# a quoted name beginning with a hash is an ordinary class field
class Box { "#x" = 1; }
console.log(new Box()["#x"]);
//= 1

//# a quoted empty method name can be called
class C { ""() { return 3; } } console.log(new C()[""]());
//= 3

//# a quoted field name can begin with an accessor prefix
class A { "get:x" = 1; }
console.log(new A()["get:x"]);
//= 1

//# level 4 a base reference cannot write outside the narrower overrides
class A { x: string | number | boolean = 1; y = 1; }
class B extends A { override x: string | number = 2; override y = 3; }
class C { constructor(public k: string) {} }
class D extends C { constructor(public override k: "a" | "b") { super(k); } }
const a:A = new B(); a.x=false; const c:C=new D('a'); c.k='c'; console.log(a.x,c.k);
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is 'B' and the destination is 'A' at 'x'. Write through the original type or make a separate copy.
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is 'D' and the destination is 'C' at 'k'. Write through the original type or make a separate copy.

//# A static method with several signatures, or with optional or default parameters, read as a value through a variable that holds its class
class P { static f(v: number, d = 1): string { return `${v}/${d}`; } static o(a: number): string; static o(a: string): number; static o(a: any): any { return typeof a === "number" ? "s" + a : 5; }
  static g<T>(t: T): T[] { return [t]; } static t(n = 2): number { return n + P.b; } static b = 10; static h(): string { return "h"; } }
class D extends P { static override b = 20; }
const k = P; let l: typeof P = P; const s: string[] = [];
function get(): typeof P { s.push("get"); return P; }
const o1: (a: number) => string = k.o; const g1 = l.g<number>;
console.log(k.f(1), k["f"](1), [4, 5].map(k.f), o1(3), g1(2), k.f === P.f, o1 === P.o);
const d = D; const t1 = d.t, t2 = k.t; console.log(t1(), t2(), t1(1));
const h = get().h; console.log(h(), s); const { f } = k; console.log(f(8));
const q = { k: P }; console.log((q.k.f)(3), q.k.f === P.f);
function gen<T extends P>(c: typeof P): string { const m = c.f; return m(9); } console.log(gen(P));
//= 1/1 1/1 ["4/0", "5/1"] s3 [2] true true
//= 12 12 11
//= h ["get"]
//= 8/1
//= 3/1 true
//= 9/1

//# level 3 project members with a colon in their names, and a class of a library with such names
import { L, type E } from "Lib/lib.ts";
abstract class B { abstract "a:b": number; abstract "m:n"(x: number): string; get "g:h"(): number { return this["a:b"]; } set "g:h"(v: number) { this["a:b"] = v; } static "s:t" = 4; static "u:v"(): number { return this["s:t"]; } }
class C extends B { "a:b" = 1; "m:n"(x: number): string { return "m" + x; } accessor "x:y" = 5; "o:p"?(): number; }
class D extends C { override "o:p"(): number { return 4; } override get "g:h"(): number { return 70; } override set "g:h"(v: number) { this["a:b"] = v; } }
const c = new C(), d = new D(); d["g:h"] = 7; console.log(c, c["m:n"](2), c["g:h"], d["g:h"], c["o:p"]?.(), d["o:p"]?.(), c["x:y"], B["s:t"], B["u:v"]());
const f = c["m:n"]; console.log(f(3), "a:b" in c, c["a:b"]); const { "a:b": q, ...r } = c; console.log(q, r);
const l: E = new L(); console.log(l["on:x"](1), l["k:l"], new L());
interface H { "m:n"(x: number): string } const h: H = c; console.log(h["m:n"](9)); const key = "z:z"; class K { [key] = 1; } 
//@ Lib/lib.ts
export interface E { "on:x"(n: number): number; "k:l": string }
export class L implements E { "on:x"(n: number): number { return n + 1; } "k:l" = "kl"; }
//= C { "a:b": 1 } m2 1 70 undefined 4 5 4 4
//= m3 true 1
//= 1 {}
//= 2 kl L { "k:l": "kl" }
//= m9

//# integer keys precede negative names on local and imported instances
import { Steps, type I, mk } from "Lib/lib.ts";
class D extends Steps { [3] = 1; }
const s = new D(); s[-1] = "z"; console.log(s, s[-1], s[-1.5](2), s[-4], "-1" in s, Object.keys({ [-2]: 1 }), new Steps());
const i: I = mk(); console.log(i[-7]);
//@ Lib/lib.ts
export class Steps { [-1] = "back"; [1] = "forward"; [-1.5](n: number): number { return -n; } get [-4](): string { return "low"; } static [-3] = 8; }
export interface I { [-7]: number }
export function mk(): I { return { [-7]: 3 }; }
//= D { "1": "forward", "3": 1, "-1": "z" } z -2 low true ["-2"] Steps { "1": "forward", "-1": "back" }
//= 3

//# An optional method with type parameters of its own
class P { a?<T>(t: T): T[]; b?<T>(t: T): string { return "b" + typeof t; } n = 1; }
class Q extends P { override a<T>(t: T): T[] { return [t, t]; } }
class R extends Q { override a<T>(t: T): T[] { return [...super.a(t), t]; } override b<T>(t: T): string { return "R" + (super.b?.(t) ?? "-"); } }
class S extends P { t(): number { return super.a?.(1).length ?? -1; } }
const xs: P[] = [new P(), new Q(), new R()];
for (const x of xs) console.log(x.a?.(1), x.b?.("s"), x.a === undefined, x.a !== undefined ? x.a<string>("k").length : 0, "a" in x);
console.log(new S().t(), new P());
class G<K> { constructor(public k: K) {} pair?<V>(v: V): [K, V]; } class H extends G<string> { override pair<V>(v: V): [string, V] { return [this.k, v]; } }
const g: G<string> = new G("g"), h: G<string> = new H("h"); console.log(g.pair?.(1), h.pair?.(2));
//= undefined bstring true 0 false
//= [1, 1] bstring false 2 true
//= [1, 1, 1] Rbstring false 3 true
//= -1 P { n: 1 }
//= undefined ["h", 2]

//# Such a method as a value, and through an interface
class P { a?<T>(t: T): T[]; } class Q extends P { override a<T>(t: T): T[] { return [t]; } }
interface I { a?<T>(t: T): T[] } const i: I = new Q(); console.log(i.a?.(4)); const f = new Q().a; console.log(f(1)); const m: P = new P(); const k = m.a; console.log(k === undefined, k?.(3));
//= [4]
//= [1]
//= true undefined

//# level 4 a class-producing function cannot choose a base at run time
class Base { describe(): string { return "base"; } }
function mix<T extends abstract new (...args: any[]) => Base>(B: T) { abstract class Mixed extends B { } return Mixed; }
class Leaf extends mix(Base) { override describe(): string { return super.describe() + "?"; } }
const Held = mix(Base);
class Other extends Held { override describe(): string { return super.describe() + "!"; } }
console.log(new Leaf().describe(), new Other().describe());
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.
//! Choosing a base class at run time is not in Caldril at level 4. Extend a named class or a const alias of it.
//! Choosing a base class at run time is not in Caldril at level 4. Extend a named class or a const alias of it.
