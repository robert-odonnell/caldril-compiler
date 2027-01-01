//# native interface, an untagged interface stays ordinary
/** Looks native; @library is only prose here.
 * @version 3
 * @grants model */
export interface IDocument { title(): string; }
const doc: IDocument = { title() { return "plain"; } };
console.log(doc.title());
//= plain

//# native statics, a modules own create is the one it exports
import { create } from './own.ts';
const make = create;
console.log(create('mine'), make(1));
//@ own.ts
function create<T>(value: T): T { return value; }
export { create };
//= mine 1

//# native statics, a programs own create is its own
function create<T>(value: T): T { return value; }
const make = create;
console.log(create<string>("mine"), make(1));
//= mine 1

//# A native interface whose '@library', '@version', '@grants' or '@namespace' tag is malformed or repeated, or whose published name another one has
import type { P as Q } from './a.ts';
/** @namespace N */ export interface P { x: number }
/** @library test.host
 * @namespace N */
export interface IHost { f(p: P, q: Q): void; }
//@ a.ts
/** @namespace N */ export interface P { x: number }
//! native-interface-tags

//# A native interface whose '@library', '@version', '@grants' or '@namespace' tag is malformed or repeated, or whose published name another one has
/** @namespace A
 * @library a */

/** A size. */
export interface Size { w: number; }
/** @namespace Other.Place */
export interface Spot { x: number; }
/** @library a */
export type Sizes = ReadonlyMap<string, Size>;
/** @library a */
export interface A { f(size: Size, spot: Spot, by: { n: number }): Sizes; }
/** @library a
 * @namespace Mine */
export interface B { g(): A; }
/** @library a */
export declare const A: { make(): A; };
export function use(b: B, size: Size): number { const a = b.g(); A.make(); return a.f(size, { x: 1 }, { n: 2 }).size; }
//! native-interface-tags

//# A native interface whose '@library', '@version', '@grants' or '@namespace' tag is malformed or repeated, or whose published name another one has
/** @namespace my file */

/** A size. */
export interface Size { w: number; }
/** @namespace Other.Place */
export interface Spot { x: number; }
/** @library a */
export type Sizes = ReadonlyMap<string, Size>;
/** @library a */
export interface A { f(size: Size, spot: Spot, by: { n: number }): Sizes; }
/** @library a
 * @namespace Mine */
export interface B { g(): A; }
/** @library a */
export declare const A: { make(): A; };
export function use(b: B, size: Size): number { const a = b.g(); A.make(); return a.f(size, { x: 1 }, { n: 2 }).size; }
//! native-interface-tags

//# A native interface whose '@library', '@version', '@grants' or '@namespace' tag is malformed or repeated, or whose published name another one has
/** @library a
 * @namespace N */ export interface A { f(): void; }
//@ a.ts
/** @library a
 * @namespace N */ export interface A { f(): void; }
//! native-interface-tags

//# `@library name` makes the interface native and names the host's library.
/** @library two words */
export interface A { f(): void; }
//! native-interface-tags

//# neither a name nor a shape makes an interface native
/** @library sample.kernel */
export interface IDocument { title(): string; }
interface Same { title(): string; }
const s: Same = { title() { return "mine"; } };
console.log(s.title());
//= mine

//# Without `@library` it is an ordinary interface, whatever its other tags say.
/** @version 3
 * @grants model
 * @namespace Sample */
export interface IDocument { title(): string; }
const doc: IDocument = { title() { return "plain"; } };
console.log(doc.title());
//= plain

//# It is exported, at the top level of its file
/** @library a */
interface A { f(): void; }
//! native-interface-declaration

//# Each member is a method or a property with an ordinary name, or the interface's one index signature.
/** @library a */
export interface A { (): void; }
//! native-interface-member-form

//# may extend other native interfaces
interface S { f(): void; }
/** @library a */
export interface A extends S { g(): void; }
//! native-interface-sealed
//! native-conversion

//# 'create' used as a value, or called for a type that is not one native interface
/** @library a */ export interface A { get(): number; }
/** @library a */ export declare const A: { open(x?: number): A; };
interface Shape { get(): number; }
function f<T extends A>(): T { return create<T>(); }
//! native-create

//# create requires one native interface as `T`
interface Shape { f(): void; }
create<Shape>();
//! native-create

//# A file that declares its own `create` uses its own.
function create<T>(value: T): T { return value; }
console.log(create("mine"));
//= mine

//# A dictionary anywhere else, and any other object that is no literal, is refused
/** @library gen */
export interface Args { readonly [name: string]: number; }
/** @library gen */
export declare const Args: { fromEntries(entries: readonly (readonly [string, number])[]): Args; };
const values: Record<string, number> = { a: 1 };
const kept: Args = values;
//! native-conversion
//! only as an argument of a native method

