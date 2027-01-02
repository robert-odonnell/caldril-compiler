//# script helper regression, entry local captures stay local through helper dependencies
const outer = (base: number) => { const inner = () => base + 1; return inner(); }; console.log(outer(6));
//= 7

//# alone script helper regression, local const arrows keep their defaults through aliases and captures
class State { count: number = 0; }
const state = new State();
function next(): number { state.count++; return state.count; }
interface Row { name: string; comment?: string }
function rows(): number {
    const combine = (first: number, second: number = first + next()): number => first * 1000 + second;
    const alias = combine;
    if (alias(next()) !== 1003) return 1;
    if (combine(next(), 9) !== 3009) return 2;
    const nested = (): number => combine(4);
    if (nested() !== 4008) return 3;
    if (state.count !== 4) return 4;
    const row = (name: string, comment?: string): Row => ({ name, comment });
    if (row('a').comment !== undefined) return 5;
    const given = row('b', 'c').comment;
    if (given === undefined || given !== 'c') return 6;
    return 0;
}
async function later(): Promise<number> {
    const row = (name: string, comment?: string): Row => ({ name, comment });
    const given = row('b', 'c').comment;
    return row('a').comment === undefined && given !== undefined && given === 'c' ? 0 : 7;
}
async function main(): Promise<number> {
    const result = rows();
    if (result !== 0) return result;
    return (await later());
}
const result = await main();
if (result !== 0) throw new Error(`unexpected result ${result}`);

//# script helper regression, module arrow defaults use saved earlier arguments and run only when omitted
class State { count: number = 0; }
const state = new State();
function next(): number { state.count++; return state.count; }
const combine = (first: number, second: number = first + next()): number => first * 10 + second;
const alias = combine;
function main(): number {
    if (alias(next()) !== 13) return 1;
    if (combine(next(), 9) !== 39) return 2;
    if (state.count !== 3) return 3;
    return 0;
}
const result = main();
if (result !== 0) throw new Error(`unexpected result ${result}`);

//# script helper regression, private computed constants are visible and initialize once in script order
let n = 0; const read = () => ++n; const first = read(); console.log(first, first, n);
//= 1 1 1

//# script helper regression, private module arrow is callable
const helper = (s: string) => s + "!"; console.log(helper("ok"));
//= ok!

//# shared binding regression, a type parameter binding shares one generic cell
class Point { x: number = 0; }
interface Box<T> { set: (v: T) => void; get: () => T; }
function holder<T>(init: T): Box<T> {
    let current = init;
    return { set: (v: T): void => { current = v; }, get: (): T => current };
}
function main(): number {
    const n = holder<number>(1);
    const s = holder<string>("a");
    const first = new Point();
    const p = holder<Point>(first);
    n.set(8000000000.5);
    s.set("z");
    const second = new Point();
    second.x = 7;
    p.set(second);
    if (n.get() !== 8000000000.5) return 1;
    if (s.get() !== "z") return 2;
    if (p.get() !== second || p.get().x !== 7) return 3;
    if (holder<number>(3).get() !== 3) return 4;
    return 0;
}
const result = main();
if (result !== 0) throw new Error(`unexpected result ${result}`);

//# level 3 shared binding regression, each execution of a declaration is a new location
class Reader { get: () => number; constructor(get: () => number) { this.get = get; } }
function make(depth: number, out: Reader[]): void {
    let level = depth;
    out.push(new Reader(() => level));
    if (depth < 2) make(depth + 1, out);
    level = level * 10;
}
function main(): number {
    const turns: Reader[] = [];
    for (const k of [1, 2, 3]) {
        let v: number = k;
        turns.push(new Reader(() => v));
        v = v * 2;
    }
    if (turns[0].get() !== 2 || turns[2].get() !== 6) return 1;
    const levels: Reader[] = [];
    make(0, levels);
    if (levels[0].get() !== 0 || levels[1].get() !== 10 || levels[2].get() !== 20) return 2;
    let late: number = 0;
    const readLate = () => late;
    const before = readLate();
    late = 5;
    if (before !== 0 || readLate() !== 5) return 3;
    return 0;
}
const result = main();
if (result !== 0) throw new Error(`unexpected result ${result}`);

//# level 3 shared binding regression, loop head and outer bindings have distinct lifetimes
interface Thunk { run: () => number }
function main(): number {
    const lets: Thunk[] = [];
    const vars: Thunk[] = [];
    for (let i: number = 0; i < 4; i++) { lets.push({ run: () => i }); i++; }
    let j = 0;
    for (; j < 3; j++) vars.push({ run: () => j });
    if (lets.length !== 2 || lets[0].run() !== 1 || lets[1].run() !== 3) return 1;
    if (vars[0].run() !== 3 || vars[2].run() !== 3) return 2;
    return 0;
}
const result = main();
if (result !== 0) throw new Error(`unexpected result ${result}`);

//# shared binding regression, type script let shares one location with its closures
function main(): number {
    let n = 1;
    let label = "a";
    const bump = (): number => { n += 10; label += "b"; return n; };
    n += 1;
    const read = (): number => n;
    if (read() !== 2) return 1;
    if (bump() !== 12) return 2;
    if (bump() !== 22 || n !== 22 || read() !== 22) return 3;
    if (label !== "abb") return 4;
    return 0;
}
const result = main();
if (result !== 0) throw new Error(`unexpected result ${result}`);

//# level 3 skipped operand, a read narrowed to absence gives what the variable holds where the place takes it
const show = (a: number | undefined): string => String(a);
const same = (a: unknown, b: unknown): boolean => a === b;
let value: number | undefined;
const refill = (n: number): void => { value = n; };
value = undefined;
console.log(show(value), same(value, undefined));
refill(5);
console.log(show(value), same(value, 5));
const held: { v?: number } = { v: value };
console.log(held.v);
//= undefined true
//= 5 true
//= 5

//# level 3 alone skipped operand, a read narrowed to absence traps where the place takes nothing else
let value: number | undefined;
const refill = (n: number): void => { value = n; };
value = undefined;
refill(5);
const nothing: undefined = value;
console.log(nothing === undefined);
//^ trap TypeMismatch: main.ts:5:28: Unchanged for undefined

//# alone skipped operand, a value outside its narrowed type traps
class A { n = 1; } function f(a: boolean | undefined, v: A | null): number { if (a ?? v === null) { return 0; } return v.n; } console.log(f(false, null));
//^ trap TypeMismatch: main.ts:1:120: expected Class

//# level 3 alone skipped operand, a value outside its narrowed type traps
interface T { k: 0 | 1 } function f(a: boolean | undefined, t: T): 1 { if (a ?? (t.k !== 1)) { return 1; } return t.k; } const r: 1 = f(false, { k: 0 }); console.log(r);
//^ trap TypeMismatch: main.ts:1:115: Unchanged for 1

