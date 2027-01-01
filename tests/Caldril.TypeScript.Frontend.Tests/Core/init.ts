//# level 3 profile refusal batch, from entries of a map with other keys names the conversion
const m = new Map<number, number>([[7, 42]]);
console.log(Object.fromEntries([...m].map(([k, v]) => [String(k), v]))["7"]);
//= 42

//# alone The files of a project are ordered by value imports and nothing else. A file is constructed after every file it value-imports, directly or not
import "./b.ts";
console.log("main");
//@ a.ts
console.log("a");
//@ b.ts
import "./a.ts";
console.log("b");
//= a
//= b
//= main

//# alone Type-only imports, and imports whose names are all types, are erased: they order nothing and cannot form a cycle.
import "./a.ts";
import "./b.ts";
//@ a.ts
import type { B } from "./b.ts";
export interface A { b: B | null; }
console.log("a");
//@ b.ts
import { A } from "./a.ts";
export interface B { a: A | null; }
console.log("b");
//! unordered-effectful-files

//# alone two effectful files neither of which imports the other, directly or not
import "./j.ts";
import "./k.ts";
//@ lib.ts
const HALF_TURN = 180;
export function degToRad(degrees: number): number { return degrees * Math.PI / HALF_TURN; }
export const twice = (n: number): number => n * 2;
export class V2 {
  static made = 0;
  static self(n: number): V2 { return this.create(n, V2.made); }
  constructor(readonly x: number, readonly y: number) {}
  static create(x: number, y: number): V2 { return new V2(x, y); }
  static counted(x: number): V2 { V2.made++; return new V2(x, 0); }
  length(): number { return Math.sqrt(this.x * this.x + this.y * this.y); }
}
export function logged(n: number): number { console.log(n); return n; }
export function called(f: () => number): number { return f(); }
export function pick(n: number): number;
export function pick(n: string): string;
export function pick(n: number | string): number | string { return n; }
export class V3 extends V2 {}
export function again(n: number): number { return n > 0 ? again(n - 1) : 0; }
//@ j.ts
import { again } from "./lib.ts";
export const j = again(1);
//@ k.ts
import { again } from "./lib.ts";
export const k = again(1);
//! unordered-effectful-files

//# alone two effectful files neither of which imports the other, directly or not
import "./j.ts";
import "./k.ts";
//@ lib.ts
const HALF_TURN = 180;
export function degToRad(degrees: number): number { return degrees * Math.PI / HALF_TURN; }
export const twice = (n: number): number => n * 2;
export class V2 {
  static made = 0;
  static self(n: number): V2 { return this.create(n, V2.made); }
  constructor(readonly x: number, readonly y: number) {}
  static create(x: number, y: number): V2 { return new V2(x, y); }
  static counted(x: number): V2 { V2.made++; return new V2(x, 0); }
  length(): number { return Math.sqrt(this.x * this.x + this.y * this.y); }
}
export function logged(n: number): number { console.log(n); return n; }
export function called(f: () => number): number { return f(); }
export function pick(n: number): number;
export function pick(n: string): string;
export function pick(n: number | string): number | string { return n; }
export class V3 extends V2 {}
export function again(n: number): number { return n > 0 ? again(n - 1) : 0; }
//@ j.ts
import { V2 } from "./lib.ts";
export const j = V2.self(1);
//@ k.ts
import { V2 } from "./lib.ts";
export const k = V2.self(1);
//! unordered-effectful-files

//# two effectful files neither of which imports the other, directly or not
import { value as j } from "./j.ts";
import { value as k } from "./k.ts";
console.log(j, k);
//@ j.ts
import { V2 } from "Maths/maths.ts";
export const value = V2.counted(1).x;
//@ k.ts
import { V2 } from "Maths/maths.ts";
export const value = V2.counted(1).x;
//@ Maths/maths.ts
const HALF_TURN = 180;
export function degToRad(degrees: number): number { return degrees * Math.PI / HALF_TURN; }
export const twice = (n: number): number => n * 2;
export class V2 {
  static made = 0;
  constructor(readonly x: number, readonly y: number) {}
  static create(x: number, y: number): V2 { return new V2(x, y); }
  static counted(x: number): V2 { V2.made++; return new V2(x, 0); }
  length(): number { return Math.sqrt(this.x * this.x + this.y * this.y); }
}
export function logged(n: number): number { console.log(n); return n; }
export function called(f: () => number): number { return f(); }
export function pick(n: number): number;
export function pick(n: string): string;
export function pick(n: number | string): number | string { return n; }
//! unordered-effectful-files

