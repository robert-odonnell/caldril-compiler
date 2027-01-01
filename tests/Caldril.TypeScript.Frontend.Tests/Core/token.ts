//# a program that writes Token<T> without a declaration of its own is told what to write instead
interface Clock { now(): number; }
export const Time: Token<Clock> = Symbol("time");
function text(t: Token<Clock>): string { return String(t); }
class Slot { constructor(readonly token: Token<string>) {} }
//! TS2304
//! TS2304
//! TS2304

//# a program's own generic class is a token, and its instances are values like any other
class Token<T> { constructor(readonly name: string, readonly fallback: T) {} toString(): string { return `Token(${this.name})`; } }
const Port: Token<number> = new Token("port", 80);
const Host = new Token<string>("host", "local");
const held = new Map<Token<number>, number>([[Port, 8080]]);
function read<T>(token: Token<T>): T { return token.fallback; }
const all: unknown[] = [Port, Host];
console.log(read(Port) + 1, read(Host).length, held.get(Port), Port === new Token("port", 80), all.length, `${Host}`, Port.name);
//= 81 5 8080 false 2 Token(host) port

//# a program's own interface of the name is an interface like any other
interface Token<T> { readonly description: string; make(): T; }
const Size: Token<number> = { description: "size", make: () => 3 };
function build<T>(token: Token<T>): T { return token.make(); }
console.log(build(Size), Size.description);
//= 3 size

//# alone an exported class of the name crosses files and projects
import { Token, Port, read, type Named } from "Keys/keys.ts";
import { Host } from "./host.ts";
class Loud<T> extends Token<T> { override text(): string { return super.text().toUpperCase(); } }
const loud: Token<boolean> = new Loud<boolean>("loud", true);
const named: Named<string> = { name: "n", value: "v" };
console.log(read(Port), read(Host), read(loud), loud.text(), Port instanceof Token, Port === Host as unknown, named.value);
//@ host.ts
import { Token } from "Keys/keys.ts";
export const Host = new Token<string>("host", "local");
//@ Keys/keys.ts
export class Token<T> { constructor(readonly name: string, readonly value: T) {} text(): string { return this.name; } }
export interface Named<T> { name: string; value: T; }
export const Port: Token<number> = new Token<number>("port", 80);
export function read<T>(token: Token<T>): T { return token.value; }
//= 80 local true LOUD true false v

//# level 3 an exported interface of the name crosses projects, and each project may have its own
import type { Token as Far } from "Keys/keys.ts";
import { first } from "Keys/keys.ts";
interface Token<T> { readonly mine: T; }
const near: Token<string> = { mine: "near" };
const far: Far<string> = { id: 1, of: "far" };
console.log(near.mine, far.of, first([far, { id: 2, of: "other" }]).id);
//@ Keys/keys.ts
export interface Token<T> { readonly id: number; readonly of: T; }
export function first(tokens: Token<string>[]): Token<string> { return tokens[0]!; }
//= near far 1

//# level 3 a container of a program's own keeps singleton and scoped values by keys that are a class of its own
class Key<T> {
  private readonly held = new Map<Container, T>();
  constructor(readonly name: string, readonly scoped: boolean, private readonly make: (from: Container) => T) {}
  get(from: Container): T {
    const owner = this.scoped ? from : from.root;
    const existing = this.held.get(owner);
    if (existing !== undefined) return existing;
    const made = this.make(owner);
    this.held.set(owner, made);
    return made;
  }
}

class Container {
  readonly root: Container;
  constructor(readonly name: string, parent?: Container) { this.root = parent === undefined ? this : parent.root; }
  scope(name: string): Container { return new Container(name, this); }
  get<T>(key: Key<T>): T { return key.get(this); }
}

class Clock { private ticks = 0; next(): number { this.ticks += 1; return this.ticks; } }
class Session { constructor(readonly owner: string, readonly started: number) {} }

const ClockKey = new Key<Clock>("clock", false, () => new Clock());
const SessionKey = new Key<Session>("session", true, (from) => new Session(from.name, from.get(ClockKey).next()));

const app = new Container("app");
const first = app.scope("first"), second = app.scope("second");
console.log(first.get(ClockKey) === second.get(ClockKey));
console.log(first.get(SessionKey) === first.get(SessionKey), first.get(SessionKey) === second.get(SessionKey));
console.log(first.get(SessionKey).owner, first.get(SessionKey).started, second.get(SessionKey).owner, second.get(SessionKey).started);
//= true
//= true false
//= first 1 second 2