//# skipped operand, what is assigned anyway runs
class A { n = 1; } function f(a: A | null, b: A | undefined) { if (a) { return a.n; } const x: null = a; if (!b) { const y = b; console.log(y); } return x; } console.log(f(null, undefined));
//= undefined
//= null

//# skipped operand, what is assigned anyway runs
function f(o: { a?: number }): number { let y = 0; let a: number; ({ a = (y = 5) } = o); return y * 10 + a; } console.log(f({ a: 1 }), f({}));
//= 1 55

//# slice three, a closure in a method captures this
class Acc {
  sum: number = 0;
  handler: (n: number) => void;
  constructor() { this.handler = (n) => { this.sum += n; }; }
  adder(): (n: number) => void { return (n) => { this.sum += n * 10; }; }
}
const acc = new Acc();
const add = acc.adder();
add(3);
acc.handler(4);
console.log(acc.sum);
//= 34

//# slice three, a constant closure can call itself through its binding
const fact: (n: number) => number = (n) => n <= 1 ? 1 : n * fact(n - 1);
console.log(fact(10));
//= 3628800

//# slice three, a loop head let is a new binding on each turn
let first: () => number = () => -1;
let last: () => number = () => -1;
for (let i = 0; i < 3; i++) {
  if (i === 0) { first = () => i; }
  last = () => i;
}
console.log(first());
console.log(last());
//= 0
//= 2

//# slice three, closures share the binding not a copy of it
let shared = 1;
const read = (): number => shared;
const bump = (by: number): void => { shared += by; };
bump(5);
console.log(read());
shared = 42;
console.log(read());
console.log(shared);
function capturesParameter(n: number): () => number {
  const reader = () => n;
  n = n * 2;
  return reader;
}
console.log(capturesParameter(4)());
//= 6
//= 42
//= 42
//= 8

//# slice three, each call of a factory gets its own binding
function makeCounter(start: number): () => number {
  let count = start;
  return () => { count += 1; return count; };
}
const a = makeCounter(10);
const b = makeCounter(100);
console.log(a());
console.log(a());
console.log(b());
//= 11
//= 12
//= 101

//# slice three, functions are values and parameters take their types from context
function twice(f: (x: number) => number, x: number): number { return f(f(x)); }
function inc(x: number): number { return x + 1; }
console.log(twice(inc, 5));
console.log(twice((x) => x * 3, 2));
console.log(twice(x => x - 1, 0));
const named: (x: number) => number = inc;
console.log(named(41));
const outer = (x: number) => (y: number) => (z: number) => x + y + z;
console.log(outer(1)(2)(3));
const block = function (s: string): string { return s + s; };
console.log(block("ab"));
//= 7
//= 18
//= -2
//= 42
//= 6
//= abab

//# slice two, a class without a constructor takes its bases parameters
class Base {
  tag: string;
  constructor(tag: string) { this.tag = tag; }
}
class Derived extends Base {
  extra: number = 3;
}
const d = new Derived("t");
console.log(d.tag + d.extra);
//= t3

//# slice two, fields keep their state and super calls the base implementation
class Shape {
  protected readonly name: string;
  private count: number = 0;
  constructor(name: string) { this.name = name; }
  area(): number { return 0; }
  describe(): string {
    this.count += 1;
    return this.name + " #" + this.count;
  }
}
class Circle extends Shape {
  radius: number;
  constructor(radius: number) {
    super("circle");
    this.radius = radius;
  }
  override area(): number { return 3 * this.radius * this.radius; }
}
class Square extends Shape {
  side: number = 2;
  override area(): number { return this.side * this.side; }
  override describe(): string { return "square: " + super.describe(); }
}const c = new Circle(2);
const s: Shape = new Square("sq");
console.log(c.describe());
console.log(c.describe());
console.log(s.describe());
c.radius = 10;
const alias: Shape = c;
console.log(alias.area());
//= circle #1
//= circle #2
//= square: sq #1
//= 300

//# slice two, fields of every kind and objects in fields
class Item {
  label: string;
  weight: number;
  done: boolean = false;
  constructor(label: string, weight: number) {
    this.label = label;
    this.weight = weight;
  }
}
class Pair {
  left: Item;
  right: Item;
  constructor(left: Item, right: Item) { this.left = left; this.right = right; }
}
const pair = new Pair(new Item("head", 1.5), new Item("tail", 2.25));
pair.left.done = true;
console.log(pair.left.label + " " + pair.left.weight + " " + pair.left.done);
console.log(pair.right.label + " " + pair.right.weight + " " + pair.right.done);
const right = pair.right;
right.weight *= 2;
console.log(pair.right.weight);
pair.right = pair.left;
console.log(pair.right === pair.left);
//= head 1.5 true
//= tail 2.25 false
//= 4.5
//= true

//# slice two, instance of tests the runtime class and equality is identity
class Shape {
  protected readonly name: string;
  private count: number = 0;
  constructor(name: string) { this.name = name; }
  area(): number { return 0; }
  describe(): string {
    this.count += 1;
    return this.name + " #" + this.count;
  }
}
class Circle extends Shape {
  radius: number;
  constructor(radius: number) {
    super("circle");
    this.radius = radius;
  }
  override area(): number { return 3 * this.radius * this.radius; }
}
class Square extends Shape {
  side: number = 2;
  override area(): number { return this.side * this.side; }
  override describe(): string { return "square: " + super.describe(); }
}const c = new Circle(2);
const s: Shape = new Square("sq");
console.log(s instanceof Square);
console.log(s instanceof Circle);
console.log(c instanceof Shape);
const same: Shape = c;
console.log(same === c);
console.log(same === s);
console.log(new Circle(1) === new Circle(1));
//= true
//= false
//= true
//= true
//= false
//= false

//# slice two, methods dispatch virtually through the base type
class Shape {
  protected readonly name: string;
  private count: number = 0;
  constructor(name: string) { this.name = name; }
  area(): number { return 0; }
  describe(): string {
    this.count += 1;
    return this.name + " #" + this.count;
  }
}
class Circle extends Shape {
  radius: number;
  constructor(radius: number) {
    super("circle");
    this.radius = radius;
  }
  override area(): number { return 3 * this.radius * this.radius; }
}
class Square extends Shape {
  side: number = 2;
  override area(): number { return this.side * this.side; }
  override describe(): string { return "square: " + super.describe(); }
}function total(a: Shape, b: Shape): number { return a.area() + b.area(); }
const c = new Circle(2);
const s: Shape = new Square("sq");
console.log(c.area());
console.log(s.area());
console.log(total(c, s));
//= 12
//= 4
//= 16