//# A native interface or map that is not exported or has type parameters, an interface declared more than once, an alias with '@library' of anything …
/** @library a */ export const S: { f(): void; } = { f() {} };
//! native-interface-declaration

//# A native interface or map that is not exported or has type parameters, an interface declared more than once, an alias with '@library' of anything …
import type { Sizes } from "First/a.ts";
import type { Sizes as Others } from "Second/b.ts";
export function f(sizes: Sizes, others: Others): number { return sizes.size + others.size; }
//@ First/a.ts
/** @library maps */
export type Sizes = ReadonlyMap<string, number>;
//@ Second/b.ts
/** @library maps */
export type Sizes = ReadonlyMap<string, number>;
//! native-interface-declaration

//# passing a map that may be the host's to a parameter whose key or value is a type parameter
/** @library a */
export type M = ReadonlyMap<string, number>;
function size<V>(map: ReadonlyMap<string, V>): number { return map.size; }
export function f(m: M): number { return size(m); }
//! native-conversion

//# A native method's argument for a parameter of type 'object' that is no plain object, or that has a field that is not a number, string, boolean, …
/** @library test.values */
export interface Values { text(): string; }
/** @library test.values */
export declare const Values: {
    fromSource(values: object): Values;
    maybe(values?: object): string;
};
class C { x = 1; }
Values.maybe(new C());
//! native-object-argument

//# A native method's argument for a parameter of type 'object' that is no plain object, or that has a field that is not a number, string, boolean, …
/** @library test.values */
export interface Values { text(): string; }
/** @library test.values */
export declare const Values: {
    fromSource(values: object): Values;
    maybe(values?: object): string;
};
Values.fromSource({ a: [{ m: new Map<string, number>() }] });
//! native-object-argument

//# An array, class instance, function, `Map` or dictionary, and a field of any other type, is refused.
/** @library a */
export declare const Values: { from(values: object): void; };
Values.from([1]);
//! native-object-argument

//# A native member's parameter, result, key or value of a type the host is not told
/** @library a */ export declare const S: { f(): object; };
//! native-crossing-type

//# A native member's parameter, result, key or value of a type the host is not told
/** @library a */ export declare const S: { f(x: Map<string, number>): void; };
//! native-crossing-type

//# A native member's parameter, result, key or value of a type the host is not told
type Box<T> = { v: T }[];
/** @library test.host
 * @namespace N */
export interface IHost { f(value: Box<number>): void; }
//! native-crossing-type

//# A native member's parameter, result, key or value of a type the host is not told
const it = { x: 1 };
/** @library test.host
 * @namespace N */
export interface IHost { f(value: typeof it): void; }
//! native-crossing-type

//# one native interface may stand beside them
/** @library a */
export interface B { f(): void; }
/** @library a */
export interface A { f(v: A | B): void; }
//! native-conversion
//! is combined with a member the program cannot tell from it

//# A type assertion, type predicate, 'instanceof' or '===' between a native handle and a value of another type
/** @library sample.kernel
 * @version 2
 * @namespace Sample */
export interface INode { title(): string; }
/** @library sample.kernel
 * @version 2
 * @namespace Sample */
export interface IOwner { owner(): INode; }
/** @library sample.kernel
 * @version 2
 * @namespace Sample */
export interface IBody extends INode, IOwner { volume(): number; twin(): IBody; }
/** @library sample.kernel
 * @version 2
 * @namespace Sample */
export interface ISheet extends IBody {}
function f(node: INode): IBody { return node as IBody; }
//! native-conversion
//! cannot be asserted as 'IBody'

//# A type assertion, type predicate, 'instanceof' or '===' between a native handle and a value of another type
/** @library a */ export type A = ReadonlyMap<string, number>;
function size<V>(map: ReadonlyMap<string, V>): number { return map.size; }
function f(a: A): number { return size(a); }
//! native-conversion

//# A type assertion, type predicate, 'instanceof' or '===' between a native handle and a value of another type
import { sum } from "Sums/sum.ts";
/** @library maps */
export type Sizes = ReadonlyMap<string, number>;
/** @library maps */
export declare const Maps: { sizes(): Sizes; };
sum(new Map([["a", 1]]));
sum(new Map(Maps.sizes()));
sum(Maps.sizes());
//@ Sums/sum.ts
export function sum(sizes: ReadonlyMap<string, number>): number { let all = 0; for (const [, size] of sizes) all += size; return all; }
//! native-conversion

//# an assertion from unknown cannot create a native handle
/** @library a */
export interface A { get(): number; }
export function f(u: unknown): A { return u as A; }
//! native-conversion
//! cannot be asserted as 'A'