//# two effectful files neither of which imports the other, directly or not
import { value as j } from "./j.ts";
import { value as k } from "./k.ts";
console.log(j, k);
//@ j.ts
import { called } from "Maths/maths.ts";
export const value = called(() => 1);
//@ k.ts
import { called } from "Maths/maths.ts";
export const value = called(() => 1);
//@ Maths/maths.ts
const HALF_TURN = 180;
export function degToRad(degrees: number): number { return degrees * Math.PI / HALF_TURN; }
export const twice = (n: number): number => n * 2;
export class V2 {
  static made = 0;
  constructor(readonly x: number, readonly y: number) {}
  static create(x: number, y: number): V2 { return new V2(x, y); }
  static counted(x: number): V2 { V2.made++; return new V2(x, 0); }
  length(): number { return Math.sqrt(this.x * this.x + this.y * this.y); }
}
export function logged(n: number): number { console.log(n); return n; }
export function called(f: () => number): number { return f(); }
export function pick(n: number): number;
export function pick(n: string): string;
export function pick(n: number | string): number | string { return n; }
//! unordered-effectful-files

//# alone two effectful files neither of which imports the other, directly or not
import { x } from './a.ts'; import { y } from './b.ts'; console.log(x, y);
//@ a.ts
using a = null; export const x = 1;
//@ b.ts
using b = null; export const y = 2;
//! unordered-effectful-files

//# alone two effectful files neither of which imports the other, directly or not
import './first.ts'; import './second.ts';
//@ common.ts
export class C { toString(): string { console.log(1); return 'c'; } } export const obj = new C();
//@ first.ts
import { obj } from './common.ts'; export const text = `${obj}`;
//@ second.ts
console.log(2);
//! unordered-effectful-files

//# alone two effectful files on one cycle of value imports
import "./a.ts";
//@ a.ts
import "./b.ts";
console.log("a");
//@ b.ts
import "./a.ts";
console.log("b");
//! effectful-files-in-cycle

//# alone The fix is an import
import "./b.ts";
import "./a.ts";
//@ a.ts
console.log("a");
//@ b.ts
import "./a.ts";
console.log("b");
//= a
//= b

//# alone two effectful files on the same cycle
import { a } from "./a.ts";
console.log(a());
//@ a.ts
import { b } from "./b.ts";
export function a(): number { return b(); }
console.log("a");
//@ b.ts
import { a } from "./a.ts";
export function b(): number { return 1; }
export const f = a;
console.log("b");
//! effectful-files-in-cycle

//# level 4 A static member read precedes the imported class
import "./a.ts";
//@ a.ts
import "./b.ts";
export class C { static n: number[] = []; }
//@ b.ts
import { C } from "./a.ts";
export const y = C.n;
//! Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read.

//# level 3 A static member read precedes the imported class
import "./a.ts";
//@ a.ts
import "./b.ts";
export class C { static n: number[] = []; }
//@ b.ts
import { C } from "./a.ts";
export const y = C.n;
//^ trap NullDeref: b.ts:2:18: FirstValue of class C

//# level 4 An imported mutable binding is read before startup
import "./a.ts";
//@ a.ts
import "./b.ts";
export let x = 1;
//@ b.ts
import { x } from "./a.ts";
export const y = [1].map(n => n);
if (x > 0) { console.log("b"); }
//! Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read.

//# level 3 An imported mutable binding is read before startup
import "./a.ts";
//@ a.ts
import "./b.ts";
export let x = 1;
//@ b.ts
import { x } from "./a.ts";
export const y = [1].map(n => n);
if (x > 0) { console.log("b"); }
//^ trap NullDeref: b.ts:3:5: 'x' is read before its declaration has run (FirstValue)

//# level 4 A self-import reads its own uninitialized binding
import "./a.ts";
//@ a.ts
import * as self from "./a.ts";
const early = self.x;
export const x = 1;
//! Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read.

//# level 3 A self-import reads its own uninitialized binding
import "./a.ts";
//@ a.ts
import * as self from "./a.ts";
const early = self.x;
export const x = 1;
//^ trap NullDeref: a.ts:2:7: 'x' is read before its declaration has run (FirstValue)

