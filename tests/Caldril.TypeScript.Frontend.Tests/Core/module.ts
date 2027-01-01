//# checker seam, a closure is made at the type its context expects
class Shape { area(): number { return 0; } }
class Square extends Shape { side: number = 3; override area(): number { return this.side * this.side; } }
const make: () => Shape = () => new Square();
console.log(make().area());
//= 9

//# checker seam, programs the stub refused now run
class Scale {
  by: number = 3;
  apply: (n: number) => number = (n) => n * this.by;
}
function pick(up: boolean): (x: number) => number { return up ? (x) => x + 1 : (x) => x - 1; }
console.log(new Scale().apply(5));
console.log(pick(true)(10) + pick(false)(10));
//= 15
//= 20

//# alone checker seam, programs the stub refused now run
class Counter {
  count: number = 0;
  bump() { this.count += 1; return this.count; }
  label() { return "count " + this.count; }
}
class Doubler extends Counter {
  override bump() { this.count += 2; return this.count; }
}
const c: Counter = new Doubler();
c.bump();
console.log(c.bump());
console.log(c.label());
//= 4
//= count 4

//# level 3 alone field initialization, a base constructor reaches an override before the derived fields are initialized
class Widget {
  constructor() { this.render(); }
  render(): void {}
}
class Label extends Widget {
  count = 3;
  text: string = "hello";
  override render(): void { console.log(this.count); }
}
new Label();
//^ trap NullDeref: main.ts:8:41: FirstValue of count

//# level 3 alone field initialization, a base constructor reaches an override before the derived fields are initialized
class Widget {
  constructor() { this.render(); }
  render(): void {}
}
class Label extends Widget {
  count = 3;
  text: string = "hello";
  override render(): void { console.log(this.text.length); }
}
new Label();
//^ trap NullDeref: main.ts:8:41: FirstValue of text

//# alone field initialization, a field a method stored first is read as stored
class Late {
  second: number;
  first = this.prepare();
  constructor() { this.show(); this.second = 2; this.show(); }
  show(): void { console.log(this.second); }
  prepare(): number { this.second = 9; return 1; }
}
new Late();
//= 9
//= 2

//# alone field initialization, a later declaration resets an earlier write
class Late {
  first = this.prepare();
  second: number;
  constructor() { this.show(); this.second = 2; }
  show(): void { console.log(this.second); }
  prepare(): number { this.second = 9; return 1; }
}
new Late();
//^ trap NullDeref: main.ts:5:30: FirstValue of second

//# alone field initialization, a field whose type holds the absent value reads undefined until assigned
class Base { constructor() { this.show(); } show(): void {} }
class Tagged extends Base {
  note?: string;
  override show(): void { console.log(this.note); }
}
const tagged = new Tagged();
tagged.note = "set";
tagged.show();
//= undefined
//= set

//# level 3 alone field initialization, printing a generic field observes the actual value
class Box<T> {
  first = this.peek();
  constructor(public value: T) {}
  peek(): T { return this.value; }
}
console.log(new Box<number>(3).first);
//= undefined

//# level 3 alone field initialization, a generic field used as a number is checked
class Box<T> {
  first = this.peek();
  constructor(public value: T) {}
  peek(): T { return this.value; }
}
console.log(new Box<number>(3).first * 2);
//^ trap TypeMismatch: main.ts:6:13: expected Number

//# level 3 alone field initialization, a method a field initializer calls traps on a later field
class Sizes {
  doubled = this.twice();
  width = 5;
  twice(): number { return this.width * 2; }
}
console.log(new Sizes().doubled);
//^ trap NullDeref: main.ts:4:28: FirstValue of width

//# level 3 alone field initialization, a parameter property is read before the constructor stores it
class Scaled {
  unit = this.scale(1);
  constructor(public factor: number) {}
  scale(value: number): number { return value * this.factor; }
}
console.log(new Scaled(3).unit);
//^ trap NullDeref: main.ts:4:49: FirstValue of factor

//# level 3 alone field initialization, an abstract field is read before the class that implements it has initialized it
abstract class Shape {
  abstract name: string;
  constructor() { console.log(this.describe()); }
  describe(): string { return "a " + this.name; }
}
class Circle extends Shape { name = "circle"; }
new Circle();
//^ trap NullDeref: main.ts:4:38: FirstValue of name

//# alone field initialization, an arrow function field counts where it is called
class Button {
  onClick = () => this.label + "!";
  label: string;
  handler: () => number;
  constructor(label: string) { this.handler = () => this.label.length; this.label = label; }
}
const button = new Button("ok");
console.log(button.onClick() + " " + button.handler());
//= ok! 2

//# level 3 alone field initialization, an arrow function field counts where it is called
class Gauge {
  read = () => this.level * 2;
  first = this.read();
  level = 4;
}
console.log(new Gauge().first);
//^ trap NullDeref: main.ts:2:16: FirstValue of level

//# level 3 alone field initialization, another projects field is checked where its construction calls the importer
import { Widget } from "Widgets/widget.ts";
const made = new Widget(widget => { widget.size = 7; console.log(widget.size); });
made.grow();
console.log(made.size);
//@ Widgets/widget.ts
export class Widget {
    size: number;
    constructor(built: (widget: Widget) => void) { built(this); this.size = 3; }
    grow(): void { this.size += 1; }
}
//= 7
//= 4

//# level 3 alone field initialization, reads through a view destructuring and compound assignment are checked
interface Sized { readonly size: number }
function measure(value: Sized): number { return value.size; }
class Base { constructor() { this.register(); } register(): void {} }
class Item extends Base {
  label = "item";
  size = 3;
  override register(): void { console.log(measure(this)); }
}
new Item();
//^ trap NullDeref: main.ts:7:43: FirstValue of size

//# level 3 alone field initialization, reads through a view destructuring and compound assignment are checked
class Base { constructor() { this.register(); } register(): void {} }
class Point extends Base {
  x = 1;
  y = 2;
  override register(): void { const { x, y } = this; console.log(x + y); }
}
new Point();
//^ trap NullDeref: main.ts:5:39: FirstValue of x

//# level 3 alone field initialization, this passed out during construction is checked there and read normally after
function audit(account: Account): number { return account.balance; }
class Account {
  opened = audit(this);
  balance = 10;
}
new Account();
//^ trap NullDeref: main.ts:1:51: FirstValue of balance

//# level 3 alone field initialization, this passed out during construction is checked there and read normally after
const ledger: Account[] = [];
function register(account: Account): number { ledger.push(account); return ledger.length; }
class Account {
  id = register(this);
  balance = 10;
  deposit(amount: number): void { this.balance += amount; }
}
const account = new Account();
console.log(account.id + " " + ledger[0].balance);
account.deposit(5);
console.log(account.balance);
//= 1 10
//= 15

//# level 2 Refused for adding declarations with 'declare global' — global augmentation, erases global block
export {}; declare global { type Size = number } function f() { type Size = string; const s: Size = 'local'; return s; } const n: Size = 7; console.log(f() + n);
//! Adding declarations with 'declare global' is not in Caldril at level 2. Export the type or value from a file and import it where needed.

//# level 2 Refused for adding declarations with 'declare global' — global augmentation, erases global block
export {}; declare global { interface X {} } console.log(1);
//! Adding declarations with 'declare global' is not in Caldril at level 2. Export the type or value from a file and import it where needed.

//# level 2 Refused for adding declarations with 'declare global' — global augmentation, merges across modules and resolves lexical types
const p: Point = { x: 3, y: 4 }; console.log(p.x + p.y);
//@ first.ts
type Local = number; declare global { interface Point { x: Local } }
//@ second.ts
declare global { type Coord = number; } declare global { interface Point { y: Coord } }
//! Adding declarations with 'declare global' is not in Caldril at level 2. Export the type or value from a file and import it where needed.
//! Adding declarations with 'declare global' is not in Caldril at level 2. Export the type or value from a file and import it where needed.
//! Adding declarations with 'declare global' is not in Caldril at level 2. Export the type or value from a file and import it where needed.

//# alone import cycle, a cycle without extensions is the same cycle
import "./a";
import { b } from "./b";
console.log(b);
//@ a.ts
import "./b";
export const x = 1;
//@ b.ts
import { x } from "./a";
function get(): number { return x; }
export const b = get();
//^ trap NullDeref: b.ts:2:33: 'x' is read before its declaration has run (FirstValue)

//# alone import cycle, a late read sees the current value
import { bump } from "./a.ts";
import { get, all } from "./b.ts";
console.log(get());
bump();
console.log(get());
console.log(all());
//@ a.ts
import "./b.ts";
export let x = 1;
export function bump(): void { x++; }
export class C { static n = 9; static readonly k = "s"; }
//@ b.ts
import { x, C } from "./a.ts";
export const k = (): string => C.k;
export const get = (): number => x;
export function all(): string { return `${C.n} ${k()}`; }
//= 1
//= 2
//= 9 s

//# import cycle, a librarys files may import each other
import { area, size } from "Shapes/a.ts";
console.log(area(), size);
//@ Shapes/a.ts
import { half } from "./b.ts";
export const size: number = 8;
export function area(): number { return half() * 2; }
//@ Shapes/b.ts
import { size } from "./a.ts";
export function half(): number { return size / 2; }
//= 8 8

//# level 3 alone import cycle, a variable assigned later is checked for both
import { set } from "./a.ts";
import { get } from "./b.ts";
set(); get();
//@ a.ts
import "./b.ts";
export let x!: number;
export function set(): void { x = 4; }
//@ b.ts
import { x, set } from "./a.ts";
export const get = (): number => x;
function early(): number { return x; }
export const b = early();
//^ trap NullDeref: b.ts:3:35: 'x' is read before it is assigned (FirstValue)

//# level 3 alone import cycle, a variable assigned later is checked for both
import { set } from "./a.ts";
import { get } from "./b.ts";
console.log(get()); set();
//@ a.ts
import "./b.ts";
export let x!: number;
export function set(): void { x = 4; }
//@ b.ts
import { x, set } from "./a.ts";
export const get = (): number => x;
function early(): number { return 1; }
export const b = early();
//^ trap NullDeref: b.ts:2:34: 'x' is read before it is assigned (FirstValue)

//# alone import cycle, an early read from another file of the cycle traps
import "./a.ts";
import { b } from "./b.ts";
console.log(b);
//@ a.ts
import "./b.ts";
export const x = [1];
//@ b.ts
import * as a from "./a.ts";
const held = a;
export const b = (() => { held.x; return "got"; })();
//^ trap NullDeref: 'x' is read before its declaration has run

//# alone import cycle, an early read from another file of the cycle traps
import "./a.ts";
import { b } from "./b.ts";
console.log(b);
//@ a.ts
import "./b.ts";
export const f = (): number => 1;
//@ b.ts
import { f } from "./a.ts";
class S { static s = [f()].length; }
export const b = S.s;
//^ trap NullDeref: b.ts:2:23: 'f' is read before its declaration has run (FirstValue)

//# level 4 A class in an import cycle cannot extend an uninitialized base
import { Node, describe } from "./node.ts";
import { Leaf, Group } from "./kinds.ts";
console.log(describe(new Leaf()), describe(new Group([new Leaf(), new Leaf()])), new Leaf() instanceof Node);
console.log(Node.root.name());
//@ node.ts
import { Leaf, Group, Root } from "./kinds.ts";
export abstract class Node {
  static readonly root: Node = new Root();
  abstract name(): string;
}
export function describe(node: Node): string {
  if (node instanceof Leaf) return "leaf 1";
  return node instanceof Group ? `group ${node.items.length}` : "other";
}
//@ kinds.ts
import { Node } from "./node.ts";
export class Leaf extends Node { name(): string { return "leaf"; } }
export class Root extends Node { name(): string { return "root"; } }
export class Group extends Node {
  constructor(readonly items: Node[]) { super(); }
  name(): string { return "group"; }
}
//! Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read.
//! Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read.
//! Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read.

