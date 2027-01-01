//# identifier expected
// spec: TypeScript TS1003
function ([a, b]: number[]): void {}
//! TS1003

//# trailing comma not allowed
// spec: TypeScript TS1009
class Base {} class D extends Base, {}
//! TS1009

//# accessibility modifier already seen
// spec: TypeScript TS1028
class C { public public p: number = 1; }
//! TS1028

//# 'readonly' modifier already seen
// spec: TypeScript TS1030
class C { readonly readonly p: number = 1; }
//! TS1030

//# 'declare' modifier cannot appear on class elements of this kind
// spec: TypeScript TS1031
class A { declare m(): void; }
//! TS1031

//# 'async' modifier cannot be used here
// spec: TypeScript TS1042
async class A {}
//! TS1042

//# An object with a then method is an ordinary value.
// spec: TypeScript TS1058
class T { then(): string { return "x"; } }
async function f(): Promise<T> { return new T(); }
//! TS1058

//# the return type of an async function or method must be the global Promise<T> type
// spec: TypeScript TS1064
async function f(): number { return 1; }
//! TS1064

//# 'extends' list cannot be empty
// spec: TypeScript TS1097
class D extends {}
//! TS1097

//# A 'return' statement can only be used within a function body
// spec: TypeScript TS1108
return;
//! TS1108

//# A 'default' clause cannot appear more than once in a 'switch' statement
// spec: TypeScript TS1113
switch (1 + 1) { case 1: break; default: break; default: break; }
//! TS1113

//# A 'continue' statement can only jump to a label of an enclosing iteration statement
// spec: TypeScript TS1115
L: { continue L; }
//! TS1115

//# octal literals are not allowed
// spec: TypeScript TS1121
const n = 012;
//! TS1121

//# hexadecimal digit expected
// spec: TypeScript TS1125
const s = "\u{}";
//! TS1125

//# invalid character
// spec: TypeScript TS1127
const a😀 = 1;
//! TS1127

//# catch clause variable type annotation must be 'any' or 'unknown' if specified
// spec: TypeScript TS1196
try { } catch (e: Error) { }
//! TS1196

//# catch clause variable cannot have an initializer
// spec: TypeScript TS1197
console.log("a");
try { } catch (e = 1) { }
//! TS1197

//# an extended Unicode escape value must be between 0x0 and 0x10FFFF inclusive
// spec: TypeScript TS1198
const s = "\u{110000}";
//! TS1198

//# unterminated Unicode escape sequence
// spec: TypeScript TS1199
const s = "\u{67";
//! TS1199

//# import assignment cannot be used when targeting ECMAScript modules
// spec: TypeScript TS1202
import a = require("./a.ts");
console.log(1);
//@ a.ts
export const a = 1;
//! TS1202

//# export assignment cannot be used when targeting ECMAScript modules
// spec: TypeScript TS1203
console.log(1);
//@ a.ts
const a = 1;
export = a;
//! TS1203

//# invalid optional chain from new expression
// spec: TypeScript TS1209
class A { b(): number { return 1; } }
const x = new A?.b();
//! TS1209

//# identifier expected
// spec: TypeScript TS1213
class yield {}
//! TS1213

//# identifier expected
// spec: TypeScript TS1214
const { a: yield } = { a: 1 };
//! TS1214

//# A type predicate is only allowed in return type position for functions and methods
// spec: TypeScript TS1228
type T = asserts this is string;
//! TS1228

//# 'abstract' modifier can only appear on a class, method, or property declaration
// spec: TypeScript TS1242
abstract function f<T>(x: T): T { return x; }
//! TS1242

//# A definite assignment assertion '!' is not permitted in this context
// spec: TypeScript TS1255
class A { m!(): void {} }
//! TS1255

//# identifier expected
// spec: TypeScript TS1262
let await = 1;
//! TS1262

//# 'accessor' modifier can only appear on a property declaration
// spec: TypeScript TS1275
accessor export { V1 };
//! TS1275
//! TS2304

//# 'await' expressions are only allowed within async functions and at the top levels of modules
// spec: TypeScript TS1308
async function f(): Promise<number> { return 1; } class A { x: number = await f(); }
//! TS1308

//# this use of 'import' is invalid
// spec: TypeScript TS1326
const x = import<string>('./m');
//! TS1326
//! TS2307

//# module './shapes.ts' does not refer to a type, but is used as a type here
// spec: TypeScript TS1340
const p: import('./shapes.ts') | null = null; console.log(p === null);
//@ shapes.ts
export interface Point { x: number; y: number }
export class Box<T> { constructor(readonly item: T) {} }
export type Metre = number;
export const origin = { x: 0, y: 0 };
//! TS1340

//# A void result is not tested
// spec: TypeScript TS1345
function f(): void { }
console.log(!f());
//! TS1345

//# type 'string' does not satisfy the expected type 'number'
// spec: TypeScript TS1360
const n = "bad" satisfies number;
//! TS1360

//# 'f' cannot be used as a value because it was imported using 'import type'
// spec: TypeScript TS1361
import type { f } from "./a.ts";
f();
//@ a.ts
export function f(): void {}
//! TS1361

//# 'D' cannot be used as a value because it was exported using 'export type'
// spec: TypeScript TS1362
import D from './a.ts';
console.log(new D().x);
//@ a.ts
import * as ns from './b.ts';
export default ns.T;
//@ b.ts
export class C { x = 1; }
export type { C as T };
//! TS1362
//! TS2339