//# level 4 A re-export reads an uninitialized binding across a cycle
import "./k.ts";
//@ k.ts
import "./f.ts";
export { g } from "./g.ts";
//@ f.ts
import { g } from "./k.ts";
export const f = g;
//@ g.ts
import "./k.ts";
export const g = 1;
//! Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read.

//# level 3 A re-export reads an uninitialized binding across a cycle
import "./k.ts";
//@ k.ts
import "./f.ts";
export { g } from "./g.ts";
//@ f.ts
import { g } from "./k.ts";
export const f = g;
//@ g.ts
import "./k.ts";
export const g = 1;
//^ trap NullDeref: f.ts:2:18: 'g' is read before its declaration has run (FirstValue)

//# alone A cycle of value imports between a project's files is allowed.
import { isEven } from "./even.ts";
console.log(isEven(4));
//@ even.ts
import { isOdd } from "./odd.ts";
export function isEven(n: number): boolean { return n === 0 || isOdd(n - 1); }
//@ odd.ts
import { isEven } from "./even.ts";
export function isOdd(n: number): boolean { return n !== 0 && isEven(n - 1); }
//= true

//# alone in the order in which a depth-first walk finishes them. The walk follows each file's value imports in source order, from the program file
import "./b.ts";
import "./a.ts";
//@ a.ts
import "./b.ts";
export const a = 2;
export function peek(): number { return a; }
//@ b.ts
import { peek } from "./a.ts";
console.log("b", peek());
//= b 2

//# alone The walk follows each file's value imports in source order
import "./a.ts";
import "./b.ts";
//@ a.ts
import "./b.ts";
export const a = 2;
export function peek(): number { return a; }
//@ b.ts
import { peek } from "./a.ts";
console.log("b", peek());
//^ trap NullDeref: a.ts:3:41: 'a' is read before its declaration has run (FirstValue)

//# alone the program file must import every effectful file of the project, directly or not
const p: import('./shapes.ts').Point = { x: 1, y: 2 }; console.log(p.x);
//@ shapes.ts
console.log('ran');
export interface Point { x: number; y: number }
export class Box<T> { constructor(readonly item: T) {} }
export type Metre = number;
export const origin = { x: 0, y: 0 };
//! unreached-effectful-file

//# alone the program file must import every effectful file of the project, directly or not
import { Shape } from './shapes.ts';
const s: Shape = { side: 1 };
console.log(s.side);
//@ shapes.ts
export interface Shape { side: number }
console.log('shapes');
//! unreached-effectful-file

//# alone Runs last, as the program's entry, after every initializer.
console.log("main");
import "./b.ts";
//@ b.ts
console.log("b");
//= b
//= main

//# alone An import cycle may read the initialized entry binding
import { a } from "./a.ts";
export const x = 1;
console.log(a());
//@ a.ts
import { x } from "./main.ts";
export function a(): number { return x; }
//= 1

//# alone No file may value-import the program file.
import { a } from "./a.ts";
export interface Size { width: number; }
console.log(a({ width: 1 }));
//@ a.ts
import type { Size } from "./main.ts";
export function a(s: Size): number { return s.width; }
//= 1

//# alone An inert file never takes part in an ambiguity.
import { a } from "./a.ts";
import { b } from "./b.ts";
console.log(a, b);
//@ a.ts
export const a = 1;
//@ b.ts
export const b = 2;
//= 1 2

//# alone Every other TypeScript project a project references initializes before it, in every isolate (8.7)
import { metre } from "Units/length.ts";
console.log("main", metre);
//@ Units/length.ts
export const metre = 1;
console.log("library");
//= library
//= main 1

//# alone a file of a library that the program does not import does not run, nor in an isolate
import { a } from "One/a.ts";
console.log("main", a);
const worker = runIsolated(() => `worker ${a}`);
console.log(worker);
//@ One/a.ts
export const a = 1;
//@ One/b.ts
import { a } from "./a.ts";
export const b = a;
console.log("b");
//= main 1
//= worker 1

//# alone an import declaration, of any form
import "./loud.ts";
import "./quiet.ts";
console.log("main");
//@ loud.ts
console.log("loud");
//@ quiet.ts
import "./parts.ts";
import d, { a } from "./parts.ts";
import * as all from "./parts.ts";
import type { Size } from "./parts.ts";
export function use(s: Size): number { return d + a + all.a + s; }
//@ parts.ts
export const a = 1;
export default 2;
export type Size = number;
//= loud
//= main