//# a type that a program does not export stays in its file, and a use elsewhere gets the advice
import { size } from "./keys.ts";
let other: Token<number> | undefined;
console.log(size, other);
//@ keys.ts
class Token<T> { constructor(readonly value: T) {} }
export const size: number = new Token(4).value;
//! TS2304

//# alone a provision token is declared and never held: no variable, assertion or null has its type
export interface Part { size: number; }
export const Parts: Provision<Part> = Symbol("parts");
let later: Provision<Part>;
//! provision-token-use

//# String writes a symbol's description, including before interpolation
import { far } from "./far.ts";
const a = Symbol("a");
const none = Symbol();
const empty: unique symbol = Symbol("");
function text(s: symbol): string { return String(s); }
function raw(s: symbol, n: number): string { return String.raw`\n${String(s)}${n}`; }
function open<T extends symbol>(v: T): string { return String(v); }
console.log(String(a), text(none), text(empty), text(far), raw(a, 1));
console.log(open(a), open(none));
console.log([a, far].map((s) => String(s)).join());
//@ far.ts
export const far = Symbol("a");
//= Symbol(a) Symbol() Symbol() Symbol(a) \nSymbol(a)1
//= Symbol(a) Symbol()
//= Symbol(a),Symbol(a)

//# String.raw cannot implicitly convert a symbol to text
try { console.log(String.raw`before${Symbol("s")}after`); }
catch (e) { console.log(e instanceof TypeError); }
//= true

//# String of a symbol of another project writes the description that its project gave it
import { key, other } from "Lib/keys.ts";
console.log(String(key), String(other()));
//@ Lib/keys.ts
export const key: unique symbol = Symbol("the key");
const hidden = Symbol("hidden");
export function other(): symbol { return hidden; }
//= Symbol(the key) Symbol(hidden)

//# a symbol in a template literal is an error
const a = Symbol("a");
console.log(`${a}`);
//! TS2731

//# alone cannot find module 'Caldril.TypeScript.Runtime/generic-functions.ts' or its corresponding type declarations
import { OrdinarySymbol } from "Caldril.TypeScript.Runtime/generic-functions.ts";
const forged = new OrdinarySymbol();
//! note: A program imports the built-in modules 'caldril:args', 'caldril:clock', 'caldril:console', 'caldril:fs', 'caldril:utf8'. The rest of the TypeScript runtime library is the compiler's.
//! TS2307

//# The declaration runs no initializer and stores no module state, so it is inert
import { Parts } from "Tokens/tokens.ts";
console.log(providers(Parts).count());
//@ Tokens/tokens.ts
export interface Part { name(): string; }
export const Parts: Provision<Part> = Symbol("parts");
export class Plate implements Part { name(): string { return "plate"; } }
provide(Parts, Plate);
//= 1

//# alone A class static unique symbol retains its identity
class C { static readonly purported: unique symbol = Symbol(); }
console.log(C.purported === C.purported);
//= true

//# alone A union of symbol keys selects the original identities
const a = Symbol(); const b = Symbol(); function read(o: { [a]: number; [b]: number }, k: typeof a | typeof b) { return o[k]; }
const pair = { [a]: 1, [b]: 2 }; console.log(read(pair, a), read(pair, b));
//= 1 2

//# symbol token, ordinary symbols keep identity as values and map keys
const first: unique symbol = Symbol("same");
const second = Symbol("same");
function kind(value: unknown): string { return typeof value; }
const alias: symbol = first;
const table = new Map<symbol, number>();
table.set(alias, 7);
table.set(second, 9);
console.log(alias === first, table.get(first), table.get(second), table.size, kind(first));
//= true 7 9 2 symbol

//# At file scope, `[export] const Name: unique symbol = Symbol();` declares an ordinary symbol.
export const key: unique symbol = Symbol();
console.log(key === key);
//= true

//# The annotation may be inferred.
const key = Symbol();
const same: typeof key = key;
console.log(same === key);
//= true

//# alone A symbol description may be a string expression
const text = "a";
const key: unique symbol = Symbol(text);
console.log(key.description);
//= a