//# octal escape sequences are not allowed
// spec: TypeScript TS1487
const s = "\01";
//! TS1487

//# escape sequence '8' is not allowed
// spec: TypeScript TS1488
const s = "\8";
//! TS1488

//# decimals with leading zeros are not allowed
// spec: TypeScript TS1489
const n = 09;
//! TS1489

//# 'export' modifier cannot appear on a 'using' declaration
// spec: TypeScript TS1491
export using x = null;
//! TS1491

//# 'using' declarations are not allowed in 'case' or 'default' clauses unless contained within a block
// spec: TypeScript TS1547
switch (1) { case 1: using x = null; }
//! TS1547

//# static members cannot reference class type parameters
// spec: TypeScript TS2302
class Box<T> { static empty: T[] = []; }
//! TS2302

//# cannot find name 'Buffer'
// spec: TypeScript TS2304
const bytes = Buffer.from([0x12, 0x34, 0x56, 0x78]);
console.log(bytes.readUInt16BE(0), bytes.readUInt16BE(2));
//! TS2304

//# cannot find name 'Inner'
// spec: TypeScript TS2304
const C = class Inner {}; new Inner();
//! TS2304

//# alone The host does not grant TextDecoder
const x = new TextDecoder();
//! Ambient TextDecoder access is not in Caldril at level 4. Pass the value as input or use a declared, granted host service.

//# cannot find name 'break'
// spec: TypeScript TS2304
function f(x: break) {}
//! TS2304

//# cannot find name 'missing'
// spec: TypeScript TS2304
console.log(missing);
//! TS2304

//# cannot find name 'process'
// spec: TypeScript TS2304
console.log(process.stdin);
//! TS2304

//# cannot find name 'process'
// spec: TypeScript TS2304
const args = process.argv.slice(2);
const verbose = args.includes("--verbose");
const nameFlag = args.indexOf("--name");
const name = nameFlag < 0 ? "world" : (args.at(nameFlag + 1) ?? "world");
console.log(`Hello, ${name} (${verbose ? "verbose" : "quiet"})`);
//! TS2304

//# alone cannot find module './a.ts' or its corresponding type declarations
// spec: TypeScript TS2307
import { a } from "./a.ts";
console.log(a);
//! note: The project lists the files main.ts.
//! TS2307

//# alone cannot find module './missing.ts' or its corresponding type declarations
// spec: TypeScript TS2307
import { a } from "./missing.ts";
console.log(a);
//@ a.ts
export const a = 1;
//! note: The project lists the files main.ts, a.ts.
//! TS2307

//# alone cannot find module 'Absent/a.ts' or its corresponding type declarations
// spec: TypeScript TS2307
function f<T>(x: T): import('Absent/a.ts').Point[] { return []; } console.log(f(1).length);
//@ shapes.ts
export interface Point { x: number; y: number }
export class Box<T> { constructor(readonly item: T) {} }
export type Metre = number;
export const origin = { x: 0, y: 0 };
//! note: The project lists the files main.ts, shapes.ts.
//! TS2307

//# alone cannot find module 'Core/core.ts' or its corresponding type declarations
// spec: TypeScript TS2307
import { one } from "Core/core.ts";
console.log(one());
//! note: The project lists the files main.ts.
//! TS2307

//# alone cannot find module 'Core/other.ts' or its corresponding type declarations
// spec: TypeScript TS2307
import { one } from "Core/other.ts";
console.log(one());
//@ Core/core.ts
export function one(): number { return 1; }
//! note: The TypeScript project 'Core_0' has no file 'other.ts'. It has: core.ts.
//! TS2307

//# alone cannot find module 'lodash' or its corresponding type declarations
// spec: TypeScript TS2307
import { a } from "lodash";
console.log(a);
//! note: The project lists the files main.ts.
//! TS2307

//# alone cannot find module 'project/a.ts' or its corresponding type declarations
// spec: TypeScript TS2307
import { a } from "project/a.ts";
console.log(a);
//@ a.ts
export const a = 1;
//! note: The project lists the files main.ts, a.ts.
//! TS2307

//# module "./a.ts" has already exported a member named 'z'
// spec: TypeScript TS2308
import { w } from "./hub.ts";
console.log(w);
//@ hub.ts
export * from "./a.ts";
export * from "./b.ts";
//@ a.ts
export const z = 1;
export const w = 0;
//@ b.ts
export const z = 2;
//! TS2308

//# type 'A' recursively references itself as a base type
// spec: TypeScript TS2310
interface A extends B { x: number; } interface B extends A { y: number; } const a: A = { x: 1, y: 2 }; console.log(a.y);
//! TS2310
//! TS2310
//! TS2339
//! TS2353

//# type '"y"' is not assignable to type '"x"'
// spec: TypeScript TS2322
interface X { x: "x"; }
const show = (value: X) => console.log(value.x);
async function f(): Promise<X> { return new Promise(resolve => resolve({ x: "y" })); }
//! TS2322