//# alone an interface, a type alias, or another type-only declaration
import "./loud.ts";
import "./quiet.ts";
console.log("main");
//@ loud.ts
console.log("loud");
//@ quiet.ts
interface Size { width: number; }
type Name = string;
export type { Size, Name };
//= loud
//= main

//# class C extends null
class C extends null {}
//! Choosing a base class at run time is not in Caldril at level 4. Extend a named class or a const alias of it.

//# String.prototype.substr is excluded at level 4
const s = "hello"; const start = 1; s.substr(start, 2);
//! String.prototype.substr is not in Caldril at level 4. Use slice with an end position. For example, write s.slice(1, 3) for s.substr(1, 2).

//# String.prototype.substr is excluded at level 4
function start() { return 1; } "hello".substr(start(), 2);
//! String.prototype.substr is not in Caldril at level 4. Use slice with an end position. For example, write s.slice(1, 3) for s.substr(1, 2).

//# alone two effectful files neither of which imports the other, directly or not
import './a.ts'; import './b.ts';
//@ a.ts
const n = outer(); const k = 4; function outer(): number { return inner(); } function inner(): number { return k; }
//@ b.ts
console.log('other');
//! unordered-effectful-files

//# the name of a function
function f() {} const name = f.name; console.log(name);
//= f

//# level 3 inert library call, two parts calling a librarys pure functions compile and run
import { value as j } from "./j.ts";
import { value as k } from "./k.ts";
console.log(j, k);
//@ j.ts
import { V2, degToRad } from "Maths/maths.ts";
export const axis = V2.create(1, 0);
export const value = degToRad(180);
//@ k.ts
import * as maths from "Maths/maths.ts";
export const value = maths.twice(maths.pick(4));
export const held = maths.V2.create(maths.degToRad(3), 1);
//@ Maths/maths.ts
const HALF_TURN = 180;
export function degToRad(degrees: number): number { return degrees * Math.PI / HALF_TURN; }
export const twice = (n: number): number => n * 2;
export class V2 {
  static made = 0;
  constructor(readonly x: number, readonly y: number) {}
  static create(x: number, y: number): V2 { return new V2(x, y); }
  static counted(x: number): V2 { V2.made++; return new V2(x, 0); }
  length(): number { return Math.sqrt(this.x * this.x + this.y * this.y); }
}
export function logged(n: number): number { console.log(n); return n; }
export function called(f: () => number): number { return f(); }
export function pick(n: number): number;
export function pick(n: string): string;
export function pick(n: number | string): number | string { return n; }
//= 3.141592653589793 8

//# alone project, fresh allocations leave sibling files unordered
import { Points } from './points.ts'; import { cache } from './cache.ts'; import './log.ts'; console.log(Points.ORIGIN.x, cache.size);
//@ points.ts
function offset(x: number): number { return x + 1; }
class Base {
    x: number;
    constructor(x: number) { this.x = offset(x); }
}
class Point extends Base {
    tag = new Error("point");
    constructor(x = 4) { super(x); }
}
const defaults = { x: 4 };
export class Points { static readonly ORIGIN = new Point(defaults.x); }
//@ cache.ts
export const cache = new Map<string, number>();
//@ log.ts
console.log('loaded');
//= loaded
//= 5 0

//# alone a function declaration, including an async one
import "./loud.ts";
import "./quiet.ts";
console.log("main");
//@ loud.ts
console.log("loud");
//@ quiet.ts
export function a(): void { console.log("a"); }
export async function b(): Promise<void> { console.log("b"); }
//= loud
//= main

//# alone a class declaration with no static block, whose `static` field initializers are inert expressions
import "./loud.ts";
import "./quiet.ts";
console.log("main");
//@ loud.ts
console.log("loud");
//@ quiet.ts
export class Gear { static made = 0; size = 1; grow(): void { console.log("grow"); } }
//= loud
//= main

//# alone an enum or `const enum` declaration
import "./loud.ts";
import "./quiet.ts";
console.log("main");
//@ loud.ts
console.log("loud");
//@ quiet.ts
export enum Size { Small, Large = 5 }
export const enum Kind { A = "a" }
//= loud
//= main