//# symbol token, class override keeps its symbol slot
const field = Symbol("read");
const method = Symbol("read");
class Base {
    [field] = 3;
    [method](): number { return this[field]; }
}
class Child extends Base {
    override [method](): number { return this[field] + 5; }
}
function read(instance: Base): number { return instance[method](); }
console.log(read(new Child()));
//= 8

//# symbol token, symbol method on an object literal uses interface dispatch
const invoke = Symbol("call");
interface Action { [invoke](n: number): number }
const object: Action = { [invoke](n: number): number { return n * 2; } };
function apply(a: Action): number { return a[invoke](3); }
console.log(apply(object));
//= 6

//# a computed member declaration or selection may use a key that the checker resolves to one represented unique symbol declaration
const key = Symbol("key");
class Part { [key] = 1; }
const object = { [key]: 2 };
console.log(new Part()[key], object[key]);
//= 1 2

//# A class or object literal declares the member with a possibly parenthesized identifier.
const key = Symbol("key");
class Part { [(key)] = 1; }
//! TS1166

//# A class or object literal declares the member with a possibly parenthesized identifier.
const key = Symbol("key");
class Part { [key] = 1; }
const object = { [key]: 2 };
const parenthesized = { [(key)]: 3 };
console.log(new Part()[key], object[key], parenthesized[key]);
//= 1 2 3

//# alone The fixed method keys `[Symbol.iterator]`, `[Symbol.asyncIterator]`, `[Symbol.dispose]` and `[Symbol.asyncDispose]`
class All {
    *[Symbol.iterator](): Generator<number> { yield 1; }
    async *[Symbol.asyncIterator](): AsyncGenerator<number> { yield 2; }
    [Symbol.dispose](): void { console.log("dispose"); }
    async [Symbol.asyncDispose](): Promise<void> { console.log("asyncDispose"); }
}
class Plain { [Symbol.dispose](): void { console.log("dispose"); } }
class Later { async [Symbol.asyncDispose](): Promise<void> { console.log("asyncDispose"); } }
for (const n of new All()) console.log(n);
for await (const n of new All()) console.log(n);
{
    using plain = new Plain();
    await using later = new Later();
    console.log("body");
}
//= 1
//= 2
//= body
//= asyncDispose
//= dispose

//# alone `Disposable` and `AsyncDisposable` describe the two disposal hooks.
class One implements Disposable { [Symbol.dispose](): void { console.log("first"); } }
class Two implements AsyncDisposable { async [Symbol.asyncDispose](): Promise<void> { console.log("second"); } }
{
    using one: Disposable = new One();
    await using two: AsyncDisposable = new Two();
    console.log("body");
}
//= body
//= second
//= first

//# Array.from uses a hidden iterator before mapping a length-only view
class Both { length = 3; *[Symbol.iterator](): Generator<number> { yield 5; } }
const view: { length: number } = new Both();
console.log(Array.from(view, (_, i) => { console.log("mapper"); return i; }).join());
//= mapper
//= 0

//# level 3 a generic class has a method named by a symbol, and such a method has type parameters of its own
const key: unique symbol = Symbol("key");
class Gear<T> {
    [key]: T;
    constructor(value: T) { this[key] = value; }
    *[Symbol.iterator](): Generator<T> { yield this[key]; yield this[key]; }
    [Symbol.dispose](): void { console.log("dispose", typeof this[key]); }
}
class Same { [key]<T>(x: T): T { return x; } }
class Twin<T> extends Gear<T> { override *[Symbol.iterator](): Generator<T> { yield this[key]; } }
{
    using gear = new Gear(4);
    for (const x of gear) console.log(x + 1);
}
const items: Iterable<string> = new Gear("s");
const twin: Gear<string> = new Twin("t");
console.log([...items].join(), [...twin].join(), new Same()[key]("u"));
//= 5
//= 5
//= dispose number
//= s,s t u

//# level 3 alone an object of a generic class whose iterator is a generic class too, closed early
class Cursor<T> implements Iterator<T> {
    private i = 0;
    constructor(private readonly xs: T[]) {}
    next(): IteratorResult<T> { return this.i < this.xs.length ? { done: false, value: this.xs[this.i++]! } : { done: true, value: undefined }; }
    return(): IteratorResult<T> { console.log("closed"); return { done: true, value: undefined }; }
}
class Bag<T> { constructor(private readonly xs: T[]) {} [Symbol.iterator](): Cursor<T> { return new Cursor(this.xs); } }
for (const x of new Bag([1, 2, 3])) { if (x === 2) break; console.log(x); }
const [first] = new Bag(["a", "b"]);
console.log(first, Array.from(new Bag(["a", "b"])).join(), new Set(new Bag([1, 1])).size);
class Later<T> { constructor(private readonly x: T) {} async *[Symbol.asyncIterator](): AsyncGenerator<T, void, unknown> { yield this.x; } }
for await (const x of new Later(8)) console.log(x);
//= 1
//= closed
//= closed
//= a a,b 1
//= 8

