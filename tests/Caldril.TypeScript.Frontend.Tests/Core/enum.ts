//# destructuring a static field through a subclass creates an own field
class A { static n: number = 1; } class B extends A {} [B.n] = [2];
console.log(A.n, B.n);
//= 1 2

//# enums statics accessors, a members value and an enum as a number stay assignable
enum E { A, B }
const e: E = 1;
const n: number = E.B;
console.log(e === E.B);
console.log(n + 1);
//= true
//= 2

//# level 2 Refused for exposing a class accessor as a data property — enums statics accessors, accessors meet chains constructors views and unions
enum Color { Red, Green, Blue }
class Gauge {
  private v = 1;
  kind = Color.Green;
  get level(): number { return this.v; }
  set level(n: number) { this.v = n; }
  get label(): string | undefined { return this.v > 1 ? "high" : undefined; }
  constructor() { this.level = 5; }
  doubled(): number { const f = (): number => Gauge.twice(this.level); return f(); }
  static twice(n: number): number { return n * 2; }
  static readonly DEFAULT = Color.Blue;
}
class Pinned extends Gauge {
  override get level(): number { return 40; }
  override set level(n: number) { super.level = n + 1; }
}
function maybe(b: boolean): Gauge | undefined { return b ? new Gauge() : undefined; }
console.log(maybe(true)?.level);
console.log(maybe(false)?.level);
console.log(new Gauge().label ?? "none");
console.log(new Gauge().kind);
console.log(new Gauge().doubled());
console.log(Gauge.DEFAULT);
interface Leveled { level: number }
const viewed: Leveled = new Pinned();
viewed.level = 10;
console.log(viewed.level);
class Plain { level = 2; }
function either(c: boolean): Gauge | Plain { return c ? new Gauge() : new Plain(); }
console.log(either(true).level + either(false).level);
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'Pinned' and the destination is 'Leveled' at 'level'. Declare the accessor in the exposed type.

//# level 3 alone enums statics accessors, accessors read and write through their slots
class Account {
  private cents = 0;
  get balance(): number { return this.cents / 100; }
  set balance(value: number) { this.cents = Math.round(value * 100); }
  get summary(): string { return "balance " + this.balance; }
}
class Audited extends Account {
  writes = 0;
  override get balance(): number { return super.balance; }
  override set balance(value: number) { this.writes++; super.balance = value; }
}
const a = new Account();
a.balance = 12.5;
console.log(a.balance);
a.balance += 0.25;
console.log(a.balance);
a.balance++;
console.log(a.summary);
const base: Account = new Audited();
base.balance = 3;
base.balance *= 2;
console.log(base.balance);
console.log((base as Audited).writes);
const accounts = [new Account(), new Account()];
accounts[1].balance -= 4;
console.log(accounts[0].balance + " " + accounts[1].balance);
const { summary } = a;
console.log(summary);
//= 12.5
//= 12.75
//= balance 13.75
//= 6
//= 2
//= 0 -4
//= balance 13.75

//# level 3 alone enums statics accessors, an accessors types are compared by their structure
class Part {
    private v: { a: number; b?: string } = { a: 1 };
    get size(): { a: number; b?: string } { return this.v; }
    set size(v: { a: number; b?: string }) { this.v = v; }
    private fs: { run(n: number): number }[] = [];
    get steps(): { run(n: number): number }[] { return this.fs; }
    set steps(v: { run(n: number): number }[]) { this.fs = v; }
}
const p = new Part(), made: { a: number; b?: string } = { a: 2, b: "x" };
p.size = made;
console.log(p.size === made, p.size.a, p.size.b);
p.size = { a: 3 };
console.log(p.size.a, p.size.b === undefined);
p.steps = [{ run(n: number) { return n + 1; } }];
console.log(p.steps[0]!.run(4));
//= true 2 x
//= 3 true
//= 5

//# alone enums statics accessors, closed base accessors dispatch on a constructed receiver
class Base {
    stored = 0;
    get count(): number { return this.stored; }
    set count(n: number) { this.stored = n; }
}
class Box<T> extends Base { value: T; constructor(v: T) { super(); this.value = v; } }
class Doubled extends Box<string> {
    override get count(): number { return this.stored * 2; }
    override set count(n: number) { this.stored = n + 1; }
}
function use<T>(box: Box<T>): void { box.count = 6; console.log(box.count); }
use(new Box(1));
use(new Doubled("one"));
//= 6
//= 14