//# slice two, strings join formatted numbers and booleans
const n = 2.5;
console.log("n=" + n);
console.log(1 + "x" + true);
console.log(1 + 2 + "x");
console.log("" + 1e21 + " " + (0.1 + 0.2));
//= n=2.5
//= 1xtrue
//= 3x
//= 1e+21 0.30000000000000004

//# level 3 source slice regression, array slice takes start and end positions with source clamping
function same(actual: number[], expected: number[]): boolean {
    if (actual.length !== expected.length) return false;
    for (let index = 0; index < actual.length; index++) if (actual[index] !== expected[index]) return false;
    return true;
}
function main(): number {
    const xs: number[] = [10, 20, 30, 40, 50];
    if (!same(xs.slice(1, 3), [20, 30])) return 1;
    if (!same(xs.slice(2), [30, 40, 50])) return 2;
    if (!same(xs.slice(-2), [40, 50])) return 3;
    if (!same(xs.slice(1, -1), [20, 30, 40])) return 4;
    if (!same(xs.slice(3, 1), [])) return 5;
    if (!same(xs.slice(-9, 99), xs)) return 6;
    if (!same(xs.slice(1.9, 3.9), [20, 30])) return 7;
    const nan = 0 / 0;
    if (!same(xs.slice(nan), xs)) return 8;
    const copy = xs.slice();
    copy[0] = 99;
    if (xs[0] !== 10 || copy.length !== 5) return 9;
    const start: number = 4;
    if (!same(xs.slice(start), [50])) return 10;
    return 0;
}
const result = main();
if (result !== 0) throw new Error(`unexpected result ${result}`);

//# source slice regression, reduce without initial starts from the first element and rejects empty
interface Area { name: string; size: number }
function area(name: string, size: number): Area { return { name, size }; }
function main(): number {
    const seen: string[] = [];
    const areas = [area('a', 2), area('b', 5), area('c', 5), area('d', 1)];
    const largest = areas.reduce((best: Area, next: Area): Area => {
        seen.push(best.name + next.name);
        return next.size > best.size ? next : best;
    });
    if (largest.name !== 'b') return 1;
    if (seen.join(',') !== 'ab,bc,bd') return 2;
    const one = [area('x', 1)];
    if (one.reduce((l: Area, r: Area): Area => r).name !== 'x') return 3;
    const empty: Area[] = [];
    try { empty.reduce((l: Area, r: Area): Area => r); } catch { return 0; }
    return 4;
}
const result = main();
if (result !== 0) throw new Error(`unexpected result ${result}`);

//# string choice regression, choices use string runtime and checked subset assignments
type Unit = 'mm' | 'deg' | 'none';
function label(unit: Unit = 'mm'): string { return unit; }
function main(): number {
    const inferred = 'mm';
    const fromInferred: Unit = inferred;
    const narrow: 'mm' = 'mm';
    const unit: Unit = narrow;
    if (fromInferred.length === 2 && unit === 'mm' && label() === label(narrow)) return 7;
    return 2;
}
const result = main();
if (result !== 7) throw new Error(`unexpected result ${result}`);

//# level 3 string choice regression, nullable choice fields and generic arrays preserve their values
type Unit = 'mm' | 'deg';
interface Setting { readonly unit: Unit | null; }
function identity<T>(value: T): T { return value; }
function main(): number {
    const absent: Setting = {unit: null};
    const present: Setting = {unit: 'deg'};
    const values: Unit[] = ['mm', identity<Unit>('deg')];
    if (absent.unit === null && present.unit! === values[1]) return present.unit!.length;
    return 0;
}
const result = main();
if (result !== 3) throw new Error(`unexpected result ${result}`);

//# string conversion regression, user string functions keep their meaning
export {};
function String(value: number): string { return 'local'; }
function main(): number { return String(1.25) === 'local' ? 0 : 1; }
const result = main();
if (result !== 0) throw new Error(`unexpected result ${result}`);

//# level 3 string method regression, part can search bearing names split and pad the output
interface Bearing { name: string; }
function part(bearing: Bearing, name: string): string {
    if (!bearing.name.includes(name)) return 'missing';
    const pieces = bearing.name.split('-');
    return pieces[1].padStart(4, '0');
}
function main(): number {
    console.log(part({ name: 'bearing-42' }, 'bearing'));
    return 0;
}
const result = main();
if (result !== 0) throw new Error(`unexpected result ${result}`);
//= 0042

//# subset guide, every pattern compiles and runs
class Stack<T> {
  private items: T[] = [];
  push(item: T): void { this.items.push(item); }
  pop(): T | undefined { return this.items.pop(); }
  get size(): number { return this.items.length; }
}

function largest<T>(xs: readonly T[], key: (x: T) => number): T | undefined {
  let best: T | undefined = undefined;
  let bestKey = -Infinity;
  for (const x of xs) {
    const k = key(x);
    if (k > bestKey) { best = x; bestKey = k; }
  }
  return best;
}

const s = new Stack<string>();
s.push("a");
s.push("b");
console.log(s.size, s.pop() ?? "", largest([3, 9, 4], x => x) ?? 0);
//= 2 b 9

//# level 4 Copying unknown fields and reading an unchecked dictionary key require proof
// spec: CMP-HIL-005(7), CMP-HIL-006(1)
interface Part { id: string; length: number }

function write(parts: readonly Part[]): string {
  const rows: Record<string, JsonValue>[] = parts.map(p => ({ id: p.id, length: p.length }));
  return JSON.stringify(rows);
}

function read(text: string): Record<string, number> {
  const lengths: Record<string, number> = {};
  const value: unknown = JSON.parse(text);
  if (value === null || typeof value !== "object" || Array.isArray(value)) throw new Error("an object is expected");
  for (const key of Object.keys(value)) {
    const length: unknown = Object.entries(value).find(([name]) => name === key)?.[1];
    if (typeof length === "number") lengths[key] = length;
  }
  return lengths;
}

const lengths = read("{\"bolt\": 20, \"nut\": 5, \"note\": \"spare\"}");
const { nut, ...kept } = lengths;
console.log(nut, JSON.stringify(kept), Object.keys(kept).length, write([{ id: "r1", length: 10 }]));
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Destructuring a property that might be absent is not in Caldril at level 4. Give the binding a default value, as in const { price = 0 } = prices.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 3 Read the numeric JSON entries and copy the remaining dictionary fields
// spec: CMP-HIL-005(7), CMP-HIL-006(1)
interface Part { id: string; length: number }