//# alone a `const` or `let` declaration whose initializers are inert expressions, or a `let` without one
import "./loud.ts";
import "./quiet.ts";
console.log("main");
//@ loud.ts
console.log("loud");
//@ quiet.ts
export const a = 1, b = "b";
export let c = 2;
export let d: number | undefined;
//= loud
//= main

//# alone `export` of one of these, an `export { … }` list, a re-export, or `export default` of an inert expression
import "./loud.ts";
import "./quiet.ts";
console.log("main");
//@ loud.ts
console.log("loud");
//@ quiet.ts
const a = 1;
export { a };
export { b } from "./parts.ts";
export * from "./parts.ts";
export default a + 1;
//@ parts.ts
export const b = 1;
export const c = 1;
//= loud
//= main

//# alone an empty statement
import "./loud.ts";
import "./quiet.ts";
console.log("main");
//@ loud.ts
console.log("loud");
//@ quiet.ts
;
//= loud
//= main

//# alone an expression statement calling an inert function with inert arguments
import "./loud.ts";
import "./quiet.ts";
console.log("main");
//@ loud.ts
console.log("loud");
//@ quiet.ts
function twice(n: number): number { return n * 2; }
twice(2);
//= loud
//= main

//# alone a namespace declaration whose body contains only inert statements, applying this rule recursively to nested namespaces
import "./loud.ts";
import "./quiet.ts";
console.log("main");
//@ loud.ts
console.log("loud");
//@ quiet.ts
namespace A { export const x = 1; export namespace B { export const y = 2; } }
//= loud
//= main

//# alone a literal: a number, a string, `true`, `false`, `null`, `undefined`, or a template without substitutions
import "./loud.ts";
import "./quiet.ts";
console.log("main");
//@ loud.ts
console.log("loud");
//@ quiet.ts
export const a = 1, b = "b", c = true, d = false, e = null, f = undefined, g = `g`;
//= loud
//= main

//# alone a template literal whose substitutions are inert and have only primitive or absent values
import "./loud.ts";
import "./quiet.ts";
console.log("main");
//@ loud.ts
console.log("loud");
//@ quiet.ts
const n = 1;
export const t = `${n} ${undefined} ${null}`;
//= loud
//= main

//# alone an array literal whose elements and spread operands are inert
import "./loud.ts";
import "./quiet.ts";
console.log("main");
//@ loud.ts
console.log("loud");
//@ quiet.ts
const a = [1, 2];
export const b = [0, ...a, ..."xy"];
//= loud
//= main

//# alone A spread copies a built-in array, tuple or string
import "./loud.ts";
import "./quiet.ts";
console.log("main");
//@ loud.ts
console.log("loud");
//@ quiet.ts
const a: [number, number] = [1, 2];
export const b = [...a];
//= loud
//= main

//# alone an object literal whose property values and spread operands are inert
import "./loud.ts";
import "./quiet.ts";
console.log("main");
//@ loud.ts
console.log("loud");
//@ quiet.ts
const n = 1;
export const o = { n, m: 2, ...{ k: 3 } };
//= loud
//= main

//# alone Methods are code, defined here and run when called
import "./loud.ts";
import "./quiet.ts";
console.log("main");
//@ loud.ts
console.log("loud");
//@ quiet.ts
export const o = { say(): void { console.log("said"); } };
//= loud
//= main

//# alone a function expression or an arrow function
import "./loud.ts";
import "./quiet.ts";
console.log("main");
//@ loud.ts
console.log("loud");
//@ quiet.ts
export const a = function (): void { console.log("a"); };
export const b = (): void => { console.log("b"); };
//= loud
//= main

//# alone two effectful files neither of which imports the other, directly or not
import "./a.ts";
import "./other.ts";
//@ a.ts
import "./b.ts";
export const k = 1;
//@ b.ts
import { k } from "./a.ts";
function get(): number { return k; }
export const y = get();
//@ other.ts
console.log("other");
//! unordered-effectful-files

//# alone two effectful files neither of which imports the other, directly or not
import "./a.ts";
import "./other.ts";
//@ a.ts
import "./b.ts";
export const k = 1;
//@ b.ts
import * as a from "./a.ts";
function get(): number { return a.k; }
export const y = get();
//@ other.ts
console.log("other");
//! unordered-effectful-files