//# alone enums statics accessors, constant members are computed as the checker computes them
enum Flags { None = 0, Read = 1 << 0, Write = 1 << 1, Both = Read | Write, Masked = ~Read & 7, Shifted = -8 >> 1, Unsigned = -1 >>> 28 }
enum Sizes { Small = 2, Medium = Small * 3, Large = Medium + Small / 4 - 1, Rest = Large % 4 }
enum Labels { Prefix = "item", Joined = Prefix + "-x", Templated = `${Joined}:${Sizes.Medium}` }
console.log(Flags.Both);
console.log(Flags.Masked);
console.log(Flags.Shifted);
console.log(Flags.Unsigned);
console.log(Sizes.Large);
console.log(Sizes.Rest);
console.log(Labels.Templated);
const both: number = Flags.Read + Flags.Write;
console.log(both === Flags.Both);
//= 3
//= 6
//= -4
//= 15
//= 5.5
//= 1.5
//= item-x:6
//= true

//# alone enums statics accessors, enums narrow switches default and live in blocks
enum Kind { Circle = "circle", Square = "square" }
interface Shape { kind: Kind; size: number }
function area(s: Shape): number {
  switch (s.kind) {
    case Kind.Circle: return 3 * s.size * s.size;
    case Kind.Square: return s.size * s.size;
  }
}
function describe(k: Kind = Kind.Square): string {
  if (k === Kind.Circle) return "round";
  return "angular";
}
function local(): number {
  enum Step { First = 10, Second }
  return Step.Second;
}
enum Quoted { "two words" = 2, plain = 3 }
console.log(area({ kind: Kind.Circle, size: 2 }));
console.log(area({ kind: Kind.Square, size: 3 }));
console.log(describe());
console.log(describe(Kind.Circle));
console.log(local());
console.log(Quoted["two words"] + Quoted.plain);
let maybe: Kind | undefined = undefined;
console.log(maybe ?? Kind.Circle);
maybe = Kind.Square;
console.log(maybe);
//= 12
//= 9
//= angular
//= round
//= 11
//= 5
//= circle
//= square

//# level 2 Refused for exposing a class accessor as a data property — enums statics accessors, interfaces and type literals reach accessors
interface Sized { size: number }
interface ReadSized { readonly size: number }
interface Declared { get area(): number; set area(value: number); }
type Measured = { get length(): number };
class Square implements Declared {
  side = 1;
  get size(): number { return this.side * 4; }
  set size(value: number) { this.side = value / 4; }
  get area(): number { return this.side * this.side; }
  set area(value: number) { this.side = Math.sqrt(value); }
}
class Fixed { get size(): number { return 7; } get length(): number { return 2; } }
function grow(s: Sized): void { s.size = s.size + 4; }
function read(s: ReadSized): number { return s.size; }
const sq = new Square();
grow(sq);
console.log(sq.side);
console.log(read(new Fixed()));
const d: Declared = sq;
d.area = 9;
console.log(sq.side + " " + d.area);
const plain: Declared = { area: 4 };
plain.area += 1;
console.log(plain.area);
const m: Measured = new Fixed();
console.log(m.length);
const copy = { ...new Fixed(), extra: true };
console.log(copy.extra);
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'Square' and the destination is 'Sized' at 'size'. Declare the accessor in the exposed type.
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'Fixed' and the destination is 'ReadSized' at 'size'. Declare the accessor in the exposed type.

//# alone enums statics accessors, numeric string and const enums read their members
enum Color { Red, Green = 5, Blue }
enum Weekday { Monday = 1, Tuesday, Wednesday }
const enum Dir { Up = "UP", Down = "DOWN" }
console.log(Color.Red);
console.log(Color.Green);
console.log(Color.Blue);
console.log(Weekday.Wednesday);
console.log(Dir.Up + " " + Dir["Down"]);
console.log(typeof Color.Blue);
console.log(typeof Dir.Up);
console.log(`${Color.Blue}-${Dir.Down}`);
const favourite: Color = Color.Green;
console.log(favourite === Color.Green);
const all: Color[] = [Color.Red, Color.Blue];
console.log(all.length + all[1]);
const named: keyof typeof Color = "Blue";
console.log(named);
//= 0
//= 5
//= 6
//= 3
//= UP DOWN
//= number
//= string
//= 6-DOWN
//= true
//= 8
//= Blue

//# alone enums statics accessors, optional enum reads inline the member and continue the chain
enum Count { One = 1, Two }
const enum Word { First = "one", Second = "two" }
Count?.Two;
Word?.["First"];
console.log(Count?.One);
console.log(Count?.["Two"]);
console.log(Word?.First);
console.log(Word?.["Second"].length);
//= 1
//= 2
//= one
//= 3

//# alone enums statics accessors, static accessors and async static methods run
class Registry {
  private items: string[] = [];
  static get version(): string { return "v2"; }
  static set version(v: string) { console.log("asked to set " + v); }
  get version(): string { return "instance " + Registry.version; }
  add(item: string): void { this.items.push(item); }
  static async load(n: number): Promise<number> { return n * 2; }
  static create(): Registry { const r = new Registry(); r.add("a"); return r; }
  get count(): number { return this.items.length; }
}
Registry.version = "v3";
Registry.version += "!";
console.log(Registry.version);
console.log(Registry.create().version);
console.log(Registry.create().count);
async function run(): Promise<void> {
  const n = await Registry.load(21);
  console.log(n);
}
await run();
//= asked to set v3
//= asked to set v2!
//= v2
//= instance v2
//= 1
//= 42