//# level 3 A class declaration cannot evaluate extends before its imported base is ready
import { Node } from "./node.ts";
console.log(Node.name);
//@ node.ts
import "./leaf.ts";
export class Node {}
//@ leaf.ts
import { Node } from "./node.ts";
export class Leaf extends Node {}
//^ trap NullDeref

//# alone An import cycle may construct classes after the base has initialized
import { Leaf, Group } from "./kinds.ts";
import { Node, describe } from "./node.ts";
console.log(describe(new Leaf()), describe(new Group([new Leaf(), new Leaf()])), new Leaf() instanceof Node);
console.log(Node.root.name());
//@ node.ts
import { Leaf, Group, Root } from "./kinds.ts";
export abstract class Node {
  static get root(): Node { return new Root(); }
  abstract name(): string;
}
export function describe(node: Node): string {
  if (node instanceof Leaf) return "leaf 1";
  return node instanceof Group ? `group ${node.items.length}` : "other";
}
//@ kinds.ts
import { Node } from "./node.ts";
export class Leaf extends Node { name(): string { return "leaf"; } }
export class Root extends Node { name(): string { return "root"; } }
export class Group extends Node {
  constructor(readonly items: Node[]) { super(); }
  name(): string { return "group"; }
}
//= leaf 1 group 2 true
//= root

//# import cycle, functions and bindings of files that import each other work
import { isEven, calls } from "./even.ts";
import { isOdd, limit } from "./odd.ts";
console.log(isEven(4), isOdd(4));
console.log(calls(), limit);
//@ even.ts
import { isOdd, limit } from "./odd.ts";
export let count = 0;
export function isEven(n: number): boolean { count += n > limit ? 100 : 1; return n === 0 || isOdd(n - 1); }
export function calls(): number { return count - 2; }
//@ odd.ts
import { isEven } from "./even.ts";
export const limit = 5;
export function isOdd(n: number): boolean { return n !== 0 && isEven(n - 1); }
//= true false
//= 3 5

//# alone import cycle, the files of a cycle are constructed as the imports are followed
import "./b.ts";
import "./a.ts";
import { seen } from "./b.ts";
console.log("main", seen);
//@ a.ts
import { base } from "./base.ts";
import "./b.ts";
export const a = base + 1;
export function peek(): number { return a; }
//@ b.ts
import { peek } from "./a.ts";
export const seen = peek();
console.log("b", seen);
//@ base.ts
export const base = 1;
//= b 2
//= main 2

//# alone import cycle, the files of a cycle are constructed as the imports are followed
import "./a.ts";
import "./b.ts";
import { seen } from "./b.ts";
console.log("main", seen);
//@ a.ts
import { base } from "./base.ts";
import "./b.ts";
export const a = base + 1;
export function peek(): number { return a; }
//@ b.ts
import { peek } from "./a.ts";
export const seen = peek();
console.log("b", seen);
//@ base.ts
export const base = 1;
//^ trap NullDeref: a.ts:4:41: 'a' is read before its declaration has run (FirstValue)

//# import type, a cycle of import types orders nothing
import { a } from "./a.ts"; import { b } from "./b.ts"; console.log(a.next === null, b.next === null);
//@ a.ts
export interface A { next: import("./b.ts").B | null } export const a: A = { next: null };
//@ b.ts
export interface B { next: import("./a.ts").A | null } export const b: B = { next: null };
//= true true

//# alone namespace declaration, early namespace read traps
function peek() { return N.x; } console.log(peek()); namespace N { export let x = 7; }
//^ trap NullDeref: main.ts:1:26: FirstValue of N.x

//# namespace declaration, project imports share namespace state
import { N } from './source.ts'; N.x += 4; console.log(N.read());
//@ source.ts
export namespace N { export let x = 3; export function read() { return x; } }
//= 7

//# namespace declaration, runs namespace declarations
class C { n = 2; } namespace C { export let extra = 5; } console.log(new C().n + C.extra);
//= 7

//# namespace declaration, runs namespace declarations
namespace N { const hidden = 2; export let x = hidden; export function read() { return x; } } namespace N { const hidden = 3; x += hidden; } N.x++; console.log(N.read());
//= 6

//# project, a closure made before a top level binding reads it once declared
const f = (): number => x;
let x = 1;
console.log(f());
x = 2;
console.log(f());
//= 1
//= 2

//# alone project, a closure made before a top level binding reads it once declared
const f = (): number => x;
console.log(f());
let x = 1;
//^ trap NullDeref: main.ts:1:25: 'x' is read before its declaration has run (FirstValue)

//# project, a default export of a member has type scripts type
import value from './value.ts';
const same: value = value; console.log(same);
//@ value.ts
enum E { A = 1, B = 2 }
export default E.B;
//@ parts.ts
export class Part { size = 3; }
//= 2

//# alone project, a default export of a member has type scripts type
import value from './value.ts';
if (value !== null) { console.log(value.length); }
//@ value.ts
class Source { value: string | null = null; }
const source = new Source();
source.value = 'x';
export default source.value;
//@ parts.ts
export class Part { size = 3; }
//= 1

//# alone project, a read before the declaration has run traps
import { early } from "./a.ts";
console.log(early);
//@ a.ts
function f(): number { return x; }
export const early = f();
const x = 1;
//^ trap NullDeref: a.ts:1:31: 'x' is read before its declaration has run (FirstValue)

//# project, a single source may export
export const x = 1;
export function f(): number { return x + 1; }
console.log(f());
//= 2

//# project, a single sources functions use its top level bindings
let count = 0;
const step = 2;
function inc(): void { count += step; }
inc();
inc();
console.log(count);
//= 4

//# alone project, a write before the declaration has run traps
function reset(): void { level = 0; }
reset();
let level = 1;
console.log(level);
//^ trap NullDeref: main.ts:1:26: FirstValue of 'level' is assigned before its declaration has run

//# alone project, an import of interfaces alone adds no edge
import { b } from './b.ts';
console.log(b.n);
//@ a.ts
import { B } from './b.ts';
export interface A { n: number }
export const a: A = { n: 2 };
export type Both = A | B;
console.log('a');
//@ b.ts
import { A, a } from './a.ts';
export interface B { n: number }
const from: A = a;
export const b: B = { n: from.n + 1 };
console.log('b');
//= a
//= b
//= 3

//# alone project, default property read evaluates once at module initialization
import snapshot from './value.ts'; console.log(snapshot, snapshot);
//@ value.ts
class Source {
    get value(): number { console.log("read"); return 7; }
}
const source = new Source();
export default source.value;
//= read
//= 7 7

//# alone project, files are constructed in import order once each
import "./b.ts";
import { a } from "./a.ts";
console.log("main " + a);
//@ a.ts
import { z } from "./z.ts";
export const a = z;
console.log("a " + a);
//@ b.ts
import { a } from "./a.ts";
console.log("b " + a);
//@ z.ts
export const z = 1;
console.log("z");
//= z
//= a 1
//= b 1
//= main 1

//# project, generics and bases come from other files
import { Box, first } from "./generic.ts";
import { Dog } from "./dog.ts";
const b = new Box<number>(3);
console.log(b.value + first<string>("x", "y"));
console.log(new Dog().speak());
//@ generic.ts
export class Box<T> { value: T; constructor(v: T) { this.value = v; } }
export function first<T>(a: T, b: T): T { return a; }
//@ animal.ts
export class Animal { speak(): string { return "..."; } }
//@ dog.ts
import { Animal } from "./animal.ts";
export class Dog extends Animal { override speak(): string { return "woof"; } }
//= 3x
//= woof

//# project, module level let is shared by functions closures and tasks
import { total, add, later, counter } from "./acc.ts";
add(2);
const f = counter();
f();
f();
await later(5);
console.log(total);
//@ acc.ts
export let total = 0;
export function add(n: number): void { total += n; }
export function counter(): () => void { return () => { total = total + 10; }; }
export async function later(n: number): Promise<void> { total = total + n; }
//= 27

//# project, two files may declare the same names
import { make as makeA, Point as PointA } from "./a.ts";
import { make as makeB, type Point as PointB } from "./b.ts";
const p: PointA = makeA();
const q: PointB = makeB();
console.log(p.x + " " + q.y);
console.log(p instanceof PointA);
//@ a.ts
export class Point { x: number = 1; }
export function make(): Point { return new Point(); }
//@ b.ts
export class Point { y: number = 2; }
export function make(): Point { return new Point(); }
//= 1 2
//= true

//# project, type only imports form no edges and may be mutual
import { total } from "./sum.ts";
import type { Item } from "./item.ts";
const items: Item[] = [{ n: 1 }, { n: 2 }];
console.log(total(items));
//@ item.ts
import type { Total } from "./sum.ts";
export interface Item { n: number }
export type Either = Item | Total;
//@ sum.ts
import { type Item } from "./item.ts";
export interface Total { value: number }
export function total(items: Item[]): number { let t = 0; for (const i of items) t += i.n; return t; }
//= 3

//# alone Each file is its own scope. Its top-level names are its own … two files may declare the same name
import { read } from "./other.ts";
const value = 1;
console.log(value, read());
//@ other.ts
const value = 2;
export function read(): number { return value; }
//= 1 2

//# alone two classes so declared are distinct nominal types
import { Gear as Other } from "./other.ts";
class Gear {}
const g: object = new Gear();
console.log(g instanceof Gear, g instanceof Other);
//@ other.ts
export class Gear {}
//= true false

//# alone An import of a class or another value that is used only for types says so: `import type { T }`, `import type T from`, … or per binding `import { …
import Wheel, { Gear } from "./gear.ts";
import { a, b, d } from "./uses.ts";
console.log(a(new Gear(1)), b(new Wheel(2)), d(new Gear(3)));
//@ uses.ts
import type { Gear } from "./gear.ts";
import type Wheel from "./gear.ts";
import { type Gear as Inline } from "./gear.ts";
export function a(g: Gear): number { return g.size; }
export function b(g: Wheel): number { return g.size; }
export function d(g: Inline): number { return g.size; }
//@ gear.ts
export class Gear { constructor(readonly size: number) {} }
export default class Wheel { constructor(readonly size: number) {} }
//= 1 2 3

//# A class that is imported without `type` and used only in types
import { Gear, make } from "./gear.ts";
const g: Gear = make();
console.log(g.size);
//@ gear.ts
export class Gear { size = 1; }
export function make(): Gear { return new Gear(); }
//= 1

//# alone The same holds for re-exports (`export type { T } from`).
import { type Gear } from "./all.ts";
const g: Gear | null = null;
console.log(g === null);
//@ all.ts
export type { Gear } from "./gear.ts";
//@ gear.ts
export class Gear { size = 1; }
//= true

//# alone it adds no initialization order
let g: import("./gear.ts").Size | undefined;
console.log("main", g === undefined);
//@ gear.ts
export interface Size { width: number; }
console.log("gear");
//! unreached-effectful-file

//# alone TypeScript elides unused and type-only imports.
import { User } from "./user.ts";
import { unused } from "./other.ts";
const u: User | null = null;
console.log(u === null);
//@ user.ts
console.log("user");
export class User { name = "a"; }
//@ other.ts
import "./user.ts";
console.log("other");
export const unused = 1;
//! unreached-effectful-file
//! unreached-effectful-file