//# level 3 a method named by a symbol in a generic class, with type parameters of its own, and overridden
const key: unique symbol = Symbol("key");
const pair = Symbol("pair");
const count = Symbol("count");
class Gear<T> {
  [count] = 3;
  constructor(public items: T[]) {}
  [key](): T { return this.items[0]!; }
  [pair]<U>(other: U): [T, U] { return [this[key](), other]; }
}
class Wheel extends Gear<string> { override [key](): string { return "wheel"; } }
const gear = new Gear<number>([7]);
gear[count] += 1;
console.log(gear[key](), gear[pair]("x").join(), gear[count]);
const wheel: Gear<string> = new Wheel(["a"]);
console.log(wheel[key](), wheel[pair](true).join());
//= 7 7,x 4
//= wheel wheel,true

//# level 3 a generic class has a field, an iterator and a disposal named by symbols
const key: unique symbol = Symbol("key");
class Gear<T> {
    [key]: T;
    constructor(value: T) { this[key] = value; }
    *[Symbol.iterator](): Generator<T> { yield this[key]; yield this[key]; }
    [Symbol.dispose](): void { console.log("dispose", typeof this[key]); }
}
class Same { [key]<T>(x: T): T { return x; } }
class Twin<T> extends Gear<T> { override *[Symbol.iterator](): Generator<T> { yield this[key]; } }
{
    using gear = new Gear(4);
    for (const x of gear) console.log(x + 1);
}
const items: Iterable<string> = new Gear("s");
const twin: Gear<string> = new Twin("t");
console.log([...items].join(), [...twin].join(), new Same()[key]("u"));
//= 5
//= 5
//= dispose number
//= s,s t u

//# a generic class has statics and accessors named by a symbol
const key = Symbol("key");
const size = Symbol("size");
class Box<T> {
  static [size] = 2;
  static [key](): string { return "static"; }
  private held: T;
  constructor(value: T) { this.held = value; }
  get [key](): T { return this.held; }
  set [key](value: T) { this.held = value; }
}
const box = new Box("a");
box[key] = box[key] + "b";
console.log(box[key], Box[key](), Box[size]);
//= ab static 2

//# level 3 alone a generic class of another project has members named by a symbol
import { Base, Gear, key, pair, count, held } from "Lib/gear.ts";
class Wheel extends Base<string> { override [key](): string { return "wheel"; } }
const gear = new Gear<number>([7]);
gear[held] = [8, 9];
console.log(gear[key](), gear[pair]("x").second, gear[count], gear[held].length);
const wheel: Base<string> = new Wheel("a");
console.log(wheel[key](), new Base<string>("base")[key]());
//@ Lib/gear.ts
export const key: unique symbol = Symbol("key");
export const pair = Symbol("key");
export const count = Symbol("key");
export const held = Symbol("key");
export class Base<T> { constructor(private value: T) {} [key](): T { return this.value; } }
export class Gear<T> {
  [count] = 3;
  constructor(private items: T[]) {}
  [key](): T { return this.items[0]!; }
  [pair]<U>(other: U): { first: T; second: U } { return { first: this[key](), second: other }; }
  get [held](): T[] { return this.items; }
  set [held](value: T[]) { this.items = value; }
}
//= 8 x 3 2
//= wheel base

//# alone an exported class has static members and accessors named by a symbol
import { Example, key, other, make } from "Lib/keys.ts";
const e = new Example();
e[key] = e[key] + 1;
Example[key] = Example[key] + 10;
Example[other] += 1;
console.log(e[key], Example[key], Example[other], Example[make](4)[key], e[make](1));
//@ Lib/keys.ts
export const key = Symbol("k");
export const other: unique symbol = Symbol("k");
export const make = Symbol("make");
export class Example {
  private n = 1;
  private static m = 100;
  get [key](): number { return this.n; }
  set [key](value: number) { this.n = value; }
  static get [key](): number { return Example.m; }
  static set [key](value: number) { Example.m = value; }
  static [other] = 5;
  static [make](n: number): Example { const e = new Example(); e[key] = n; return e; }
  [make](n: number): string { return "own " + n; }
}
//= 2 110 6 4 own 1