//# enums statics accessors, static members are static callables of their class
enum Color { Red, Green }
class Gauge {
  private level = 1;
  static zero(): number { return Color.Green - 1; }
  static get unit(): string { return "bar"; }
  get unit(): string { return Gauge.unit + this.level; }
}
console.log(Gauge.zero() + " " + new Gauge().unit);
//= 0 bar1

//# enums statics accessors, static method values share their declaring methods identity
class Base { static op(x: number): number { return x + 1; } }
class Child extends Base {}
class Other<T> { static op(x: number): number { return x * 2; } }
const f = Base.op;
console.log(f === Child.op, f === Other.op);
const used = new Set([f, Other.op]);
console.log(used.has(Child.op), [1, 5].map(Base.op).join(","));
//= true false
//= true 2,6

//# enums statics accessors, static methods and constants are read through the class
class Temperature {
  static readonly FREEZING = 32;
  static readonly SCALE: string = "F";
  static readonly BOILING = Temperature.FREEZING + 180;
  static readonly LABEL = `${Temperature.BOILING}${Temperature.SCALE}`;
  static readonly HOT = !false;
  static readonly HALF = -Temperature.FREEZING / 2;
  degrees: number;
  constructor(degrees: number) { this.degrees = degrees; }
  static fromCelsius(c: number): Temperature { return new Temperature(c * 9 / 5 + Temperature.FREEZING); }
  static between(a: number, b: number): boolean { return a < b; }
  static get range(): number { return Temperature.BOILING - Temperature.FREEZING; }
  isFreezing(): boolean { return !Temperature.between(Temperature.FREEZING, this.degrees); }
}
class Kelvin extends Temperature {
  static offset(): number { return 273; }
}
console.log(Temperature.FREEZING);
console.log(Temperature.SCALE);
console.log(Temperature.BOILING);
console.log(Temperature.LABEL);
console.log(Temperature.HOT);
console.log(Temperature.HALF);
console.log(Temperature.fromCelsius(100).degrees);
console.log(Temperature.range);
console.log(new Temperature(10).isFreezing());
console.log(Kelvin.fromCelsius(0).degrees + Kelvin.offset());
console.log(Kelvin.BOILING);
function fact(n: number): number { return n <= 1 ? 1 : n * fact(n - 1); }
class MathBox {
  static fib(n: number): number { return n < 2 ? n : MathBox.fib(n - 1) + MathBox.fib(n - 2); }
  static twice(f: (x: number) => number, x: number): number { return f(f(x)); }
}
console.log(MathBox.fib(15));
console.log(MathBox.twice((x: number) => x + fact(3), 1));
//= 32
//= F
//= 212
//= 212F
//= true
//= -16
//= 212
//= 180
//= true
//= 305
//= 212
//= 610
//= 13

//# static state, a derived class reaches what does not depend on this
class A {
  static n = 1;
  static who(): string { return "A" + this.n; }
  static plain(): string { return "plain"; }
}
class B extends A {
  static n2 = A.n + 1;
  static override who(): string { return "B" + this.n2 + super.plain(); }
}
console.log(`${A.who()} ${B.who()} ${B.plain()} ${B.n}`);
//= A1 B2plain plain 1

//# static state, a module level let without an initializer holds undefined until assigned
import { mode, configure, current } from "./config.ts";
console.log(`${mode}`);
configure("fast");
console.log(`${mode} ${current()}`);
//@ config.ts
export let mode: string | undefined;
export function configure(m: string): void { mode = m; }
export function current(): string | undefined { return mode; }
//= undefined
//= fast fast

//# static state, a module level let without an initializer holds undefined until assigned
let cache: number | undefined;
const get = () => cache;
console.log(get());
cache = 3;
console.log(get());
//= undefined
//= 3

//# alone static state, a static field read before its class has run traps
function peek(): number { return Config.level; }
console.log(peek());
class Config { static level = 3; }
//^ trap NullDeref: main.ts:1:34: FirstValue of class Config

//# static state, constructors write static state
class Item {
  static made = 0;
  static readonly all: Item[] = [];
  readonly id: number;
  constructor() { Item.made++; this.id = Item.made; Item.all.push(this); }
  static latest(): Item | null { return this.all.length === 0 ? null : this.all[this.all.length - 1]; }
}
console.log(Item.latest() === null);
new Item(); new Item(); const third = new Item();
console.log(Item.made, third.id, Item.latest() === third, Item.all.length);
//= true
//= 3 3 true 3