//# alone Unused imports do not run a library file.
import { Box } from "Boxes/box.ts";
import { unused } from "Boxes/loud.ts";
const b: Box | null = null;
console.log(b === null);
//@ Boxes/box.ts
export class Box { n = 1; }
//@ Boxes/loud.ts
console.log("loud");
export const unused = 1;
//= true

//# level 3 Two classes that name each other only in types
import { Parent } from "./parent.ts";
const p = new Parent();
p.add();
console.log(p.kids.length, p.kids[0]!.up === p);
//@ parent.ts
import { Child } from "./child.ts";
export class Parent { kids: Child[] = []; add(): void { this.kids.push(new Child(this)); } }
//@ child.ts
import { Parent } from "./parent.ts";
export class Child { constructor(readonly up: Parent) {} }
//= 1 true

//# alone A re-export of types runs no file, with `type` or without
import { Size, Name } from "./all.ts";
const s: Size = { width: 1 };
const n: Name = "n";
console.log(s.width, n);
//@ all.ts
export { Size, Name } from "./size.ts";
//@ size.ts
export interface Size { width: number; }
export type Name = string;
console.log("size");
//! unreached-effectful-file

//# A re-export of an interface without `type`
import { Size } from "./all.ts";
const s: Size = { width: 1 };
console.log(s.width);
//@ all.ts
export { Size } from "./size.ts";
//@ size.ts
export interface Size { width: number; }
//= 1

//# alone Read-only users can share an imported array view
import { dogs, Animal } from "./kennel.ts";
const view: Animal[] = dogs;
console.log(view.length);
//@ kennel.ts
export class Animal { name: string = "animal"; }
class Dog extends Animal { bark(): string { return "woof"; } }
export const dogs: Dog[] = [new Dog()];
const animals: Animal[] = [new Animal()];
const own: Animal[] = dogs;
console.log(own.length);
//= 1
//= 1

//# alone Adding an incompatible element through the imported array view is refused
import { dogs, Animal } from "./kennel.ts";
const view: Animal[] = dogs;
view.push(new Animal());
//@ kennel.ts
export class Animal { name: string = "animal"; }
class Dog extends Animal { bark(): string { return "woof"; } }
export const dogs: Dog[] = [new Dog()];
const animals: Animal[] = [new Animal()];
const own: Animal[] = dogs;
console.log(own.length);
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is 'Dog[]' and the destination is 'Animal[]'. Write through the original type or make a separate copy.

//# A class or another value that is imported without `type` and used only in types
import Shape, { type Shape as Form, make } from "./a.ts";
const value: Shape | Form | null = null;
console.log(value === null);
//@ a.ts
export default class Shape { n = 1; }
export { Shape };
export function make(): Shape { return new Shape(); }
//= true

//# A class or another value that is imported without `type` and used only in types
import make, * as forms from "./a.ts";
type Module = typeof forms;
console.log(make().n);
//@ a.ts
export class Shape { n = 1; }
export default function make(): Shape { return new Shape(); }
//= 1

//# An import none of whose names is used
import { compose, type IGenerator } from "Contract/contract.ts";
import { Counting, Good } from "Parts/parts.ts";
function late(): void { compose('x', { inputs: [], generate() { return ''; } }); } late();
//@ Contract/contract.ts
export interface IGenerator { readonly inputs: readonly string[]; generate(scale?: number): string; }
export const Generators: Provision<IGenerator> = Symbol("generators");
/** Builds a generator once for each id.
 *  @composes generator */
export function compose(id: string, generator: IGenerator, scale?: number): string {
    return `${id}(${generator.inputs.join(",")})=${generator.generate(scale)}`;
}
export function build(generator: IGenerator): string { return generator.generate(); }
//@ Parts/parts.ts
import { Generators, type IGenerator } from "Contract/contract.ts";
export class Good implements IGenerator {
    readonly inputs = ["w", "h"];
    generate(scale = 1): string { return "good" + scale; }
}
export class Child extends Good { override generate(scale = 1): string { return "child" + scale; } }
export class Counting implements IGenerator {
    readonly inputs = ["n"];
    private count = 0;
    generate(): string { this.count++; return "counting" + this.count; }
}
provide(Generators, Good);
provide(Generators, Counting);
//! composed-interface-class

//# An import none of whose names is used
import { compose, type IGenerator } from "Contract/contract.ts";
import { Counting, Good } from "Parts/parts.ts";
class Own<T> implements IGenerator { readonly inputs: readonly string[] = []; generate(): string { return ''; } } compose('x', new Own<string>());
//@ Contract/contract.ts
export interface IGenerator { readonly inputs: readonly string[]; generate(scale?: number): string; }
export const Generators: Provision<IGenerator> = Symbol("generators");
/** Builds a generator once for each id.
 *  @composes generator */
export function compose(id: string, generator: IGenerator, scale?: number): string {
    return `${id}(${generator.inputs.join(",")})=${generator.generate(scale)}`;
}
export function build(generator: IGenerator): string { return generator.generate(); }
//@ Parts/parts.ts
import { Generators, type IGenerator } from "Contract/contract.ts";
export class Good implements IGenerator {
    readonly inputs = ["w", "h"];
    generate(scale = 1): string { return "good" + scale; }
}
export class Child extends Good { override generate(scale = 1): string { return "child" + scale; } }
export class Counting implements IGenerator {
    readonly inputs = ["n"];
    private count = 0;
    generate(): string { this.count++; return "counting" + this.count; }
}
provide(Generators, Good);
provide(Generators, Counting);
//! composed-interface-class

//# An import none of whose names is used
import D from './a.ts';
console.log(D);
//@ a.ts
import { N } from './b.ts';
export default N.I;
//@ b.ts
export namespace N { export const v = 1; export interface I { a: number } }
//! TS2339
//! TS2693

//# An import none of whose names is used
import { unused, Shape } from "./a.ts";
const value: Shape = { n: 1 };
console.log(value.n);
//@ a.ts
export interface Shape { n: number }; export const unused = 0;
//= 1

//# project export, a re exported value beside a type of the same name crosses projects
import { Cat, name } from "./index.ts";
import * as all from "./index.ts";
const cat: Cat = { id: "x" };
const other: all.Cat = { id: "y" };
console.log(Cat.one(1), all.Cat.one(2), Cat === all.Cat, name(cat), all.name(other));
//@ oracle.ts
export const Cat = { one(n: number): number { return n; } };
//@ index.ts
export { Cat } from "./oracle.ts";
export type Cat = { readonly id: string };
export function name(cat: Cat): string { return cat.id; }
//= 1 2 true x y

//# project export, a re exported value beside a type of the same name crosses projects
import { Cat, name } from "Cats/index.ts";
import * as all from "Cats/index.ts";
const cat: Cat = { id: "x" };
const other: all.Cat = { id: "y" };
console.log(Cat.one(1), all.Cat.one(2), Cat === all.Cat, name(cat), all.name(other));
//@ Cats/oracle.ts
export const Cat = { one(n: number): number { return n; } };
//@ Cats/index.ts
export { Cat } from "./oracle.ts";
export type Cat = { readonly id: string };
export function name(cat: Cat): string { return cat.id; }
//= 1 2 true x y

//# project, an unused binding beside a value use is accepted
import { a, b } from './a.ts'; console.log(a);
//@ a.ts
export const a = 1; export const b = 2;
//= 1

//# An import none of whose names is used
import { size } from "./gear.ts";
console.log(1);
//@ gear.ts
export const size = 1;
//= 1

//# alone A binding with no uses may remain beside a binding used as a value.
import { size, unused } from "./gear.ts";
console.log(size);
//@ gear.ts
export const size = 1;
export const unused = 2;
//= 1

//# alone an interface or a type alias does not
import { size, Size, Name } from "./gear.ts";
const s: Size = { width: 2 };
const n: Name = 3;
console.log(size, s.width, n);
//@ gear.ts
export const size = 1;
export interface Size { width: number; }
export type Name = number;
//= 1 2 3

//# alone project, an interface is imported without the type modifier
import Named, { area } from './named.ts'; const s: Named = { side: 1 }; console.log(area(s));
//@ shapes.ts
export interface Shape { side: number }
export type Side = number;
export function area(s: Shape): number { return s.side * s.side; }
console.log('shapes');
//@ hub.ts
export type { Shape, Side } from './shapes.ts';
//@ named.ts
import { Shape, area } from './shapes.ts';
export default interface Named extends Shape {}
export { area };
//= shapes
//= 1

//# alone project, an interface is imported without the type modifier
import './shapes.ts'; import { Shape, Side } from './hub.ts'; const s: Shape = { side: 5 }, n: Side = s.side; console.log(n);
//@ shapes.ts
export interface Shape { side: number }
export type Side = number;
export function area(s: Shape): number { return s.side * s.side; }
console.log('shapes');
//@ hub.ts
export type { Shape, Side } from './shapes.ts';
//@ named.ts
import { Shape, area } from './shapes.ts';
export default interface Named extends Shape {}
export { area };
//= shapes
//= 5

//# alone `import "./x.ts"` binds nothing and is a value import of `x.ts`.
import "./gear.ts";
console.log("main");
//@ gear.ts
console.log("gear");
//= gear
//= main

//# alone `export { x } from`, `export * from` and `export * as ns from` re-export the target's members, live.
import { count as a, add } from "./named.ts";
import { count as b } from "./star.ts";
import { ns } from "./spaced.ts";
console.log(a, b, ns.count);
add();
console.log(a, b, ns.count);
//@ named.ts
export { count, add } from "./counter.ts";
//@ star.ts
export * from "./counter.ts";
//@ spaced.ts
export * as ns from "./counter.ts";
//@ counter.ts
export let count = 0;
export function add(): void { count++; }
//= 0 0 0
//= 1 1 1

//# alone A file may re-export a value and declare an exported type of the same name: the one export then has both meanings, and each use takes the value or …
import { size } from "./all.ts";
const s: size = { label: "x" };
console.log(size, s.label);
//@ all.ts
export { size } from "./a.ts";
export interface size { label: string; }
//@ a.ts
export const size = 7;
//= 7 x

//# commonJS forms (import x = require()) and import x = N.M
import m = Foo.Bar;
console.log(1);
//! TS2503

//# dynamic import() and import.meta
async function load(): Promise<void> { await import("./a.ts"); }
await load();
//@ a.ts
export const a = 1;
//! Dynamic import with `import()` is not in Caldril at level 4. Use a static import declaration.

//# dynamic import() and import.meta
const promise = import('x');
//! TS2307

//# triple-slash directives
/// <reference path="other.ts" />
console.log(1);
//! TS6053

//# triple-slash directives
/// <reference path='a.ts' />
with ({}) { var a = import('nested'); }
@d class C {}
//! TS6053
//! TS1101
//! TS2410
//! TS2307
//! TS2304

//# triple-slash directives
/// <reference types="node" />
/// <reference lib="dom" />
console.log(1);
//! TS2688

//# alone import attributes (`with { type: ... }`: nothing selects another kind of module)
import { size } from "./gear.ts" with { type: "text" };
console.log(size);
//@ gear.ts
export const size = 1;
//! Using import attributes is not in Caldril at level 4. Remove the attributes and name a TypeScript module directly.

//# alone import phases (`import defer`, `import source`)
import defer * as gear from "./gear.ts";
console.log(gear.size);
//@ gear.ts
export const size = 1;
//! import-phases

//# alone its construction is its top-level code, in order, a class's static initialization where the class is declared
function log(text: string): string { console.log(text); return text; }
log("before");
class Gear {
  static name1 = log("static field");
  static { log("static block"); }
}
log("after");
//= before
//= static field
//= static block
//= after