//# alone two projects with a symbol of the same name keep their members apart
import { key as first } from "One/keys.ts";
import { key as second } from "Two/keys.ts";
import { Both } from "Lib/both.ts";
console.log(Both[first], Both[second], new Both()[first], new Both()[second]);
//@ One/keys.ts
export const key = Symbol("key");
//@ Two/keys.ts
export const key = Symbol("key");
//@ Lib/both.ts
import { key as first } from "One/keys.ts";
import { key as second } from "Two/keys.ts";
export class Both {
  static [first] = 1;
  static [second] = 2;
  get [first](): number { return 3; }
  get [second](): number { return 4; }
}
//= 1 2 3 4

//# alone a method named by a symbol of another project's class is read as a function value
import { counter, Counter, read, add } from "SymbolSource/keys.ts";
const c = counter();
const detached = c[read];
const plus: (n: number) => number = c[add];
function run(f: () => number): number { return f(); }
try { console.log(detached()); } catch (e) { if (!(e instanceof TypeError)) throw e; console.log("detached read"); }
try { console.log(plus(5)); } catch (e) { if (!(e instanceof TypeError)) throw e; console.log("detached add"); }
console.log(c[read](), c[add](5), run(() => c[read]()), [1, 2].map(n => c[add](n)).join());
class Sub extends Counter { override [read](): number { return 100; } }
const s: Counter = new Sub();
const own = s[read];
console.log(own());
//@ SymbolSource/keys.ts
export const read = Symbol("value");
export const add: unique symbol = Symbol("value");
export class Counter { n = 10; [read](): number { return this.n + 1; } [add](by: number): number { this.n += by; return this.n; } }
export function counter(): Counter { return new Counter(); }
//= detached read
//= detached add
//= 11 15 16 16,18
//= 100

//# alone A unique symbol assertion cannot manufacture identity at level 4
const key = Symbol();
function fake(other: symbol): typeof key { return other as typeof key; }
//! Asserting a primitive type without a check is not in Caldril at level 4. Check the primitive with typeof first.

//# alone A dynamic symbol key tests identity
const key = Symbol();
function has(o: { [key]?: number }, k: symbol): boolean { return k in o; }
const o = { [key]: 1 }; console.log(has(o, key), has(o, Symbol()));
//= true false

//# `[export] const Name: Provision<T> = Symbol("description");` declares a provision token
interface Part { name(): string; }
const Parts: Provision<Part> = Symbol("parts");
console.log(providers(Parts).count());
//= 0

//# alone `T` must be a closed, non-generic interface with at least one member
type Shape = { name(): string };
export const Parts: Provision<Shape> = Symbol("parts");
//! provision-token-interface

//# compile provide(Token, Class) follows CMP-TOKEN-004: a provision token, and an exported, concrete, non-generic class of this file constructible with no …
//@ Contract/contract.ts
/** @library cad.kernel
 * @grants model
 * @namespace Cad */
export interface IDocument { title(): string; }
/** @library cad.kernel
 * @grants model
 * @namespace Cad */
export declare const IDocument: { create(title: string): IDocument; };

export type GeneratorArgument = number | string | boolean;
/** @library cad.kernel
 * @grants model
 * @namespace Cad */
export interface GeneratorArguments { readonly [name: string]: GeneratorArgument | undefined; }

export interface GeneratorInput {
    readonly name: string;
    readonly label?: string;
    readonly value?: GeneratorArgument;
}