//# type 'IPart | Row' is not assignable to type 'Row'
// spec: TypeScript TS2322
export interface Row { readonly kind: 'row'; readonly id: string; readonly note?: string; }
/** @library gen */
export interface Arguments { readonly [name: string]: number | string | undefined; }
/** @library gen */
export declare const Arguments: { fromEntries(entries: readonly (readonly [string, number | string])[]): Arguments; };
/** @library gen */
export interface Tagged { readonly kind: 'tagged'; readonly count: number; }
/** @library gen */
export interface IPart { readonly name: string; size(): number; }
/** @library gen */
export declare const Generators: {
    pick(what: Arguments | Row): Arguments | Row;
    all(what: readonly (IPart | Row | number | undefined)[]): (IPart | Row | number | undefined)[];
    tagged(): Tagged;
};
/** @library gen */
export declare const Log: { note(text: string): void; };
const part = create<IPart>();
function f(value: IPart | Row): Row { return value; }
//! TS2322

//# type 'JsonObject' is not assignable to type 'Record<string, JsonValue>'
// spec: TypeScript TS2322
function f(o: JsonObject): Record<string, JsonValue> { return o; }
//! TS2322

//# type 'RegExpMatchArray | null' is not assignable to type 'string[]'
// spec: TypeScript TS2322
const all: string[] = "a".match(/a/g);
//! TS2322

//# type 'T[]' is not assignable to type 'number'
// spec: TypeScript TS2322
function f<T>(x: T | T[]): number { if (Array.isArray(x)) { const n: number = x; return n; } return 0; } console.log(f(1));
//! TS2322

//# type 'boolean' is not assignable to type 'number'
// spec: TypeScript TS2322
import { take } from "Lib/lib.ts";
take({ value: false });
//@ Lib/lib.ts
export interface Query { [key: string]: number }
export function take(query: Record<string, number>): void {}
//! TS2322

//# type 'boolean' is not assignable to type 'number'
// spec: TypeScript TS2322
import { take } from "Lib/lib.ts";
take({ value: false });
//@ Lib/lib.ts
export interface Query { [key: string]: number }
export function take(query: Query): void {}
//! TS2322

//# type 'boolean' is not assignable to type 'number'
// spec: TypeScript TS2322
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
part.sum({ a: 1, bad: true });
//! TS2322

//# type 'number | undefined' is not assignable to type 'number'
// spec: TypeScript TS2322
function f(a: number[]): number { return a.pop(); }
//! TS2322

//# type 'number' is not assignable to type 'never'
// spec: TypeScript TS2322
interface X { a: number; b: string } function f(x: X, k: keyof X) { for (x[k] of [2]) {} }
//! TS2322

//# type 'number' is not assignable to type 'string'
// spec: TypeScript TS2322
let s = ""; const xs = [1]; [s] = xs; console.log(s);
//! TS2322

//# type 'number' is not assignable to type 'string'
// spec: TypeScript TS2322
const s: string = 3;
//! TS2322

//# type 'number' is not assignable to type 'string'
// spec: TypeScript TS2322
const pair: [number, string] = [1, 2];
//! TS2322

//# type 'number' is not assignable to type 'string'
// spec: TypeScript TS2322
let s: string = 1; console.log(missing); let a: typeof a = 1;
//! TS2304
//! TS2322
//! TS2502

//# type 'number' is not assignable to type 'string'
// spec: TypeScript TS2322
const f: (x: number) => string = (x) => x;
//! TS2322

//# type 'string' is not assignable to type 'number'
// spec: TypeScript TS2322
async function wrong(): Promise<number> { return Promise.resolve("wrong"); }
//! TS2322

//# type 'string' is not assignable to type 'number'
// spec: TypeScript TS2322
const read = (): number => "bad";
//! TS2322

//# type 'string' is not assignable to type 'number'
// spec: TypeScript TS2322
const C = class { read(): number { return 'bad'; } };
//! TS2322

//# type 'string' is not assignable to type 'number'
// spec: TypeScript TS2322
const values = { good: 1, bad: "wrong" } satisfies Record<string, number>;
//! TS2322

//# type 'symbol' is not assignable to type 'unique symbol'
// spec: TypeScript TS2322
const key: unique symbol = (Symbol)();
//! TS2322

//# type 'symbol' is not assignable to type 'unique symbol'
// spec: TypeScript TS2322
export const s: unique symbol = (Symbol)(); console.log(typeof s);
//! TS2322

//# type 'undefined' is not assignable to type 'JsonValue'
// spec: TypeScript TS2322
const v: JsonValue[] = [undefined];
//! TS2322

//# type 'undefined' is not assignable to type 'number'
// spec: TypeScript TS2322
const x: number = void 0;
//! TS2322

//# type 'undefined' is not assignable to type 'string'
// spec: TypeScript TS2322
function f(): string { return void 0; }
//! TS2322

//# alone An unchecked IteratorResult value cannot be used as text
function id<T>(x:T):T{return x;}const r:IteratorResult<number>={value:1,done:true};const s:string=id(r.value);console.log(s);
//! Asserting a primitive type without a check is not in Caldril at level 4. Check the primitive with typeof first.

//# type 'void' is not assignable to type 'number'
// spec: TypeScript TS2322
function f(): void {} const n: number = f();
//! TS2322

//# type '{ x
// spec: TypeScript TS2322
interface X { x: "x"; }
const show = (value: X) => console.log(value.x);
async function f(): Promise<X[]> { return Promise.all([Promise.resolve({ x: "y" })]); }
//! TS2322

//# alone A string yields a UTF-16 code unit
const s = 'text'; console.log(s.charCodeAt(0));
//= 116