//# alone static state, other files read and write static state live
import { Counter } from "./counter.ts";
import * as counters from "./counter.ts";
import { report } from "./report.ts";
Counter.bump();
Counter.count += 10;
counters.Counter.bump();
console.log(Counter.count, counters.Counter.count, report());
//@ counter.ts
export class Counter {
  static count = 0;
  static readonly created = Counter.stamp();
  static stamp(): string { return "c" + Counter.count; }
  static bump(): void { Counter.count++; }
}
//@ report.ts
import { Counter } from "./counter.ts";
export function report(): string { return `count=${Counter.count} created=${Counter.created}`; }
//= 12 12 count=12 created=c0

//# alone static state, private static state accessors and tasks
class Thermostat {
  private static celsius = 20;
  static note?: string;
  static get fahrenheit(): number { return Thermostat.celsius * 9 / 5 + 32; }
  static set fahrenheit(f: number) { Thermostat.celsius = (f - 32) * 5 / 9; }
  static async settle(target: number): Promise<number> {
    await Thermostat.pause();
    Thermostat.celsius = target;
    return Thermostat.celsius;
  }
  static async pause(): Promise<void> {}
}
console.log(Thermostat.fahrenheit, Thermostat.note);
Thermostat.fahrenheit = 212;
Thermostat.note = "boiling";
console.log(Thermostat.fahrenheit, Thermostat.note);
console.log(await Thermostat.settle(25), Thermostat.fahrenheit);
//= 68 undefined
//= 212 boiling
//= 25 77

//# alone static state, static blocks and closures in a library file
import { Registry, counter } from "./registry.ts";
import Settings from "./settings.ts";
const next = counter();
next();
Settings.level += next();
console.log(`${Registry.readers.map((read: () => number) => read()).join(",")} ${Registry.total} ${Settings.level}`);
//@ registry.ts
export class Registry {
  static readers: (() => number)[] = [];
  static total = 0;
  static {
    for (let i = 0; i < 3; i++) { Registry.readers.push(() => i * 10); }
    [1, 2].forEach((n: number) => { this.total += n; });
    try { throw new Error("bad"); } catch (e) { if (e instanceof Error) console.log("caught " + e.message); }
  }
}
export function counter(): () => number { let n = 0; return () => { n = n + 1; return n; }; }
//@ settings.ts
export default class Settings { static level = 1; }
//= caught bad
//= 0,10,20 3 3

//# alone static state, static blocks run in the import graphs order
import { Registry } from "./registry.ts";
import "./plugin.ts";
Registry.add("app");
console.log(Registry.names.join(","));
//@ registry.ts
export class Registry {
  static names: string[] = [];
  static { console.log("registry ready"); }
  static add(name: string): void { Registry.names.push(name); }
}
//@ plugin.ts
import { Registry } from "./registry.ts";
Registry.add("plugin");
console.log("plugin registered " + Registry.names.length);
//= registry ready
//= plugin registered 1
//= plugin,app

//# static state, static fields and blocks initialize in source order
class Counter {
  static count = 0;
  static readonly log: string[] = [];
  static next(): number { Counter.count += 1; Counter.log.push("n" + Counter.count); return Counter.count; }
  static { console.log("block " + Counter.count); Counter.count = 10; }
  static readonly first = Counter.next();
  static label = `first ${Counter.first}`;
}
console.log(Counter.count, Counter.first, Counter.label);
Counter.count++;
Counter.count *= 2;
console.log(Counter.next());
console.log(Counter.log.join(","));
//= block 0
//= 11 11 first 11
//= 25
//= n11,n25

//# static state, static fields and module bindings interleave in source order
let a = 1;
class C {
  static b = a + 1;
}
let c = C.b + 1;
function f(): number { return c + C.b + a; }
console.log(f());
//= 6

//# level 3 static state, static fields hold objects arrays and functions
class Point { x: number; y: number; constructor(x: number, y: number) { this.x = x; this.y = y; } }
class Geometry {
  static readonly ORIGIN = new Point(0, 0);
  static points: Point[] = [Geometry.ORIGIN];
  static last: Point | null = null;
  static handler: (p: Point) => string = (p: Point) => `(${p.x}, ${p.y})`;
  static make(): Geometry { return new this(); }
  static remember(p: Point): void { this.last = p; this.points.push(p); }
}
console.log(Geometry.ORIGIN === Geometry.ORIGIN, Geometry.points[0] === Geometry.ORIGIN);
console.log(Geometry.last === null);
Geometry.remember(new Point(3, 4));
if (Geometry.last !== null) console.log(Geometry.last.x + Geometry.last.y);
console.log(Geometry.points.length, Geometry.handler(Geometry.points[1]));
console.log(Geometry.make() instanceof Geometry);
//= true true
//= true
//= 7
//= 2 (3, 4)
//= true