function write(parts: readonly Part[]): string {
  const rows: Record<string, JsonValue>[] = parts.map(p => ({ id: p.id, length: p.length }));
  return JSON.stringify(rows);
}

function read(text: string): Record<string, number> {
  const lengths: Record<string, number> = {};
  const value: unknown = JSON.parse(text);
  if (value === null || typeof value !== "object" || Array.isArray(value)) throw new Error("an object is expected");
  for (const key of Object.keys(value)) {
    const length: unknown = Object.entries(value).find(([name]) => name === key)?.[1];
    if (typeof length === "number") lengths[key] = length;
  }
  return lengths;
}

const lengths = read("{\"bolt\": 20, \"nut\": 5, \"note\": \"spare\"}");
const { nut, ...kept } = lengths;
console.log(JSON.stringify(kept), Object.keys(kept).length, write([{ id: "r1", length: 10 }]));
//= {"bolt":20} 1 [{"id":"r1","length":10}]

//# syntax regression, a generic call preserves its type arguments
function first<A,B>(a: A, b: B): A { return a; }
console.log(first<number,string>(7, "two"));
//= 7

//# syntax regression, statements end at a line break without a semicolon
const n = 2
const m = n + 1
console.log(m)
//= 3

//# token factory conversion, generic literal method captures this and applies its bound
interface Reader { prefix:string; read<T extends {name:string}>(v:T): string; }
const reader: Reader = {
  prefix: "#",
  read<U extends {name:string}>(v:U): string { return this.prefix + v.name; }
};
class Named { name = "box"; }
console.log(reader.read(new Named()));
console.log(reader.read === reader.read);
//= #box
//= true

//# token factory conversion, generic method invokes the declared nullable result abi
interface Maybe { get<T>(v:T, keep:boolean):T | undefined; }
class Impl { get<T>(v:T, keep:boolean):T | undefined { return keep ? v : undefined; } }
function use(m:Maybe):void {
  console.log(`${m.get("ok",true) ?? "no"} ${m.get(1,false) ?? 2}`);
}
use(new Impl());
//= ok 2

//# level 3 token factory conversion, generic structural method binds its receiver and dispatches overrides
interface Resolver { resolve<T>(left: T, right: T): T; }
class First { resolve<T>(a: T, b: T): T { return a; } }
class Last extends First { override resolve<U>(a: U, b: U): U { return b; } }
function read(resolver: Resolver): void {
  console.log(resolver.resolve(1, 2));
  const { resolve } = resolver;
  console.log(resolve<string>("a", "b"));
}
read(new First());
read(new Last());
//= 1
//= a
//= 2
//= b

//# token factory conversion, linked structural method uses its providers bound receiver
import { resolver } from "Resolvers/resolver.ts";
const r = resolver();
console.log(r.pick(1,2));
console.log(r.pick("a","b"));
//@ Resolvers/resolver.ts
export interface Resolver { pick<T>(a:T,b:T):T; }
class Last { pick<T>(a:T,b:T):T { return b; } }
export function resolver():Resolver { return new Last(); }
//= 2
//= b

//# token factory conversion, optional generic method skips the absent call
interface Reader { echo?<T>(value:T):T; }
class Present { echo<T>(value:T):T { return value; } }
let calls = 0;
function next():number { calls++; return calls; }
function read(r:Reader):void { console.log(r.echo?.(next()) ?? 9); }
const absent:Reader = {};
read(absent);
read(new Present());
console.log(calls);
//= 9
//= 1
//= 1

//# level 3 token factory conversion, token fixes representation for fresh factory result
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
const prefix = "to ";
const result = register(token, () => ({ send: (to) => prefix + to }));
console.log(`${result.send("A")} ${token.value.send("B")} ${token.value === result}`);
//= to A to B true

//# type query regression, async function return type is the task type
async function value(): Promise<number> { return 8; }
async function main(): Promise<number> { const task: ReturnType<typeof value> = value(); return await task; }
const result = await main();
if (result !== 8) throw new Error(`unexpected result ${result}`);

//# type query regression, concrete type queries and indexed fields preserve their types
interface Item { readonly value: number; readonly label: string; }
const initial: Item = {value: 3, label: "ok"};
type Factory = typeof make;
type Value = Item['value'];
function make(value: Value): Item { return {value, label: "made"}; }
function main(): number {
    const copy: typeof initial = initial;
    const factory: Factory = make;
    const result: ReturnType<Factory> = factory(4);
    return (copy.value + result.value) as number;
}
const result = main();
if (result !== 7) throw new Error(`unexpected result ${result}`);

//# undefined regression, compound guards narrow both values and short circuit operands
interface Pt { z: number; }
function both(a: Pt | undefined, b: Pt | undefined): number {
  if (a === undefined || b === undefined) return 0;
  return a.z + b.z;
}
function inverted(a: Pt | undefined, b: Pt | undefined): number {
  const present = a !== undefined && b !== undefined;
  if (!present) return 0;
  return a.z + b.z;
}
function short(a: Pt | undefined): boolean {
  return a !== undefined && a.z > 0;
}
function main(): number {
  const pt: Pt = {z: 4};
  if (short(undefined) || !short(pt)) return 1;
  return (both(pt, pt) + both(pt, undefined) + inverted(pt, pt) + inverted(undefined, pt)) as number;
}
const result = main();
if (result !== 16) throw new Error(`unexpected result ${result}`);

//# level 3 undefined regression, optional chains skip keys and defined scalars unbox
class Counter { count: number = 0; }
function key(counter: Counter): number { counter.count++; return 0; }
function check(values: number[] | undefined, counter: Counter): number {
    return values?.[key(counter)] ?? 8;
}
function require(value: number | undefined): number { return value!; }
function main(): number {
    const counter = new Counter();
    const first = check(undefined, counter);
    const second = check([4], counter);
    return (first + second + require(3) + counter.count) as number;
}
const result = main();
if (result !== 16) throw new Error(`unexpected result ${result}`);

//# level 3 undefined regression, optional fields default to undefined and allow typed present values
interface Point { readonly x: number; }
interface Shape { readonly point?: Point; readonly count?: number; }
class Box { count?: number; }
function main(): number {
    const absent: Shape = {};
    const present: Shape = {point: {x: 4}, count: 3};
    const box = new Box();
    if (typeof absent.point !== 'undefined' || box.count !== undefined) return 1;
    return ((absent.count ?? 8) + present.point!.x + present.count!) as number;
}
const result = main();
if (result !== 15) throw new Error(`unexpected result ${result}`);