//# alone a reference to a local module namespace by its imported name, or to a function, class … to a `const` declared earlier in the same file, or to an …
import "./loud.ts";
import "./quiet.ts";
console.log("main");
//@ loud.ts
console.log("loud");
//@ quiet.ts
import * as parts from "./parts.ts";
import { size, Gear, grow } from "./gear.ts";
const own = 1;
export const all = [own, size];
export const f = grow;
export const G = Gear;
export const p = parts;
//@ gear.ts
export const size = 1;
export function grow(): void { console.log("grow"); }
export class Gear {}
//@ parts.ts
export const count = 1;
//= loud
//= main

//# alone of the project or of a referenced module
import "./loud.ts";
import "./quiet.ts";
console.log("main");
//@ loud.ts
console.log("loud");
//@ quiet.ts
import { size, grow, Gear } from "Parts/parts.ts";
export const s = size;
export const f = grow;
export const G = Gear;
//@ Parts/parts.ts
export const size = 1;
export function grow(n: number): void { console.log(n); }
export class Gear {}
//= loud
//= main

//# A 'namespace' declaration should not be declared using the 'module' keyword
module M { export const x = 1; }
//! TS1540

//# alone A string has a structural length
const value: { length: number } = "s";
console.log(value.length);
//= 1

//# alone The boxed Object view needs a supported constructor
function f(value: Object) {} f(2);
//! = Caldril cannot yet compile constructing this library class. Name the class and its base at module scope and declare its fields and methods directly.
//! = Caldril cannot yet compile constructing this library class. Name the class and its base at module scope and declare its fields and methods directly.

//# alone An imported source namespace retains its exported members
import * as m from './a.ts'; const value = m.N;
console.log(value.x);
//@ a.ts
export namespace N { export const x = 1; }
//= 1

//# alone A stored file namespace retains its nested namespace
import * as m from './a.ts'; const value = m;
console.log(value.N.x);
//@ a.ts
export namespace N { export const x = 1; }
//= 1

//# alone A literal key reads a source namespace
namespace N { export const x = 3; } const k = 'x'; console.log(N[k]);
//= 3

//# ambient namespaces and quoted module declarations (declare module "m") that supply or augment values
declare module 'other' { export const x: number; }
//! TS2664

//# alone an enum member, a member of a namespace import that is itself one of case 6
import "./loud.ts";
import "./quiet.ts";
console.log("main");
//@ loud.ts
console.log("loud");
//@ quiet.ts
import * as parts from "./parts.ts";
enum Size { Small }
export const a = Size.Small;
export const b = parts.size;
export const c = parts.grow;
//@ parts.ts
export const size = 1;
export function grow(): void { console.log("grow"); }
//= loud
//= main

//# alone A read of a direct data property on a fresh object literal bound to an earlier unannotated module `const` in this file is also inert.
import "./loud.ts";
import "./quiet.ts";
console.log("main");
//@ loud.ts
console.log("loud");
//@ quiet.ts
const o = { size: 1 };
export const s = o.size;
//= loud
//= main

//# alone an operand of `-`, `+`, `!`, `~` or `typeof`
import "./loud.ts";
import "./quiet.ts";
console.log("main");
//@ loud.ts
console.log("loud");
//@ quiet.ts
const n = 1;
export const all = [-n, +n, ~n];
export const no = !true;
export const kind = typeof n;
//= loud
//= main

//# alone or of an arithmetic, bitwise, comparison, equality or logical operator, `?:` or `??`, when every operand is inert
import "./loud.ts";
import "./quiet.ts";
console.log("main");
//@ loud.ts
console.log("loud");
//@ quiet.ts
const n: number = 5, m: number = 3, yes: boolean = true, no: boolean = false, maybe: number | null = null;
export const a = [n + m, n - m, n * m, n / m, n % m, n ** m];
export const b = [n & m, n | m, n ^ m, n << m, n >> m, n >>> m];
export const c = [n < m, n > m, n <= m, n >= m, n === m, n !== m, yes && no, yes || no];
export const d = [yes ? n : m, maybe ?? n];
export const e = "a" + n;
//= loud
//= main

//# alone a parenthesized inert expression, `e as T` to a wider type, and `e satisfies T`
import "./loud.ts";
import "./quiet.ts";
console.log("main");
//@ loud.ts
console.log("loud");
//@ quiet.ts
export const a = (1);
export const b = "x" as string;
export const c = 3 satisfies number;
export const d = [1, 2] as const;
//= loud
//= main