export interface IGenerator {
    readonly inputs?: readonly GeneratorInput[];
    build(args?: GeneratorArguments): IDocument | Promise<IDocument>;
}
export const Parts: Provision<IGenerator> = Symbol("parts");
//@ Sdk/index.ts
export { Parts, IDocument } from "Contract/contract.ts";
export type { GeneratorArgument, GeneratorArguments, GeneratorInput, IGenerator } from "Contract/contract.ts";
//@ Lib/plate.ts
import { IDocument, Parts, type GeneratorInput, type IGenerator } from "Sdk/index.ts";
export class PlateNumbers { inputs(): readonly GeneratorInput[] { return [{ name: "width", value: 40 }]; } }
const SHARED: readonly GeneratorInput[] = [{ name: "shared", label: "Shared" }];
export abstract class Base implements IGenerator {
    abstract readonly inputs: readonly GeneratorInput[];
    build(): IDocument { return IDocument.create("plate"); }
}
export class Plain { build(): IDocument { return IDocument.create("plain"); } }
export class Literal implements IGenerator { readonly inputs = [] as const; build(): IDocument { return IDocument.create("a"); } }
provide(Parts, Literal);
//! import cad.kernel IDocument.create
//# compile provide(Token, Class) follows CMP-TOKEN-004: a provision token, and an exported, concrete, non-generic class of this file constructible with no …
//@ Contract/contract.ts
/** @library cad.kernel
 * @grants model
 * @namespace Cad */
export interface IDocument { title(): string; }
/** @library cad.kernel
 * @grants model
 * @namespace Cad */
export declare const IDocument: { create(title: string): IDocument; };

export type GeneratorArgument = number | string | boolean;
/** @library cad.kernel
 * @grants model
 * @namespace Cad */
export interface GeneratorArguments { readonly [name: string]: GeneratorArgument | undefined; }

export interface GeneratorInput {
    readonly name: string;
    readonly label?: string;
    readonly value?: GeneratorArgument;
}

export interface IGenerator {
    readonly inputs?: readonly GeneratorInput[];
    build(args?: GeneratorArguments): IDocument | Promise<IDocument>;
}
export const Parts: Provision<IGenerator> = Symbol("parts");
//@ Sdk/index.ts
export { Parts, IDocument } from "Contract/contract.ts";
export type { GeneratorArgument, GeneratorArguments, GeneratorInput, IGenerator } from "Contract/contract.ts";
//@ Lib/plate.ts
import { IDocument, Parts, type GeneratorInput, type IGenerator } from "Sdk/index.ts";
export class PlateNumbers { inputs(): readonly GeneratorInput[] { return [{ name: "width", value: 40 }]; } }
const SHARED: readonly GeneratorInput[] = [{ name: "shared", label: "Shared" }];
export abstract class Base implements IGenerator {
    abstract readonly inputs: readonly GeneratorInput[];
    build(): IDocument { return IDocument.create("plate"); }
}
export class Plain { build(): IDocument { return IDocument.create("plain"); } }
export class Literal implements IGenerator { readonly inputs = [{ name: "gap", value: 0.5 }]; build(): IDocument { return IDocument.create("a"); } }
provide(Parts, Literal);
//! import cad.kernel IDocument.create
//# `provide(Token, Class);` at file scope, a statement calling the profile library's `provide`, declares that `Class` implements the provision …
import { Parts } from "Plates/plates.ts";
console.log(providers(Parts).at(0).create().name());
//@ Plates/plates.ts
export interface Part { name(): string; }
export const Parts: Provision<Part> = Symbol("parts");
export class Plate implements Part { name(): string { return "plate"; } }
provide(Parts, Plate);
//= plate

//# the class is declared in this file
import { Parts, Plate } from "Plates/plates.ts";
provide(Parts, Plate);
//@ Plates/plates.ts
export interface Part { name(): string; }
export const Parts: Provision<Part> = Symbol("parts");
export class Plate implements Part { name(): string { return "plate"; } }
//! provide-declaration

//# alone `provide` anywhere but file scope
export interface Part { name(): string; }
export const Parts: Provision<Part> = Symbol("parts");
export class Plate implements Part { name(): string { return "plate"; } }
function later(): void { provide(Parts, Plate); }
//! provide-at-top-level

//# `provide` is inert.
import { Parts } from "Plates/plates.ts";
console.log(providers(Parts).count());
//@ Plates/plates.ts
export interface Part { name(): string; }
export const Parts: Provision<Part> = Symbol("parts");
export class Plate implements Part { name(): string { return "plate"; } }
export class Gear implements Part { name(): string { return "gear"; } }
provide(Parts, Plate);
provide(Parts, Gear);
//= 2

//# alone the argument of providers(Token) must name the provision declaration
export interface Part { size: number; } export const Parts: Provision<Part> = Symbol("parts"); export class A implements Part { size: number = 1; } export function f(b: boolean): void { for (const p of providers(b ? Parts : Parts)) { console.log(1); } }
//! providers-argument