//# undefined regression, strict undefined guards narrow and loose equality tests both absent values
function value(input: number | undefined): number {
    const defined = input !== undefined;
    return defined ? input : 6;
}
function nullish(input: number | null | undefined): boolean { return input == null; }
console.log(nullish(undefined), nullish(null), nullish(1), undefined == null, undefined != null);
console.log(value(undefined) + value(7));
//= true true false true false
//= 13

//# undefined regression, undefined remains distinct from null and optional access returns undefined
interface Expr { readonly value: number; }
function given(input: Expr | number | undefined, fallback: number): number {
    return typeof input === "object" ? input.value : fallback;
}
function read(input?: Expr): number { return input?.value ?? 7; }
function absent(): Expr | undefined { return undefined; }
const expression: Expr = { value: 9 };
const missing = absent();
console.log(typeof undefined, typeof null, missing !== undefined, undefined === null, typeof missing?.value);
console.log(given(undefined, 5) + given(expression, 0) + read() + read(expression));
//= undefined object false false undefined
//= 30

//# union construction regression, string literal alternatives form one choice beside records
type Value = "left" | "right" | { x: number }; function read(v: Value): string { return typeof v === "string" ? v : String(v.x); }
console.log(read("left")); console.log(read({x:3}));
//= left
//= 3

//# union construction regression, tagged objects can be passed as union members
type Shape = { kind: "x"; x: number } | { kind: "y"; y: number };
function read(s: Shape): number { return s.kind === "x" ? s.x : s.y; }
console.log(read({kind:"x",x:2}), read({kind:"y",y:3}));
//= 2 3

//# union field regression, common field read preserves each alternatives value
type Value = {kind: "s"; data: string} | {kind: "n"; data: number}; function get(v: Value): string | number { return v.data; }
console.log(get({kind:"s",data:"x"})); console.log(get({kind:"n",data:4}));
//= x
//= 4

//# union field regression, common fields dispatch once and literal discriminants narrow variants
interface Line {type: 'line'; id: string; length: number;}
interface Circle {type: 'circle'; id: string; radius: number;}
class Counter {count: number = 0;}
function next(counter: Counter, value: Line | Circle): Line | Circle {counter.count++; return value;}
function measure(value: Line | Circle): number {
  const line = value.type === 'line';
  if (!line) return value.radius;
  else return value.length;
}
function reverse(value: Line | Circle): number {
  return 'circle' !== value.type ? value.length : value.radius;
}
function continued(value: Line | Circle): number {
  if (value.type !== 'line') return 0;
  return value.length;
}
function main(): number {
  const line: Line = {type: 'line', id: 'abc', length: 4};
  const circle: Circle = {type: 'circle', id: 'z', radius: 5};
  const counter = new Counter();
  const id = next(counter, line).id;
  return (id.length + counter.count + measure(line) + measure(circle) + reverse(circle) + continued(line) + continued(circle)) as number;
}
const result = main();
if (result !== 22) throw new Error(`unexpected result ${result}`);

//# union regression, branch guard retains reference identity and narrowing stays scoped
class Sketch { count: number = 1; }
interface Outlined { readonly sketch: Sketch; readonly outline: string; }
function take(drawn: Sketch | Outlined): Sketch {
    if ('outline' in drawn) { drawn.sketch.count = 9; return drawn.sketch; }
    else { return drawn; }
}
function main(): number {
    const sketch = new Sketch();
    const outlined: Outlined = {sketch, outline: 'profile'};
    const returned = take(outlined);
    if (returned === sketch && take(sketch) === sketch) return sketch.count as number;
    return 0;
}
const result = main();
if (result !== 9) throw new Error(`unexpected result ${result}`);

//# union regression, discriminated literal selects its unique checked record arm
interface Sketch { type: 'sketch'; id: string; }
interface Extrude { type: 'extrude'; id: string; distance: number; }
function read(value: Sketch | Extrude): number {
  if ('distance' in value) return value.distance;
  else return value.id.length;
}
function main(): number { return (read({type:'sketch',id:'abc'}) + read({type:'extrude',id:'e',distance:4})) as number; }
const result = main();
if (result !== 7) throw new Error(`unexpected result ${result}`);

//# union regression, type of negation preserves wide ids and null uses object category
interface Box { readonly value: bigint; }
function id(input: bigint | Box): bigint {
    const boxed = typeof input !== "bigint";
    return boxed ? input.value : input;
}
function category(input: number | Box | null): string { return typeof input; }
const large = 9007199254740993n;
const box: Box = { value: large };
console.log(id(large) === large, id(box) === large, category(null), category(3), category(box));
//= true true object number object

//# union regression, type of union checks concrete boxes and narrows each category
interface Expr { readonly value: number; }
function value(input: number | string | boolean | Expr): number {
    const numeric = typeof input === 'number';
    if (numeric) return input + 1;
    else if (typeof input === 'string') return input.length;
    else if ('boolean' === typeof input) return input ? 3 : 0;
    else return input.value;
}
function main(): number {
    const expression: Expr = {value: 9};
    return (value(4) + value('abcd') + value(true) + value(expression)) as number;
}
const result = main();
if (result !== 21) throw new Error(`unexpected result ${result}`);

//# union template regression, map and flat map instantiate over a record union
interface A { readonly kind: 'a'; readonly x: number; }
interface B { readonly kind: 'b'; readonly y: string; }
type U = A | B;
function pick(i: number): U { return i % 2 === 0 ? { kind: 'a', x: i } : { kind: 'b', y: 'b' }; }
function main(): number {
  const xs: number[] = [1, 2, 3, 4];
  const us: U[] = xs.map((i) => pick(i));
  const kinds = us.map((u) => u.kind);
  const flat: U[] = us.flatMap((u) => [u, u]);
  let n = 0;
  for (const u of us) { if (u.kind === 'a') n += u.x; }
  return (n + flat.length + kinds.length) as number;
}
const result = main();
if (result !== 18) throw new Error(`unexpected result ${result}`);

//# union template regression, undefined string and task shapes instantiate over a union
interface A { readonly kind: 'a'; readonly x: number; }
interface B { readonly kind: 'b'; readonly y: string; }
type U = A | B;
type S = string | A | B;
function pick(i: number): U { return i % 2 === 0 ? { kind: 'a', x: i } : { kind: 'b', y: 'b' }; }
function pickS(i: number): S { if (i > 2) return 'big'; return pick(i); }
async function later(i: number): Promise<U> { return pick(i); }
async function main(): Promise<number> {
  const xs: number[] = [1, 2, 3, 4];
  const us: U[] = xs.map((i) => pick(i));
  const maybe: (A | undefined)[] = us.map((u) => (u.kind === 'a' ? u : undefined));
  let n = 0;
  for (const m of maybe) { if (m !== undefined) n += m.x; }
  const nested: U[][] = us.map((u) => [u, u]);
  const flat: U[] = nested.flat();
  const onlyA: U[] = us.filter((u) => u.kind === 'a');
  const anyB = us.some((u) => u.kind === 'b');
  const ss: S[] = xs.map((i) => pickS(i));
  const labels = ss.map((s) => (typeof s === 'string' ? s : s.kind));
  const w: U = (await later(3));
  const fromTasks: U[] = [(await later(2)), (await later(4))];
  console.log(`${n} ${flat.length} ${onlyA.length} ${anyB} ${labels.join(',')} ${fromTasks.length} ${w.kind}`);
  return 0;
}
const result = await main();
if (result !== 0) throw new Error(`unexpected result ${result}`);
//= 6 8 2 true b,a,big,big 2 b