//# alone Functions and classes are code, not fields; function declarations are hoisted.
console.log(twice(1));
function twice(n: number): number { return n * 2; }
//= 2

//# the object of a file whose only export is no value of one signature is a value
import * as m from './a.ts'; const value = m;
console.log(typeof value, value === m, m.f(), m.f(3));
//@ a.ts
export function f(x = 1): number { return x; }
//= object true 1 3

//# project, namespace barrel forwards aliases default and nested identity
import * as api from "./hub.ts";
import * as source from "./a.ts";
import * as other from "./b.ts";
const obj = api;
source.inc();
const key: "renamed" = "renamed";
console.log(obj.child === source, source === other, obj[key], obj.child.n, obj.default);
//@ a.ts
export interface Erased { x: number } export let n = 4; export function inc(): void { n++; }
//@ b.ts
export let n = 4; export function inc(): void { n++; }
//@ hub.ts
export * as child from './a.ts'; export { n as renamed } from './a.ts'; export default 7;
//= true false 5 5 7

//# alone An importer reads the exporting file's binding each time it reads it: no copy is taken at import.
import { count, add } from "./counter.ts";
console.log(count);
add();
console.log(count);
//@ counter.ts
export let count = 0;
export function add(): void { count++; }
//= 0
//= 1

//# 'erased' cannot be used as a value because it was exported using 'export type'
import { erased } from './hub.ts'; const value = erased.child;
//@ hub.ts
export type * as erased from './middle.ts';
//@ middle.ts
export * as child from './a.ts';
//@ a.ts
export const n = 1;
//! TS1362

//# alone A namespace reference keeps its promise member
import * as N from "./n"; const x = N;
console.log(await x.p);
//@ n.ts
export const p = Promise.resolve(1);
//= 1

//# level 3 project, namespace value retains identity and live bindings
import * as m from "./a.ts";
import { ns } from "./hub.ts";
function pass(value: typeof m): typeof m { return value; }
function read(value: { readonly count: number }): number { return value.count; }
const copy = pass(m);
const snapshot = { ...copy };
console.log(copy === ns, typeof m);
copy.bump();
console.log(snapshot.count, copy["count"], read(copy), copy.bump === m.bump);
//@ hub.ts
export * as ns from './a.ts';
//@ a.ts
export let count = 1; export function bump(): void { count++; }
//= true object
//= 1 2 2 true

//# alone All imports of that file, including through `export * as`, observe the same object.
import * as gear from "./gear.ts";
import { ns } from "./all.ts";
import { held } from "./other.ts";
const mine: object = gear;
console.log(mine === held, mine === (ns as object));
//@ all.ts
export * as ns from "./gear.ts";
//@ other.ts
import * as again from "./gear.ts";
export const held: object = again;
//@ gear.ts
export const size = 1;
//= true true

//# alone Different files have distinct objects, including files with no value exports.
import * as a from "./a.ts";
import * as b from "./b.ts";
const first: object = a;
const second: object = b;
console.log(first === second);
//@ a.ts
export interface A { x: number; }
//@ b.ts
export interface B { x: number; }
//= false

//# alone An erased re-export is absent from a live namespace
import * as all from "./all.ts";
const held: object = all;
console.log(typeof held);
//@ all.ts
export type { size } from "./gear.ts";
export const teeth = 2;
//@ gear.ts
export const size = 1;
//= object

//# level 3 an enum of a module object, by its name, as a value and by a computed key
import * as m from "./size.ts";
import Tag, { Size } from "./size.ts";
const held = m;
function read(k: keyof typeof m.Size): m.Size { return m.Size[k]; }
console.log(m.Size.Small, m.Size["Large"], m.Size[4], read("Large"), m.Size === Size);
console.log(held.Size.Large, held.Size === Size, held.default.Hi, held.default === Tag);
for (const k of Object.keys(m.Size)) console.log(k);
//@ size.ts
export enum Size { Small, Large = 4 }
enum Tag { Hi = "hi" }
export default Tag;
//= 0 4 Large 4 true
//= 4 true hi true
//= 0
//= 4
//= Small
//= Large

//# the object of a file holds the classes it exports
import * as gears from "./gear.ts";
const held = gears;
function make(from: typeof gears): gears.Gear { return new from.Gear(9); }
const g = new held.Gear(3);
const { Gear } = held;
console.log(g.teeth, g instanceof gears.Gear, held.Gear === gears.Gear, held.default === gears.default);
console.log(held.Gear.of(5).teeth, new Gear(7).teeth, make(gears).teeth, held.Gear.made);
console.log(new held.default().name(), typeof held.Part);
//@ gear.ts
export abstract class Part { abstract name(): string; }
export class Gear {
    static made = 0;
    constructor(readonly teeth: number) { Gear.made++; }
    static of(teeth: number): Gear { return new Gear(teeth); }
}
export default class extends Part { name(): string { return "part"; } }
//= 3 true true true
//= 5 7 9 4
//= part function

//# the object of a file holds a generic function and one with a rest parameter
import * as tools from "./tools.ts";
const held = tools;
const { same } = held;
console.log(held.same(1), held.same("s"), same(true), held.same === tools.same);
console.log(held.count(1, 2), held.count(), held.count(...[1, 2, 3]));
const view: { readonly count: (...xs: number[]) => number } = tools;
console.log(view.count(4));
//@ tools.ts
export function same<T>(x: T): T { return x; }
export function count(...xs: number[]): number { return xs.length; }
//= 1 s true true
//= 2 0 3
//= 1

//# a file with overloads, optional and default parameters and generic classes has an object, and they are used through the import
import * as tools from "./tools.ts";
const held = tools;
held.add();
console.log(held.total, held.scale(3), tools.scale(3), tools.scale(3, 4), tools.maybe(), tools.show(1), tools.show("a"), new tools.Box("b").value);
console.log("total" in held, "scale" in held);
//@ tools.ts
export let total = 1;
export function add(): void { total++; }
export function scale(x: number, by = 2): number { return x * by; }
export function maybe(x?: number): number { return x ?? 0; }
export function show(x: number): string;
export function show(x: string): string;
export function show(x: number | string): string { return `<${x}>`; }
export class Box<T> { constructor(readonly value: T) {} }
//= 2 6 6 12 0 <1> <a> b
//= true true

//# alone Calling an unproved overload through an imported namespace
import * as tools from "./tools.ts";
const held = tools;
new held.Box(2);
held.show(1);
//@ tools.ts
export const n = 1;
export function show(x: number): string;
export function show(x: string): void;
export function show(x: number | string): unknown { return `<${x}>`; }
export class Box<T> { constructor(readonly value: T) {} }
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.

//# alone Rest cannot hide an overload copied from an imported namespace
import * as tools from "./tools.ts";
const { n, ...rest } = tools;
//@ tools.ts
export const n = 1;
export function scale(x: number): number;
export function scale(x: string): void;
export function scale(x: number | string): unknown { return typeof x === "number" ? x : 0; }
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# alone A narrower namespace view keeps the hidden member
import * as tools from "./tools.ts";
const narrow: { readonly n: number } = tools;
const wide: { readonly n: number; readonly scale?: unknown } = narrow;
console.log(typeof wide.scale);
//@ tools.ts
export const n = 1;
export function scale(x: number): number;
export function scale(x: string): void;
export function scale(x: number | string): unknown { return typeof x === "number" ? x : 0; }
//= function

//# alone A narrower namespace view cannot invent a type for a hidden member
import * as tools from "./tools.ts";
const narrow: { readonly n: number } = tools;
const wide: { readonly n: number; readonly scale?: number } = narrow;
console.log(wide.scale);
//@ tools.ts
export const n = 1;
export function scale(x: number): number;
export function scale(x: string): void;
export function scale(x: number | string): unknown { return typeof x === "number" ? x : 0; }
//! Keeping a narrowed object type while another reference can change it is not in Caldril at level 4. The source type is '{ readonly n: number; }' and the destination is '{ readonly n: number; readonly scale?: number | undefined; }' at 'scale'. Use a readonly view with stable member types.

//# alone An imported namespace satisfies a constraint by its actual members
import * as tools from "./tools.ts";
function lacks<T extends { readonly n: number; readonly scale?: unknown }>(of: T): boolean { return of.scale === undefined; }
console.log(lacks(tools));
//@ tools.ts
export const n = 1;
export function scale(x: number): number;
export function scale(x: string): void;
export function scale(x: number | string): unknown { return typeof x === "number" ? x : 0; }
//= false

//# alone A file that exports a source namespace is an object
import * as gear from "./gear.ts";
const held: object = gear;
console.log(typeof held);
//@ gear.ts
export namespace N { export const size = 1; }
//= object

//# The object of a library's file is a value of the program
import * as length from "Units/length.ts";
const held: object = length;
console.log(typeof held);
//@ Units/length.ts
export const metre = 1;
//= object

//# alone A type-only re-export is absent from the namespace
import * as m from './hub.ts'; const value = m;
console.log(value.other, 'n' in value);
//@ hub.ts
export const other = 1; export type { n } from './a.ts';
//@ a.ts
export const n = 1;
//= 1 false

//# checker seam, a default export of a property read is never lowered as a re export
class C { get b(): number { console.log("read"); return 1; } }
const o = new C();
export default o.b;
console.log("main");
//= read
//= main

//# alone project export, a default export of a property read is published
import value from "Parts/part.ts";
console.log(value, value);
//@ Parts/part.ts
class Source { get value(): number { console.log("read"); return 7; } }
const source = new Source();
export default source.value;
//= read
//= 7 7

//# alone project, storing a namespace in an initializer is inert
import { value } from './holder.ts'; import './log.ts'; console.log(value.n);
//@ holder.ts
import * as ns from './a.ts'; export const value = ns;
//@ log.ts
console.log('initialized');
//@ a.ts
export let n = 2;
//= initialized
//= 2

//# alone `import d from` binds it, live
import d, { add } from "./gear.ts";
console.log(d);
add();
console.log(d);
//@ gear.ts
let size = 1;
export { size as default };
export function add(): void { size++; }
//= 1
//= 2

//# alone `export default size` keeps the value the variable has at that statement, and `export { size as s }` gives the variable
import d, { add, s } from "./gear.ts";
import * as gear from "./gear.ts";
import { default as again } from "./again.ts";
console.log(d, s, gear.default, again);
add();
console.log(d, s, gear.default, again);
//@ gear.ts
let size = 1;
size = 2;
export default size;
export { size as s };
export function add(): void { size++; }
//@ again.ts
export { default } from "./gear.ts";
//= 2 2 2 2
//= 2 3 2 2

//# alone another project's `export default size` keeps that value too, and the type of the name
import Size, { set, live } from "Parts/size.ts";
const kept: Size<number> = Size;
set();
console.log(kept === Size, Size.v, live.v);
//@ Parts/size.ts
interface Size<T> { v: T }
let Size: Size<number> = { v: 1 };
export default Size;
export { Size as live };
export function set(): void { Size = { v: 2 }; }
//= true 1 2

//# the name in a `typeof` type reads nothing, although a call may have changed the variable
let n: { v: number } | null = null;
function fill(): void { n = { v: 1 }; }
fill();
type N = typeof n;
const m: N = null;
console.log(m === null);
//= true

//# alone `export default a.b` reads the property once, when the file is initialized, and an importer sees the property's declared type.
import d, { grow } from "./gear.ts";
console.log(d);
grow();
console.log(d);
//@ gear.ts
const a = { b: 1 };
export default a.b;
export function grow(): void { a.b = 2; }
//= 1
//= 1