//# an ordinary object can be tested for an absent key
interface P { x: number } const f = (p: P) => "y" in p; const withY = { x: 2, y: 3 }; console.log(f({ x: 1 }), f(withY));
//= false true

//# A native handle used for anything but its methods' calls, its properties and its identity
/** @library a */ export interface A { get(): number; }
/** @library a */ export declare const A: { open(x?: number): A; };
interface Shape { get(): number; }
console.log(typeof A);
//! native-method-value

//# A native handle used for anything but its methods' calls, its properties and its identity
import * as a from './a.ts';
const all = a;
export { all };
//@ a.ts
/** @library a */ export interface A { get(): number; }
/** @library a */ export declare const A: { open(x?: number): A; };
interface Shape { get(): number; }
//! native-method-value

//# two native interfaces in a union cannot be distinguished
/** @library a */
export interface A { f(): void; }
/** @library a */
export interface B { g(): void; }
export function f(v: A | B): void { }
//! native-conversion
//! is combined with a member the program cannot tell from it

//# a rest parameter whose elements do not cross
/** @library a */
export interface A { f(...x: Map<string, number>[]): void; }
//! native-crossing-type

//# a dictionary given for a rest parameter
/** @library a */
export interface Args { readonly [name: string]: number; }
/** @library a */
export declare const Args: { fromEntries(entries: readonly (readonly [string, number])[]): Args; };
/** @library a */
export interface A { f(...x: Args[]): void; }
export function f(a: A, values: Record<string, number>): void { a.f(values); }
//! native-conversion
//! only as an argument of a native method

//# a writable index signature beside another member
/** @library a */
export interface A { [key: string]: number; count: number; }
//! native-interface-member-form

//# a constant that declares a writable property
/** @library a */
export declare const A: { count: number; };
//! native-interface-member

//# alone native interface, a call is a call of the method the tag names
/** @library sample.kernel */
export interface IDocument { title(): string; }
export function title(doc: IDocument): string { return doc.title(); }
console.log(typeof title);
//^ sample.kernel IDocument.title: library sample.kernel is not registered

//# alone native interface, two libraries in one project and a handle of one passed to the other
import type { A } from "./one.ts";
/** @library two
 * @version 3 */
export interface B { take(a: A): void; }
export function pass(a: A, b: B): string { b.take(a); return a.name(); }
console.log(typeof pass);
//@ one.ts
/** @library one */
export interface A { name(): string; }
//^ two B.take
//^ one A.name

//# alone native interface, two files declare one name and the host sees the interface and the method
import type { IPart as Q } from "./b.ts";
/** @library a */
export interface IPart { title(): string; }
export function both(p: IPart, q: Q): string { return p.title() + q.size(); }
console.log(typeof both);
//@ b.ts
/** @library a */
export interface IPart { size(): number; }
//^ a IPart.title
//^ a IPart.size

//# alone native statics, a constant beside the interface of its name is called without a handle
/** @library a */
export interface IRun { stop(): void; }
/** @library a */
export declare const IRun: { describe(name: string): boolean; };
console.log(IRun.describe("x"));
//^ a IRun.describe

//# alone native interface, a compound assignment of a property calls the getter and the setter
/** @library a */
export interface IPart { mass: number; }
export function grow(p: IPart): void { p.mass += 1; }
console.log(typeof grow);
//^ a IPart.mass
//^ a IPart.set:mass

//# alone native interface, a program does not start without the libraries of calls it never reaches
import { one } from "Lib/a.ts";
/** @library b */
export interface B { g(): void; }
export function unused(b: B): void { b.g(); }
console.log(typeof unused);
console.log(one());
//@ Lib/a.ts
/** @library a */
export interface A { f(): void; }
export function never(a: A): void { a.f(); }
export function one(): number { return 1; }
//^ a A.f: library a is not registered
//^ b B.g: library b is not registered

//# alone native interface, a librarys interface, statics and map keep their tags in an importer
import { A, type M } from "Lib/a.ts";
export function use(m: M): void { A.make().f(); m.get("x"); }
console.log(typeof use);
//@ Lib/a.ts
/** @library a */
export interface A { f(): void; }
/** @library a */
export declare const A: { make(): A; };
/** @library a */
export type M = ReadonlyMap<string, number>;
//^ a A.make
//^ a A.f
//^ a M.get

//# a value of the program cannot implement an empty native interface
/** @library a */
export interface A {}
const a: A = {};
//! native-conversion
//! Only the host makes a value of a native interface.

//# a generic record with a type argument that has no name
interface Page<T> { items: T[]; }
/** @library a */
export interface A { f(page: Page<{ x: number }>): void; }
//! native-crossing-type