//# as `Providers`, whose elements are `Provider`, each with its `ProviderKey`
import { Parts, type Part } from "Plates/plates.ts";
const all: Providers<Part> = providers(Parts);
const one: Provider<Part> = all.at(0);
const key: ProviderKey = one.key();
console.log(all.count(), key.equals(all.at(0).key()), key.typeName().startsWith("plates.ts/"));
//@ Plates/plates.ts
export interface Part { name(): string; }
export const Parts: Provision<Part> = Symbol("parts");
export class Plate implements Part { name(): string { return "plate"; } }
export class Gear implements Part { name(): string { return "gear"; } }
provide(Parts, Plate);
provide(Parts, Gear);
//= 2 true true

//# `providers(Token)` lists the linked providers of a lifted or imported provision token
import { Parts } from "Plates/plates.ts";
const names: string[] = [];
for (const provider of providers(Parts)) names.push(provider.create().name());
console.log(names.sort().join(" "));
//@ Plates/plates.ts
export interface Part { name(): string; }
export const Parts: Provision<Part> = Symbol("parts");
export class Plate implements Part { name(): string { return "plate"; } }
export class Gear implements Part { name(): string { return "gear"; } }
provide(Parts, Plate);
provide(Parts, Gear);
//= gear plate

//# The providers of a token in a program without a library, and visited by something other than a loop
export interface Shape { area(): number; } export const Shapes: Provision<Shape> = Symbol("shapes");
const all = providers(Shapes); console.log(all.count());
for (const p of all) console.log(p.create().area());
for (const p of providers(Shapes)) console.log(p.create().area());
console.log("end");
//= 0
//= end

//# alone Providers have no guaranteed first item when destructured
export interface Shape { area(): number; } export const Shapes: Provision<Shape> = Symbol("shapes");
const all = providers(Shapes); const [first] = all; const n = [...all].length; const s = new Set(all);
//! Destructuring an item that might be absent is not in Caldril at level 4. Give the binding a default value, as in const [first = 0] = items.
//# provision, each create makes a new instance
import { Parts } from "Plates/plates.ts";
const all = providers(Parts);
const one = all.at(0).create(), two = all.at(0).create();
one.size = 9;
console.log(all.count(), one === two, two.size, all.at(1).create().size);
//@ Plates/plates.ts
export interface Part { size: number; }
export const Parts: Provision<Part> = Symbol("parts");
export class Plate implements Part { size = 1; }
export class Axle implements Part { size = 2; }
provide(Parts, Plate);
provide(Parts, Axle);
//= 2 false 2 1

//# level 3 Detached symbol methods use the receiver only when their bodies need it
// spec: CMP-HIL-014(1)
import { Words, key, type Gear, Small } from "Lib/lib.ts";
const words = new Words();
const start = words[Symbol.iterator];
const it = start();
console.log("started");
try { console.log(it.next().value); }
catch (e) { if (!(e instanceof TypeError)) throw e; console.log("TypeError"); }
console.log(words[Symbol.iterator]().next().value, [...words].length);
const gear: Gear = new Small(3);
const turn = gear[key];
try { console.log(turn(2)); }
catch (e) { if (!(e instanceof TypeError)) throw e; console.log("TypeError"); }
const list: ((by: number) => number)[] = [turn, gear[key]];
console.log(list[0] === turn, list[1] === turn);
const bound = (n: number) => gear[key](n);
console.log(gear[key](2), [bound, bound].map(f => f(1)).join(), typeof turn);
//@ Lib/lib.ts
export const key = Symbol("turn");
export class Words {
  readonly items = ["a", "b"];
  [Symbol.iterator]() {
    let at = 0;
    return { next: (): IteratorResult<string> => at < this.items.length ? { done: false, value: this.items[at++]! } : { done: true, value: undefined } };
  }
}
export class Gear { constructor(protected readonly teeth: number) {} [key](by: number): number { return this.teeth * by; } }
export class Small extends Gear { override [key](by: number): number { return this.teeth * by + 1; } }
//= started
//= TypeError
//= a 2
//= TypeError
//= true true
//= 7 4,4 function