//# property 'clear' does not exist on type 'ReadonlyMap<string, number>'
// spec: TypeScript TS2339
function f(m: ReadonlyMap<string, number>): void { m.forEach((v,k,table) => table.clear()); }
//! TS2339

//# property 'copyWithin' does not exist on type 'readonly number[]'
// spec: TypeScript TS2339
const a: readonly number[] = [1]; a.copyWithin(0, 0);
//! TS2339

//# alone The String constructor can make a character
console.log(String.fromCharCode(97));
//= a

//# property 'length' does not exist on type 'MapIterator<[string, number]>'
// spec: TypeScript TS2339
const m = new Map<string, number>([['a', 1]]);
console.log(m.entries().length);
//! TS2339

//# alone Unicode normalization requires a library
const s: string = "abc"; console.log(s.normalize());
//! = Unicode normalization is not available yet and will come as a library. Normalize the text with a declared Unicode service.

//# alone An Array.isArray branch cannot make a readonly array writable
function f<T>(x: number | number[] | readonly string[], y: T): void { if (Array.isArray(x)) { x.push(1); } }
const names: readonly string[] = ['start']; f(names, 2);
//! TS2339

//# alone A subclass inherits the optional Error stack
class Code { constructor(readonly n: number) {} toString(): string { return "code " + this.n; } }
class Silent { constructor(readonly n: number) {} }
class Hidden { private toString(): string { return "h"; } show(): string { return this.toString(); } }
class Failure extends Error { constructor(message: string) { super(message); this.name = "Failure"; } }
class Own extends Error { override toString(): string { return "own"; } }
class Box<T> { constructor(readonly value: T) {} toString(radix?: number): string { return `box ${String(this.value as unknown)}`; } }
const message = (e: unknown): string => e instanceof Error ? e.message : String(e);
function f(e: Failure | undefined): void { console.log(e?.stack); }
f(undefined);
//= undefined

//# property 'x' does not exist on type 'Both'
// spec: TypeScript TS2339
type Both = string | { x: number }; function wrong(b: Both): number { return b.x; }
//! TS2339

//# property 'x' does not exist on type 'Choice'
// spec: TypeScript TS2339
type Choice = { kind: "a" | "b"; x: number } | { kind: "c" };
function f(c: Choice): number { return c.kind !== "a" ? c.x : 0; }
//! TS2339

//# argument of type '"blue"' is not assignable to parameter of type '"green" | "red"'
// spec: TypeScript TS2345
function choose<T extends string>(options: T[], initial: NoInfer<T>): T {
  for (const option of options) if (option === initial) return option;
  return options[0];
}
const picked = choose(["red", "green"], "blue");
//! TS2345

//# argument of type '"c"' is not assignable to parameter of type 'keyof T'
// spec: TypeScript TS2345
type T={a:string,b:number};function f(x:T,k:keyof T){return x[k];}console.log(f({a:'v',b:2},'c'));
//! TS2345

//# argument of type '"other"' is not assignable to parameter of type '"x"'
// spec: TypeScript TS2345
class Box<E extends Record<string, unknown>> { keys = new Set<keyof E>(); }
function make<T extends Record<string, unknown>>() { return new Box<T>(); }
const b = make<{x: number}>(); b.keys.add('other');
//! TS2345

//# argument of type '"other"' is not assignable to parameter of type 'Choice'
// spec: TypeScript TS2345
type Choice = "a" | "b"; function take(c: Choice): string { return c; } console.log(take("other"));
//! TS2345

//# argument of type '"y"' is not assignable to parameter of type '"x"'
// spec: TypeScript TS2345
const a: 'x'[] = ['x']; const b: 'y'[] = ['y']; a.unshift(...b);
//! TS2345

//# argument of type '1' is not assignable to parameter of type 'never'
// spec: TypeScript TS2345
function f(x: never): void {} f(1);
//! TS2345

//# alone An unchecked JSON value is not a verified recursive argument
type J = null | boolean | number | string | J[] | { [key: string]: J };
function f(j: J) { } f(JSON.parse('{}'));
//! Accessing an object through `any` or `unknown` is not in Caldril at level 4. Check the fields and construct a typed object.

//# alone Object.fromEntries accepts a number key
const m = new Map<number, number>([[1, 3]]); const obj = Object.fromEntries(m);
console.log(obj[1] ?? -1);
//= 3

//# argument of type 'Map<string, string>' is not assignable to parameter of type 'A'
// spec: TypeScript TS2345
/** @library a */ export type A = ReadonlyMap<string, number>;
/** @library a */ export interface I { m(a: A): void; }
function f(i: I): void { i.m(new Map([['a', 'b']])); }
//! TS2345

//# argument of type 'Narrow' is not assignable to parameter of type 'Wide'
// spec: TypeScript TS2345
interface Wide { pick<T extends string>(x:T): string; }
class Narrow { pick<T extends "x">(x:T): string { return x; } }
function run(w:Wide): string { return w.pick("y"); }
console.log(run(new Narrow()));
//! TS2345

//# argument of type 'P' is not assignable to parameter of type 'Numbers'
// spec: TypeScript TS2345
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
class P { a = 1; } part.sum(new P());
//! TS2345

//# Set union preserves both element types and insertion order
const mixed = new Set([1]).union(new Set(["x"]));
console.log([...mixed].join(), mixed.size);
//= 1,x 2