//# alone a direct call to a project function, a static method named through its class, or a constant function expression when its arguments, parameter …
import "./loud.ts";
import "./quiet.ts";
console.log("main");
//@ loud.ts
console.log("loud");
//@ quiet.ts
import { half } from "./parts.ts";
function twice(n: number, by = 2): number { return n * by; }
class Maths { static square(n: number): number { return n * n; } }
const inc = (n: number): number => n + 1;
export const all = [half(1), twice(1), Maths.square(3), inc(1)];
//@ parts.ts
export function half(n: number): number { return n / 2; }
//= loud
//= main

//# alone Follow the resolved declaration through imports, constant function aliases and calls in its body.
import "./loud.ts";
import "./quiet.ts";
console.log("main");
//@ loud.ts
console.log("loud");
//@ quiet.ts
import { half } from "./parts.ts";
const alias = half;
function quarter(n: number): number { return alias(alias(n)); }
export const x = quarter(8);
//@ parts.ts
export function half(n: number): number { return n / 2; }
//= loud
//= main

//# alone refuses it in a source file
/** @inert */
export function twice(n: number): number { return n * 2; }
console.log(twice(1));
//! compiler-written-tag

//# alone two effectful files neither of which imports the other, directly or not
import './a.ts'; import './b.ts';
//@ lib.ts
function inner(n: number): number { console.log(n); return n; } export function outer(n: number): number { return inner(n); }
//@ a.ts
import { outer } from './lib.ts'; const values = [1].map(n => outer(n));
//@ b.ts
console.log('other');
//! unordered-effectful-files

//# alone two effectful files neither of which imports the other, directly or not
import './a.ts'; import './b.ts';
//@ lib.ts
function inner(n: number): number { console.log(n); return n; } export function outer(n: number): number { return inner(n); }
//@ a.ts
import { outer } from './lib.ts'; const value = outer(1);
//@ b.ts
console.log('other');
//! unordered-effectful-files

//# alone primitive `String` conversion, a constant of `Math` such as `Math.PI`, deterministic scalar `Math` calls and array `map` with an inline inert …
import "./loud.ts";
import "./quiet.ts";
console.log("main");
//@ loud.ts
console.log("loud");
//@ quiet.ts
const list = [1, 2];
export const a = String(1);
export const b = Math.PI;
export const c = Math.sqrt(2);
export const d = list.map(n => n * 2);
//= loud
//= main

//# alone A default initializer can still perform a visible action
import './a.ts'; import './b.ts';
//@ a.ts
function f(n = console.log('default')) {} f();
//@ b.ts
console.log("other");
//! unordered-effectful-files

//# alone A later parameter write still counts as an effect
import './a.ts'; import './b.ts';
//@ a.ts
function f(n = 2): number { n = 3; return n; } f();
//@ b.ts
console.log("other");
//! unordered-effectful-files

//# alone An array callback can read a module constant before its first value
import './a.ts'; import './b.ts';
//@ a.ts
const a = [1].map(n => n + x); const x = 1;
//@ b.ts
console.log("other");
//! unordered-effectful-files

//# alone An async call during initialization needs an order
import './a.ts'; import './b.ts';
//@ a.ts
async function f() { return 1; } const n = f();
//@ b.ts
console.log("other");
//! unordered-effectful-files

//# alone A local constructor named Error cannot borrow the runtime effect rule
import './a.ts'; import './b.ts';
//@ a.ts
class Error { constructor(s: string) { console.log(s); } } new Error('x'); export {};
//@ b.ts
console.log("other");
//! unordered-effectful-files

//# alone An unrelated map method cannot borrow the built-in effect rule
import './a.ts'; import './b.ts';
//@ a.ts
class Box { map(f: (n: number) => number) { console.log(f(1)); } } new Box().map(n => n + 1);
//@ b.ts
console.log("other");
//! unordered-effectful-files

//# alone A callback may bind identifiers or the elements of a fixed tuple.
import "./loud.ts";
import "./quiet.ts";
console.log("main");
//@ loud.ts
console.log("loud");
//@ quiet.ts
const list: [number, number][] = [[1, 2]];
export const d = list.map(([a, b]) => a + b);
//= loud
//= main