//# static state, this and super in static members are the class and its base
class Base {
  static base = 5;
  static readonly unit = 2;
  static twice(n: number): number { return n * 2; }
  static describe(): string { return `base ${this.base} unit ${this.unit}`; }
  static bump(): void { this.base += 1; }
}
class Derived extends Base {
  static derived = super.twice(Base.base);
  static total(): number { return super.twice(this.derived) + this.base + Derived.base; }
  static { this.derived += 1; }
}
console.log(Derived.derived, Derived.total());
Base.bump();
console.log(`${Base.describe()} ${Derived.base} ${Derived.unit}`);
const make = () => Base.describe();
console.log(make());
//= 11 32
//= base 6 unit 2 6 2
//= base 6 unit 2

//# An enum, `const` or not, is a closed set of named constants
enum Color { Red = 1, Green = 2 }
const enum Mode { A = "a" }
console.log(Color.Red); console.log(Color.Green); console.log(Mode.A);
//= 1
//= 2
//= a

//# Numeric members count up from 0
enum E { A, B, C }
console.log(E.A); console.log(E.B); console.log(E.C);
//= 0
//= 1
//= 2

//# or from the member before
enum E { A = 5, B, C = -2, D }
console.log(E.A); console.log(E.B); console.log(E.C); console.log(E.D);
//= 5
//= 6
//= -2
//= -1

//# level 3 an enum with members of both is the union of a number and a string
enum Mix { No = 0, Yes = "YES", Maybe = 5 }
class Box { held: Mix = Mix.Maybe; }
function show(m: Mix): string {
    switch (m) { case Mix.No: return "no"; case Mix.Yes: return "yes"; case Mix.Maybe: return "maybe"; }
}
const box = new Box();
for (const m of [Mix.No, Mix.Yes, box.held]) console.log(show(m), m, typeof m, m === Mix.Yes);
box.held = Mix.Yes;
const wide: number | string = box.held;
const counts = new Map<Mix, number>([[Mix.No, 1], [Mix.Yes, 2]]);
console.log(wide, counts.get(Mix.Yes), counts.get(Mix.Maybe), Mix[5], Object.values(Mix).join("|"));
//= no 0 number false
//= yes YES string true
//= maybe 5 number false
//= YES 2 undefined Maybe No|Maybe|0|YES|5

//# `+ - * / % ** << >> >>> & | ^ ~`
enum E {
  Base = 4, One = 1,
  Add = Base + One, Sub = Base - One, Mul = Base * 2, Div = Base / 2, Rem = 9 % Base, Pow = Base ** 2,
  Shl = Base << 2, Shr = -4 >> 2, UShr = Base >>> 2, And = 6 & 3, Or = 6 | 1, Xor = 6 ^ 3, Not = ~Base,
}
console.log(E.Add); console.log(E.Sub); console.log(E.Mul); console.log(E.Div); console.log(E.Rem); console.log(E.Pow);
console.log(E.Shl); console.log(E.Shr); console.log(E.UShr); console.log(E.And); console.log(E.Or); console.log(E.Xor); console.log(E.Not);
//= 5
//= 3
//= 8
//= 2
//= 1
//= 16
//= 16
//= -1
//= 1
//= 2
//= 7
//= 5
//= -5

//# parentheses and templates of them
enum N { A = 2, B = (A + 1) * 3 }
enum S { A = "a", B = `${A}b`, C = `item-${N.B}` }
console.log(N.B); console.log(S.C); console.log(S.B);
//= 9
//= item-9
//= ab

//# level 3 In a static method that is called through a derived class, `new this(…)` makes an instance of the derived class
// spec: CMP-HIL-014(1)
class Base {
  static readonly n = 3;
  static make(): Base { return new this(); }
  static read(): number { return this.n; }
}
class Derived extends Base {}
const make = Derived.make;
try { make(); } catch (e) { console.log(e instanceof TypeError); }
console.log(Derived.read(), Derived.make() instanceof Derived);
//= true
//= 3 true

//# an enum can use a literal string as a computed member name
enum E { ["a"] = 1 }
console.log(E.a);
//= 1

//# A member is named by an identifier or a string literal
enum E { A = 1, "two words" = 2 }
console.log(E.A); console.log(E["two words"]);
//= 1
//= 2

//# a constant that holds a member's name is a key
enum E { A }
const k: keyof typeof E = "A";
console.log(E[k]);
//= 0

//# generic statics, another projects generic class static reads its library state
import { Box, count } from "Boxes/box.ts";
console.log(count() + " " + Box.of("next").value + " " + Box.describe());
//@ Boxes/box.ts
export class Box<T> {
  static made: number = 0;
  constructor(readonly value: T) {
    Box.made++;
  }
  static describe(): string {
    return `${Box.made} made`;
  }
  static of<U>(value: U): Box<U> {
    return new Box<U>(value);
  }
}
export function count(): string {
  return Box.of(1).value + " " + Box.describe();
}
//= 1 1 made next 2 made

//# `E.A`
enum E { A = 1 }
console.log(E.A);
//= 1

//# `E["A"]` with a string literal
enum E { A = 1 }
console.log(E["A"]);
//= 1