//# level 3 a linked iterator interface accepts an object with a next method
import { Words } from "Lib/lib.ts";
const words = new Words();
console.log([...words].join(","), [...words].length);
//@ Lib/lib.ts
export class Words {
  readonly items = ["a", "b"];
  [Symbol.iterator](): Iterator<string> {
    let at = 0;
    return { next: (): IteratorResult<string> => at < this.items.length ? { done: false, value: this.items[at++]! } : { done: true, value: undefined } };
  }
}
//= a,b 2

//# level 3 a class with a next method still requires an instance
// spec: CMP-HIL-006(14)
import { Cursor } from "Lib/lib.ts";
const cursor: Cursor = { next: () => "a" };
console.log(cursor.next());
//@ Lib/lib.ts
export class Cursor { next(): string { return "b"; } }
//! Using a plain object as a class instance is not in Caldril at level 3. The source type is '{ next: () => string; }' and the destination is 'Cursor'. Construct an instance with new.

//# level 3 symbol in a union, told apart by typeof and by identity
const a = Symbol("alpha"); const b = Symbol("beta");
type U = symbol | string | number | null;
function kind(v: U): string {
  if (typeof v === "symbol") return "sym";
  if (v === null) return "null";
  if (typeof v === "string") return "str " + v;
  return "num " + (v + 1);
}
console.log(kind(a), kind("q"), kind(4), kind(null));
let s: symbol | undefined = undefined; const ss = (): symbol | undefined => s;
console.log(ss() === undefined, ss() === a); s = a; console.log(ss() === a, ss() === b, ss() ? "t" : "f", typeof ss());
function sw(v: U): number { switch (typeof v) { case "symbol": return 1; case "string": return 2; case "number": return 3; default: return 4; } }
console.log(sw(a), sw("x"), sw(1), sw(null));
class K { n = 1; } function ob(v: K | symbol): string { return typeof v === "object" ? "K" + v.n : "S"; }
console.log(ob(new K()), ob(b));
function ob2(v: K | symbol): string { return v instanceof K ? "K" + v.n : "S"; } console.log(ob2(new K()), ob2(b));
const m = new Map<string | symbol, number>([["a", 1], [a, 2]]); console.log(m.get(a), m.get("a"), m.get(b), m.has(a));
interface O { id: symbol | string; opt?: symbol } const o: O = { id: a }; console.log(o.id === a, o.opt === undefined);
const xs: (symbol | string)[] = [a, "z", b]; console.log(xs.indexOf(b), xs.includes(a), xs.filter(x => typeof x === "symbol").length);
const un: unknown = xs[0]; if (typeof un === "symbol") { const back: symbol | string = un; console.log(back === a); }
function pick<T>(v: T | symbol): string { return typeof v === "symbol" ? "S" : "other"; } console.log(pick(1), pick(a), pick("x"));
const sh = (v: { x: number } | symbol) => typeof v === "symbol" ? "S" : "x" + v.x; console.log(sh({ x: 2 }), sh(a));
const f2 = (v: (() => number) | symbol) => typeof v === "function" ? v() : "S"; console.log(f2(() => 5), f2(a));
const ar = (v: number[] | symbol) => Array.isArray(v) ? v.length : -1; console.log(ar([1, 2]), ar(a));
console.log((s ?? b) === a, a as symbol | string === a, (a as symbol | number) === (b as symbol | number));
//= sym str q num 5 null
//= true false
//= true false t symbol
//= 1 2 3 4
//= K1 S
//= K1 S
//= 2 1 undefined true
//= true true
//= 2 true 2
//= true
//= other S other
//= x2 S
//= 5 S
//= 2 -1
//= true true false

//# a static field named by a symbol is read by it
const key = Symbol(); class Foo { static [key] = 1; } export const value = Foo[key]; console.log(value);
//= 1

//# a static method named by a symbol is read as a value
const key = Symbol("k"); class Foo { static [key](): number { return 1; } } export const value = Foo[key]; console.log(value());
//= 1

//# a callback calls a symbol method with optional parameters and a generator can run detached
// spec: CMP-HIL-014(1)
const k = Symbol("k"); class A { b = 1; [k](from = 1): number { return from + this.b; } *[Symbol.iterator](from = 1): Generator<number> { yield from; yield 2; } }
const a = new A();
const s = (from?: number) => a[k](from); console.log(s(), s(4)); const t: () => number = () => a[k](); console.log(t()); const u = new A()[Symbol.iterator]; console.log([...u()].join(), [...u(7)].join());
//= 2 5
//= 2
//= 1,2 7,2