//# unknown uses, a caught error is written
class Code { constructor(readonly n: number) {} toString(): string { return "code " + this.n; } }
class Silent { constructor(readonly n: number) {} }
class Hidden { private toString(): string { return "h"; } show(): string { return this.toString(); } }
class Failure extends Error { constructor(message: string) { super(message); this.name = "Failure"; } }
class Own extends Error { override toString(): string { return "own"; } }
class Box<T> { constructor(readonly value: T) {} toString(radix?: number): string { return `box ${String(this.value as unknown)}`; } }
const message = (e: unknown): string => e instanceof Error ? e.message : String(e);
try { try { throw new Code(1); } catch (e) { throw new Error(`outer: ${e}`, { cause: e }); } } catch (e) { if (e instanceof Error) console.log(e.message, e.cause); }
//= outer: code 1 code 1

//# alone unknown uses, a caught error is written
class Code { constructor(readonly n: number) {} toString(): string { return "code " + this.n; } }
class Silent { constructor(readonly n: number) {} }
class Hidden { private toString(): string { return "h"; } show(): string { return this.toString(); } }
class Failure extends Error { constructor(message: string) { super(message); this.name = "Failure"; } }
class Own extends Error { override toString(): string { return "own"; } }
class Box<T> { constructor(readonly value: T) {} toString(radix?: number): string { return `box ${String(this.value as unknown)}`; } }
const message = (e: unknown): string => e instanceof Error ? e.message : String(e);
async function f(): Promise<void> { for (const r of await Promise.allSettled([Promise.reject(new Error("z"))])) if (r.status === "rejected") console.log(r.reason instanceof Error ? r.reason.message : String(r.reason), `${r.reason}`); } await f();
//= z Error: z

//# level 2 Refused for accessing an object through `any` or `unknown` — unknown uses, an error is read through readonly members
class Code { constructor(readonly n: number) {} toString(): string { return "code " + this.n; } }
class Silent { constructor(readonly n: number) {} }
class Hidden { private toString(): string { return "h"; } show(): string { return this.toString(); } }
class Failure extends Error { constructor(message: string) { super(message); this.name = "Failure"; } }
class Own extends Error { override toString(): string { return "own"; } }
class Box<T> { constructor(readonly value: T) {} toString(radix?: number): string { return `box ${String(this.value as unknown)}`; } }
const message = (e: unknown): string => e instanceof Error ? e.message : String(e);
try { throw new Failure("m"); } catch (e: any) { const x: { readonly message?: string; readonly name?: string } = e; console.log(x.message, x.name); }
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.

//# level 2 Refused for accessing an object through `any` or `unknown` — unknown uses, an error is read through readonly members
class Code { constructor(readonly n: number) {} toString(): string { return "code " + this.n; } }
class Silent { constructor(readonly n: number) {} }
class Hidden { private toString(): string { return "h"; } show(): string { return this.toString(); } }
class Failure extends Error { constructor(message: string) { super(message); this.name = "Failure"; } }
class Own extends Error { override toString(): string { return "own"; } }
class Box<T> { constructor(readonly value: T) {} toString(radix?: number): string { return `box ${String(this.value as unknown)}`; } }
const message = (e: unknown): string => e instanceof Error ? e.message : String(e);
const u: unknown = { code: 1 }; console.log((u as { readonly message?: string; readonly code: number }).message ?? "none");
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.

//# unknown uses, an unknown has the text of what it holds
class Code { constructor(readonly n: number) {} toString(): string { return "code " + this.n; } }
class Silent { constructor(readonly n: number) {} }
class Hidden { private toString(): string { return "h"; } show(): string { return this.toString(); } }
class Failure extends Error { constructor(message: string) { super(message); this.name = "Failure"; } }
class Own extends Error { override toString(): string { return "own"; } }
class Box<T> { constructor(readonly value: T) {} toString(radix?: number): string { return `box ${String(this.value as unknown)}`; } }
const message = (e: unknown): string => e instanceof Error ? e.message : String(e);
const xs: any[] = [1, "a"]; for (const x of xs) console.log(x, `${x}`, String.raw`${x}`); const text = String; console.log(text(xs[0]));
//= 1 1 1
//= a a a
//= 1

//# unknown uses, an unknown has the text of what it holds
class Code { constructor(readonly n: number) {} toString(): string { return "code " + this.n; } }
class Silent { constructor(readonly n: number) {} }
class Hidden { private toString(): string { return "h"; } show(): string { return this.toString(); } }
class Failure extends Error { constructor(message: string) { super(message); this.name = "Failure"; } }
class Own extends Error { override toString(): string { return "own"; } }
class Box<T> { constructor(readonly value: T) {} toString(radix?: number): string { return `box ${String(this.value as unknown)}`; } }
const message = (e: unknown): string => e instanceof Error ? e.message : String(e);
const xs: unknown[] = [1, "a", null, undefined, 2n, false, new Code(1), new Box<string>("b"), { toString: () => "lit" }, /a/g]; console.log(...xs); console.log(xs.map(String).join("|")); console.log(xs.join());
//= 1 a null undefined 2n false code 1 box b lit /a/g
//= 1|a|null|undefined|2|false|code 1|box b|lit|/a/g
//= 1,a,,,2,false,code 1,box b,lit,/a/g

//# unknown uses, console writes the text an object declares
class Code { constructor(readonly n: number) {} toString(): string { return "code " + this.n; } }
class Silent { constructor(readonly n: number) {} }
class Hidden { private toString(): string { return "h"; } show(): string { return this.toString(); } }
class Failure extends Error { constructor(message: string) { super(message); this.name = "Failure"; } }
class Own extends Error { override toString(): string { return "own"; } }
class Box<T> { constructor(readonly value: T) {} toString(radix?: number): string { return `box ${String(this.value as unknown)}`; } }
const message = (e: unknown): string => e instanceof Error ? e.message : String(e);
class G { toString<T>(x?: T): string { return "g"; } } const xs: (number | G)[] = [new G(), 1]; const u: unknown = xs[0]; console.log(xs.map(String).join(), [new G()].map(String).join(), u, new G());
//= g,1 g g g