//# alone two effectful files neither of which imports the other, directly or not
import './a.ts'; import './b.ts';
//@ a.ts
function log(): number { console.log('base'); return 0; } class Base { x = log(); } class Derived extends Base {} const point = new Derived();
//@ b.ts
console.log('other');
//! unordered-effectful-files

//# alone two effectful files neither of which imports the other, directly or not
import './a.ts'; import './b.ts';
//@ a.ts
class Base { accessor x: number; constructor() { this.x = 1; } }
class Derived extends Base {
    override get x(): number { return 0; }
    override set x(v: number) { console.log("set", v); }
}
const d = new Derived();
//@ b.ts
console.log('other');
//! unordered-effectful-files

//# alone construction of a statically named project class when the arguments, parameter defaults, base construction, instance field initializers and …
import "./loud.ts";
import "./quiet.ts";
console.log("main");
//@ loud.ts
console.log("loud");
//@ quiet.ts
class Part { name = "part"; constructor(readonly n: number, m = 2) {} }
class Gear extends Part { teeth = 3; constructor(n: number) { super(n); } }
export const g = new Gear(1);
//= loud
//= main

//# alone A constructor may also assign an inert value directly to one of its own instance fields on the fresh receiver.
import "./loud.ts";
import "./quiet.ts";
console.log("main");
//@ loud.ts
console.log("loud");
//@ quiet.ts
class Gear { size: number; constructor(n: number) { this.size = n * 2; } }
export const g = new Gear(1);
//= loud
//= main

//# a client waits for a library with top-level await
import "Lib/shadow.ts";
//@ Lib/shadow.ts
async function get(n: number): Promise<number | string> { if (n > 1) return "many"; return n; } console.log(await get(1), await get(2)); export {};
//= 1 many

//# alone A dependent module waits for a top-level await
import { v } from "./a.ts";
console.log(v);
//@ a.ts
async function one(): Promise<number> { return 1; }
export const v = await one();
//= 1

//# Instance field initializers run when an instance is constructed.
const Gear = class { size = log(); };
function log(): number { console.log("size"); return 1; }
console.log("defined");
new Gear();
//= defined
//= size

//# Top-level `await` and `for await…of` are accepted only in the program file
async function* one(): AsyncGenerator<number> { yield 2; }
console.log(await Promise.resolve(1));
for await (const n of one()) console.log(n);
//= 1
//= 2

//# alone a using declaration is effectful, also with an inert initializer
import "./loud.ts";
import "./quiet.ts";
//@ loud.ts
console.log("loud");
//@ quiet.ts
using x = null;
//! unordered-effectful-files

//# alone a file runs once however many files import it, and before statements above the import
console.log("main", b + c);
import { b } from "./b.ts";
import { c } from "./c.ts";
//@ a.ts
console.log("a");
export const a = 1;
//@ b.ts
import { a } from "./a.ts";
export const b = a;
//@ c.ts
import { a } from "./a.ts";
export const c = a + 1;
//= a
//= main 3

//# alone a library's import cycle is walked from its files in the order of their paths
import { b } from "Cycle/b.ts";
console.log(b);
//@ Cycle/z.ts
import "./b.ts";
export const a = 1;
export function peek(): number { return a; }
//@ Cycle/b.ts
import { peek } from "./z.ts";
console.log("b", peek());
export const b = 2;
//= b 1
//= 2

//# alone a library runs after the library that it uses
import { a } from "One/a.ts";
import { b } from "Two/b.ts";
console.log(a, b);
//@ Two/b.ts
export const b = 2;
console.log("two");
//@ One/a.ts
import { b } from "Two/b.ts";
export const a = b;
console.log("one");
//= two
//= one
//= 2 2

//# alone an error of a file's top-level code ends the program before the next file
import "./a.ts";
console.log("main");
//@ a.ts
throw new Error("stop here");
//^ trap Caldril.TypeScript.Runtime.Error: stop here

//# alone the name of an enum, used as a value, is inert
import "./loud.ts";
import "./quiet.ts";
console.log("main");
//@ loud.ts
console.log("loud");
//@ quiet.ts
import { Size } from "./size.ts";
enum Kind { A = 1, B = "b" }
export const held = Kind;
export const other = Size;
export const both = { held: Kind, other: [Size] };
//@ size.ts
export enum Size { Small, Large }
//= loud
//= main