//# a key computed when the program runs, through the enum and through a value that holds it
enum E { A = 1, B = 2 }
function read(k: keyof typeof E): E { return E[k]; }
const held = E;
const names: (keyof typeof E)[] = ["B", "A"];
for (const name of names) console.log(read(name), held[name]);
//= 2 2
//= 1 1

//# level 3 alone a key that names no member traps, though an assertion says that it does
enum E { A = 1, B = 2 }
const parse = (text: string): E => E[text as keyof typeof E];
parse("C");
//^ trap TypeMismatch

//# level 3 the name of a member by its value: the last member declared with it
enum E { Zero, Five = 5, Uno = 1, One = 1, Half = 0.5, Less = -1, None = 0 / 0 }
let n: number = 5;
console.log(E[0], E[n], E[E.Uno], E[-0], E[0.5], E[-1], E[NaN]);
console.log(E[7] ?? "none", E[7] === undefined, E[7]?.length, E[n]?.length);
//= Zero Five One Zero Half Less None
//= none true undefined 4

//# level 3 alone a value of no member has no name, where the program takes one to be there
enum E { A }
let n: number = 3;
const name: string = E[n];
console.log(name);
//^ trap TypeMismatch: main.ts:3:22: expected String

//# level 4 using a numeric index on an enum alias requires a presence check
enum E { A }
const held = E;
console.log(held[0]);
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.

//# an enum passed, returned, stored and compared is one object
enum Size { Small, Large = 4 }
enum Tag { Hi = "hi" }
class Holder { static readonly kinds = Size; own = Size; }
function largest(sizes: typeof Size): Size { return sizes.Large; }
function same<T>(value: T): T { return value; }
const sizes = Size;
const pack = { Size, tag: Tag, all: [Size, sizes] };
const { Small, Large } = Size;
const known: unknown = Size;
console.log(largest(Size), sizes.Small, same(Size).Large, Holder.kinds.Large, new Holder().own === Size);
console.log(pack.Size === Size, pack.tag.Hi, pack.all[1] === Size, known === Size, known === Tag, typeof Size, Small, Large);
//= 4 0 4 4 true
//= true hi true true false object 0 4

//# level 3 an enum of another project gives its names and lists its values
import { Size } from "Boxes/index.ts";
for (const k of Object.keys(Size)) console.log(k);
console.log(Size[4], Size[Size.Small], Object.values(Size).length);
//@ Boxes/index.ts
export enum Size { Small, Large = 4 }
//= 0
//= 4
//= Small
//= Large
//= Large Small 4

//# an enum of another project is looked up by a computed key
import { Size, Tone as T } from "Boxes/index.ts";
import * as boxes from "Boxes/index.ts";
function size(key: keyof typeof Size): Size { return Size[key]; }
console.log(size("Large"), size("Small") === Size.Small);
for (const key of ["Dark", "Light"] as const) console.log(T[key], boxes.Tone[key], (boxes.Size)["Large"]);
const parse = (text: string): Size | undefined => text === "Small" || text === "Large" ? Size[text] : undefined;
console.log(parse("Large"), parse("None") === undefined);
//@ Boxes/index.ts
export enum Size { Small, Large = 4 }
export enum Tone { Light = "l", Dark = "d" }
//= 4 true
//= d d 4
//= l l 4
//= 4 true

//# level 3 alone a computed key that another project's enum has not
import { Size } from "Boxes/index.ts";
const parse = (text: string): Size => Size[text as keyof typeof Size];
parse("None");
//@ Boxes/index.ts
export enum Size { Small, Large = 4 }
//^ trap TypeMismatch

//# the enum of a function is looked up by a computed key
function f(key: "A" | "B") { enum L { A = 1, B = 2 } return L[key]; }
function g(key: "A" | "B") { enum L { A = "x", B = "y" } const read = () => L[key]; return read(); }
console.log(f("B"), f("A"), g("B"));
//= 2 1 y

//# level 4 a local enum needs checked indexing and explicit key iteration
function f() { enum L { A, B } for (const k in L) console.log(k, Object.keys(L).length, L[1]); return L; }
f();
//! A `for...in` loop is not in Caldril at level 4. Iterate over Object.keys with for of.
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.

//# key iteration visits the names, and for a number its value's too, whole numbers first
enum E { Neg = -1, B = 2, A = 1 }
enum T { X = "x", Y = "y" }
for (const k of Object.keys(E)) { if (k === "2") continue; console.log(k); }
outer: for (const t of Object.keys(T)) for (const k of Object.keys(E)) { if (k === "2") continue outer; if (t === "Y") break outer; console.log(t, k); }
let last = "";
for (last of Object.keys(T)) { }
console.log(last);
//= 1
//= Neg
//= -1
//= B
//= A
//= X 1
//= Y