//# argument of type 'number' is not assignable to parameter of type 'object'
// spec: TypeScript TS2345
new WeakMap<object, number>().get(1);
//! TS2345

//# argument of type 'number' is not assignable to parameter of type 'object'
// spec: TypeScript TS2345
function f(x: object): void { } f(1);
//! TS2345

//# argument of type 'number' is not assignable to parameter of type 'string'
// spec: TypeScript TS2345
const err = new Error(42);
//! TS2769

//# alone Array.from checks the declared item type
Array.from<string>([1, 2]);
//! TS2769
//! TS2769

//# argument of type 'number[][]' is not assignable to parameter of type 'Iterable<readonly [number, number]>'
// spec: TypeScript TS2345
const rows: number[][] = [[1], [2, 3]]; const invalid = new Map<number, number>(rows);
//! TS2769

//# argument of type 'string' is not assignable to parameter of type 'number'
// spec: TypeScript TS2345
const m = new Map<string, number>(); m.getOrInsert("x", "bad");
//! TS2345

//# argument of type 'string' is not assignable to parameter of type 'number'
// spec: TypeScript TS2345
function f(n: number): number; function f(n: number | string) { return 1; } f('s');
//! TS2345

//# argument of type 'string' is not assignable to parameter of type 'number'
// spec: TypeScript TS2345
function f(n: number): number { return n; } f("x");
//! TS2345

//# argument of type 'string' is not assignable to parameter of type 'number'
// spec: TypeScript TS2345
const sum = (...ns: number[]): number => ns.length; const alias = sum; console.log(alias("x"));
//! TS2345

//# argument of type 'string' is not assignable to parameter of type 'number'
// spec: TypeScript TS2345
type Events = { count: number; title: string };
function on<K extends keyof Events>(key: K, value: Events[K]): void {}
on("count", "bad");
//! TS2345

//# argument of type 'string' is not assignable to parameter of type 'number'
// spec: TypeScript TS2345
class A { f(x: number): number { return x; } } function m(n: number): A | null { return n > 0 ? new A() : null; } console.log(m(1)?.f("a") ?? 0);
//! TS2345

//# argument of type 'string' is not assignable to parameter of type 'number'
// spec: TypeScript TS2345
const f = (x: number) => x; f("s");
//! TS2345

//# argument of type 'string' is not assignable to parameter of type 'number'
// spec: TypeScript TS2345
const a: number[] = []; a.push("wrong");
//! TS2345

//# argument of type 'string' is not assignable to parameter of type 'number'
// spec: TypeScript TS2345
class Box<T> { value: T; constructor(value: T) { this.value = value; } } console.log(new Box<number>("x").value);
//! TS2345

//# argument of type 'undefined' is not assignable to parameter of type '{}'
// spec: TypeScript TS2345
function f(x: {}): void { } f(undefined);
//! TS2345

//# this expression is not callable
// spec: TypeScript TS2349
const s = "ab";
console.log(s.length());
//! TS2349

//# object literal may only specify known properties, and 'y' does not exist in type '{ kind
// spec: TypeScript TS2353
type Choice = { kind: "p"; x: number } | { kind: "q"; y: string }; const value: Choice = { kind: "p", y: "bad" };
//! TS2353

//# object literal may only specify known properties, and 'z' does not exist in type 'Shape'
// spec: TypeScript TS2353
type Shape = { x: number } | { y: number }; const s: Shape = { z: 2 };
//! TS2353

//# an arithmetic operand must be of type 'any', 'number', 'bigint' or an enum type
// spec: TypeScript TS2356
class A { s: string = "x"; m(): void { this.s++; } } const a = new A(); a.m(); console.log(a.s);
//! TS2356

//# the left-hand side of an 'instanceof' expression must be of type 'any', an object type or a type parameter
// spec: TypeScript TS2358
import { Point } from "Shapes/point.ts";
function f(n: number | string): boolean { return n instanceof Point; }
console.log(f(1));
//@ Shapes/point.ts
export class Point { x = 1; }
export class Box<T> { constructor(readonly v: T) {} }
//@ Shapes/facade.ts
import { Point } from "./point.ts";
export const P = Point;
//! TS2358

//# function lacks ending return statement and return type does not include 'undefined'
// spec: TypeScript TS2366
function read(x: boolean): number { if (x) return 1; }
//! TS2366

//# this comparison appears to be unintentional because the types 'true' and 'false' have no overlap
// spec: TypeScript TS2367
const t = true; const f = false; console.log(t === f);
//! TS2367

//# parameter 'a' cannot reference identifier 'b' declared after it
// spec: TypeScript TS2373
function f(a: number = b, b: number = 1): number { return a; } console.log(f());
//! TS2373

//# constructors for derived classes must contain a 'super' call
// spec: TypeScript TS2377
class A { constructor(x: number) { } } class B extends A { constructor() { console.log(1); } }
//! TS2377

//# property 'm' in type 'B' is not assignable to the same property in base type 'A'
// spec: TypeScript TS2416
class A { m<T>(x: T): T { return x; } } class B extends A { override m(x: number): number { return x; } } console.log(new B().m(1));
//! TS2416

//# class 'A' used before its declaration
// spec: TypeScript TS2449
const a = new A(); class A { }
//! TS2449