//# unknown uses, console writes the text an object declares
class Code { constructor(readonly n: number) {} toString(): string { return "code " + this.n; } }
class Silent { constructor(readonly n: number) {} }
class Hidden { private toString(): string { return "h"; } show(): string { return this.toString(); } }
class Failure extends Error { constructor(message: string) { super(message); this.name = "Failure"; } }
class Own extends Error { override toString(): string { return "own"; } }
class Box<T> { constructor(readonly value: T) {} toString(radix?: number): string { return `box ${String(this.value as unknown)}`; } }
const message = (e: unknown): string => e instanceof Error ? e.message : String(e);
const xs: (Error | string)[] = [new Error("a"), "s"]; console.log(...xs, new Box<number>(1), { toString: () => "lit" }, /a/g);
//= Error: a s box 1 lit /a/g

//# level 3 unknown uses, in asks an object
class Code { constructor(readonly n: number) {} toString(): string { return "code " + this.n; } }
class Silent { constructor(readonly n: number) {} }
class Hidden { private toString(): string { return "h"; } show(): string { return this.toString(); } }
class Failure extends Error { constructor(message: string) { super(message); this.name = "Failure"; } }
class Own extends Error { override toString(): string { return "own"; } }
class Box<T> { constructor(readonly value: T) {} toString(radix?: number): string { return `box ${String(this.value as unknown)}`; } }
const message = (e: unknown): string => e instanceof Error ? e.message : String(e);
function hasA(x: unknown): x is { readonly a: number } { return typeof x === "object" && x !== null && "a" in x && typeof x.a === "number"; } for (const v of [{ a: 1 }, { a: "s" }, { b: 1 }] as unknown[]) if (hasA(v)) console.log(v.a); else console.log("not");
//= 1
//= not
//= not

//# unknown uses, in asks an object
class Code { constructor(readonly n: number) {} toString(): string { return "code " + this.n; } }
class Silent { constructor(readonly n: number) {} }
class Hidden { private toString(): string { return "h"; } show(): string { return this.toString(); } }
class Failure extends Error { constructor(message: string) { super(message); this.name = "Failure"; } }
class Own extends Error { override toString(): string { return "own"; } }
class Box<T> { constructor(readonly value: T) {} toString(radix?: number): string { return `box ${String(this.value as unknown)}`; } }
const message = (e: unknown): string => e instanceof Error ? e.message : String(e);
class A { get g(): number { return 1; } f?: string; static s = 1; } const o: object = new A(); console.log("g" in o, "f" in o, "z" in o, "s" in o); const b: object = new Box<number>(1); if ("value" in b) { const { value } = b; console.log(value, b["value"]); }
//= true true false false
//= 1 1

//# unknown uses, in never guesses between projects
import { coded } from "Fail/fail.ts"; const e = coded(); console.log(e); if (typeof e === "object" && e !== null && "message" in e) console.log(e.message);
//@ Fail/fail.ts
export class Coded extends Error { constructor(readonly code: string) { super("c"); } }
export function coded(): unknown { return new Coded("E1"); }
//= Error: c
//= c

//# A membership test sees a field through an object view.
import { coded } from "Fail/fail.ts"; const e = coded(); if (typeof e === "object" && e !== null) console.log("code" in e);
//@ Fail/fail.ts
export class Coded extends Error { constructor(readonly code: string) { super("c"); } }
export function coded(): unknown { return new Coded("E1"); }
//= true

//# unknown uses, text crosses projects
import { line, held, fail } from "Log/log.ts";
class Mine { toString(): string { return "mine"; } }
class Wrong extends Error { constructor() { super("no"); this.name = "Wrong"; } }
console.log(line(1, new Mine(), new Wrong(), { toString: () => "lit" }), held(new Mine()), held(2));
try { fail(); } catch (e) { console.log(e instanceof Error ? e.message : String(e)); }
//@ Log/log.ts
export class Reason { constructor(readonly why: string) {} toString(): string { return "because " + this.why; } }
export function line(...values: unknown[]): string { return values.map(v => `${v}`).join(" "); }
export function held<T>(value: T): string { const u: unknown = value; return String(u); }
export function fail(): never { throw new Reason("it did"); }
//= 1 mine Wrong: no lit mine 2
//= because it did

//# A membership test sees a field through an object view.
class Code { constructor(readonly n: number) {} toString(): string { return "code " + this.n; } }
class Silent { constructor(readonly n: number) {} }
class Hidden { private toString(): string { return "h"; } show(): string { return this.toString(); } }
class Failure extends Error { constructor(message: string) { super(message); this.name = "Failure"; } }
class Own extends Error { override toString(): string { return "own"; } }
class Box<T> { constructor(readonly value: T) {} toString(radix?: number): string { return `box ${String(this.value as unknown)}`; } }
const message = (e: unknown): string => e instanceof Error ? e.message : String(e);
const o: object = new Hidden(); const p: object = new Code(1); class Q { private n = 1; get m(): number { return this.n; } } const q: object = new Q(); console.log("n" in q);
//= true

//# level 2 Refused for accessing an object through `any` or `unknown` — unknown uses, what cannot be read so traps
class Code { constructor(readonly n: number) {} toString(): string { return "code " + this.n; } }
class Silent { constructor(readonly n: number) {} }
class Hidden { private toString(): string { return "h"; } show(): string { return this.toString(); } }
class Failure extends Error { constructor(message: string) { super(message); this.name = "Failure"; } }
class Own extends Error { override toString(): string { return "own"; } }
class Box<T> { constructor(readonly value: T) {} toString(radix?: number): string { return `box ${String(this.value as unknown)}`; } }
const message = (e: unknown): string => e instanceof Error ? e.message : String(e);
const u: unknown = { message: "m" }; const x = u as { message?: string };
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.

//# level 3 alone unknown uses, what has no answer traps
class Code { constructor(readonly n: number) {} toString(): string { return "code " + this.n; } }
class Silent { constructor(readonly n: number) {} }
class Hidden { private toString(): string { return "h"; } show(): string { return this.toString(); } }
class Failure extends Error { constructor(message: string) { super(message); this.name = "Failure"; } }
class Own extends Error { override toString(): string { return "own"; } }
class Box<T> { constructor(readonly value: T) {} toString(radix?: number): string { return `box ${String(this.value as unknown)}`; } }
const message = (e: unknown): string => e instanceof Error ? e.message : String(e);
const xs: any[] = [1, "s"]; const ns: number[] = xs.map(x => x as number);
//^ trap TypeMismatch: main.ts:8:62: expected a value of type number