//# alone Traps `NullDeref`, with a message naming the binding and its declaration ("'x' is read before its declaration has run (a.ts:3:5)"
function peek(): number { return x; }
console.log(peek());
let x = 1;
//^ trap NullDeref: main.ts:1:34: 'x' is read before its declaration has run (FirstValue)

//# level 4 A namespace import cannot read its own binding before declaration
import { early } from "./gear.ts";
console.log(early);
//@ gear.ts
import * as self from "./gear.ts";
export const early = self.size;
export const size = 1;
//! Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read.

//# level 3 A namespace import cannot read its own binding before declaration
import { early } from "./gear.ts";
console.log(early);
//@ gear.ts
import * as self from "./gear.ts";
export const early = self.size;
export const size = 1;
//^ trap NullDeref: gear.ts:2:14: 'size' is read before its declaration has run (FirstValue)

//# alone must have a type that holds the absent value, which it holds until assigned
let x: number | undefined;
function read(): number | undefined { return x; }
console.log(read() === undefined);
x = 1;
console.log(read());
//= true
//= 1

//# alone The file's own top-level reads are checked by TypeScript's definite assignment (TS2454).
let x: number;
x = 1;
console.log(x);
//= 1

//# level 3 alone A variable declared `let x!: T` may be of any type; a read before its first assignment traps.
let x!: number;
function read(): number { return x; }
console.log(read());
//^ trap NullDeref: main.ts:2:34: 'x' is read before it is assigned (FirstValue)

//# alone Each isolate has private module state before its entry.
import { add, count } from "./counter.ts";
console.log(runIsolated(() => String(add())));
console.log(runIsolated(() => String(add())));
console.log(count);
//@ counter.ts
export let count = 0;
export function add(): number { return ++count; }
//= 1
//= 1
//= 0

//# alone The program file's top-level code runs once, in the root isolate.
console.log("main");
function one(): string { return "1"; }
console.log(runIsolated(() => one(), { grants: ["console"] }));
//= main
//= 1

//# 'x' implicitly has type 'any' because it does not have a type annotation and is referenced directly or indirectly in its own initializer
let x = x + 1;
//! TS2448
//! TS7022

//# A global augmentation published by a library
//@ Lib/lib.ts
declare global { interface X {} }
//! Adding declarations with 'declare global' is not in Caldril at level 4. Export the type or value from a file and import it where needed.

//# A library's namespace is used by another project as by its own files
import { N, A, Gear, run, Color, Local, Renamed } from "Lib/lib.ts";
import * as lib from "Lib/lib.ts";
import { N as M } from "Lib/lib.ts";
console.log(N.size, N.count, N.label, N.maybe, N.add(1), N.add(1, 5), N.count, N.total());
N.count = 10; N.count += 5; N.count++; ++N.count; N.count--; console.log(N.count, N.total(), M.count, lib.N.count);
console.log(N.count++, N.count, N.count = 3, N.count, N.count *= 2);
N.label = "set"; console.log(N.label.length, N.label); N.label = null; N.label ??= "again"; console.log(N.label);
N.maybe = 4; if (N.maybe !== undefined) console.log(N.maybe + 1);
[N.count, N.label] = [21, "pat"]; ({ x: N.count } = { x: 22 }); console.log(N.count, N.label);
for (N.count of [1, 2, 3]) { } console.log(N.total());
console.log(N.pick(4), N.pick("four"), N.same("s"), N.same<number>(3), [...N.upTo(3)].join());
const g = new N.Gear(4); console.log(g.teeth, g.double, g.turn(3), N.Gear.made, N.Gear.make(6).teeth, N.Gear.made, g instanceof N.Gear);
N.Gear.made = 50; console.log(N.Gear.made);
const b: N.Box<string> = new N.Box(5).map(x => "b" + x); console.log(b.value);
class Sq extends N.Shape { constructor(private s: number) { super(); } area(): number { return this.s * this.s; } }
console.log(new Sq(3).describe()); const sh: N.Shape = new Sq(2); console.log(sh.area());
class Big extends N.Gear { constructor() { super(100); } override turn(n: number): number { return super.turn(n) + 1; } } console.log(new Big().turn(2));
console.log(N.Kind.Large, N.Kind[1] ?? "missing", N.Name.B, Object.keys(N.Name).join()); const k = N.Kind.Small as N.Kind; switch (k) { case N.Kind.Small: console.log("small"); break; case N.Kind.Large: console.log("large"); }
const p: N.Point = N.Inner.up(N.origin); console.log(p.x, p.y, N.twice(4)); const id: N.Id = "id"; console.log(id);
console.log(N.Inner.deep, new N.Inner.Gear().w, N.Inner.tick); N.Inner.tick += 4; console.log(N.Inner.tick);
console.log(N.left, N.right, N.reveal(), N.second, A.B.C.v); A.B.C.w = 9; console.log(A.B.C.w);
console.log(new Gear().t, Gear.extra, Gear.build().t, run(), run.speed, Color.parse("blue"), Color.Red, Color[1] ?? "missing"); run.gear = 6; console.log(run.gear);
console.log(Local.z, Renamed.zz(), lib.N.Inner.deep, lib.run.speed);
const f = N.add, h = N.reveal, t = N.twice, G = N.Gear, q = N.Inner.up; console.log(f(1), f(1, 1), h(), t(2), new G(8).teeth, q({ x: 5 }).x, [1, 2].map(N.twice).join());
const { size, second } = { size: N.size, second: N.second }; console.log(size, second, N["size"], N["add"](2)); N["count"] = 77; console.log(N["count"]);
const inc = (): void => { N.count += 1; }; inc(); inc(); console.log(N.total());

//@ Lib/lib.ts
export namespace N {
  export const size = 3;
  export let count = 0;
  export let label: string | null = null;
  export let maybe: number | undefined;
  export function add(a: number, b = 2): number { count += a; return a + b; }
  export function pick(x: number): string; export function pick(x: string): number;
  export function pick(x: number | string): number | string { return typeof x === "number" ? "n" + x : x.length; }
  export function same<T>(x: T): T { return x; }
  function* gen(n: number): Generator<number> { for (let i = 0; i < n; i++) yield i; }
  export class Gear { static made = 0; static make(t: number): Gear { return new Gear(t); } constructor(public teeth: number) { Gear.made++; } get double(): number { return this.teeth * 2; } turn(n: number): number { return this.teeth * n; } }
  export class Box<T> { constructor(public value: T) {} map<U>(f: (x: T) => U): Box<U> { return new Box(f(this.value)); } }
  export abstract class Shape { abstract area(): number; describe(): string { return "area " + this.area(); } }
  export enum Kind { Small = 1, Large = 5 }
  export enum Name { A = "a", B = "b" }
  export interface Point { x: number; y?: number }
  export type Id = string | number;
  export const origin: Point = { x: 1 };
  export const twice = (n: number): number => n * 2;
  export namespace Inner { export const deep = 7; export class Gear { w = 9; } export function up(p: Point): Point { return { x: p.x + 1, y: deep }; } export let tick = 1; }
  export const { left, right } = { left: 1, right: "r" };
  const hidden = 11; export function upTo(n: number): Iterable<number> { return gen(n); }
  export function reveal(): number { return hidden; }
}
export namespace N { export const second = N.size + 1; export function total(): number { return N.count; } }
export namespace A.B.C { export const v = "abc"; export let w = 1; }
export class Gear { t = "top"; }
export namespace Gear { export const extra = 5; export function build(): Gear { return new Gear(); } }
export function run(): string { return "run"; }
export namespace run { export const speed = 8; export let gear = 1; }
export enum Color { Red, Blue }
export namespace Color { export function parse(s: string): Color { return s === "red" ? Color.Red : Color.Blue; } }
namespace Local { export const z = 4; export function zz(): number { return z; } }
export { Local, Local as Renamed };
//= 3 0 null undefined 3 6 2 2
//= 16 16 16 16
//= 16 17 3 3 6
//= 3 set
//= again
//= 5
//= 22 pat
//= 3
//= n4 4 s 3 0,1,2
//= 4 8 12 1 6 2 true
//= 50
//= b5
//= area 9
//= 4
//= 201
//= 5 Small b A,B
//= small
//= 2 7 8
//= id
//= 7 9 1
//= 5
//= 1 r 11 4 abc
//= 9
//= top 5 top run 8 1 0 Blue
//= 6
//= 4 4 7 8
//= 3 2 11 4 8 6 2,4
//= 3 4 3 4
//= 77
//= 79

//# alone An asynchronous function of a library's namespace
import { N } from "Lib/lib.ts";
await N.later(4).then(v => console.log(v, N.count));
//@ Lib/lib.ts
export namespace N { export let count = 1; export async function later(n: number): Promise<number> { count++; return n * 2; } }
//= 8 2

//# A library that reads its own namespaces has no effects
import N, { b, M } from "Lib/lib.ts"; console.log(b, M.c, M.d.x, M.g(), N.a);
//@ Lib/lib.ts
export namespace N { export const a = 1; export class C { x = 1; } export enum E { A = 2 } export function f(): number { return 1; } }
export const b = N.a + N.E.A; export namespace M { export const c = N.a; export const d = new N.C(); export const g = N.f; }
export default N;
//= 3 1 1 1 1

//# level 3 A library's namespaces declare classes of the same name
import { N, Gear, file, inN, deep, pair, give, Uses, Sub } from "Lib/lib.ts";
import type { T, I, T1 } from "Lib/lib.ts";
import type { N as TN } from "Lib/lib.ts";
console.log(N.Inner.mine.kind, N.Inner.mine.i, N.Inner.outer.kind, N.Inner.outer.n, N.Inner.box[0].kind, N.Inner.f(new N.Gear()).i, N.Inner.g().n);
const r = N.Inner.h({ a: 5 }); console.log(r.q.a, r.r.kind, N.Inner.mp.a, N.Inner.m2.b, N.top.i, N.list[0].kind);
const h = new N.Holder(); console.log(h.g.kind, h.o.kind, h.p.i, N.Holder.s.kind, h.m().kind);
console.log(file.kind, inN.n, deep.i, pair.a.kind, pair.b.kind, give().n, new Uses().x.kind, new Uses().y.a, new Uses().z?.i, new Sub().s + new Sub().i, new Gear().kind);
const t: T = { b: "b", c: 1 }, i: I = { a: 1, d: 2 }, b: T1.B = { v: { a: 9 } }, tn: TN.P = { a: 3 }; console.log(t.b, i.d, b.v.a, tn.a);
//@ Lib/lib.ts
export class Gear { kind = "file"; }
export namespace N {
  export class Gear { kind = "N"; n = 1; }
  export interface P { a: number }
  export namespace Inner {
    export class Gear { kind = "Inner"; i = 2; }
    export interface P { b: string }
    export const mine = new Gear();
    export const outer = new N.Gear();
    export const box = [new N.Gear()];
    export const f = (g: N.Gear) => new Gear();
    export function g() { return new N.Gear(); }
    export function h(p: N.P) { return { q: p, r: new Gear() }; }
    export const mp: N.P = { a: 4 };
    export const m2: P = { b: "p" };
  }
  export const top = new Inner.Gear();
  export const list = [Inner.mine];
  export class Holder { g = new Inner.Gear(); o = new Gear(); get p() { return new Inner.Gear(); } static s = new Inner.Gear(); m() { return new Gear(); } }
}
export const file = new Gear();
export const inN = new N.Gear();
export const deep = new N.Inner.Gear();
export const pair = { a: new N.Gear(), b: new N.Inner.Gear() };
export function give() { return N.Inner.outer; }
export class Uses { x = new N.Inner.Gear(); y: N.P = { a: 1 }; z?: typeof N.top; }
export type T = N.Inner.P & { c: number };
export interface I extends N.P { d: number }
export class Sub extends N.Inner.Gear { s = 3; }
export namespace T1 { export type A = N.P; export interface B { v: A } }
//= Inner 2 N 1 N 2 1
//= 5 Inner 4 p 2 Inner
//= Inner N 2 Inner N
//= file 1 2 N Inner 1 Inner 1 undefined 5 file
//= b 2 9 3