//# cannot redeclare block-scoped variable 'd'
// spec: TypeScript TS2451
let d = 1; let d = 2; console.log(d);
//! TS2451
//! TS2451

//# module '"a"' declares 'hidden' locally, but it is not exported
// spec: TypeScript TS2459
import { hidden } from "./a.ts";
console.log(hidden);
//@ a.ts
const hidden = 1;
export const shown = hidden;
//! TS2459

//# the type returned by the 'next()' method of an iterator must have a 'value' property
// spec: TypeScript TS2490
class It { next(): { done: boolean } { return { done: true }; } [Symbol.iterator](): It { return this; } } for (const x of new It()) {}
//! TS2490

//# 'A' is referenced directly or indirectly in its own base expression
// spec: TypeScript TS2506
class A extends A { }
//! TS2506

//# cannot create an instance of an abstract class
// spec: TypeScript TS2511
abstract class Base { run(): number { return 1; } }
const b = new Base();
console.log(b.run());
//! TS2511

//# cannot create an instance of an abstract class
// spec: TypeScript TS2511
abstract class Base {}
function make(c: abstract new () => Base): Base { return new c(); }
make(Base);
//! TS2511

//# overload signatures must all be abstract or non-abstract
// spec: TypeScript TS2512
function f(x: string): void; function f(x: number): void; abstract function f(x: string | number): void {}
//! TS1242
//! TS2512
//! TS2512

//# non-abstract class 'Impl' does not implement inherited abstract member go from class 'Base'
// spec: TypeScript TS2515
abstract class Base { abstract go(): void; }
class Impl extends Base { }
new Impl();
//! TS2515

//# object is possibly 'null'
// spec: TypeScript TS2531
class A { v: number = 1; } function m(n: number): A | null { return n > 0 ? new A() : null; } console.log(m(1).v);
//! TS2531

//# object is possibly 'undefined'
// spec: TypeScript TS2532
function f(a: string[]): number { return a.shift().length; }
//! TS2532

//# object is possibly 'undefined'
// spec: TypeScript TS2532
class H { m?(): number; }
new H().m();
//! TS2722

//# A function returning 'never' cannot have a reachable end point
// spec: TypeScript TS2534
function bad(): never {}
//! TS2534

//# cannot assign to 'a' because it is a read-only property
// spec: TypeScript TS2540
function f(d: Readonly<Record<'a', number>>) { d.a = 1; }
//! TS2540

//# cannot assign to 'count' because it is a read-only property
// spec: TypeScript TS2540
import * as m from "./a.ts";
m.count = 2;
//@ a.ts
export let count = 1;
//! TS2540

//# cannot assign to 'renamed' because it is a read-only property
// spec: TypeScript TS2540
type Rename<T> = { [K in keyof T as "renamed"]: T[K] };
function write(v: Rename<{ readonly x: number }>) { v.renamed = 3; }
//! TS2540

//# cannot assign to 'step' because it is a read-only property
// spec: TypeScript TS2540
import { Part } from "Parts/part.ts";
Part.step = 3;
console.log(Part.hidden);
//@ Parts/part.ts
export class Part<T> {
    static readonly step = 2;
    static total = Part.step;
    static readonly items: number[] = [1];
    protected static hidden = 4;
}
export function change(): number { Part.total = 20; return 3; }
export function items(): number[] { return Part.items; }
//! TS2445
//! TS2540

//# cannot assign to 'x' because it is a read-only property
// spec: TypeScript TS2540
class P { readonly x: number = 1; } const p = new P(); [p.x] = [2]; console.log(p.x);
//! TS2540

//# level 3 index signature in type 'Readonly<Record<string, number>>' only permits reading
// spec: TypeScript TS2542
import { make } from "Lib/lib.ts"; make()["up"] = 1;
//@ Lib/lib.ts
export function make(): Readonly<Record<string, number>> { return { up: 6 }; }
export function total(counts: Readonly<Record<string, number>>): number { return counts["up"]; }
//! TS2542

//# the type returned by the 'return()' method of an async iterator must be a promise for a type with a 'value' property
// spec: TypeScript TS2547
class It { async next(): Promise<{ done: boolean; value: number }> { return { done: false, value: 1 }; } async return(): Promise<{ done: boolean }> { return { done: true }; } [Symbol.asyncIterator](): It { return this; } } for await (const x of new It()) { break; }
//! TS2547

//# cannot find name 'creates'
// spec: TypeScript TS2552
import * as a from './a.ts';
export { a };
//@ a.ts
export { creates };
//! TS2552

//# expected 1 arguments, but got 0
// spec: TypeScript TS2554
function f(n: number): number { return n; } f();
//! TS2554

//# property 'x' has no initializer and is not definitely assigned in the constructor
// spec: TypeScript TS2564
class A { accessor x: number; }
console.log(new A().x);
//! TS2564

//# A rest element cannot have a property name
// spec: TypeScript TS2566
const { ...a: b } = {a: 1};
//! TS2566

//# unused '@ts-expect-error' directive
// spec: TypeScript TS2578
/* @ts-nocheck */
// @ts-expect-error
const a = 1;
//! TS2578

//# unused '@ts-expect-error' directive
// spec: TypeScript TS2578
const first = 0;
// @ts-nocheck
// @ts-expect-error
const a = 1;
//! TS2578

//# cannot assign to 'fixed' because it is a constant
// spec: TypeScript TS2588
const fixed = 1; let variable = fixed; variable = 2; console.log(variable); fixed = 2;
//! TS2588