//# alone unknown uses, what has no answer traps
class Code { constructor(readonly n: number) {} toString(): string { return "code " + this.n; } }
class Silent { constructor(readonly n: number) {} }
class Hidden { private toString(): string { return "h"; } show(): string { return this.toString(); } }
class Failure extends Error { constructor(message: string) { super(message); this.name = "Failure"; } }
class Own extends Error { override toString(): string { return "own"; } }
class Box<T> { constructor(readonly value: T) {} toString(radix?: number): string { return `box ${String(this.value as unknown)}`; } }
const message = (e: unknown): string => e instanceof Error ? e.message : String(e);
const u: any = { toString: 3 }; console.log(`${u}`);
//^ trap TypeMismatch: expected a callable toString returning a string

//# level 2 Refused for accessing an object through `any` or `unknown` — unknown uses, whether it is there is asked
class Code { constructor(readonly n: number) {} toString(): string { return "code " + this.n; } }
class Silent { constructor(readonly n: number) {} }
class Hidden { private toString(): string { return "h"; } show(): string { return this.toString(); } }
class Failure extends Error { constructor(message: string) { super(message); this.name = "Failure"; } }
class Own extends Error { override toString(): string { return "own"; } }
class Box<T> { constructor(readonly value: T) {} toString(radix?: number): string { return `box ${String(this.value as unknown)}`; } }
const message = (e: unknown): string => e instanceof Error ? e.message : String(e);
const a: any = null; const p: { a: number } = a ?? { a: 2 }; console.log(p.a);
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.

//# unknown uses, whether it is there is asked
class Code { constructor(readonly n: number) {} toString(): string { return "code " + this.n; } }
class Silent { constructor(readonly n: number) {} }
class Hidden { private toString(): string { return "h"; } show(): string { return this.toString(); } }
class Failure extends Error { constructor(message: string) { super(message); this.name = "Failure"; } }
class Own extends Error { override toString(): string { return "own"; } }
class Box<T> { constructor(readonly value: T) {} toString(radix?: number): string { return `box ${String(this.value as unknown)}`; } }
const message = (e: unknown): string => e instanceof Error ? e.message : String(e);
function f(x: unknown): string { return typeof x === "object" && x ? "y" : "n"; } console.log(f(null), f([1]), f(1));
//= n y n

//# level 3 alone values of any, a literal is tested where it is read
console.log("before");
const o: { k: 1 | "b" | null } = { k: 1 }; function flip(): void { o.k = "b"; } if (o.k !== "b") { flip(); const k: 1 | null = o.k; }
console.log("after");
//^ trap TypeMismatch: main.ts:2:128: Unchanged for 1 | null

//# level 3 alone values of any, a literal is tested where it is read
console.log("before");
interface A { k: "a" } interface K { k: string } function isA(v: K): v is A { return true; } const v: K = { k: "b" }; if (isA(v)) { const a: A = v; }
console.log("after");
//^ trap TypeMismatch: main.ts:2:123: PredicateHolds

//# values of any, a literal that holds is read
function pick(v: "a" | { n: number } | null): number { if (v === "a") return 0; return v === null ? 1 : v.n; } console.log(pick("a") + pick(null) + pick({ n: 5 }));
//= 6

//# values of any, a literal that holds is read
const o: { k?: "a" | 2 } = {}; const f = (): "a" | 2 | undefined => o.k; console.log(f() === undefined); o.k = 2; console.log(f() === 2);
//= true
//= true

//# level 2 Refused for accessing an object through `any` or `unknown` — values of any, a value that does not fit traps at the place
interface P { x: number; name?: string }
class C { constructor(public n: number) {} }
class Node<T> { constructor(readonly value: T) {} }
class Leaf<T> extends Node<T> { leaf(): T { return this.value; } }
console.log("before");
const n: Node<number> = new Leaf<number>(1); if (n instanceof Leaf) { const l: Leaf<string> = n as unknown as Leaf<string>; }
console.log("after");
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.

//# level 3 alone values of any, a value that does not fit traps at the place
interface P { x: number; name?: string }
class C { constructor(public n: number) {} }
class Node<T> { constructor(readonly value: T) {} }
class Leaf<T> extends Node<T> { leaf(): T { return this.value; } }
console.log("before");
const a: any = "s"; const o: { p: { q: number }[] } = { p: [{ q: a }] };
console.log("after");
//^ trap TypeMismatch: main.ts:6:66: expected a value of type number

//# level 3 alone values of any, a value that fits goes into a typed place
interface P { x: number; name?: string }
class C { constructor(public n: number) {} }
class Node<T> { constructor(readonly value: T) {} }
class Leaf<T> extends Node<T> { leaf(): T { return this.value; } }
function f(a: any): number { return a; } async function g(a: any): Promise<number> { return a; } console.log(f(1)); await g(2).then(n => { console.log(n); });
//= 1
//= 2

//# level 3 values of any, a value that fits goes into a typed place
interface P { x: number; name?: string }
class C { constructor(public n: number) {} }
class Node<T> { constructor(readonly value: T) {} }
class Leaf<T> extends Node<T> { leaf(): T { return this.value; } }
function pair<T, U>(a: T, b: U): [T, U] { return [a, b]; } const [, b] = pair(1, 2); const [c, , d] = [1, 2, 3], [...s] = [0, 0], { e, ...r } = { e: 1, f: 2, g: 3 }; console.log(b + c + d + e + r.g + s.length);
//= 12

//# weak collections, generic weak collections cross library boundaries and live in fields
import { Cache, seen } from "WeakCache/cache.ts";
class Key { n = 1; }
const key = new Key();
const cache = new Cache<Key, string>();
cache.set(key, "hit");
console.log(cache.get(key), cache.get(new Key()), seen(key).has(key));
//@ WeakCache/cache.ts
export class Cache<K extends object, V> {
    private table = new WeakMap<K, V>();
    set(key: K, value: V): void { this.table.set(key, value); }
    get(key: K): V | undefined { return this.table.get(key); }
}
export function seen<K extends object>(key: K): WeakSet<K> {
    return new WeakSet<K>().add(key);
}
//= hit undefined true

//# level 4 A generic class instance supplies a field shared by both union arms
class G<X> { a = 1; constructor(public b: X) {} }
function f(x: { a: number } | { a: number; b: string }): number { return x.a; }
console.log(f(new G("x")));
//= 1

//# level 4 A numeric record key retains its writable array of numbers
const visited: Record<number, number[]> = { 0: [] };
visited[0]?.push(3, 4);
console.log(visited[0]?.join());
//= 3,4