//# level 3 alone a closure, a yield and an await in the body of a key iteration over an enum
enum T { X = "x", Y = "y" }
const read: (() => string)[] = [];
for (const k of Object.keys(T)) read.push(() => k);
console.log(read.map(f => f()).join());
function* keys(): Generator<string> { for (const k of Object.keys(T)) { const own = k; yield own; yield T[own as keyof typeof T]; } }
console.log([...keys()].join());
async function wait(): Promise<void> { for (const k of Object.keys(T)) { await Promise.resolve(1); console.log(k); } }
await wait();
//= X,Y
//= X,x,Y,y
//= X
//= Y

//# level 3 Object.keys, Object.values and Object.entries list what for…in visits
enum E { A, B = 5 }
enum T { X = "x", Y = "y" }
console.log(Object.keys(E).join(), Object.values(E).join(), Object.keys(T).join());
for (const [key, value] of Object.entries(E)) console.log(key, value, typeof value);
const all: T[] = Object.values(T);
console.log(all.join(), Object.values(E).filter(v => typeof v === "number").length);
//= 0,5,A,B A,B,0,5 X,Y
//= 0 A string
//= 5 B string
//= A 0 number
//= B 5 number
//= x,y 2

//# level 4 an inherited factory cannot pass a number to a narrower constructor
class Base {
  constructor(n: number) {}
  static make(n: number): Base { return new this(n); }
}
class Derived extends Base {
  constructor(readonly literal: 1) { super(literal); }
}
const value = Derived.make(2);
if (value instanceof Derived) {
  const one: 1 = value.literal;
  console.log(one);
}
//! inherited-static-constructor