//# alone cannot find name 'node:fs'
// spec: TypeScript TS2591
import { readFileSync } from 'node:fs';
//! TS2591

//# cannot assign to 'count' because it is an import
// spec: TypeScript TS2632
import { count } from "./a.ts";
count = 2;
//@ a.ts
export let count = 1;
//! TS2632

//# cannot assign to 'count' because it is an import
// spec: TypeScript TS2632
import { count } from "Core/core.ts";
count = 1;
console.log(count);
//@ Core/core.ts
export let count = 0;
//! TS2632

//# cannot export 'setTimeout'
// spec: TypeScript TS2661
import * as a from './a.ts';
export { a };
//@ a.ts
export { setTimeout };
//! TS2661

//# type 'string' is not comparable to type 'number'
// spec: TypeScript TS2678
const n = 1 + 1; switch (n) { case "a": break; }
//! TS2678

//# 'this' implicitly has type 'any' because it does not have a type annotation
// spec: TypeScript TS2683
class A { x: number = 7; m(): () => number { return function (): number { return this.x; }; } } console.log(new A().m()());
//! TS2683

//# namespace '"shapes"' has no exported member 'Missing'
// spec: TypeScript TS2694
const p: import('./shapes.ts').Missing | null = null; console.log(p === null);
//@ shapes.ts
export interface Point { x: number; y: number }
export class Box<T> { constructor(readonly item: T) {} }
export type Metre = number;
export const origin = { x: 0, y: 0 };
//! TS2694

//# left side of comma operator is unused and has no side effects
// spec: TypeScript TS2695
const q = (1, 2);
//! TS2695

//# spread types may only be created from object types
// spec: TypeScript TS2698
function f(u: unknown): void { const o = { ...u }; }
//! TS2698

//# subsequent property declarations must have the same type
// spec: TypeScript TS2717
declare global { interface Point { x: number } }
//@ second.ts
declare global { interface Point { x: string } }
//! TS2717

//# property 'x' is used before its initialization
// spec: TypeScript TS2729
class P { doubled = this.x * 2; constructor(private x: number) {} }
console.log(new P(1).doubled);
//! TS2729

//# operator '+' cannot be applied to type 'bigint'
// spec: TypeScript TS2736
console.log(+1n);
//! TS2736

//# type 'TemplateStringsArray' is missing the following properties from type 'string[]'
// spec: TypeScript TS2740
/** @intrinsic provider_not_found */
declare function notFound(data: string[], moduleName: string, digest: string, typeName: string): void;
notFound`a${"b"}c${"d"}e${"f"}`;
//! TS2740

//# property 'a' is missing in type 'B' but required in type 'A'
// spec: TypeScript TS2741
class A { a: number = 1; } class B { b: number = 1; } const a: A = new B();
//! TS2741

//# property 'y' is missing in type '{ x
// spec: TypeScript TS2741
interface Pair { x: number; y: number; } const bad: Pair = { x: 1 };
//! TS2741

//# property 'y' is missing in type '{ x
// spec: TypeScript TS2741
const p: Point = { x: 1 };
//@ first.ts
declare global { interface Point { x: number } }
//@ second.ts
declare global { interface Point { y: number } }
//! TS2741

//# 'P' refers to a value, but is being used as a type here
// spec: TypeScript TS2749
import { P } from "Shapes/facade.ts";
const point: P = new P();
//@ Shapes/point.ts
export class Point { static n = 1; }
//@ Shapes/facade.ts
import { Point } from "./point.ts";
export const P = Point;
//! TS2749

//# no overload matches this call
// spec: TypeScript TS2769
const m = new Map<string, number>(); Array.from(m, (x: number) => x);
//! TS2769

//# no overload matches this call
// spec: TypeScript TS2769
class Row { index: number = 0; }
function compose<T>(g: T, options: {}, row: number): T;
function compose<T>(g: T, options: {}, row: Row): T;
function compose<T>(g: T, options: {}, row: number | Row): T { return g; }
console.log(compose(1, {}, "not-a-row"));
//! TS2769

//# no overload matches this call
// spec: TypeScript TS2769
async function f(): Promise<number> { return 1; } Promise.all(f());
//! TS2769

//# 'a' is specified more than once, so this usage will be overwritten
// spec: TypeScript TS2783
function run0(x: boolean) { interface T { a?: { n: number }; b: { n: number }; c?: { n: number } } class M { a: { n: number } = { n: 1 }; c: { n: number } = { n: 3 }; }  const show = (v: { n: number } | undefined) => v === undefined ? "-" : v.n + ""; function f<U>(u: U): U { return u; } const r = f<T>({ a: { n: 5 }, ...new M(), b: { n: 4 } }); console.log(show(r.a), show(r.b), show(r.c)); }
run0(true);
run0(false);
//! TS2783

//# the initializer of a 'using' declaration must be either an object with a '[Symbol.dispose]()' method, or be 'null' or 'undefined'
// spec: TypeScript TS2850
{ using x = { [Symbol.dispose](n: number) {} }; }
//! TS2850

//# the initializer of an 'await using' declaration must be either an object with a '[Symbol.asyncDispose]()' or '[Symbol.dispose]()' method, or be …
// spec: TypeScript TS2851
class Bad { [Symbol.asyncDispose]() { return 4; } } { await using x = new Bad(); }
//! TS2851