//# The members of a library's namespace, of every kind
import * as L from "Lib/lib.ts";
import { N } from "Lib/lib.ts";
console.log(N.token, N.f(), new N.Pub().read(), N.Pub.n(), new N.Pub().p());
console.log(N.G.of(3).w, N.G.count, new N.G("v").v, 1, N.Abs.make());
N.G.count = 9; console.log(N.G.count, new N.Alias().read(), new N.Later(2).w);
class A extends N.Abs { go(): number { return this.k; } } console.log(new A().go());
class H extends N.G<number> { twice(): number { return this.v * 2; } } console.log(new H(4).twice(), new H(4) instanceof N.G);
const pick = (e: N.E): string => { switch (e) { case N.E.A: return "A"; case N.E.B: return "B"; } }; console.log(pick(N.e), N.CE.Two, N.en === N.E.A);
console.log(N.fn(1), N.arr.length, N.obj.a, N.u, N.gg.w); L.bump(); console.log(N.fn(1), N.arr.length, N.u, N.en);
N.fn = x => -x; N.arr = [...N.arr, 9]; N.obj = { a: 2, b: "z" }; N.obj.a++; function setU(value: number | string) { N.u = value; } setU(6); N.gg = new N.G("t"); function setE(value: N.E) { N.en = value; } setE(N.E.A); console.log(N.fn(1), N.arr.join(), N.obj.a, N.obj.b, N.u, N.gg.v, N.en);
N.arr.push(4); console.log(N.arr.at(3), N.cb(x => "c" + x), N.rest(1, 2, 3), N.generic({ id: 1, z: 1 }, { id: 2, z: 2 }).z);
const uk: unknown = "abc"; if (N.narrow(uk)) console.log(uk.length); const un: unknown = 5; if (typeof un === "number") console.log(un + 1);
try { N.boom(); } catch (e) { if (e instanceof N.Err) console.log(e.code, e.message); }
console.log(N.over.x, N.a, N.c, N.m.get("k"), typeof N.u, L.N.a);
N["arr"].splice(0, 1, 3); console.log(N["arr"].at(0), new N["Pub"]().p());
const { G, fn } = { G: N.Pub, fn: N.fn }; console.log(new G().read(), fn(2));
const cbs = [N.f, N.fn]; console.log(cbs.length, `${N.token}`); N.u = N.u === 6 ? "six" : "no"; console.log(N.u);
//@ Lib/lib.ts
export namespace N {
  export const token = 1;
  class Hidden { w = 2; }
  export function f(): number { return new Hidden().w; }
  export class Pub { private h = new Hidden(); read(): number { return this.h.w; } static #n = 5; static n(): number { return Pub.#n; } #p = 3; p(): number { return this.#p; } }
  export class G<T> { static count = 1; static of<U>(x: U): G<U> { G.count++; return new G(x); } constructor(readonly v: T) {} get w(): T { return this.v; } }
  export class Over { constructor(x: number); constructor(x: string, y: number); constructor(readonly x: number | string, readonly y = 0) {} }
  export abstract class Abs { protected k = 4; abstract go(): number; static make(): string { return "made"; } }
  export const Alias = Pub;
  export const Later = G;
  export enum E { A = "x", B = "y" }
  export const enum CE { One = 1, Two }
  export const e: E = E.B;
  export let fn: (x: number) => number = x => x + 1;
  export let arr: number[] = [1];
  export let obj: { a: number; b?: string } = { a: 1 };
  export let u: number | string = 5;
  export let gg: G<string> = new G("s");
  export let en: E = E.A;
  export function cb(f: (x: number) => string): string { return f(3); }
  export function rest(...xs: number[]): number { return xs.length; }
  export function generic<T extends { id: number }>(x: T, y: T): T { return x.id > y.id ? x : y; }
  export function narrow(x: unknown): x is string { return typeof x === "string"; }
  export function assertN(x: unknown): asserts x is number { if (typeof x !== "number") throw new Error("no"); }
  export class Err extends Error { code = 7; }
  export function boom(): never { throw new Err("boom"); }
  export const over: Over = new Over("s", 2);
  export const a = 1, c = "c";
  export const m = new Map<string, number>([["k", 1]]);
}
export function bump(): void { N.fn = x => x * 10; N.arr = [7, 8]; N.u = "str"; N.en = N.E.B; }
//= 1 2 2 5 3
//= 3 2 v 1 made
//= 9 2 2
//= 4
//= 8 true
//= B 2 true
//= 2 1 1 5 s
//= 10 2 str y
//= -1 7,8,9 3 z 6 t x
//= 4 c3 3 2
//= 3
//= 6
//= 7 boom
//= s 1 c 1 number 1
//= 3 3
//= 2 -2
//= 2 1
//= six

//# an imported assertion must not supply the only proof of the value type
import { N } from "Lib/lib.ts";
const value: unknown = 5; N.assertN(value); console.log(value + 1);
//@ Lib/lib.ts
export namespace N { export function assertN(x: unknown): asserts x is number { if (typeof x !== "number") throw new Error("number"); } }
//! Relying on a user-defined type predicate

//# A library's namespace by quoted names
import { N } from "Lib/lib.ts";
console.log(N["add"](1), N["id"]("s"), new N["C"]().x, new (N.C)().x, N["C"].s, N["C"].f(), new N["G"](6).v, N["E"].A, N["S"]["A"], N["I"].deep, N["I"]["deep"], N.I["deep"], new N["I"]["D"]().y);
const a = N["add"], C = N["C"], i = N["I"]["w"]; console.log(a(2), new C().x, i, N.id<string>("t"));
N["I"]["w"] = 5; N["I"]["w"]++; N.I["w"] *= 2; ({ q: N["v"] } = { q: 40 }); N["C"].s = 8; N["C"].s++; (N.C).s += 2; console.log(N.I.w, N.v, N.C.s, N["add"](1), (N).v, (N.I).w, (N.I.w));
class K extends N.C { z = 1; } console.log(new K().x, new K() instanceof N["C"], new K() instanceof (N.C), N["t"]["a"], N["t"].a);
const e = N.E.B as N.E; console.log(e === N["E"]["B"], N.E[e] ?? "missing"); const { x } = new N["C"](); console.log(x);
const f = (): number => N.I.w++; console.log(f(), N.I.w, typeof N.I.w, `${N.I.w}`, N.I.w > 5 ? "y" : "n"); if ((N.I.w = 3) === 3) console.log(N.I.w); N.v = 2; console.log(N.v, -N.v, N.v ** 2);
//@ Lib/lib.ts
export namespace N { export let v = 1; export function add(a: number): number { return a + v; } export function o(x: number): string; export function o(x: string): string; export function o(x: number | string): string { return "o" + x; } export function id<T>(x: T): T { return x; }
 export class C { static s = 1; static f(): number { return 2; } x = 3; } export class G<T> { constructor(readonly v: T) {} } export enum E { A = 1, B } export enum S { A = "a" } export namespace I { export const deep = 4; export let w = 0; export class D { y = 5; } } export const t: { a: number } = { a: 1 }; }
//= 2 s 3 3 1 2 6 1 a 4 4 4 5
//= 3 3 0 t
//= 12 40 11 41 40 12 12
//= 3 true true 1 1
//= true B
//= 3
//= 12 13 number 13 y
//= 3
//= 2 -2 4

//# A library's namespace keeps names to itself that its exports use, in two blocks and in nested ones
import { N, A } from "Lib/lib.ts";
console.log(N.f().a, N.g().b, A.B.f().a, A.B.g().b, A.B.u(), A.B.w(), A.B.u(), A.B.w());
console.log(N.mk(N.c), N.In.h({ a: 1 }), N.of("q").v, new N.P().a, new N.P().r());
//@ Lib/lib.ts
export namespace N {
  class K { a = 1; } export function f(): K { return new K(); }
  namespace Priv { export class C { a = 5; } } export const c = new Priv.C(); export function mk(x: Priv.C): number { return x.a; }
}
export namespace N {
  class K { b = "2"; } export function g(): K { return new K(); }
  interface Hid { a: number } type Al = Hid | null; enum Col { R = 3 } export namespace In { export const h = (x: Al): Col => x === null ? Col.R : Col.R; }
  class Box<T> { constructor(readonly v: T) {} } export function of<T>(x: T): Box<T> { return new Box(x); }
  class Base { a = 6; } export class P extends Base { constructor(private readonly k: K | null = null) { super(); } r(): number { return this.k === null ? 1 : 2; } }
}
export namespace A.B { class K { a = 1; } export function f(): K { return new K(); } let v = 1; export function u(): number { return v++; } }
export namespace A.B { class K { b = "3"; } export function g(): K { return new K(); } let v = 7; export function w(): number { return v++; } }
//= 1 2 1 3 1 7 2 8
//= 5 3 q 6 1

//# level 3 alone A library's namespace has overloads, a static member with a symbol key, an enum's dictionary and functions as values
import { N, tag } from "Lib/lib.ts";
console.log(N.first([4, 5]), N.first("xy"), N.K[tag], new N.K()[tag](), N.show?.(N.E.A), N.call(N.show));
for (const k of Object.keys(N.E)) console.log(k, Object.keys(N.names).length); console.log(N.names[N.E.B], N.area({ kind: "sq", s: 3 }));
const held: N.Shape[] = [{ kind: "c", r: 2 }]; console.log(held.map(N.area).join()); N.K[tag] = 8; console.log(N.K[tag]);
const { show, E } = { show: N.show, E: N.first([6]) }; console.log(show(N.E.B, 1), E);
//@ Lib/lib.ts
export const tag: unique symbol = Symbol("tag");
export namespace N {
  export function first(x: number[]): number; export function first(x: string): string; export function first(x: number[] | string): number | string { return x[0]; }
  export class K { static [tag] = 7; [tag](): string { return "own"; } }
  export enum E { A = "a", B = "b" }
  export const names: Record<E, number> = { a: 1, b: 2 };
  export function call(f: (e: E, n?: number) => string): string { return f(E.B); }
  export function show(e: E, n = 3): string { return e + n; }
  export type Shape = { kind: "sq"; s: number } | { kind: "c"; r: number };
  export const area = (x: Shape): number => x.kind === "sq" ? x.s * x.s : x.r;
}
//= 4 x 7 own a3 b3
//= A 2
//= B 2
//= 2 9
//= 2
//= 8
//= b1 6

//# level 3 enumerating an imported enum with for in
import { E } from "Lib/lib.ts";
for (const key in E) console.log(key);
//@ Lib/lib.ts
export enum E { A, B }
//! A `for...in` loop is not in Caldril at level 3. Iterate over Object.keys with for of.

//# A library's namespace merges with a class
import { Gear } from "Lib/lib.ts"; Gear.increment(); const o: Gear.Opt = { q: 1 }; class G extends Gear {} console.log(Gear.made, new G().t, o.q);
//@ Lib/lib.ts
export class Gear { t = 1; } export namespace Gear { export let made = 0; export function increment() { made += 2; } export interface Opt { q: number } }
//= 2 1 1

//# A library's namespace as its default export
import N from "Lib/lib.ts"; N.b++; console.log(N.a, N.b);
//@ Lib/lib.ts
namespace N { export const a = 1; export let b = 2; } export default N;
//= 1 3

//# level 3 A library's namespace merges with an enum inside a namespace
import { N } from "Lib/lib.ts"; console.log(N.E.first, N.E.all().length, N.E[1], N.E.B);
//@ Lib/lib.ts
export namespace N { export enum E { A, B } export namespace E { export const first = E.A; export function all(): E[] { return [E.A, E.B]; } } }
//= 0 2 B 1

//# A class of a library's namespace has a member with a symbol key
import { N, s } from "Lib/lib.ts"; console.log(new N.K()[s]);
//@ Lib/lib.ts
const s: unique symbol = Symbol('s'); export { s }; export namespace N { export class K { [s] = 4; } }
//= 4

//# A block of a library's namespace reads what another block exports by its bare name
import { N } from "Lib/lib.ts";
console.log(N.second, N.total()); N.increment(); console.log(N.total());
//@ Lib/lib.ts
export namespace N { export const size = 3; export let count = 1; export function increment() { count += 2; } }
export namespace N { export const second = size + 1; export function total(): number { return count; } }
//= 4 1
//= 3

//# A library's namespace keeps a name to itself, which another project cannot say
import { N } from "Lib/lib.ts"; console.log(new N.K().a);
//@ Lib/lib.ts
export namespace N { class K { a = 1; } export function f(): K { return new K(); } }
//! TS2339

//# a library namespace can be read through a local binding
import { N } from "Lib/lib.ts"; const v = N; console.log(v.a);
//@ Lib/lib.ts
export namespace N { export const a = 1; }
//= 1

//# a library namespace resolves a finite computed key
import { N } from "Lib/lib.ts"; const k = "a" as "a" | "b"; console.log(N[k]);
//@ Lib/lib.ts
export namespace N { export const a = 1; export const b = 2; }
//= 1

//# A static member with a dot in its name, in a library's class that a namespace merges with
//@ Lib/lib.ts
export class N { static "a.b"(): number { return 1; } } export namespace N { export namespace a { export function b(): number { return 2; } } }
//! undescribed-declaration

//# ambient namespaces and quoted module declarations (declare module "m") that supply or augment values
import './a.ts'; declare module './a.ts' { export const extra: number; }
//@ a.ts
export const x = 1;
//! Adding members with 'declare module' is not in Caldril at level 4. Define and export the members in the module itself.

//# alone ambient namespaces and quoted module declarations (declare module "m") that supply or augment values
declare module '*.css' with { type: 'css' } {}
//! TS1551
//! TS2664

//# cannot assign to 'inc' because it is a function
function inc(x: number): number { return x + 1; } inc = (x: number) => x;
//! TS2630

//# in declare global, a declaration of a built-in global name
export {};
declare global { interface Map<K, V> { extra: V } }
const items = [3, 1, 2].map((item) => item + 1).filter((item) => item > 1);
const text = "a,b".split(",").join("-");
const map = new Map<string, number>([["a", 1]]);
const set = new Set([1, 2]);
const error = new RangeError("no");
const parts = /a(b)/.exec("ab");
const day = new Date(0);
async function later(): Promise<number> { return Math.max(...items) + set.size; }
function* counted(): Generator<number> { yield* items; }
for (const [key, value] of map) console.log(key, value, text.length);
for (const item of counted()) console.log(item, error.message, parts === null, day.getTime());
console.log(await later(), map.extra);
//! Adding declarations with 'declare global' is not in Caldril at level 4. Export the type or value from a file and import it where needed.

//# in declare global, a declaration of a built-in global name
export {}; declare global { interface Array<T> { extra: number } }
//! Adding declarations with 'declare global' is not in Caldril at level 4. Export the type or value from a file and import it where needed.

//# in declare global, any member other than an interface or a type alias
export {};
declare global { class Extra { count: number } }
const items = [3, 1, 2].map((item) => item + 1).filter((item) => item > 1);
const text = "a,b".split(",").join("-");
const map = new Map<string, number>([["a", 1]]);
const set = new Set([1, 2]);
const error = new RangeError("no");
const parts = /a(b)/.exec("ab");
const day = new Date(0);
async function later(): Promise<number> { return Math.max(...items) + set.size; }
function* counted(): Generator<number> { yield* items; }
for (const [key, value] of map) console.log(key, value, text.length);
for (const item of counted()) console.log(item, error.message, parts === null, day.getTime());
console.log(await later(), new Extra().count);
//! Adding declarations with 'declare global' is not in Caldril at level 4. Export the type or value from a file and import it where needed.
//! Using unbound 'Extra' is not in Caldril at level 4. Supply an implementation or import a declared binding.

//# project, empty namespaces remain distinct set keys
import * as a from "./a.ts";
import * as again from "./a.ts";
import * as b from "./b.ts";
const keys = new Set<object>();
keys.add(a);
keys.add(again);
keys.add(b);
console.log(a === again, a === b, keys.size);
//@ a.ts
export interface A { x: number }
//@ b.ts
export {};
//= true false 2

//# A source `namespace` executes its body at the declaration's position.
console.log("before");
namespace N { export const x = 1; console.log("body"); }
console.log("after");
//= before
//= body
//= after

//# A dotted declaration nests namespaces.
namespace A.B { export const x = 4; }
console.log(A.B.x);
//= 4

//# alone its exported property becomes available when execution reaches the declaration. Access to a field before its declaration runs traps.
function peek(): number { return N.nine(); }
console.log(peek());
namespace N { export function nine(): number { return 9; } }
//^ trap NullDeref: main.ts:1:34: FirstValue of N.nine

//# alone Computed access through a literal key reads a namespace
namespace N { export const x = 1; }
const key = "x";
console.log(N[key]);
//= 1

//# A namespace declares a variable without an initializer, by the rule for the top level of a file
namespace N {
  let n: number;
  n = 4;
  export const m = n;
  export let later: string | undefined;
  export let count!: number;
}
console.log(N.m, N.later);
N.later = "set"; N.count = 2;
console.log(N.later, N.count);
//= 4 undefined
//= set 2

//# level 3 A namespace declares its variables by patterns
namespace N {
  const o = { a: 1, b: { c: "x" }, d: [1, 2, 3] };
  export const { a, b: { c } } = o;
  export let [first, ...rest] = o.d;
  export const read = () => first;
}
N.first = 9;
console.log(N.a, N.c, N.first, N.read(), N.rest.join());
//= 1 x 9 9 2,3

//# An exported constant of a namespace holds a class
class Gear { constructor(readonly teeth: number) {} }
namespace N { export class Own { v = 3; } export const Same = Gear; export const Other = Own; }
const g = new N.Same(5);
console.log(g.teeth, g instanceof Gear, N.Same === Gear, new N.Other().v, new N.Other() instanceof N.Own);
//= 5 true true 3 true

//# level 3 A namespace declares classes and enums
namespace N {
  export class Gear {
    static made = 0;
    constructor(public teeth: number) { Gear.made++; }
    spin(): string { return "spin" + this.teeth; }
    static of(n: number): Gear { return new Gear(n); }
  }
  export abstract class Shape { abstract area(): number; }
  export class Square extends Shape { constructor(readonly side: number) { super(); } area() { return this.side ** 2; } }
  export class Box<T> { constructor(public v: T) {} map<U>(f: (t: T) => U): Box<U> { return new Box(f(this.v)); } }
  export enum Size { Small, Large = 4 }
  class Hidden { v = 1; }
  export const hidden = new Hidden().v;
}
namespace N { class Hidden { w = 2; } export const other = new Hidden().w; export class Big extends N.Gear { constructor() { super(100); } } }
class Outer extends N.Gear { override spin() { return "outer " + super.spin(); } }
class Text2 extends N.Box<string> {}
const g: N.Gear = new N.Gear(7);
console.log(g.spin(), new N.Big().spin(), new Outer(5).spin(), N.Gear.of(3).teeth, N.Gear.made);
console.log(new N.Square(3).area(), new N.Box(3).map(x => "b" + x).v, new Text2("t").v, N.hidden, N.other);
console.log(g instanceof N.Gear, g instanceof N.Big, new N["Gear"](1).teeth);
const make = (c: typeof N.Gear) => new c(12);
console.log(make(N.Gear).teeth, N.Size.Small, N.Size[4], N["Size"].Large, Object.keys(N.Size).length);
const sizes = N.Size;
console.log(sizes === N.Size, sizes.Large);
//= spin7 spin100 outer spin5 3 4
//= 9 b3 t 1 2
//= true false 1
//= 12 0 Large 4 4
//= true 4

//# The classes and enums of nested namespaces, and of one that has the name of a class or a function
class C { x = 1; }
namespace C { export class D { y = 2; } export enum E { A = 3 } }
namespace A.B {
  export class X { z = 5; static readonly s = "st"; }
  export namespace Y { export class W extends X { w = 6; } export enum V { P = "p" } }
  export function g(n: number): number { return n + g.k; }
  export namespace g { export const k = 20; }
}
console.log(new C().x, new C.D().y, C.E.A, A.B.X.s, new A.B.Y.W().z, new A.B.Y.W().w, A.B.Y.V.P, A.B.g(1), A.B.g.k);
//= 1 2 3 st 5 6 p 21 20

//# The classes, enums and functions of a namespace that another file exports
import * as m from "./lib.ts";
import { N } from "./lib.ts";
class X extends m.N.Box<string> {}
console.log(new m.N.Gear(2).t, new N.Gear(3).t, m.N.Size.Big, N.opt(), m.N.id("z"), N.Gear.count, new X("x").v);
console.log(m.N.Gear === N.Gear, new X("y") instanceof N.Box);
//@ lib.ts
export namespace N {
  export class Gear { static count = 0; constructor(public t: number) { Gear.count++; } }
  export enum Size { Big = 1 }
  export class Box<T> { constructor(public v: T) {} }
  export function opt(a = "d"): string { return a; }
  export function id<T>(t: T): T { return t; }
}
//= 2 3 1 d z 2 x
//= true true

//# alone A static field of a namespace's class, read before the namespace has run
function peek(): number { return N.C.n; }
peek();
namespace N { export class C { static n = [1].length; } }
//^ trap NullDeref

//# level 3 Generic and overloaded functions of a namespace, and optional, defaulted and rest parameters
namespace N {
  export function id<T>(x: T): T { return x; }
  export function opt(x: number, y = 2, z?: number): string { return x + ":" + y + ":" + z; }
  export function all(...xs: number[]): number { return xs.length; }
  export function over(x: number): number;
  export function over(x: string): string;
  export function over(x: number | string): number | string { return x; }
  export function each<T>(xs: T[], f: (t: T) => void): void { for (const x of xs) f(x); }
  console.log(id(3), opt(1), all(1, 2), over("s"));
}
namespace N { export const via = N.id("via") + N.opt(5); }
console.log(N.id("q"), N.opt(1, 3, 4), N.opt(1), N.all(), N.all(1, 2, 3), N.over(3) + 1, N.over("t"), N["id"](4), N.via);
const id = N.id;
const all = N.all;
console.log(id(5), id("s"), all(1, 2), N.id === id);
N.each(["a"], x => console.log(x));
//= 3 1:2:undefined 2 s
//= q 1:3:4 1:2:undefined 0 3 4 t 4 via5:2:undefined
//= 5 s 2 true
//= a

//# level 3 Two namespaces and the file each declare the same names
namespace N { export function id<T>(x: T): T { return x; } export class G { v = 1; } export enum S { A } }
namespace M { export function id<T>(x: T): T[] { return [x]; } export class G { v = 2; } export enum S { B } }
function id<T>(x: T): string { return "f" + typeof x; }
class G { v = 3; }
enum S { C }
const a = [N.G], b = [M.G], c = [G];
const x = N.S, y = M.S, z = S;
let n = 0;
console.log(new a[0]!().v, new b[0]!().v, new c[0]!().v, N.id(1), M.id(1).length, id(1));
console.log(x.A, y.B, z.C, N.S[n], M.S[n], S[n]);
//= 1 2 3 1 1 fnumber
//= 0 0 0 A B C

//# An optional call of a function that a module object or a namespace names
import * as m from "./a.ts";
namespace N { export function f(n = 1): number { return n; } }
console.log(m.f?.(1), N.f?.(1));
//@ a.ts
export function f(n: number): number { return n; }
//= 1 1

//# alone A generic function of a namespace, called before its declaration has run
function peek(): number { return N.id(1); }
peek();
namespace N { export function id<T>(x: T): T { return x; } }
//^ trap NullDeref

//# alone A namespace cannot declare the reserved prototype property
namespace N { export const __proto__ = 1; }
console.log(1);
//! Changing an object's prototype is not in Caldril at level 4. Declare the methods in a class body.

//# Declarations of built-in global names … are refused.
export {};
declare global { interface Array<T> { first(): T; } }
console.log(1);
//! Adding declarations with 'declare global' is not in Caldril at level 4. Export the type or value from a file and import it where needed.

//# other kinds of block member … are refused
export {};
declare global { var size: number; }
console.log(1);
//! Adding declarations with 'declare global' is not in Caldril at level 4. Export the type or value from a file and import it where needed.

//# A type of a namespace that is imported as a type
import type * as m from "Lib/library.ts"; import { Gear } from "Lib/library.ts";
const g: m.Gear = new Gear(2); const i: m.I = { a: 3 }; console.log(g.n, i.a);
//@ Lib/library.ts
export class Gear { constructor(public n: number) {} } export interface I { a: number }
//= 2 3

//# alone a function named main runs only where it is called
function main(): void { console.log("called"); }
console.log("top");
//= top

//# alone A namespace used only as a type is elided.
import * as m from "./gear.ts";
let g: m.Gear | null = null;
console.log("main", g === null);
//@ gear.ts
export class Gear {}
console.log("gear");
//! unreached-effectful-file

//# exported classes and generic functions are used by name through a namespace import
import * as m from "./gear.ts";
console.log(new m.Gear().size, m.same("a"), m.opt());
//@ gear.ts
export class Gear { size = 2; }
export function same<T>(x: T): T { return x; }
export function opt(n = 7): number { return n; }
//= 2 a 7

//# alone an expression after export default is evaluated once
import d, { add, a } from "./gear.ts";
console.log(d);
add();
console.log(d, a);
//@ gear.ts
export let a = 1;
export default a + 1;
export function add(): void { a++; }
//= 2
//= 2 2

//# alone a write to a static field before its declaration has run traps
function set(): void { Gear.made = [1]; }
set();
class Gear { static made: number[] = []; }
//^ trap NullDeref: main.ts:1:24: FirstValue of class Gear

//# alone A default export of a variable that holds an enum or a function keeps the value of its statement
import color, { Color, change, now } from "./color";
import op from "./op";
change();
console.log(color === Color.Red, now() === Color.Blue, op(2));
//@ color.ts
export enum Color { Red, Blue }
let held: Color = Color.Red;
export default held;
export function change(): void { held = Color.Blue; }
export function now(): Color { return held; }
//@ op.ts
import { Color } from "./color";
let op = (n: number): number => n + 1 + Color.Red;
export default op;
op = n => n * 10;
//= true true 3

//# a namespace's function with an optional parameter, or with overloads, as a value
namespace N { export function o(x: number, y = 10): number { return x + y; }
  export function v(a: string): string; export function v(a: number): string; export function v(a: string | number): string { return "v" + a; }
  export const again = o; export function use(f: (x: number) => number): number { return f(1); } export const inside = use(o); }
const one: (x: number) => number = N.o; const two: (x: number, y?: number) => number = N.o;
console.log(one(1), two(1), two(1, 2), [1, 2].map(x => N.o(x)).join(), N.use(N.o), N.inside, N.again(3), N.again(3, 4));
const s: (a: string) => string = N.v; const n: (a: number) => string = N.v; console.log(s("x"), n(3));
const pack = { f: N.o }; console.log(pack.f(1), pack.f(1, 1)); console.log(one === N.o, two === N.o);
class C { cb: (x: number) => number = N.o; } console.log(new C().cb(4));
//= 11 11 3 11,12 11 11 13 7
//= vx v3
//= 11 2
//= true true
//= 14

//# alone a namespace's function, read at another function type before its declaration has run
const early: () => number = N.f;
namespace N { export function f(x = 1): number { return x; } }
//^ trap NullDeref

//# level 3 the object of a file holds a function with an optional parameter, and a rest keeps it
import * as m from "./a.ts";
const h = m; console.log(h.f(), h.f(3), h.g("a"), h.g("a", "b"), m.f === h.f);
const k: (x?: number) => number = h.f; console.log(k(), k(2)); const { f, ...rest } = h; console.log(f(7), rest.g("q"));
//@ a.ts
export function f(x = 1): number { return x; }
export function g(a: string, b?: string): string { return a + (b ?? "-"); }
export enum K { P, Q }
//= 1 3 a- ab true
//= 1 2
//= 7 q-

//# the object of a file is not listed
import * as m from "./a.ts";
for (const k in m) console.log(k);
Object.keys(m);
//@ a.ts
export const x = 1;
//! A `for...in` loop is not in Caldril at level 4. Iterate over Object.keys with for of.

//# a member of a namespace names an object or a function of the library
namespace N { export const M = Math; export const { floor, max: big } = Math; export const log = console.log; export function f(): number { return M.floor(3.2) + floor(1.1) + big(1, 2); } }
console.log(N.M.floor(1.5), N.floor(2.5), N.f()); N.log(1);
//= 1 2 6
//= 1

//# level 3 the object of a file holds an overloaded function
import * as m from "./a.ts";
function use(tools: typeof m): string { const s = tools.show; return s(3) + s(true) + tools.show(4); }
const { show: f, ...rest } = m;
console.log(use(m), use({ show: () => "other", self: m }), f(false), m.self.show === m.show, rest.self.show(1));
//@ a.ts
import * as me from "./a.ts";
export function show(value: number): string;
export function show(value: boolean): string;
export function show(value: number | boolean): string { return `<${value}>`; }
export const self: { readonly show: typeof show } = me;
//= <3><true><4> otherotherother <false> true <1>

//# an overloaded function is one value at the type of each signature that it is adapted to
import * as m from "./a.ts";
const held = m, table = { show: m.show };
const f: (value: number) => string = held.show, g: (value: number) => string = m.show, h: (value: number) => string = table.show;
console.log(f(1), f === g, g === h, f === m.show, new Set([f, g, h]).size);
//@ a.ts
export function show(value: number): string;
export function show(value: boolean): string;
export function show(value: number | boolean): string { return `<${value}>`; }
//= <1> true true true 1

//# level 3 a namespace's nested array, joined literals and enum beside a taken `log`, a rest made for its place and an optional call
namespace N {
  export enum K { first = "a", second = "b" }
  export const rows: (number | number[])[] = [1, [2, 3]];
  export function pick(k: boolean) { return k ? { a: 1, t: K.first } : { b: 1, t: K.second }; }
}
const { log } = console;
const pick = N.pick;
let rest: { b: number; c?: number | undefined };
let a: number;
({ a, ...rest } = { a: N.rows.flat().length, b: 2 });
log(N.rows.flat().join(), [true, false].map(k => pick(k).t).join(), a, Object.keys(rest).join());
const xs = [N.rows.flat(), undefined];
const none = xs[0]?.forEach(x => log(x));
log(none === undefined, N["rows"].length);
//= 1,2,3 a,b 3 b
//= 1
//= 2
//= 3
//= true 2

//# level 3 a module variable without a value that a function reads after the assignment
let n: number;
function f(): number { return n; }
n = 1;
console.log(f());
//= 1

//# level 3 alone a static field that reads a module variable before its value stops
let x: number;
class C { static y = x; }
x = 1;
console.log(C.y);
//^ trap NullDeref: main.ts:2:22: 'x' is read before it is assigned (FirstValue)

//# level 3 an arrow reads a module variable that got its value after it was made
let y: number; const read = () => y; y = 1; console.log(read());
//= 1

//# alone A module binding requires initialization before its first read
let cache: { n: number };
function get(): { n: number } { if (!cache) cache = { n: 1 }; return cache; }
console.log(get().n);
//! Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read.
//! Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read.

//# a library's namespace exports a variable that a function of the library gives its value
import { N } from "Lib/lib.ts";
N.set(2); console.log(N.x);
//@ Lib/lib.ts
export namespace N { export let x: number; export function set(n: number): void { x = n; } }
//= 2

//# alone A required exported let is checked before its first assignment
namespace N { export let x: number; }
console.log(N.x);
//^ trap NullDeref: main.ts:2:13: 'x' is read before it is assigned (FirstValue)

//# alone An exported let that admits undefined starts with that value
namespace N { export let x: number | undefined; }
console.log(N.x);
//= undefined

//# A library publishes each binding of a pattern under its local name
// spec: TS-MODULE-014(30)
import { left, name, second, update, View } from "Lib/lib.ts";
console.log(left, name, second, View.label, View.item);
update(5);
console.log(left, name, second, View.label, View.item);
//@ Lib/lib.ts
{ const { left } = { left: 0 }; console.log(left); }
export let { left, nested: { value: name } } = { left: 1, nested: { value: "a" } };
export let [, second] = [0, 2];
export namespace View {
  export let { view: label } = { view: "top" };
  export let [item] = [3];
}
export function update(n: number): void {
  left = n; name = "b"; second = n + 1; View.label = "updated"; View.item = n + 2;
}
//= 0
//= 1 a 2 top 3
//= 5 b 6 updated 7

//# Namespace reads observe each assignment across linked libraries
// spec: CMP-HIL-013(4)
import * as lib from "Lib/lib.ts";
import { N } from "Lib/lib.ts";
import { change } from "Other/other.ts";
lib.N.label = "first";
console.log(N.label, change(), N.label, N.get());
N["label"] = null;
N.label ??= "fallback";
console.log(lib.N.label, N.get());
[N.label] = ["last"];
console.log(N.label, N["label"], N.get());
//@ Lib/lib.ts
export namespace N { export let label: string | null = null; export function get(): string | null { return label; } }
//@ Other/other.ts
import { N } from "Lib/lib.ts";
export function change(): string | null { N.label = "second"; return N.get(); }
//= first second second second
//= fallback fallback
//= last last last

//# The module's own exports stay readonly through a namespace import
// spec: CMP-HIL-006(12)
import * as lib from "Lib/lib.ts";
lib.value = 2;
lib["value"] = 3;
//@ Lib/lib.ts
export let value = 1;
//! TS2540
//! TS2540

//# Quoted functions of merged namespaces have the same bindings as dotted names
// spec: CMP-HIL-012(3)
import { F, C, E } from "Lib/lib.ts";
console.log(F["f"](1), C[("f")](1), E[`f`](1));
console.log(F["f"] === F.f, C["f"] === C.f, E["f"] === E.f);
//@ Lib/lib.ts
export function F(): void {}
export namespace F { export function f(n: number): number { return n + 1; } }
export class C {}
export namespace C { export function f(n: number): number { return n + 2; } }
export enum E { A }
export namespace E { export function f(n: number): number { return n + 3; } }
//= 2 3 4
//= true true true