//# level 2 Refused for defining a class inside a function — local class environment, implicit constructor forwards only base parameters
class Base { constructor(public n: number) {} }
function make(offset: number) {
  class Item extends Base {
    static scale = 3;
    total(): number { return this.n + offset; }
  }
  return Item;
}
const A = make(10);
const B = make(20);
const alias = A;
alias.scale += 2;
const a = new A(A.scale);
console.log(a.total(), new B(B.scale).total(), a instanceof A, a instanceof B, a instanceof Base);
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# level 2 Refused for defining a class inside a function — local class environment, private brands distinguish evaluations
function make(n: number) {
  return class {
    #value = n;
    read(): number { return this.#value; }
    has(x: object): boolean { return #value in x; }
  };
}
const A = make(1);
const B = make(2);
const a = new A();
const b = new B();
console.log(a.read(), b.read(), a.has(new A()), a.has(b), b.has(a));
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# `E` is the union of its members, `E.A` a member
enum E { A = 1, B = 2 }
const a: E.A = E.A;
const u: E.A | E.B = E.B;
const e: E = u;
console.log(a); console.log(e);
//= 1
//= 2

//# `typeof E` and `keyof typeof E` are types
enum E { A = 1, B = 2 }
type Whole = typeof E;
type Names = keyof typeof E;
type One = Whole["A"];
const one: One = E.A;
const n: Names = "B";
if (one === E.A) { console.log(n); }
//= B

//# A numeric literal whose value is a member's is
enum E { A = 1, B = 2 }
const e: E = 2;
console.log(e);
//= 2

//# incrementing a numeric enum value selects the next value
enum E { A = 1, B = 2 }
let e: E = E.A;
e++;
console.log(e);
//= 2

//# A combination of flags (`Flags.A | Flags.B`) is a `number`
enum Flags { A = 1, B = 2 }
const both: number = Flags.A | Flags.B;
console.log(both); console.log(typeof both);
//= 3
//= number

//# A `switch` that covers every member ends its function
enum E { A, B }
function f(e: E): string { switch (e) { case E.A: return "a"; case E.B: return "b"; } }
console.log(f(E.B));
//= b

//# level 3 enums, an assertion checks that a number is a member's value
enum E { A = 1, B = 2 }
const seven: number = 7;
console.log(seven as E);
//^ trap TypeMismatch: main.ts:3:13: expected a value of type E

//# enums, a library exports an enum
import { Color, Mode, name } from "Lib/lib.ts";
console.log(Color.Green, Mode.A, name(Color.Red), name(4));
//@ Lib/lib.ts
export enum Color { Red = 3, Green }
export const enum Mode { A = "a" }
export function name(c: Color): string { return c === Color.Red ? "red" : "green"; }
//= 4 a red green

//# enums, a function reads a member before the declaration is reached
function f(): number { return E.B; }
console.log(f());
enum E { A, B = 7 }
//= 7

//# level 3 the members of an enum as keys of a dictionary, in a pattern and in a loop
enum E { A, B = "b", C = 5 }
type Named = { total: number; [key: string]: number };
const d: Named = { total: 1, [E.B]: 2 };
const key: keyof typeof E = "C"; d[key] = E[key] as number;
console.log(d[E.B], d.C, Object.keys(d).join());
const { [E.B]: viaMember, total } = d; console.log(viaMember, total);
const { A, B: bee } = E; console.log(A, bee);
const byE: Record<E, string> = { [E.A]: "a", [E.B]: "bee", [E.C]: "c" }; console.log(byE[E.B], byE[E.C]);
for (const k of Object.keys(E)) { if (k === "0") continue; console.log(k); }
let out: string = ""; for (out of Object.keys(E)) { } console.log(out);
console.log(Object.keys(E).join(), Object.values(E).length);
function* names() { for (const k of Object.keys(E)) yield k; } console.log([...names()].join());
//= 2 5 total,b,C
//= 2 1
//= 0 b
//= bee c
//= 5
//= A
//= B
//= C
//= C
//= 0,5,A,B,C 5
//= 0,5,A,B,C

//# a value that holds an enum does not list the names by value
enum E { A, B }
const held = E;
for (const k in held) console.log(k);
Object.keys(held);
//! A `for...in` loop is not in Caldril at level 4. Iterate over Object.keys with for of.

//# level 3 A spread of an enum gives its members in the order of their declaration
enum S { A = "a", B = "b" } const o = { x: 1, ...S }; console.log(Object.keys(o).join(), Object.values(o).join());
const d: Record<string, string> = { ...S }; console.log(Object.keys(d).join(), JSON.stringify(d));
enum T { Z = "z", A = "a", M = "m", Q = "q" } const t = { x: "own", ...T }; console.log(Object.keys(t).join()); for (const k of Object.keys(t)) console.log(k);
const r = { ...S, ...T, C: 1 }; console.log(Object.keys(r).join());
const held = T; const c = { ...T }; console.log(Object.keys(c).join(), held.Q); const c2 = { ...held }; console.log(Object.values(c2).join());
function f(): void { const { A, ...rest } = { ...S, last: 2 }; console.log(A, Object.keys(rest).join()); } f();
const one = { q: 0, ...S, B: "over" }; console.log(Object.keys(one).join(";"), Object.values(one).join());
const v: { readonly M: string; readonly A: string } = T; console.log(Object.keys(v).join(), v.M);
namespace N { export enum E { D = "d", C = "c" } } console.log(Object.keys({ ...N.E, b: 1 }).join());
//= x,A,B 1,a,b
//= A,B {"A":"a","B":"b"}
//= x,Z,A,M,Q
//= x
//= Z
//= A
//= M
//= Q
//= A,B,Z,M,Q,C
//= Z,A,M,Q q
//= z,a,m,q
//= a B,last
//= q;A;B 0,a,over
//= Z,A,M,Q m
//= D,C,b

//# level 3 alone A copy of an enum that is seen with fewer members
enum T { Z = "z", A = "a", M = "m" }
const v: { readonly M: string; readonly A: string } = T;
console.log({ ...v }.M);
//^ trap TypeMismatch: This object also has a 'Z', which its type here does not name.

//# A spread of an enum with numbers is refused
enum N { B = 5, A = 1 }
enum Mixed { B = "b", A = 1 }
const o = { x: 1, ...N }, p = { ...Mixed, x: 1 };
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 3 A view of an enum lists the members that its type names
enum N { B = 5, A = 1 } const v: { readonly A: number; readonly B: number } = N; console.log(Object.keys(v).join(), Object.keys({ ...v }).join(), v.A);
//= B,A B,A 1

//# level 3 An enum of a library is a value in another project, and is one object on both sides
import { S, same, self, pick, N, Q } from "Lib/lib.ts";
const m = S; function g(x: typeof S): string { return x.A + x.B; }
console.log(g(S), g(m), same(S), self() === S, m === S, Object.keys({ z: 1, ...S }).join(), pick(S).A);
let k: keyof typeof S = "B"; const o = { S, T: S }, l = [N.E]; const { A, B } = N.E;
console.log(S[k], o.T.A, o.S === o.T, l[0]!.B, A, B, N.E[5], new Map([["k", Q]]).get("k")?.P);
//@ Lib/lib.ts
export enum S { A = "a", B = "b" }
export function same(x: typeof S): boolean { return x === S; } export function self(): typeof S { return S; }
export function pick<T>(x: T): T { return x; }
export namespace N { export enum E { A, B = 5 } }
enum Own { P = "p" } export { Own as Q };
//= ab ab true true true z,A,B a
//= b a true 5 0 5 B p

//# a merged enum retains its namespace on the linked object
import { M } from "Lib/lib.ts"; const e = M; console.log(e.A, e.x);
//@ Lib/lib.ts
export enum M { A = 1 } export namespace M { export const x = 1; }
//= 1 1

//# level 3 a namespace merged into an enum updates existing aliases without creating reverse keys
enum Counter { Initial = 1 }
const alias = Counter;
namespace Counter { export let current = 1; export function bump(): void { current++; } }
Counter.bump();
console.log(alias.current, alias[1], "2" in alias);
//= 2 Initial false