//# 'await using' statements are only allowed within async functions and at the top levels of modules
// spec: TypeScript TS2852
function f() { await using x = null; }
//! TS2852

//# this kind of expression is always truthy
// spec: TypeScript TS2872
if (1n) console.log(1);
//! TS2872

//# this member cannot have an 'override' modifier because its containing class 'A' does not extend another class
// spec: TypeScript TS4112
class A { override m(): number { return 1; } }
//! TS4112

//# this member cannot have an 'override' modifier because it is not declared in the base class 'A'
// spec: TypeScript TS4113
class A { }
class B extends A { override x: number = 1; }
console.log(new B().x);
//! TS4113

//# alone A method override may omit the optional override modifier
class A { m(): number { return 1; } }
class B extends A { m(): number { return 2; } }
console.log(new B().m());
//= 2

//# A labeled tuple element is declared as optional with a question mark after the name and before the colon, rather than after the type
// spec: TypeScript TS5086
type T = [x: number?];
//! TS5086

//# A labeled tuple element is declared as rest with a '...' before the name, rather than before the type
// spec: TypeScript TS5087
type T = [x: ...string[]];
//! TS5087

//# parameter 'x' implicitly has an 'any' type
// spec: TypeScript TS7006
const f = (x) => x; class A { x: number; } console.warn("x");
//! TS7006
//! TS2564

//# alone The host does not grant fetch
globalThis.fetch('x');
//! Ambient fetch access is not in Caldril at level 4. Supply the response as input or use a declared, granted network service.

//# unreachable code detected
// spec: TypeScript TS7027
while (true) { } console.log(1);
//! TS7027

//# unused label
// spec: TypeScript TS7028
P: while (true) { break Q; }
//! TS1116
//! TS7028

//# unused label
// spec: TypeScript TS7028
L: L: while (true) { break L; }
//! TS1114
//! TS7028

//# unused label
// spec: TypeScript TS7028
L: for (let i = 0; i < 2; i++) { const f = () => { continue L; }; }
//! TS1107
//! TS7028

//# fallthrough case in switch
// spec: TypeScript TS7029
switch (1 + 1) { case 1: console.log(1); case 2: console.log(2); }
//! TS7029

//# not all code paths return a value
// spec: TypeScript TS7030
function f(x: number): number | undefined { if (x > 1) return 1; }
//! TS7030

//# element implicitly has an 'any' type because expression of type '"c"' can't be used to index type 'Record<Category, string>'
// spec: TypeScript TS7053
type Category = "a" | "b";
const names: Record<Category, string> = { a: "first", b: "last" };
console.log(names["c"]);
//! TS7053

//# element implicitly has an 'any' type because expression of type 'string' can't be used to index type '{ a
// spec: TypeScript TS7053
const obj = { a: 1, b: 2 }; function get(k: string): number { return obj[k]; }
//! TS7053

//# A mapped type may not declare properties or methods
// spec: TypeScript TS7061
type T = { [K in 'x']: number; y: string };
//! TS7061

//# index signature, which lacks type annotation, implicitly has an 'any' type
// spec: TypeScript TS7062
interface I { [public a] }
//! TS1018
//! TS2369
//! TS7006
//! TS7062

//# JSDoc types can only be used inside documentation comments
// spec: TypeScript TS8020
type T = *;
//! TS8020

//# '!' at the end of a type is not valid TypeScript syntax
// spec: TypeScript TS17019
type T = string!;
//! TS17019

//# '?' at the start of a type is not valid TypeScript syntax
// spec: TypeScript TS17020
type T = ?string;
//! TS17020

//# classes may not have a field named 'constructor'
// spec: TypeScript TS18006
class C { 'constructor': number = 1; }
//! TS18006

//# property '#x' is not accessible outside class 'A' because it has a private identifier
// spec: TypeScript TS18013
class A { #x = 1; }
class B { m(a: A): number { return a.#x; } }
console.log(new B().m(new A()));
//! TS18013

//# an optional chain cannot contain private identifiers
// spec: TypeScript TS18030
class C { #b = 1; m(c: C | undefined): void { c?.#b; } }
//! TS18030

//# 'for await' loops cannot be used inside a class static block
// spec: TypeScript TS18038
class A { static { for await (const n of [1]) { console.log(n); } } }
//! TS18038

//# alone A capture typed any needs a check
console.log("a".replace(/(a)/, (m, c) => c.toUpperCase()));
//! Using a value of type `any` without narrowing it is not in Caldril at level 4. Give the value a concrete type or narrow it from unknown before use.

//# alone A rejection typed any needs a check
const outcomes = await Promise.allSettled([Promise.reject(new Error())]);
for (const item of outcomes) if (item.status === "rejected") console.log(item.reason.message);
//! Using a value of type `any` without narrowing it is not in Caldril at level 4. Give the value a concrete type or narrow it from unknown before use.

//# 'a' is possibly 'undefined'
// spec: TypeScript TS18048
function read(a: string | undefined, b: string | undefined): number { if (a !== undefined || b !== undefined) return a.length + b.length; return 0; }
//! TS18048
//! TS18048

//# 'x' is possibly 'undefined'
// spec: TypeScript TS18048
function f(x: string | undefined): number {
  const read = () => x.length;
  return x === undefined ? 0 : read();
}
//! TS18048
