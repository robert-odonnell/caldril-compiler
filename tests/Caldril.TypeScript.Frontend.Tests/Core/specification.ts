//# a generator has the runtime library's class in every project
// spec: CMP-OWNERSHIP-001(4)
import { each, same } from "Lib/api.ts";
const g = each();
console.log(same(g) === g, g.next().value);
//@ Lib/api.ts
export function* each(): Generator<number, void, unknown> { yield 1; }
export function same(g: Generator<number, void, unknown>): Generator<number, void, unknown> { return g; }
//= true 1

//# project export, projects await each others tasks through functions and virtual methods
// spec: CMP-OWNERSHIP-001(4)
import { later, start, drive, Base, Hidden, fail } from "Core/core.ts";
class Gear extends Base { override async step(): Promise<number> { return 2; } }
class Quiet extends Hidden {}
const task = later(2);
const box = await task;
box.n = 7;
console.log((await task).n);
console.log(await start({ run: async () => 3 }));
console.log(await drive(new Gear()));
console.log(new Quiet().sync());
try { await fail(); } catch (e) { if (e instanceof Error) console.log(e.message); }
//@ Core/core.ts
export class Box { constructor(public n: number) {} }
export async function later(n: number): Promise<Box> { return new Box(n + 1); }
export type Done = void;
export async function fail(): Promise<Done> { throw new Error("from library"); }
export interface Job { run(): Promise<number>; }
export async function start(job: Job): Promise<number> { return await job.run(); }
export class Base {
    async step(): Promise<number> { return 1; }
}
export async function drive(value: Base): Promise<number> { return await value.step(); }
export class Hidden { private async p(): Promise<void> {} sync(): number { return 5; } }
//= 7
//= 3
//= 2
//= 5
//= from library

//# utc date, date passes through a linked library
// spec: CMP-OWNERSHIP-001(4)
import { next } from "Calendar/dates.ts";
console.log(next(new Date(-1)).toISOString());
//@ Calendar/dates.ts
export function next(value: Date): Date { return new Date(value.getTime() + 1); }
//= 1970-01-01T00:00:00.000Z

//# A library's file whose path begins with <, which marks the compiler's own declarations records
// spec: CMP-OWNERSHIP-002(1)
//@ Lib/<x>.ts
export const unit: string = "m";
//! reserved-file-path

//# type rules, a library states its types once and the number of its rules
// spec: CMP-OWNERSHIP-002(1)
import { Cat, type Pet, name } from "Parts/pets.ts";
class Kitten extends Cat { override speak(): string { return "mew"; } }
const p: Pet = new Kitten();
console.log(name(p));
//@ Parts/pets.ts
export class Pet { speak(): string { return "..."; } }
export class Cat extends Pet { override speak(): string { return "meow"; } }
export function name(p: Pet): string { return p.speak(); }
//= mew

//# json, case3 json value export runs
// spec: CMP-OWNERSHIP-002(3)
// Module Lib, compiled on its own: an exported function whose parameter is JsonValue.
export function emit(value: JsonValue): string { return JSON.stringify(value); }
console.log(emit({ n: 1 }));
//= {"n":1}

//# json, case3 json value export runs
// spec: CMP-OWNERSHIP-002(3)
import { emit } from "Lib/lib.ts";
console.log(emit({ n: 1 }));
//@ Lib/lib.ts
// Module Lib, compiled on its own: an exported function whose parameter is JsonValue.
export function emit(value: JsonValue): string { return JSON.stringify(value); }
//= {"n":1}

//# open dictionary project, a record result and exported fields cross projects
// spec: CMP-OWNERSHIP-002(3)
import { Counts, view, make } from "Lib/lib.ts";
for (const source of [new Counts().counts, view().counts, make()]) {
    for (const [key, value] of Object.entries(source)) console.log(key, value);
}
//@ Lib/lib.ts
export class Counts { counts: Record<string, number> = { right: 2, left: 3 }; }
export interface View { counts: Record<string, number> }
export function view(): View { return { counts: { first: 4, second: 5 } }; }
export function make(): Record<string, number> { return { up: 6, down: 7 }; }
//= right 2
//= left 3
//= first 4
//= second 5
//= up 6
//= down 7

//# open dictionary project, catalogue queries keep values and iteration order
// spec: CMP-OWNERSHIP-002(3)
export class Dim { constructor(readonly mm: number) {} }
export type QueryValue = string | number | Dim;
export interface CatalogueQuery { [key: string]: QueryValue }
export class CatalogueMatch { constructor(readonly text: string) {} }
export class Catalogue {
    static one(catalogue: string, where: Record<string, QueryValue>, about?: readonly Dim[]): CatalogueMatch {
        let text = catalogue + ":";
        for (const [field, given] of Object.entries(where)) {
            const value = given instanceof Dim ? given.mm : given;
            text += field + "=" + value + ";";
        }
        for (const key of Object.keys(where)) text += key + ",";
        text += !Object.hasOwn(where, "missing") ? "missing;" : "present;";
        return new CatalogueMatch(text + (about === undefined ? 0 : about.length));
    }
}
const x = new Dim(12);
console.log(Catalogue.one("sample.bearings.standard", { bore: x, type: "deep groove ball", width: 10 }).text);
//= sample.bearings.standard:bore=12;type=deep groove ball;width=10;bore,type,width,missing;0

//# open dictionary project, catalogue queries keep values and iteration order
// spec: CMP-OWNERSHIP-002(3)
import { Catalogue, Dim } from "Parts/lib.ts";
const x = new Dim(12);
console.log(Catalogue.one("sample.bearings.standard", { bore: x, type: "deep groove ball", width: 10 }).text);
//@ Parts/lib.ts
export class Dim { constructor(readonly mm: number) {} }
export type QueryValue = string | number | Dim;
export interface CatalogueQuery { [key: string]: QueryValue }
export class CatalogueMatch { constructor(readonly text: string) {} }
export class Catalogue {
    static one(catalogue: string, where: { [key: string]: QueryValue }, about?: readonly Dim[]): CatalogueMatch {
        let text = catalogue + ":";
        for (const [field, given] of Object.entries(where)) {
            const value = given instanceof Dim ? given.mm : given;
            text += field + "=" + value + ";";
        }
        for (const key of Object.keys(where)) text += key + ",";
        text += !Object.hasOwn(where, "missing") ? "missing;" : "present;";
        return new CatalogueMatch(text + (about === undefined ? 0 : about.length));
    }
}
//= sample.bearings.standard:bore=12;type=deep groove ball;width=10;bore,type,width,missing;0

//# level 3 project export, an imported methods overloads are held in its own types
// spec: CMP-OWNERSHIP-002(3)
import { Cat, Dog, Labels } from "Labels/labels.ts";
const l = new Labels();
console.log(l.over(2) + 1, l.over("ab").length, l.pad("a"), l.pad("a", "b"), l.pet(new Cat("c")), l.pet(new Dog(3)) + 1, l.find("all").length, l.find("one"));
const over: (a: number) => number = l.over;
const pad: (a: string) => string = l.pad;
console.log(over(4), pad("q"));
//@ Labels/labels.ts
export class Cat { constructor(readonly name: string) {} }
export class Dog { constructor(readonly age: number) {} }
export class Labels {
  over(a: number): number;
  over(a: string): string;
  over(a: number | string): number | string { return a; }
  pad(a: string): string;
  pad(a: string, by: string): string;
  pad(a: string, by?: string): string { return a + (by ?? "-"); }
  pet(a: Cat): string;
  pet(a: Dog): number;
  pet(a: Cat | Dog): string | number { return a instanceof Cat ? a.name : a.age; }
  find(key: "all"): string[];
  find(key: "one"): string;
  find(key: string): string[] | string { return key === "all" ? ["x", "y"] : "z"; }
}
//= 3 2 a- ab c 4 2 z
//= 4 q-

//# type rules, a constructor value crosses the project boundary
// spec: CMP-OWNERSHIP-002(3)
import { Api } from "Lib/api.ts";
const Maker = new Api().make();
console.log(new Maker(7).size);
//@ Lib/api.ts
export class Factory { constructor(public size: number) {} }
export class Api {
    make(): typeof Factory { return Factory; }
    pass(f: <T>(x: T) => T): void {}
    view(m: ReadonlyMap<string, number>, s: ReadonlySet<string>): void {}
}
//= 7

//# optional presence, in is true for a member that holds no value
// spec: CMP-OWNERSHIP-003(1)
interface Options { x?: number; y?: number; z?: string | null }
function show(o: Options): void { console.log("x" in o, "y" in o, "z" in o); }
function maybe(give: boolean): number | undefined { return give ? 7 : undefined; }
function shorthand(x?: number): Options { return { x }; }
show({});
show({ x: undefined });
show({ x: 1, z: null });
show(shorthand());
show({ y: maybe(false) });
const o: Options = {};
o.x = undefined;
show(o);
const key: "x" | "y" = maybe(true) === 7 ? "y" : "x";
o[key] = undefined;
show(o);
o.z ??= undefined;
show(o);
show({ ...{ x: 1 }, ...o });
const { x, ...rest } = o;
show(rest);
const { y, ...none }: Options = {};
show(none);
//= false false false
//= true false false
//= true false true
//= true false false
//= false true false
//= true false false
//= true true false
//= true true true
//= true true true
//= false true true
//= false false false

//# level 4 A class exposing only x cannot promise the optional y copied through the view
// spec: CMP-HIL-006(1,12)
interface Options { x?: number; readonly y?: string }
function show(o: Options): void {
  const r: Options = { ...{ x: 1, y: "y" }, ...o };
  console.log("x" in o, "y" in o, r.x, r.y);
}
class Both { x?: number; readonly y?: string; }
class One { x?: number; }
class Set { x?: number = 5; }
show(new Both());
show(new One());
show(new Set());
const one = new One();
console.log("x" in one);
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Assuming an undeclared optional member has the requested type is not in Caldril at level 4. The source type is 'One' and the destination is 'Options'. Declare the optional member in the source type.
//! Assuming an undeclared optional member has the requested type is not in Caldril at level 4. The source type is 'Set' and the destination is 'Options'. Declare the optional member in the source type.

//# level 3 A declared slot emits no field while an uninitialized class field is present
// spec: CMP-HIL-006(1,12)
interface Options { x?: number; readonly y?: string }
function show(o: Options): void {
  const r: Options = { ...{ x: 1, y: "y" }, ...o };
  console.log("x" in o, "y" in o, r.x, r.y);
}
class Both { x?: number; readonly y?: string; }
class One { declare readonly y?: string; x?: number; }
class Set { declare readonly y?: string; x?: number = 5; }
show(new Both());
show(new One());
show(new Set());
const one = new One();
console.log("x" in one);
//= true true undefined undefined
//= true false undefined y
//= true false 5 y
//= true

//# level 3 cross module presence, each project asks about the others objects
// spec: CMP-OWNERSHIP-003(2)
import { type Options, make, show } from "Lib/options.ts";
import { copy, twice, without } from "Middle/copy.ts";
function here(o: Options): string {
  const r = { ...{ x: 9, label: "d" } as Options, ...o };
  const { x, ...rest } = o;
  return `${"x" in o} ${"label" in o} ${r.x} ${r.label} ${"label" in rest}`;
}
function all(o: Options): void {
  const s = show(o);
  console.log(s, here(o) === s && here(copy(o)) === s && show(copy(o)) === s && twice(o) === s);
  console.log("label" in without(o), "x" in without(o));
}
for (const kind of ["empty", "given", "undefined", "class", "stored"]) all(make(kind));
all({ x: undefined });
//@ Lib/options.ts
export interface Options { x?: number; label?: string }
export class Held { x?: number; label?: string = "held"; }
export function make(kind: string): Options {
  switch (kind) {
    case "empty": return {};
    case "given": return { x: 1 };
    case "undefined": return { x: undefined };
    case "class": return new Held();
    default: { const o: Options = {}; o.label = undefined; return o; }
  }
}
export function show(o: Options): string {
  const r = { ...{ x: 9, label: "d" } as Options, ...o };
  const { x, ...rest } = o;
  return `${"x" in o} ${"label" in o} ${r.x} ${r.label} ${"label" in rest}`;
}
export function showAll(a: Options, b: Options, c: Options, d: Options, e: Options): string {
  return [show(a), show(b), show(c), show(d), show(e)].join("\n");
}
//@ Middle/copy.ts
import { type Options, show } from "Lib/options.ts";
export function copy(o: Options): Options { return { ...o }; }
export function without(o: Options): Options { const { label, ...rest } = o; return rest; }
export function twice(o: Options): string { return show(copy(copy(o))); }
//= false false 9 d false true
//= false false
//= true false 1 d false true
//= false true
//= true false undefined d false true
//= false true
//= true true undefined held true true
//= false true
//= false true 9 undefined true true
//= false false
//= true false undefined d false true
//= false true

//# alone An import from an absent project reports the missing module
import { type Options, make } from "Old/options.ts";
function here(o: Options): string {
  const r = { ...{ x: 9, label: "d" } as Options, ...o };
  return `${"x" in o} ${"label" in o} ${r.x} ${r.label}`;
}
console.log(here(make("empty")));
console.log(here(make("given")));
console.log(here(make("undefined")));
console.log(here({ x: undefined }));
//! TS2307
//! note: The project lists the files main.ts.

//# An open library view cannot prove the fields of a spread or rest
// spec: CMP-HIL-006(1)
//@ Lib/options.ts
export interface Options { x?: number; label?: string }
export class Held { x?: number; label?: string = "held"; }
export function make(kind: string): Options {
  switch (kind) {
    case "empty": return {};
    case "given": return { x: 1 };
    case "undefined": return { x: undefined };
    case "class": return new Held();
    default: { const o: Options = {}; o.label = undefined; return o; }
  }
}
export function show(o: Options): string {
  const r = { ...{ x: 9, label: "d" } as Options, ...o };
  const { x, ...rest } = o;
  return `${"x" in o} ${"label" in o} ${r.x} ${r.label} ${"label" in rest}`;
}
export function showAll(a: Options, b: Options, c: Options, d: Options, e: Options): string {
  return [show(a), show(b), show(c), show(d), show(e)].join("\n");
}
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 3 Check membership of the optional fields returned by the library
// spec: CMP-HIL-006(1)
import { type Options, make } from "Lib/options.ts";
function here(o: Options): string {
  const r = { ...{ x: 9, label: "d" } as Options, ...o };
  return `${"x" in o} ${"label" in o} ${r.x} ${r.label}`;
}
console.log(here(make("empty")));
console.log(here(make("given")));
console.log(here(make("undefined")));
console.log(here({ x: undefined }));
//@ Lib/options.ts
export interface Options { x?: number; label?: string }
export class Held { x?: number; label?: string = "held"; }
export function make(kind: string): Options {
  switch (kind) {
    case "empty": return {};
    case "given": return { x: 1 };
    case "undefined": return { x: undefined };
    case "class": return new Held();
    default: { const o: Options = {}; o.label = undefined; return o; }
  }
}
export function show(o: Options): string {
  const r = { ...{ x: 9, label: "d" } as Options, ...o };
  const { x, ...rest } = o;
  return `${"x" in o} ${"label" in o} ${r.x} ${r.label} ${"label" in rest}`;
}
export function showAll(a: Options, b: Options, c: Options, d: Options, e: Options): string {
  return [show(a), show(b), show(c), show(d), show(e)].join("\n");
}
//= false false 9 d
//= true false 1 d
//= true false undefined d
//= true false undefined d

//# alone A quoted member cannot use the generated-name prefix
// spec: CMP-OWNERSHIP-003(4)
class A { ["<>x"] = 1; } console.log(new A() !== undefined);
//! compiler-member-name

//# A variable, parameter, field, result, member or expression whose type the compiler cannot represent is refused where it is declared or used
// spec: CMP-OWNERSHIP-003(4)
const a = { "<>has"(key: string): boolean { return true; }, y: 2 }; console.log(a.y);
//! Declaring member '<>has' is not in Caldril at level 4. A member cannot be named '<>has'. Choose a name without the reserved '<>' prefix.

//# level 3 compiler member name, a dictionary key is data
// spec: CMP-OWNERSHIP-003(4)
const words: Record<string, number> = { "<>x": 1, "<y>": 2 };
words["<>z"] = 3;
console.log(words["<>x"], words["<>z"], Object.keys(words).length);
//= 1 3 3

//# alone cannot find module 'Core' or its corresponding type declarations
// spec: CMP-SOURCE-005(6)
import * as core from "Core";
console.log(core.one());
//@ Core/core.ts
export function one(): number { return 1; }
//! note: The project lists the files main.ts and references the modules Core_0.
//! TS2307

//# project export, enums aliases and constants cross as their declarations say
// spec: CMP-SOURCE-005(6)
import { Colour, Mode, type Channel, all, has, pick, label } from "Palette/colour.ts";
const channel: Channel = "g";
console.log(Colour.Blue + " " + has(all, Colour.Green) + " " + has(Colour.Red, pick(channel)) + " " + label(Mode.Dark));
//@ Palette/colour.ts
export enum Colour { Red = 1, Green = 2, Blue = 4 }
export const enum Mode { Light = "light", Dark = "dark" }
export type Channel = "r" | "g" | "b";
export const all = 7;
export function has(set: number, colour: Colour): boolean { return set % (colour * 2) >= colour; }
export function pick(channel: Channel): Colour { return channel === "r" ? Colour.Red : channel === "g" ? Colour.Green : Colour.Blue; }
export function label(mode: Mode): string { return "mode " + mode; }
//= 4 true false mode dark

//# alone cannot find module 'Caldril.TypeScript.Runtime/math.ts' or its corresponding type declarations
// spec: CMP-SOURCE-005(7)
import { round } from "Caldril.TypeScript.Runtime/math.ts";
console.log(round(2.5));
//! note: A program imports the built-in modules 'caldril:args', 'caldril:clock', 'caldril:console', 'caldril:fs', 'caldril:utf8'. The rest of the TypeScript runtime library is the compiler's.
//! TS2307

//# runtime library project, a library and its program share the runtime library
// spec: CMP-SOURCE-005(7)
import { cents } from "Units/round.ts";
console.log(cents(1.005) + " " + Math.abs(-cents(0.125)));
//@ Units/round.ts
export function cents(value: number): number { return Math.round(value * 100); }
//= 100 13

//# runtime library project, a program references the runtime library exactly when it calls one of its exports
// spec: CMP-SOURCE-005(7)
console.log(Math.round(2.5) + " " + Math.max(1, 3, 2) + " " + Number.isSafeInteger(2 ** 53) + " " + isNaN(0 / 0));
//= 3 3 false true

//# A class or another value that is imported without `type` and used only in types
// spec: CMP-SOURCE-006(3)
import { make, Shape as Form } from "./a.ts";
const s: Form = make();
console.log(s.n);
//@ a.ts
export class Shape { n = 1; }
export function make(): Shape { return new Shape(); }
//= 1

//# A class or another value that is imported without `type` and used only in types
// spec: CMP-SOURCE-006(3)
import { make, Shape } from "./a.ts";
const s: Shape = make();
console.log(s.n);
//@ a.ts
export class Shape { n = 1; }
export function make(): Shape { return new Shape(); }
//= 1

//# A class or another value that is imported without `type` and used only in types
// spec: CMP-SOURCE-006(3)
import { Shape } from "./a.ts";
const s: Shape | null = null;
console.log(s === null);
//@ a.ts
export class Shape { n = 0; }
//= true

//# A namespace import of another project used as a value
// spec: CMP-SOURCE-006(3)
import * as units from "Units/length.ts";
const copy = units;
console.log(copy.metre);
//@ Units/length.ts
export const metre = 1;
//= 1

//# A re-export of an interface without `type`
// spec: CMP-SOURCE-006(3)
import type { Shape } from "./hub.ts";
const s: Shape | null = null;
console.log(s === null);
//@ hub.ts
export { Shape } from "./a.ts";
//@ a.ts
export interface Shape { n: number }
//= true

//# An import none of whose names is used
// spec: CMP-SOURCE-006(3)
import { a } from "./a.ts";
console.log(1);
//@ a.ts
export const a = 1;
//= 1

//# An import none of whose names is used
// spec: CMP-SOURCE-006(3)
import { unused, type Shape } from "./a.ts";
const value: Shape = { n: 1 };
console.log(value.n);
//@ a.ts
export interface Shape { n: number }; export const unused = 0;
//= 1

//# alone the program file must import every effectful file of the project, directly or not
// spec: CMP-SOURCE-006(3)
console.log("main"); // end
//@ dead.ts
let n = 1;
n = 2;
//! unreached-effectful-file

//# alone two effectful files neither of which imports the other, directly or not
// spec: CMP-SOURCE-006(3)
import "./log.ts";
import "./audit.ts";
console.log("main");
//@ log.ts
console.log("log");
//@ audit.ts
console.log("audit");
//! unordered-effectful-files

//# 'readonly' modifier can only appear on a property declaration or index signature
// spec: CMP-SOURCE-006(4)
class A { readonly get x(): number { return 1; } }
//! TS1024

//# 'using' declarations must be initialized
// spec: CMP-SOURCE-006(4)
{ using x; }
//! TS1155
//! TS7005

//# 'x' is defined as a property in class 'A', but is overridden here in 'B' as an accessor
// spec: CMP-SOURCE-006(4)
class A { x = 1; } class B extends A { override accessor x = 2; }
//! TS2611

//# A constructor with the readonly or override modifier
// spec: CMP-SOURCE-006(4)
class A { readonly constructor() {} }
//! TS1024

//# alone A fixed argument spread can supply the Array.from callback
// spec: CMP-SOURCE-006(4)
const o: [(x: number) => number] = [(x) => x]; console.log(Array.from([1], ...o).length);
//= 1

//# String.concat takes a variable number of strings
// spec: CMP-HIL-012(6)
const parts = ["b", "c"]; console.log("a".concat(...parts));
//= abc

//# An array of strings cannot fill two fixed parameters
// spec: CMP-SOURCE-006(4)
const parts = ["b", "c"];
function concat(a: string, b: string): string { return a + b; }
console.log(concat(...parts));
//! TS2556
//! A spread argument must either have a tuple type or be passed to a rest parameter.

//# alone An empty argument spread supplies zero arguments
// spec: CMP-SOURCE-006(4)
const o: [] = []; console.log("a".toUpperCase(...o));
//= A

//# an accessor that implements an abstract field of the base class, whose reads and writes go to a field
// spec: CMP-SOURCE-006(4)
abstract class A<T> { abstract x: T; } class B extends A<number> { get x(): number { return 1; } set x(v: number) {} } console.log(new B().x);
//= 1

//# an accessor without a body that is neither abstract nor ambient
// spec: CMP-SOURCE-006(4)
class A { static get x(): number; }
//! TS1005

//# alone A callback may capture this before super if invoked only afterwards
// spec: CMP-SOURCE-006(4)
class A { constructor(readonly f: () => void) {} } class B extends A { m(): void { console.log("called"); } constructor() { super(() => this.m()); } }
new B().f();
//= called

//# an arithmetic operand is of type 'number'
// spec: CMP-SOURCE-006(4)
const d = new Date(0); console.log(d + 'x');
//! Implicitly converting an object to text or a number is not in Caldril at level 4. Read a field or call a conversion method explicitly.

//# cannot assign to 'x' because it is a read-only property
// spec: CMP-SOURCE-006(4)
import { A, c } from "lib/index.ts"; A.x = [2]; c = 3;
//@ lib/index.ts
export class A { static readonly x: number[] = [1]; } export const c = 1;
//! TS2540
//! TS2632

//# class field 'f' defined by the parent class is not accessible in the child class via super
// spec: CMP-SOURCE-006(4)
class A { f = (): void => {}; } class B extends A { g(): void { super.f(); } }
//! TS2855

//# expected 0 type arguments, but got 1
// spec: CMP-SOURCE-006(4)
class A {} new A<number>();
//! TS2558

//# expected 1-3 arguments, but got 4
// spec: CMP-SOURCE-006(4)
const a = Array.from([1], (x: number): number => x, 1, 2);
//! TS2554

//# function implementation is missing or not immediately following the declaration
// spec: CMP-SOURCE-006(4)
class A { f(): void; }
//! TS2391

//# no value exists in scope for the shorthand property 'zz'
// spec: CMP-SOURCE-006(4)
const o = { zz }; console.log(o.zz);
//! TS18004

//# only a single variable declaration is allowed in a 'for...of' statement
// spec: CMP-SOURCE-006(4)
for (const a, b of [1]) { console.log(a); }
//! TS1188

//# property 'm' in type 'B' is not assignable to the same property in base type 'A'
// spec: CMP-SOURCE-006(4)
import { A } from "lib/index.ts"; class B extends A { override m(a: number, b: number): void { console.log(b); } } new B().m(1, 2);
//@ lib/index.ts
export class A { m(a: number): void { console.log(a); } }
//! TS2416

//# property 'x' in type 'B' is not assignable to the same property in base type 'A'
// spec: CMP-SOURCE-006(4)
class A { x(): number { return 1; } } class B extends A { override accessor x = 2; }
//! TS2416
//! TS2423

//# the left-hand side of an assignment expression may not be an optional property access
// spec: CMP-SOURCE-006(4)
const xs: number[] | undefined = [1]; function f(ys?: number[]): void { ys?.[0] = 1; } f(xs);
//! TS2779

//# this overload signature is not compatible with its implementation signature
// spec: CMP-SOURCE-006(4)
export function f(): void; export function f(x: number): void { console.log(x); }
//! TS2394

//# type 'T' is not assignable to type 'object'
// spec: CMP-SOURCE-006(4)
class A { #x = 1; static f<T>(v: T): boolean { return #x in v; } }
//! TS2322

//# language gate before lowering, and these are built
// spec: CMP-SOURCE-006(4)
class A { #x = 1; static has<T extends object>(v: T): boolean { return #x in v; } } class B {} console.log(A.has(new A()), A.has(new B()));
//= true false

//# level 3 language gate before lowering, and these are built
// spec: CMP-SOURCE-006(4)
type A = { k: "a"; x: number } | { k: "b"; x: number }; function h(): A | undefined { return { k: "a", x: 1 }; } function g(o?: A): number { if (o) { o.x = 2; } return o!.x; } const m = h()!; m.x = 3; const xs: A[] = [m]; xs[0]!.x = 3; console.log(g(h()), m.x, xs[0]!.x);
//= 2 3 3

//# 'super' must be called before accessing 'this' in the constructor of a derived class
// spec: CMP-SOURCE-009(1)
class A { x = 1; } class B extends A { constructor() { console.log(this.x); super(); } }
//! TS17009

//# == and != (no coercing equality)
// spec: CMP-SOURCE-009(1)
const pair: [boolean, string] = [1 == (2 as string | number), 2];
//! TS2322

//# A 'break' statement can only be used within an enclosing iteration or switch statement
// spec: CMP-SOURCE-009(1)
break;
//! TS1105

//# A 'get' accessor must return a value
// spec: CMP-SOURCE-009(1)
class G { get v(): number { } }
//! TS2378
//! TS2355

//# alone A nested block may initialize the derived receiver
// spec: CMP-SOURCE-009(1)
class A { x = 1; } class B extends A { constructor() { console.log(1); { super(); } } }
console.log(new B().x);
//= 1
//= 1

//# A parameter property may not be declared using a binding pattern
// spec: CMP-SOURCE-009(1)
class C { constructor(public [a]: [number]) {} }
//! TS1187

//# for…in
// spec: CMP-SOURCE-009(1)
for (const x in { a: 1 }) { for (const y: string in { a: 1 }) { console.log(y); } }
//! TS2404

//# function lacks ending return statement and return type does not include 'undefined'
// spec: CMP-SOURCE-009(1)
class G { f = true; get v(): number { if (this.f) return 1; } }
//! TS2366

//# import declaration conflicts with local declaration of 'x'
// spec: CMP-SOURCE-009(1)
//@ Lib/main.ts
import { x } from './part.ts'; const x = 1; console.log(x);
//@ Lib/part.ts
export const x = 1;
//! TS2440

//# import phases (import defer, import source)
// spec: CMP-SOURCE-009(1)
//@ Lib/main.ts
import defer * as part from './part.ts';
//@ Lib/part.ts
export const x = 1;
//! import-phases

//# module '"part"' has no exported member 'missing'
// spec: CMP-SOURCE-009(1)
//@ Lib/main.ts
import { missing } from './part.ts';
//@ Lib/part.ts
export const x = 1;
//! TS2305

//# the left-hand side of a 'for...in' statement cannot be a destructuring pattern
// spec: CMP-SOURCE-009(1)
for (const [x] in { a: 1 }) { console.log(1); }
//! TS2491

//# the left-hand side of a 'for...in' statement cannot use a type annotation
// spec: CMP-SOURCE-009(1)
for (const x: string in { a: 1 }) { console.log(x); }
//! TS2404

//# the right-hand side of a 'for...in' statement must be of type 'any', an object type or a type parameter, but here has type '5'
// spec: CMP-SOURCE-009(1)
for (const x in 5) { console.log(1); }
//! TS2407

//# the variable declaration of a 'for...in' statement cannot have an initializer
// spec: CMP-SOURCE-009(1)
for (const x = 1 in { a: 1 }) { console.log(x); }
//! TS1189

//# alone Detaching a function that uses its receiver requires a wrapper
// spec: CMP-SOURCE-009(1)
function f() {} const g = f.bind; console.log(typeof g);
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.

//# a method of another project's class takes an exported mapped type at closed arguments
// spec: CMP-OWNERSHIP-002(3)
import { Api } from "Lib/api.ts"; console.log(new Api().flags({ a: true, b: false }));
//@ Lib/api.ts
export interface Options { a: number; b: string; }
export type Flags<T> = { [K in keyof T]: boolean };
export class Api {
    accept(value: object): object { return value; }
    flags(value: Flags<Options>): boolean { return value.a; }
    private hidden(value: Flags<Options>): boolean { return value.b; }
}
export function scalar(): number { return 2; }
//= true

//# dictionary read, stringify leaves out an undefined entry
// spec: INTRINSIC-010
const counts: Record<string, number | undefined> = { a: 1 };
counts.b = undefined;
counts.c = 2;
console.log(JSON.stringify(counts), Object.keys(counts).length);
const lists: Record<string, string[] | number | undefined> = { a: ["p"], b: 3, z: undefined };
const nested: Record<string, Record<string, string | undefined> | undefined> = { q: { a: "1", b: undefined }, r: undefined };
console.log(JSON.stringify(lists), JSON.stringify(nested), JSON.stringify({ lists, n: 1 }), JSON.stringify([counts]));
const holes: Record<string, (number | null)[] | undefined> = { a: [1, null], b: undefined };
console.log(JSON.stringify(holes));
//= {"a":1,"c":2} 3
//= {"a":["p"],"b":3} {"q":{"a":"1"}} {"lists":{"a":["p"],"b":3},"n":1} [{"a":1,"c":2}]
//= {"a":[1,null]}

//# level 3 json, root needs no grants
// spec: INTRINSIC-010(1)
const text = '{"answer":42}';
if (JSON.stringify(JSON.parse(text)) !== text) throw new Error("JSON round trip");

//# alone A value is stored as JsonValue only when its type is JsonValue or one of its members
// spec: INTRINSIC-010(3)
function emit(value: JsonValue): void { console.log(JSON.stringify(value)); }
const row = { id: "a", n: 1 };
const rows: { id: string; n: number }[] = [row];
const out: JsonValue[] = [null];
emit({ rows });
//! Using an object whose members cannot be verified against the requested type is not in Caldril at level 4. The source type is '{ id: string; n: number; }[]' and the destination is 'JsonValue | undefined' at '[]'. Construct an object with the declared fields.

//# alone A value is stored as JsonValue only when its type is JsonValue or one of its members
// spec: INTRINSIC-010(3)
function emit(value: JsonValue): void { console.log(JSON.stringify(value)); }
const row = { id: "a", n: 1 };
const rows: { id: string; n: number }[] = [row];
const out: JsonValue[] = [null];
const pairs: [string, { id: string; n: number }][] = [["r", row]]; new Map<string, JsonValue>(pairs);
//! Using an object whose members cannot be verified against the requested type is not in Caldril at level 4. The source type is '[string, { id: string; n: number; }][]' and the destination is 'Iterable<readonly [string, JsonValue]> | null | undefined' at '[]'. Construct an object with the declared fields.

//# json, dictionary contexts use the index signature
// spec: INTRINSIC-010(3)
const row: { [key: string]: JsonValue } | string[] = { keys: ["a"], values: [], entries: [1] };
console.log(JSON.stringify(row));
//= {"keys":["a"],"values":[],"entries":[1]}

//# json, dictionary contexts use the index signature
// spec: INTRINSIC-010(3)
const row: Record<string, JsonValue> = { keys: ["a"], values: [], entries: [1] };
console.log(JSON.stringify(row));
//= {"keys":["a"],"values":[],"entries":[1]}

//# json, limits are range errors
// spec: INTRINSIC-010(3)
let text = "0";
let data: JsonValue = 0;
for (let i = 0; i < 129; ++i) {
    text = "[" + text + "]";
    const row: JsonValue[] = [data];
    data = row;
}
try { JSON.parse(text); } catch (error) { console.log(error instanceof RangeError); }
try { JSON.stringify(data); } catch (error) { console.log(error instanceof RangeError); }
//= true
//= true

//# json, stringify preserves values and property order
// spec: INTRINSIC-010(3)
const row: Record<string, number> = { "2": 2, "4294967295": 9, "01": 1, "1": 3, z: 4 };
row["0"] = 0;
row["2"] = 5;
console.log(JSON.stringify(row));
const fixed = { b: 1, a: 2 };
fixed.b = 3;
console.log(JSON.stringify(fixed));
console.log(JSON.stringify({ z: "é\n", "2": -0, "1": NaN, y: Infinity, missing: undefined }));
const child: JsonValue[] = [true, null];
const parent: JsonValue[] = [child, child];
console.log(JSON.stringify(parent));
child.push(parent);
try { JSON.stringify(parent); } catch (error) { console.log(error instanceof TypeError); }
//= {"0":0,"1":3,"2":5,"4294967295":9,"01":1,"z":4}
//= {"b":3,"a":2}
//= {"1":null,"2":0,"z":"é\n","y":null}
//= [[true,null],[true,null]]
//= true

//# level 3 result data, json array writes accept representable elements
// spec: INTRINSIC-010(3)
function emit(value: JsonValue): void { console.log(JSON.stringify(value)); }
const values: JsonValue[] = [null];
values.push(1);
values.unshift(...["a", "b"]);
values[2] = true;
emit(values.concat(Array.from<JsonValue>([2, 3])));
emit(Array.from<number, JsonValue>([4], n => ({ n })));
//= ["a","b",true,1,2,3]
//= [{"n":4}]

//# level 3 json, parse distinguishes syntax and representation failures
// spec: INTRINSIC-010(4)
for (const text of ["01", "1.", "[]a", "[1,]", '"\\ud800"']) {
    try { JSON.parse(text); }
    catch (error) {
        console.log(error instanceof SyntaxError, error instanceof TypeError);
    }
}
console.log(JSON.stringify(JSON.parse('"\\ud83d\\ude00"')));
//= true false
//= true false
//= true false
//= true false
//= false true
//= "😀"

//# regex, matching needs no capability
// spec: INTRINSIC-012(1)
if (!/a+/.test("baa") || "😀b".search(/b/) !== 2)
    throw new Error("failed regex assertions");

//# alone A regular expression over the runtime's limits on its text, its nested groups or its expanded repetitions
// spec: INTRINSIC-012(2)
const r = /(?:a{1000}){1000}/; console.log(r.test("a"));
//! This regular expression is not in Caldril at level 4. Split the regular expression into smaller patterns.

//# regex, unicode simple folding with and without u
// spec: INTRINSIC-012(2)
console.log(/[A-Z]/i.test("K"), /[Σ-Τ]/iu.test("ς"), /𐐀/i.test("𐐨"));
console.log(/ß/i.test("SS"), /ẞ/iu.test("ß"), /[^É]/i.test("é"));
//= false true false
//= false true false

//# alone Resizable array buffer options need compiler support
// spec: INTRINSIC-013(1)
new ArrayBuffer(1, { maxByteLength: 2 });
//! = Caldril cannot yet compile buffer options. Use one concrete view type, an ArrayBuffer and numeric offsets.

//# typed array, buffer operations need no capability
// spec: INTRINSIC-013(1)
const buffer = new ArrayBuffer(4);
const bytes = new Uint8Array(buffer);
const words = new DataView(buffer);
words.setUint16(1, 0x1234);
if (bytes[1] !== 0x12 || bytes[2] !== 0x34 || Array.isArray(bytes))
    throw new Error("buffer invariant");

//# typed array, unsupported builtins name section six and shadowed names remain ordinary
// spec: INTRINSIC-013(1)
class Uint8Array {
        size: number = 12;
}
function main(): void {
    console.log(new Uint8Array().size);
}
main();
//= 12

//# typed array, an optional length and a set read a typed array
// spec: INTRINSIC-013(2)
const make = (length?: number): Uint8Array => new Uint8Array(length ?? 0);
const part = (from?: number, count?: number): number => new Uint16Array(new ArrayBuffer(8), from, count).length;
console.log(make().length, make(3).length, part(), part(2), part(2, 1), part(undefined, 2));
console.log(new Set(new Uint8Array([1, 1, 2])).size);
//= 0 3 4 3 1 2
//= 2

//# typed array, constructors apply to index and check alignment
// spec: INTRINSIC-013(2)
const bytes = new ArrayBuffer(6.9);
console.log(bytes.byteLength, new Int16Array(bytes, 2.7, 1.9).byteOffset,
            new Uint8Array(0.5).length, new Uint16Array(bytes, 6).length);
console.log(Uint16Array.BYTES_PER_ELEMENT, new Uint16Array(bytes).BYTES_PER_ELEMENT, bytes.slice(1, -1).byteLength);
try { new Uint16Array(bytes, 1); } catch (e) { console.log(e instanceof RangeError); }
try { new Uint16Array(new ArrayBuffer(3)); } catch (e) { console.log(e instanceof RangeError); }
try { new Uint8Array(-2); } catch (e) { console.log(e instanceof RangeError); }
try { new DataView(bytes, 3, 4); } catch (e) { console.log(e instanceof RangeError); }
//= 6 2 0 0
//= 2 2 4
//= true
//= true
//= true
//= true

//# level 3 typed array, conversions and endian order match expected bytes
// spec: INTRINSIC-013(3)
const clamped = new Uint8ClampedArray([-1, 1.5, 2.5, 256, NaN]);
const signed = Int8Array.of(128, 256, -129);
const float = Float32Array.of(-0, 16777217, NaN, Infinity);
const data = new DataView(new ArrayBuffer(10), 1);
data.setUint32(0, 0x01020304);
data.setBigInt64(0, -2n, true);
console.log(clamped.join(), signed.join(), 1 / float[0], float[1], isNaN(float[2]), float[3]);
console.log(data.getBigInt64(0, true), data.getBigUint64(0, true));
data.setUint32(1, 0x01020304);
console.log(data.getUint32(1), data.getUint32(1, true), data.getUint8(1));
const bits = new DataView(new ArrayBuffer(4));
bits.setUint32(0, 0x7fc01234, true);
const bytes = new Float32Array(bits.buffer).slice().buffer;
console.log(new DataView(bytes).getUint32(0, true));
//= 0,2,2,255,0 -128,0,127 -Infinity 16777216 true Infinity
//= -2n 18446744073709551614n
//= 16909060 67305985 1
//= 2143294004

//# level 3 typed array, subscripts trap and data view range errors are catchable
// spec: INTRINSIC-013(4)
const a = new Uint8Array(2);
a[1] = 77;
const d = new DataView(a.buffer, 1, 1);
try { d.setUint16(0, 65535); }
catch (error) { console.log(error instanceof RangeError, d.getUint8(0), a[1]); }
try { new DataView(a.buffer, 2).getUint8(0); }
catch (error) { console.log(error instanceof RangeError); }
console.log(a[-1]);
//^ trap InvalidArray: typed array subscript is outside the view

//# level 3 typed array, subscripts trap and data view range errors are catchable
// spec: INTRINSIC-013(4)
const a = new Uint8Array(2);
a[1] = 77;
const d = new DataView(a.buffer, 1, 1);
try { d.setUint16(0, 65535); }
catch (error) { console.log(error instanceof RangeError, d.getUint8(0), a[1]); }
try { new DataView(a.buffer, 2).getUint8(0); }
catch (error) { console.log(error instanceof RangeError); }
console.log(a[0.5]);
//^ trap InvalidArray: typed array subscript is outside the view

//# level 3 typed array, iteration and callbacks observe live elements and sorting is numeric
// spec: INTRINSIC-013(5)
const a = Uint8Array.of(5, 20, 3);
const out = a.map((value, index, original) => {
    if (index === 0) original[1] = 4;
    return value + 1;
});
console.log(out.join(), a.toSorted().join(), a.join());
for (const [index, value] of a.entries()) console.log(index, value);
console.log(a.filter(x => x > 3).join(), a.findLast(x => x > 3), a.reduce((s, x) => s + x, 1));
console.log(Uint8Array.from(a, (x, i) => x + i).join(), a.toReversed().join(), a.with(-1, 7).join());
let sum = 0;
let item = 0;
for (item of a) sum += item;
function* numbers(): Generator<number, void, unknown> { yield 3; yield 260; }
console.log(sum, Array.from(a).join(), new Uint8Array(numbers()).join(), Uint8Array.of(...a).join());
function mapper(): (n: number) => number {
    a[0] = 7;
    return (n) => n * 2;
}
console.log(Uint8Array.from(a.values(), mapper()).join(), new Uint8Array(a.keys()).join());
console.log(a.includes(a[0] = 9));
const live = Array.from(a, (n, i) => {
    if (i === 0) a[1] = 99;
    return n;
});
console.log(live.join());
//= 6,5,4 3,4,5 5,4,3
//= 0 5
//= 1 4
//= 2 3
//= 5,4 4 13
//= 5,5,5 3,4,5 5,4,7
//= 12 5,4,3 3,4 5,4,3
//= 14,8,6 0,1,2
//= true
//= 9,99,3

//# level 3 typed array, subarray aliases slice copies and overlapping set uses original values
// spec: INTRINSIC-013(5)
const a = Uint8Array.of(1, 2, 3, 4, 5, 6);
const b = a.subarray(1, 4);
const c = b.slice();
b[0] = 7;
console.log(a[1], c[0], a === b, a.buffer === b.buffer, b.buffer === c.buffer);
a.set(a.subarray(0, 4), 2);
console.log(a.join());
const wide = new Uint16Array(a.buffer, 0, 3);
wide.set(a.subarray(0, 3));
console.log(a.join());
c.fill(9, 1).copyWithin(0, 1);
console.log(c.join());
//= 7 2 false true false
//= 1,7,1,7,3,4
//= 1,0,7,0,1,0
//= 9,9,9

//# intrinsic function, bytes cross as a uint8 array
// spec: INTRINSIC-013(6)
/** @intrinsic string_to_bytes_utf8 */
declare function encode(s: string): Uint8Array;
/** @intrinsic string_from_bytes_utf8 */
declare function decode(b: Uint8Array): string;
/** @intrinsic read_json */
declare function read(text: string, dictionary: unknown, mode: number): unknown;
/** @intrinsic render_value */
declare function render(value: unknown, names: unknown, gap: string, style: number, level: number): unknown;
const dictionary: Record<string, unknown> = {};
console.log(encode("é!").join(), decode(encode("é😀")), decode(new Uint8Array(0)) === "");
const result = read("[1, true]", dictionary, 0);
console.log(read("[", dictionary, 0) === 2, Array.isArray(result) ? render(result[0], null, "", 0, 0) : "");
//= 195,169,33 é😀 true
//= true [1,true]

//# level 3 async order, an await of a settled promise lets the caller continue
async function f(): Promise<void> { console.log(1); await Promise.resolve(); console.log(3); }
void f();
console.log(2);
//= 1
//= 2
//= 3

//# level 3 async order, nested calls return in the order of the call stack
async function h(): Promise<void> { console.log("h1"); await Promise.resolve(); console.log("h2"); }
async function g(): Promise<void> { console.log("g1"); await h(); console.log("g2"); }
async function f(): Promise<void> { console.log("f1"); await g(); console.log("f2"); }
void f();
console.log("main");
//= f1
//= g1
//= h1
//= main
//= h2
//= g2
//= f2

//# level 3 async order, a throw before the first await reaches the await and not the call
async function fails(): Promise<number> { console.log("body"); throw new Error("early"); }
let task: Promise<number> | null = null;
try { task = fails(); console.log("returned"); }
catch (e) { console.log("caught at the call"); }
try { await task!; }
catch (e) { if (e instanceof Error) console.log("caught " + e.message); }
//= body
//= returned
//= caught early

//# level 3 async order, an unawaited throw before the first await fails the run at its end
async function fails(): Promise<void> { throw new Error("nobody waits"); }
void fails();
console.log("main ends");
//^ trap Caldril.TypeScript.Runtime.Error: nobody waits

//# alone async result regression, void tasks complete explicit and implicit returns without producing values
class Counter { count: number = 0; }
async function explicit(counter: Counter): Promise<void> { counter.count++; return; }
async function implicit(counter: Counter): Promise<void> { counter.count += 2; }
async function chain(counter: Counter): Promise<void> {
    await explicit(counter);
    await implicit(counter);
}
async function main(): Promise<number> {
    const counter = new Counter();
    (await chain(counter));
    (await explicit(counter));
    return counter.count;
}
const result = await main();
if (result !== 4) throw new Error(`unexpected result ${result}`);

//# provide(Token, Class) follows CMP-TOKEN-004: a provision token, and an exported, concrete, non-generic class of this file constructible with no …
// spec: CMP-TOKEN-004(2)
//@ ProvisionContract/contract.ts
export interface Generator { get(): number; }
export interface Other { get(): number; }
export class Foreign { constructor() {} }
export const Generators: Provision<Generator> = Symbol("generators");
export const Others: Provision<Other> = Symbol("others");
//@ Lib/api.ts
import { type Generator, type Other } from "ProvisionContract/contract.ts";
export const Parts: Provision<Generator> = Symbol("parts");
import { Foreign } from "ProvisionContract/contract.ts";
export { Foreign };
provide(Parts, Foreign);
//! provide-declaration

//# cannot assign to 'value' because it is a read-only property
// spec: TypeScript TS2540
interface View { readonly value: number; read(): number; }
export function overwrite(view: View): void { view.value = 8; }
//! TS2540

//# the profile's own assignability checks refuse some programs TypeScript accepts
// spec: TypeScript TS2420
interface Mixed { readonly value: number; read(): number; } class Missing implements Mixed { read(): number { return 0; } }
//! TS2420

//# level 4 An absent class slot cannot be treated as a declared optional slot
// spec: CMP-HIL-006(1,12)
interface Mixed<T> { readonly value: T; read(): number; }
interface Optional { readonly value?: number; read(): number; }
class Present implements Mixed<number> { readonly value: number = 3; read(): number { return this.value; } }
class Absent implements Optional { read(): number { return 0; } }
function use(x: Mixed<number>): number { return x.value; }
function useAbsent(x: Optional): number { return x.value ?? x.read(); }
console.log(use(new Present())); console.log(useAbsent(new Absent()));
//! Assuming an undeclared optional member has the requested type is not in Caldril at level 4. The source type is 'Absent' and the destination is 'Optional'. Declare the optional member in the source type.

//# level 4 A declared optional class slot can be absent at the read
// spec: CMP-HIL-006(1,12)
interface Mixed<T> { readonly value: T; read(): number; }
interface Optional { readonly value?: number; read(): number; }
class Present implements Mixed<number> { readonly value: number = 3; read(): number { return this.value; } }
class Absent implements Optional { declare readonly value?: number; read(): number { return 0; } }
function use(x: Mixed<number>): number { return x.value; }
function useAbsent(x: Optional): number { return x.value ?? x.read(); }
console.log(use(new Present())); console.log(useAbsent(new Absent()));
//= 3
//= 0

//# interface read slot regression, readonly property retains the alias supplied at construction
class Cell { value = 1; }
interface View { readonly cell: Cell; read(): number; }
class Holder implements View {
    readonly cell: Cell;
    constructor(cell: Cell) { this.cell = cell; }
    read(): number { return this.cell.value; }
}
function update(view: View): void { view.cell.value = 7; }
const cell = new Cell();
update(new Holder(cell));
console.log(cell.value);
//= 7

//# async generator, imported sync and async hooks retain different identities
// spec: RMOD-IDENTITY-005(1)
import { Values, source } from "BothHooks/api.ts";
console.log(new Values()[Symbol.iterator]().next().value);
console.log((await new Values()[Symbol.asyncIterator]().next()).value);
console.log((await source()[Symbol.asyncIterator]().next()).value);
//@ BothHooks/api.ts
export interface Step { done: boolean; value: number; }
export interface Sync { next(): Step; }
export interface Async { next(): Promise<Step>; }
export interface Both { [Symbol.asyncIterator](): Async; [Symbol.iterator](): Sync; }
export class Values {
    [Symbol.asyncIterator](): Async { return { async next(): Promise<Step> { return {done:false, value:7}; } }; }
    [Symbol.iterator](): Sync { return { next(): Step { return {done:false, value:4}; } }; }
}
export function source(): Both { return new Values(); }
//= 4
//= 7
//= 7

//# level 3 Async delegation prefers the async hook even through a synchronous view.
// spec: RMOD-IDENTITY-005(1)
interface Cursor { next(): {done: boolean; value: number}; }
interface Source { [Symbol.iterator](): Cursor; }
class Both {
    [Symbol.iterator](): Cursor { console.log("wrong"); return {next() { return {done:true,value:1}; }}; }
    async *[Symbol.asyncIterator]() { yield 2; }
}
async function* collect(s: Source) { yield* s; }
console.log((await collect(new Both()).next()).value);
//= 2

//# alone using, imported methods preserve both key ids
// spec: RMOD-IDENTITY-005(1)
import { Both, Sync, make } from "Resources/api.ts";
{ await using x = new Sync(), y = make(); }
{ using a = new Both(); a.dispose(); a[Symbol.dispose](); }
{ await using b = new Both(); }
//@ Resources/api.ts
export class Sync {
    [Symbol.dispose](): void { console.log("fallback"); }
}
class Preferred extends Sync {
    async [Symbol.asyncDispose](): Promise<void> { console.log("hidden"); }
}
export function make(): Sync { return new Preferred(); }
export class Both {
    dispose() { console.log("string"); }
    [Symbol.dispose](): void { console.log("sync"); }
    async [Symbol.asyncDispose](): Promise<void> { console.log("async"); }
}
//= hidden
//= fallback
//= string
//= sync
//= sync
//= async

//# using, null and undefined are skipped and methods keep their receiver
// spec: RMOD-IDENTITY-005(1)
class Both {
    name = "original";
    dispose() { console.log("string"); }
    [Symbol.dispose]() { console.log(this.name); }
}
function use(x: Disposable | null): void { using r = x; }
const both = new Both();
{ using r = both; both.name = "updated"; both.dispose(); }
use(null);
{ using x = null, y = undefined; }
use(both);
//= string
//= updated
//= updated

//# alone well known iterator, imported hooks keep their shape and descriptor keys
// spec: RMOD-IDENTITY-005(1)
import { Numbers, source } from "IteratorLibrary/api.ts";
for (const n of new Numbers()) { console.log(n); break; }
console.log([...source()].join(","));
//@ IteratorLibrary/api.ts
export interface Step { done: boolean; value: number }
export interface Cursor { next(): Step; return(): Step; }
export interface Source { [Symbol.iterator](): Cursor; iterator(): Cursor; }
export class Numbers {
    [Symbol.iterator](): Cursor {
        let n = 0;
        return { next(): Step { n++; return { done: n > 2, value: n }; },
            return(): Step { console.log("closed"); return { done: true, value: 0 }; } };
    }
}
export function source(): Source {
    return { [Symbol.iterator](): Cursor { return new Numbers()[Symbol.iterator](); },
        iterator(): Cursor { return new Numbers()[Symbol.iterator](); } };
}
//= 1
//= closed
//= 1,2

//# well known iterator, object methods keep distinct keys and close on break
// spec: RMOD-IDENTITY-005(1)
class Cursor {
    n = 0;
    next() { this.n++; return { done: this.n > 2, value: this.n }; }
    return() { console.log("return"); return { done: true, value: 0 }; }
}
const source = {
    "<Symbol.iterator>"() { return 99; },
    [Symbol.iterator]() { console.log("open"); return new Cursor(); }
};
console.log(source["<Symbol.iterator>"]());
for (const n of source) { console.log(n); break; }
console.log([...source].join(","));
//= 99
//= open
//= 1
//= return
//= open
//= 1,2

//# recursive shape contract, a recursive shape keeps its exact member types through back references
// spec: RMOD-IDENTITY-006(1)
interface Link { value: number; next?: Link }
interface Tree { label: string; children?: Forest }
interface Forest { first: Tree; rest?: Forest }
interface Walker { step(link: Link): number }
class Summer implements Walker { step(link: Link): number { return link.value + (link.next === undefined ? 0 : this.step(link.next)); } }
function count(f: Forest): number { return 1 + (f.rest === undefined ? 0 : count(f.rest)); }
const chain: Link = { value: 1, next: { value: 2, next: { value: 3 } } };
const w: Walker = new Summer();
console.log(w.step(chain));
const leaf: Tree = { label: "leaf" };
const forest: Forest = { first: leaf, rest: { first: { label: "other" } } };
const root: Tree = { label: "root", children: forest };
console.log(root.label + " " + (root.children === undefined ? 0 : count(root.children)));
//= 6
//= root 2

//# alone cannot find module 'Parts/<caldril:types>' or its corresponding type declarations
// spec: RMOD-SECTIONS-009(1)
import { name } from "Parts/<caldril:types>";
console.log(name);
//@ Parts/pets.ts
export class Pet { speak(): string { return "..."; } }
export class Cat extends Pet { override speak(): string { return "meow"; } }
export function name(p: Pet): string { return p.speak(); }
//! note: The TypeScript project 'Parts_0' has no file '<caldril:types>'. It has: pets.ts.
//! TS2307

//# project export, a program calls a librarys functions classes and bindings
// spec: RMOD-SECTIONS-009(3)
import { Metre, made, unit, make, identity } from "Units/length.ts";
import * as length from "Units/length.ts";
const a = make(2);
const b = new Metre(3);
console.log(a.plus(b).describe() + " " + unit);
console.log(made + " " + length.made);
make(1);
console.log(made);
b.label = "metres";
console.log(b.describe() + " " + b.value + " " + Metre.zero().describe());
console.log(identity<number>(4) + identity("x"));
//@ Units/length.ts
export class Metre {
    readonly value: number;
    label: string;
    constructor(value: number) { this.value = value; this.label = "m"; }
    describe(): string { return this.value + this.label; }
    plus(other: Metre): Metre { return new Metre(this.value + other.value); }
    static zero(): Metre { return new Metre(0); }
}
export let made = 0;
export const unit = "m";
export function make(value: number): Metre { made = made + 1; return new Metre(value); }
export function identity<T>(item: T): T { return item; }
//= 5m m
//= 1 1
//= 2
//= 3metres 3 0m
//= 4x

//# map and set, keys compare as strict equality with na n as one key
const numbers = new Map<number, string>();
numbers.set(NaN, "nan");
numbers.set(0 / 0, "also nan");
numbers.set(0, "zero");
numbers.set(-0, "minus zero");
numbers.set(1, "one");
console.log(numbers.size + " " + numbers.get(NaN) + " " + numbers.get(0) + " " + numbers.get(-0) + " " + numbers.has(Math.sqrt(-1)));
for (const k of numbers.keys()) console.log(k);
const minusFirst = new Set<number>([-0, 0]);
for (const k of minusFirst) console.log(k);
const words = new Map<string, number>();
const ab = "a" + "b";
words.set(ab, 1);
console.log(words.get("ab") + " " + words.has("a" + "b") + " " + words.has("ba"));
class Point { x: number; constructor(x: number) { this.x = x; } }
const p = new Point(1), q = new Point(1);
const points = new Set<Point>([p, q, p]);
console.log(points.size + " " + points.has(p) + " " + points.has(new Point(1)));
const mixed = new Map<number | string | boolean, string>();
mixed.set(1, "number").set("1", "string").set(true, "boolean").set(NaN, "nan").set(NaN, "nan again");
console.log(mixed.size + " " + mixed.get(1) + " " + mixed.get("1") + " " + mixed.get(true) + " " + mixed.get(false) + " " + mixed.get(NaN));
const flags = new Set<boolean>([true, false, true]);
console.log(flags.size);
const fns = new Map<() => number, string>();
const f = () => 1, g = () => 1;
fns.set(f, "f").set(g, "g");
console.log(fns.size + " " + fns.get(f) + " " + fns.get(g));
const arrays = new Set<number[]>();
const a = [1];
arrays.add(a).add([1]).add(a);
console.log(arrays.size + " " + arrays.has(a));
//= 3 also nan minus zero minus zero true
//= NaN
//= 0
//= 1
//= 0
//= 1 true false
//= 2 true false
//= 4 number string boolean undefined nan again
//= 2
//= 2 f g
//= 2 true

//# utc date, civil calendar round trips negative and extended years
function roundtrip(ms: number): void {
  const iso = new Date(ms).toISOString();
  console.log(iso, Date.parse(iso) === ms);
}
roundtrip(-8640000000000000);
roundtrip(-1);
roundtrip(8640000000000000);
console.log(new Date("0000-02-29").toISOString(), new Date("-000001-01-01").toISOString());
console.log(Date.parse("1970"), Date.parse("1970-01"), Date.parse("1969-12-31T24:00Z"));
console.log(new Date(Date.UTC(1999)).toISOString(), Date.parse("1970-01-01T05:30+05:30"));
//= -271821-04-20T00:00:00.000Z true
//= 1969-12-31T23:59:59.999Z true
//= +275760-09-13T00:00:00.000Z true
//= 0000-02-29T00:00:00.000Z -000001-01-01T00:00:00.000Z
//= 0 0 0
//= 1999-01-01T00:00:00.000Z 0

//# Fractional milliseconds are truncated.
try { function read(x: number) { return new Date(x); } console.log(read(0.5).getTime()); }
catch (e) {
    if (e instanceof RangeError) console.log(e.name, e.message);
}
//= 0

//# Date.UTC normalizes February 29 in a non-leap year.
try { function read(x: number) { return Date.UTC(x, 1, 29); } console.log(new Date(read(2021)).toISOString()); }
catch (e) {
    if (e instanceof RangeError) console.log(e.name, e.message);
}
//= 2021-03-01T00:00:00.000Z

//# Date.UTC returns the normalized instant.
function read(x: number) { return Date.UTC(x, 1, 29); } console.log(read(2021));
//= 1614556800000

//# An ISO date without a zone is a valid date.
function read(x: string) { return new Date(x); } console.log(read('2024-01-01T00:00').getFullYear());
//= 2024

//# alone A provision token is not a function parameter
interface Part { size: number; } function inspect(x?: Provision<Part>): void { console.log(1); }
//! provision-token-use

//# a provision token has no description to read
export interface Part { size(): number; }
export const Parts: Provision<Part> = Symbol("Parts");
export const text = Parts.description;
//! TS2339

//# a provision token in an inert file can be used across files and projects
import { Parts } from "TokenLibrary/tokens.ts";
import { count } from "TokenLibrary/reader.ts";
console.log(providers(Parts).count() === count());
//@ TokenLibrary/generator.ts
export interface Generator { build(): string; }
//@ TokenLibrary/tokens.ts
import type { Generator } from "./generator.ts";
export const Parts: Provision<Generator> = Symbol("parts");
//@ TokenLibrary/reader.ts
import { Parts } from "./tokens.ts";
export function count(): number { return providers(Parts).count(); }
//= true

//# A class that extends a class of the library other than an error class (class Names extends Map)
//@ ProvisionContract/contract.ts
export interface Generator { get(): number; }
export interface Other { get(): number; }
export class Foreign { constructor() {} }
export const Generators: Provision<Generator> = Symbol("generators");
export const Others: Provision<Other> = Symbol("others");
//@ Lib/api.ts
import { type Generator, type Other } from "ProvisionContract/contract.ts";
export const Parts: Provision<Generator> = Symbol("parts");
export class Plate { get(): number { return 7; } }
export abstract class Mine extends ProviderKey {}
//! TS2675

//# a constant that names `providers` is the same function
import { Parts, Tools } from "Contract/contract.ts";
import "Shop/shop.ts";
import { find as theirs } from "./find.ts";
const find = providers;
const again = find;
for (const tool of find(Tools)) console.log(tool.create().use());
function count(): number { const local = providers; return local(Parts).count(); }
console.log(count(), again(Parts).at(0).create().get(), theirs(Parts).count());
//@ find.ts
export const find = providers;
//@ Contract/contract.ts
export interface Part { get(): number; }
export interface Tool { use(): string; }
export const Parts: Provision<Part> = Symbol("parts");
export const Tools: Provision<Tool> = Symbol("tools");
//@ Shop/shop.ts
import { type Part, type Tool, Parts, Tools } from "Contract/contract.ts";
export class Saw implements Tool { use(): string { return "saw"; } }
export class Plate implements Part { get(): number { return 7; } }
provide(Tools, Saw);
provide(Parts, Plate);
//= saw
//= 1 7 1

//# another project exports a constant that names `providers`
import { find, Parts } from "Contract/contract.ts";
import "Shop/shop.ts";
console.log(find(Parts).count());
//@ Contract/contract.ts
export interface Part { get(): number; }
export const Parts: Provision<Part> = Symbol("parts");
export const find = providers;
//@ Shop/shop.ts
import { type Part, Parts } from "Contract/contract.ts";
export class Plate implements Part { get(): number { return 7; } }
provide(Parts, Plate);
//= 1

//# `providers` in a variable, an argument or a property is refused, for nothing could call it
interface Part { get(): number; }
const Parts: Provision<Part> = Symbol("parts");
const held = { find: providers };
//! providers-function-value
//! type-without-representation

//# alone The argument of an alias of providers must name the original token
interface Part { get(): number; }
const Parts: Provision<Part> = Symbol("parts");
const find = providers;
function list(p: Provision<Part>): number { return find(p).count(); }
//! provision-token-use
//! provision-token-use

//# An import none of whose names is used
// spec: CMP-TOKEN-002(1)
//@ Contract/contract.ts
export interface Part { get(value: string): number; readonly size: number; }
export interface Twin { get(value: string): number; readonly size: number; }
export interface Unlisted { get(): number; }
export const Parts: Provision<Part> = Symbol("parts");
//@ Lib/api.ts
import { Parts, type Part, type Twin, type Unlisted } from "Contract/contract.ts";
class Merged { get(): number { return 1; } } interface Merged { more(): void } const Bad: Provision<Merged> = Symbol('bad');
//! provision-token-interface
//! interface-class-merge

//# provide(Token, Class) follows CMP-TOKEN-004: a provision token, and an exported, concrete, non-generic class of this file constructible with no …
// spec: CMP-TOKEN-004(3)
//@ ProvisionContract/contract.ts
export interface Generator { get(): number; }
export interface Other { get(): number; }
export class Foreign { constructor() {} }
export const Generators: Provision<Generator> = Symbol("generators");
export const Others: Provision<Other> = Symbol("others");
//@ Lib/api.ts
import { type Generator, type Other } from "ProvisionContract/contract.ts";
export const Parts: Provision<Generator> = Symbol("parts");
export class Plate implements Generator { get(): number { return 7; } }
console.log('effect'); provide(Parts, Plate);
//! provide-declaration

//# provide(Token, Class) follows CMP-TOKEN-004: a provision token, and an exported, concrete, non-generic class of this file constructible with no …
// spec: CMP-TOKEN-004(2)
//@ Contract/contract.ts
export interface Part { get(value: string): number; readonly size: number; }
export interface Twin { get(value: string): number; readonly size: number; }
export interface Unlisted { get(): number; }
export const Parts: Provision<Part> = Symbol("parts");
//@ Lib/api.ts
import { Parts, type Part, type Twin, type Unlisted } from "Contract/contract.ts";
export class P implements Twin { get(value: string): number { return 1; } readonly size = 1; } provide(Parts, P);
//! provide-declaration

//# the profile's own assignability checks refuse some programs TypeScript accepts
//@ ProvisionContract/contract.ts
export interface Generator { get(): number; }
export interface Other { get(): number; }
export class Foreign { constructor() {} }
export const Generators: Provision<Generator> = Symbol("generators");
export const Others: Provision<Other> = Symbol("others");
//@ Lib/api.ts
import { type Generator, type Other } from "ProvisionContract/contract.ts";
export const Parts: Provision<Generator> = Symbol("parts");
export class Plate { get(): number { return 7; } }
export abstract class Mine implements Provider<Generator> {}
//! TS2420

//# type script provision, a library provides its own interfaces
// spec: CMP-TOKEN-002(1)
import { Names, Again, Counts } from "Parts/parts.ts";
for (const p of providers(Names)) console.log(p.create().name());
console.log(providers(Again).count(), providers(Counts).at(0).create().count);
//@ Parts/parts.ts
export interface Named { name(): string; }
export interface Counted { readonly count: number; }
export const Names: Provision<Named> = Symbol("names");
export const Again: Provision<Named> = Symbol("again");
export const Counts: Provision<Counted> = Symbol("counts");
export class Both implements Named, Counted { readonly count = 4; name(): string { return "both"; } }
provide(Names, Both);
provide(Again, Both);
provide(Counts, Both);
//= both
//= 1 4

//# the argument of providers(Token) must name the provision declaration
// spec: CMP-TOKEN-003(1)
//@ ProvisionContract/contract.ts
export interface Generator { get(): number; }
export interface Other { get(): number; }
export class Foreign { constructor() {} }
export const Generators: Provision<Generator> = Symbol("generators");
export const Others: Provision<Other> = Symbol("others");
//@ Lib/api.ts
import { type Generator, type Other } from "ProvisionContract/contract.ts";
export const Parts: Provision<Generator> = Symbol("parts");
export function count(): number { return providers(Parts as Provision<Generator>).count(); }
//! providers-argument

//# the argument of providers(Token) must name the provision declaration
// spec: CMP-TOKEN-003(1)
//@ ProvisionContract/contract.ts
export interface Generator { get(): number; }
export interface Other { get(): number; }
export class Foreign { constructor() {} }
export const Generators: Provision<Generator> = Symbol("generators");
export const Others: Provision<Other> = Symbol("others");
//@ Lib/api.ts
import { type Generator, type Other } from "ProvisionContract/contract.ts";
export const Parts: Provision<Generator> = Symbol("parts");
export function count(): number { return providers(42).count(); }
//! TS2345

//# alone type script provision, providers mix with other base classes
// spec: CMP-TOKEN-003(2)
import { Parts, type Part } from "Contract/contract.ts";
import { Boxed } from "First/first.ts";
import { Third } from "Second/second.ts";
const sizes: string[] = [];
for (const p of providers(Parts)) { const part = p.create(); sizes.push(`${part.size}:${part.get("abcd")}`); }
const boxed = new Boxed<number>();
console.log(sizes.sort().join(" "), boxed.size, new Third().size);
//@ Contract/contract.ts
export interface Part { get(value: string): number; readonly size: number; }
export interface Twin { get(value: string): number; readonly size: number; }
export interface Unlisted { get(): number; }
export const Parts: Provision<Part> = Symbol("parts");
//@ First/first.ts
import { Parts, type Part } from "Contract/contract.ts";
export class First implements Part { get(value: string): number { return value.length; } readonly size: number = 1; }
export class Boxed<T> extends First { item: T | null = null; }
provide(Parts, First);
//@ Second/second.ts
import { Parts, type Part } from "Contract/contract.ts";
import { First } from "First/first.ts";
export class Second extends First { override readonly size: number = 2; }
export class Listed<T> { items: T[] = []; get(value: T): number { this.items.push(value); return this.items.length; } }
export class Third extends Listed<string> implements Part { readonly size: number = 3; }
provide(Parts, Second);
provide(Parts, Third);
//= 1:4 2:4 3:1 1 3

//# The standard String declarations exclude runtime helper methods.
const s = "aé€😀z";
console.log(`${s.length} ${s.byte_length()} ${"".byte_length()}`);
console.log(`${s.byte_at(0)} ${s.byte_at(1)} ${s.byte_at(2)} ${s.byte_at(10)}`);
console.log(`${s.code_points(0, 11)} ${s.code_points(1, 10)} ${s.code_points(3, 3)}`);
console.log(`${s.advance(0, 2)} ${s.advance(3, 1)} ${s.advance(6, 100)} ${s.advance(11, 0)}`);
console.log(`${s.index_of("😀", 0)} ${s.index_of("z", 0)} ${s.index_of("é", 2)} ${s.index_of("", 6)}`);
console.log(`${s.starts_with_at("€😀", 3)} ${s.starts_with_at("€", 4)} ${s.starts_with_at("a", 12)}`);
console.log(`[${s.cut(1, 3)}] [${s.cut(3, 10)}] [${s.cut(6, 6)}] [${s.cut(0, 11)}]`);
console.log(s.concat("!").concat(""));
const at = s.index_of("€", 0);
console.log(s.cut(at, s.advance(at, 1)) + " " + s.code_points(0, at));
//! TS2339
//! TS2339
//! TS2339
//! TS2339
//! TS2339
//! TS2339
//! TS2551
//! TS2551
//! TS2551
//! TS2339
//! TS2339
//! TS2339
//! TS2339
//! TS2551
//! TS2551
//! TS2551
//! TS2551
//! TS2551
//! TS2551
//! TS2551
//! TS2339
//! TS2339
//! TS2339
//! TS2339
//! TS2551
//! TS2339
//! TS2339
//! TS2551

//# The standard String declarations exclude runtime helper methods.
// spec: INTRINSIC-STRING-016(2)
const s = "aé€😀z";
console.log("before");
console.log(s.advance(0, -1));
//! TS2339

//# The standard String declarations exclude runtime helper methods.
// spec: INTRINSIC-STRING-018(2)
const s = "aé€😀z";
console.log("before");
console.log(s.cut(0, 12));
//! TS2339

//# The standard String declarations exclude runtime helper methods.
// spec: INTRINSIC-STRING-019(2)
const texts = ["1.5", "-2.5e3", ".5", "5.", "-0", "9007199254740993", "5e-324", "inf", "-infinity", "nan",
    "", "+1", " 1", "1 ", "1x", "0x10", "Infinity", "1e309", "-1e309", "1e-400"];
for (const text of texts) {
    console.log(`[${text}] ${text.parse_f64_or_nan()} ${Number(text)} ${parseFloat(text)}`);
}
//! TS2339

//# alone isolate, an empty list of grants grants nothing
// spec: VM-CAP-003
function print(): string { console.log("from the child"); return "printed"; }
function outcome(run: () => string): string {
    try { return run(); } catch (error) { return error instanceof Error && error.message.includes("console") ? "GrantMissing" : "?"; }
}
const none = [1].length > 0;
console.log(runIsolated(() => "plain", { grants: [] }));
console.log([
    outcome(() => runIsolated(() => print(), { grants: [] })),
    outcome(() => runIsolated(() => print(), { grants: ([]) })),
    outcome(() => runIsolated(() => print(), { grants: [...[]], units: 1000000 })),
    outcome(() => runIsolated(() => print(), { grants: none ? [] : ["console"] })),
].join(" "));
//= plain
//= GrantMissing GrantMissing GrantMissing GrantMissing

//# alone isolate, the child holds exactly the grants listed
// spec: VM-CAP-003
function print(): string { console.log("from the child"); return "printed"; }
function outcome(run: () => string): string {
    try { return run(); } catch (error) { return error instanceof Error && error.message.includes("console") ? "GrantMissing" : "?"; }
}
console.log(outcome(() => runIsolated(() => print(), { grants: ["console"] })));
console.log(outcome(() => runIsolated(() => print())));
console.log(outcome(() => runIsolated(() => print(), { grants: ["spawn"] })));
//= from the child
//= printed
//= GrantMissing
//= GrantMissing

//# parameters and operators, unsigned shift lowers to wrapping conversion and logical shift
// spec: VM-CONF-006(4)
function shift(value: number, count: number): number { return value >>> count; }
console.log(shift(-1, 0));
//= 4294967295

//# register allocation, an untaken arm does not spend budget loading its parameter
// spec: VM-DIAG-014(3)
function pick(take: boolean, payload: number): number {
  if (take) return payload;
  return 0;
}
pick(false, 12);

//# register allocation, a caller keeps an operand across a call
// spec: VM-EXEC-004(3)
function right(n: number): number { return n + 1; }
function sum(n: number): number { return n * 10 + right(n); }
console.log(sum(3));
//= 34

//# register allocation, an unaddressed variable stays in its register across a call
// spec: VM-EXEC-004(3)
function twice(n: number): number { return n + n; }
function choose(n: number): number {
  let positive: boolean = n > 0;
  let result: number = twice(n);
  return positive ? result : n;
}
console.log(choose(3), choose(-4));
//= 6 -4

//# function identity, an imported function is the same value in every file
// spec: VM-EXEC-016(1)
import { handler, registered } from "./registry.ts";
import * as reg from "./registry.ts";
console.log(registered() === handler);
console.log(reg.handler === handler);
console.log(registered()(2));
//@ registry.ts
export function handler(x: number): number {
  return x * 10;
}
export function registered(): (x: number) => number {
  return handler;
}
//= true
//= true
//= 20

//# function identity, a declared handler is the same value at every mention
// spec: VM-EXEC-017(4)
type Handler = (topic: string) => void;
class Bus {
  private handlers: Handler[] = [];
  on(h: Handler): void {
    this.handlers.push(h);
  }
  off(h: Handler): boolean {
    const before = this.handlers.length;
    this.handlers = this.handlers.filter((x) => x !== h);
    return this.handlers.length !== before;
  }
  emit(topic: string): void {
    for (const h of this.handlers) h(topic);
  }
}
const log: string[] = [];
function handler(topic: string): void {
  log.push(`handled ${topic}`);
}
function other(): void {
  log.push("other");
}
const bus = new Bus();
bus.on(handler);
bus.on(other);
bus.emit("a");
console.log(handler === handler);
const asHandler: Handler = handler;
console.log(asHandler === handler);
console.log(bus.off(handler));
console.log(bus.off(handler));
bus.emit("b");
console.log(log.join(", "));
//= true
//= true
//= true
//= false
//= handled a, other, other

//# function variance, a callback of fewer parameters fills a nullable function field
// spec: VM-EXEC-017(4)
class Cache {
  onEvict: ((key: string, value: number) => void) | undefined;
  constructor(onEvict?: (key: string, value: number) => void) {
    this.onEvict = onEvict;
  }
  evict(key: string, value: number): void {
    if (this.onEvict !== undefined) this.onEvict(key, value);
  }
}
const evicted: string[] = [];
const cache = new Cache((key) => evicted.push(key));
cache.evict("a", 1);
cache.evict("b", 2);
const quiet = new Cache();
quiet.evict("c", 3);
console.log(evicted.join(" "));
//= a b

//# function variance, an event bus keeps listeners of fewer parameters as the same values
// spec: VM-EXEC-017(4)
type Listener = (topic: string, payload: number) => void;
class Bus {
  private listeners: Listener[] = [];
  on(listener: Listener): Listener {
    this.listeners.push(listener);
    return listener;
  }
  off(listener: Listener): boolean {
    const before = this.listeners.length;
    this.listeners = this.listeners.filter((l) => l !== listener);
    return this.listeners.length !== before;
  }
  has(listener: Listener): boolean {
    for (const l of this.listeners) {
      if (l === listener) return true;
    }
    return false;
  }
  emit(topic: string, payload: number): void {
    for (const l of this.listeners) l(topic, payload);
  }
  count(): number {
    return this.listeners.length;
  }
}
const log: string[] = [];
const bus = new Bus();
const all = (topic: string, payload: number) => {
  log.push(`all ${topic} ${payload}`);
};
const topicOnly = (topic: string) => {
  log.push(`topic ${topic}`);
};
const nothing = () => {
  log.push("ping");
};
bus.on(all);
const stored = bus.on(topicOnly);
bus.on(nothing);
bus.on((t) => log.push(`pushed ${t}`));
console.log(stored === topicOnly);
console.log(bus.has(topicOnly));
console.log(bus.has(nothing));
bus.emit("a", 1);
console.log(bus.off(topicOnly));
console.log(bus.off(topicOnly));
console.log(bus.has(topicOnly));
bus.emit("b", 2);
console.log(bus.count());
for (const line of log) console.log(line);
//= true
//= true
//= true
//= true
//= false
//= false
//= 3
//= all a 1
//= topic a
//= ping
//= pushed a
//= all b 2
//= ping
//= pushed b

//# function variance, callbacks whose results are ignored are stored and passed
// spec: VM-EXEC-017(4)
class Recorder {
  onValue: (x: number) => void = () => {};
  feed(xs: number[]): void {
    for (const x of xs) this.onValue(x);
  }
}
function each(xs: number[], visit: (x: number, index: number) => void): void {
  for (let i = 0; i < xs.length; i++) visit(xs[i], i);
}
const values: number[] = [];
const push = (x: number) => values.push(x * 10);
const recorder = new Recorder();
recorder.onValue = push;
recorder.feed([1, 2, 3]);
console.log(recorder.onValue === push);
each([4, 5], push);
each([6], (x, i) => values.push(x + i));
console.log(values.join(","));
//= true
//= 10,20,30,40,50,6

//# function variance, module state holds functions of fewer parameters
// spec: VM-EXEC-017(4)
const handler: (x: number, y: number) => void = (x) => {
  console.log(`x=${x}`);
};
const handlers: ((x: number, y: number) => void)[] = [handler, () => console.log("none"), (x, y) => console.log(`${x}+${y}`)];
function fire(): void {
  for (const h of handlers) h(1, 2);
  console.log(handlers[0] === handler);
}
fire();
//= x=1
//= none
//= 1+2
//= true

//# function variance, an async callback runs where a void one is expected
// spec: VM-EXEC-017(5)
let count = 0;
async function tick(): Promise<void> {
  count++;
}
async function other(): Promise<number> {
  return 1;
}
function each(f: (n: number) => void): void {
  f(1);
  f(2);
}
each(async (n) => {
  count += n;
});
const t: () => void = tick;
t();
const r = await other();
console.log(count + r);
//= 5

//# async lowering, an await of a finished task takes one turn
// spec: VM-FIBER-005(5)
async function ready(): Promise<number> { return 1; }
const done = ready();
await done;
async function worker(name: string, done: Promise<number>, rounds: number): Promise<void> {
  for (let i = 0; i < rounds; i++) {
    await done;
    console.log(name + " " + i);
  }
}
const a = worker("a", done, 3);
const b = worker("b", done, 3);
await a;
await b;
console.log("both done");
//= a 0
//= b 0
//= a 1
//= b 1
//= a 2
//= b 2
//= both done

//# level 3 alone async generator, pending yield serializes reentrant requests
// spec: VM-FIBER-006(4)
let release: (v: number) => void = v => {};
const gate = new Promise<number>(resolve => { release = v => resolve(v); });
const err = new Error("original");
async function* body(): AsyncGenerator<number, number, number> {
    try {
        void iterator.next(7);
        const sent = yield gate;
        console.log("sent", sent);
        yield 2;
    } catch (e) { console.log("caught", e === err); yield 3; }
    finally { console.log("cleanup"); }
    return 5;
}
const iterator = body();
const first = iterator.next(100);
async function finish(): Promise<void> {
    const third = iterator.throw(err);
    release(1);
    console.log((await first).value, (await third).value);
    console.log((await iterator.next()).value);
}
await finish();
//= sent 7
//= caught true
//= 1 3
//= cleanup
//= 5

//# generator, async generator queues requests in call order
// spec: VM-FIBER-006(4)
async function* g() { yield 1; yield 2; }
const it = g();
const a = it.next();
const b = it.next();
console.log((await b).value, (await a).value, (await it.next()).done);
//= 2 1 true

//# level 3 promise reaction, ignored reaction reports its own unobserved fault
// spec: VM-FIBER-011(1)
async function fail(): Promise<number> { throw new Error("lost"); }
void fail().then();
//^ trap Caldril.TypeScript.Runtime.Error: lost

//# register allocation, references in registers survive collections and swaps
// spec: VM-GC-004(3)
class Item { constructor(readonly value: number, readonly name: string) {} }
function make(value: number): Item { return new Item(value, `item ${value}`); }
function hold<T>(value: T): T {
  let kept: T = value;
  for (let i = 0; i < 3000; i++) make(i);
  return kept;
}
function churn(): string {
  let first: Item = make(1);
  let second: Item = make(2);
  for (let i = 0; i < 6001; i++) {
    const other: Item = make(i);
    const kept: Item = first;
    first = second;
    second = kept;
    if (other.name !== `item ${i}`) return "lost";
  }
  return first.name + ", " + second.name;
}
console.log(churn(), hold(12.5), hold(make(7)).name);
//= item 2, item 1 12.5 item 7

//# generic bases lowering, overrides in a chain of constructed bases are dispatched at the bases arguments
// spec: VM-GEN-010(1)
class Shape {
  kind: string;
  constructor(kind: string) { this.kind = kind; }
  area(): number { return 0; }
  name(): string { return "shape " + this.kind; }
}
class Box<T> {
  item: T;
  constructor(item: T) { this.item = item; }
}
class Holder<T> extends Shape {
  held: T;
  constructor(held: T) { super("holder"); this.held = held; }
  reader(): () => T { const h = this.held; return () => h; }
  boxed(): Box<T> { return new Box<T>(this.held); }
  override area(): number { return 1; }
}
class Pair<A, B> extends Holder<Box<A>> {
  second: B;
  constructor(first: A, second: B) { super(new Box<A>(first)); this.second = second; }
  override reader(): () => Box<A> { const s = this.held; return () => new Box<A>(s.item); }
  override area(): number { return 2; }
}
class Tagged<T> extends Holder<number> {
  tag: T;
  constructor(tag: T) { super(42); this.tag = tag; }
  override boxed(): Box<number> { return new Box<number>(this.held + 1); }
}
function readHeld(h: Holder<Box<string>>): string { return h.reader()().item; }
function areaOf(s: Shape): number { return s.area(); }
const p = new Pair<string, number>("first", 2);
console.log(readHeld(p));
console.log(p.second);
console.log(areaOf(p));
console.log(p.name());
console.log(p.boxed().item.item);
const t = new Tagged<boolean>(true);
const h: Holder<number> = t;
console.log(h.boxed().item);
console.log(h.reader()());
console.log(t.tag);
console.log(t instanceof Holder);
console.log(areaOf(t));
console.log(t.name());
const plain = new Holder<number>(7);
console.log(plain.boxed().item + plain.reader()());
//= first
//= 2
//= 2
//= shape holder
//= first
//= 43
//= 42
//= true
//= true
//= 1
//= shape holder
//= 14

//# generic bases lowering, a leaf over a node inherits its fields and dispatches through its slots
// spec: VM-GEN-010(2)
class Node<T> {
  value: T;
  count: number;
  constructor(value: T) { this.value = value; this.count = 0; }
  get(): T { this.count = this.count + 1; return this.value; }
  describe(): string { return "node"; }
  set(value: T): void { this.value = value; }
}
class Leaf<T> extends Node<T> {
  extra: number;
  constructor(value: T, extra: number) { super(value); this.extra = extra; }
  override describe(): string { return "leaf of " + super.describe(); }
  bump(): number { this.extra = this.extra + 1; return this.extra; }
}
function show(n: Node<number>): string { return n.describe() + " " + n.get(); }
const a = new Node<number>(1.5);
const b = new Leaf<number>(-0.25, 10);
console.log(show(a));
console.log(show(b));
b.set(1e21);
console.log(b.get());
console.log(b.count);
console.log(b.bump());
const s = new Leaf<string>("text", 3);
console.log(s.describe());
console.log(s.get() + "!");
console.log(b instanceof Node);
console.log(a instanceof Leaf);
const n: Node<number> = b;
console.log(n instanceof Leaf);
const m: Node<number> = a;
console.log(m instanceof Leaf);
//= node 1.5
//= leaf of node -0.25
//= 1e+21
//= 2
//= 11
//= leaf of node
//= text!
//= true
//= false
//= true
//= false

//# generic bases lowering, inherited type parameter fields survive collections and keep their bits
// spec: VM-GEN-010(3)
class Cell<T> {
  value: T;
  constructor(value: T) { this.value = value; }
  read(): T { return this.value; }
}
class Link<T> extends Cell<T> {
  label: string;
  constructor(value: T, label: string) { super(value); this.label = label; }
}
class Point { x: number; constructor(x: number) { this.x = x; } }
const a = new Link<Point>(new Point(1), "a");
const b = new Link<Cell<Point>>(new Cell<Point>(new Point(2)), "b");
let total = 0;
for (let i = 0; i < 3000; i++) {
  const garbage = new Link<Point>(new Point(i), "g");
  total = total + garbage.read().x;
}
console.log(a.read().x + b.read().read().x);
console.log(a.label + b.label);
console.log(total);
const z = new Link<number>(-0, "z");
console.log(1 / z.read());
const q = new Link<number>(0 / 0, "q");
console.log(q.read());
q.value = 2.5e-300;
console.log(q.read() * 1e300);
//= 3
//= ab
//= 4498500
//= -Infinity
//= NaN
//= 2.5

//# level 2 Refused for accessing an object through `any` or `unknown` — generics completeness, an instance is used at the arguments an annotation or a guard names
// spec: VM-GEN-010(4)
class Box<T> { item: T; constructor(item: T) { this.item = item; } }
class Node<T> { value: T; constructor(value: T) { this.value = value; } get(): T { return this.value; } }
class Leaf<T> extends Node<T> {
  extra: number;
  constructor(value: T, extra: number) { super(value); this.extra = extra; }
  pair(): Box<T> { return new Box<T>(this.value); }
}
class Deep<T> extends Leaf<T> { depth: number; constructor(value: T) { super(value, 7); this.depth = 3; } }
class Pair<A> extends Node<Box<A>> { tag: string; constructor(a: A) { super(new Box<A>(a)); this.tag = "pair"; } }
function isLeaf<T>(n: Node<T>): n is Leaf<T> { return n instanceof Leaf; }
function probe(n: Node<number>): string {
  if (n instanceof Deep) { const deep: Deep<number> = n; return "deep " + (deep.depth + deep.extra + deep.value); }
  if (isLeaf(n)) { return "leaf " + (n.extra + n.value) + " " + n.pair().item; }
  return "node " + n.get();
}
function boxed(n: Node<Box<string>>): string {
  if (n instanceof Pair) { const pair: Pair<string> = n; return pair.tag + " " + pair.value.item; }
  return "plain " + n.get().item;
}
console.log(probe(new Node<number>(1)));
console.log(probe(new Leaf<number>(2, 10)));
console.log(probe(new Deep<number>(-0.5)));
console.log(boxed(new Pair<string>("x")));
console.log(boxed(new Node<Box<string>>(new Box<string>("y"))));
class Holder { node: Node<number>; constructor(node: Node<number>) { this.node = node; } }
const h = new Holder(new Leaf<number>(4, 1));
if (h.node instanceof Leaf) { const leaf: Leaf<number> = h.node; console.log(leaf.extra); }
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. The source type is 'Deep<any>' and the destination is 'Deep<number>' at 'pair().item'. Check the fields and construct a typed object.
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. The source type is 'Pair<any>' and the destination is 'Pair<string>' at 'value.item'. Check the fields and construct a typed object.
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. The source type is 'Leaf<any>' and the destination is 'Leaf<number>' at 'pair().item'. Check the fields and construct a typed object.

//# generic bases lowering, a class over another instantiation repeats its bases interface
// spec: VM-GEN-010(7)
class B<T> { constructor(readonly s: T) {} m(x: T): T { return x; } }
class G extends B<number> {}
class H<U> extends B<U[]> {}
class I extends H<number> {}
class K extends B<string> { override m(x: string): string { return this.s + x; } }
interface V { m(x: string): string }
const vs: V[] = [new B<string>("q"), new K("k")];
console.log(vs[0].m("a"), vs[1].m("a"), new G(1).m(2), new H<string>(["h"]).m([]).length, new I([1]).m([2, 3]).length);
//= a ka 2 0 2

//# level 2 Refused for exposing a class accessor as a data property — generic bases lowering, an importers class repeats the interface of a librarys generic base
// spec: VM-GEN-010(7)
import { B, show } from "Views/lib.ts";
class G extends B<number> {}
class K extends B<string> {
  override m(x: string): string { return "K" + x; }
  override name(): string { return "K"; }
  override get n(): string { return "!"; }
}
class J extends K {}
class H<U> extends B<U> { override m(x: U): U { return this.s; } }
console.log(show(new B<string>("b")), show(new K("k")), show(new J("j")), show(new H<string>("h")), new G(1).m(2));
//@ Views/lib.ts
export class B<T> {
  constructor(readonly s: T) {}
  m(x: T): T { return x; }
  name(): string { return "B"; }
  get n(): T { return this.s; }
}
interface V { m(x: string): string; name(): string; readonly n: string }
export function show(b: B<string>): string { const vs: V[] = [b]; return vs[0].m("z") + vs[0].name() + vs[0].n; }
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'B<string>' and the destination is 'V' at 'n'. Declare the accessor in the exposed type.

//# internal error regression, a generic class inherits a generic method for an interface
// spec: VM-GEN-010(7)
interface I { m<T>(x: T): T; n(): number; readonly p: number }
class A implements I { p: number = 4; m<T>(x: T): T { return x; } n(): number { return 1; } }
class B<K> extends A { k: K | undefined; constructor() { super(); this.p = 7; } override n(): number { return 2; } }
class C<Q> extends B<Q> {} class D extends C<string> {} const i: I = new D(); console.log(i.m(1), i.n(), i.p);
//= 1 2 7

//# internal error regression, a generic class inherits a generic method for an interface
// spec: VM-GEN-010(7)
interface I { m<T>(x: T): T; n(): number; readonly p: number }
class A implements I { p: number = 4; m<T>(x: T): T { return x; } n(): number { return 1; } }
class B<K> extends A { k: K | undefined; constructor() { super(); this.p = 7; } override n(): number { return 2; } }
const a: A = new B<number>(); const i: I = a; console.log(i.m(1), i.n(), i.p);
//= 1 2 7

//# class sweep, a closed class inherits a generic slot through a closed base
// spec: VM-GEN-010(9)
class Root { kind(): string { return "root"; } }
class A<T> extends Root { m(v: T): T { return v; } }
class B extends A<string> { }
class C extends B { }
class D extends C { override m(v?: string): string { return v ?? "none"; } }
class E extends D { }
function use(x: C): string { return String(x.m("1")); }
const b: B = new B();
const c = new C();
const results = [b instanceof C ? "wrong" : use(c), use(new C()), use(new E())];
console.log(results.join(" "));
//= 1 1 1

//# class sweep, a closed class inherits a generic slot through a closed base
// spec: VM-GEN-010(9)
class Root { kind(): string { return "root"; } }
class A<T> extends Root { get g(): number { return 1; } set g(v: number) { console.log("set A", v); } }
class B extends A<string> { }
class C extends B { }
class D extends C { override get g(): number { return 2; } override set g(v: number) { console.log("set D", v); } }
class E extends D { }
function use(x: C): string { return String(x.g += 1); }
const b: B = new B();
const c = new C();
const results = [b instanceof C ? "wrong" : use(c), use(new C()), use(new E())];
console.log(results.join(" "));
//= set A 2
//= set A 2
//= set D 3
//= 2 2 3

//# generics completeness, a closed class over an instantiation inherits its layout and slots
// spec: VM-GEN-010(9)
class Shape { kind(): string { return "shape"; } }
class Box<T> extends Shape {
  item: T;
  count: number;
  constructor(item: T) { super(); this.item = item; this.count = 0; }
  get(): T { this.count = this.count + 1; return this.item; }
  set(item: T): void { this.item = item; }
  describe(): string { return "box"; }
  override kind(): string { return "box-kind"; }
}
class Numbers extends Box<number> {
  scale: number;
  constructor(item: number, scale: number) { super(item); this.scale = scale; }
  override describe(): string { return "numbers x" + this.scale + " of " + super.describe(); }
  scaled(): number { return this.item * this.scale; }
}
class Big extends Numbers {
  constructor() { super(1e21, 2); }
  override get(): number { return super.get() + 1; }
}
class Words extends Box<string> {
  constructor(word: string) { super(word); }
  shout(): string { return this.item + "!"; }
}
function read(b: Box<number>): string { return b.describe() + " " + b.get(); }
function kinds(s: Shape): string { return s.kind(); }
const n = new Numbers(-0.5, 4);
console.log(read(n));
console.log(n.scaled());
n.set(2.5);
console.log(n.get() + n.count);
console.log(n instanceof Box);
const big = new Big();
console.log(read(big));
console.log(big.count);
console.log(kinds(big));
const w = new Words("hey");
console.log(w.shout() + w.get());
const b: Box<number> = big;
console.log(b instanceof Numbers);
if (b instanceof Numbers) { console.log(b.scale); }
const plain = new Box<number>(7);
console.log(read(plain));
console.log(plain instanceof Numbers);
let total = 0;
for (let i = 0; i < 3000; i++) { const t = new Numbers(i, 1); total = total + t.get(); }
console.log(total);
//= numbers x4 of box -0.5
//= -2
//= 4.5
//= true
//= numbers x2 of box 1e+21
//= 1
//= box-kind
//= hey!hey
//= true
//= 2
//= box 7
//= false
//= 4498500

//# generics completeness, a method with type parameters of its own is overridden and called virtually
// spec: VM-GEN-011(1)
class Box<T> { item: T; constructor(item: T) { this.item = item; } }
class Shape {
  tag: string;
  constructor(tag: string) { this.tag = tag; }
  wrap<U>(value: U): Box<U> { return new Box<U>(value); }
  pick<U>(a: U, b: U): U { return a; }
}
class Circle extends Shape {
  constructor() { super("circle"); }
  override pick<U>(a: U, b: U): U { return b; }
}
class Ring extends Circle {
  constructor() { super(); this.tag = "ring"; }
  override wrap<U>(value: U): Box<U> { const inner = super.wrap<U>(value); return new Box<U>(inner.item); }
  override pick<U>(a: U, b: U): U { return super.pick<U>(b, a); }
}
function choose<U>(s: Shape, a: U, b: U): U { return s.pick<U>(a, b); }
const shapes: Shape[] = [new Shape("plain"), new Circle(), new Ring()];
for (const s of shapes) {
  console.log(s.tag + " " + s.pick<number>(1, 2) + " " + s.pick<string>("a", "b") + " " + choose<boolean>(s, true, false) + " " + s.wrap<number>(7).item);
}
const c: Circle = new Ring();
console.log(c.pick<string>("x", "y"));
class Node<T> {
  value: T;
  constructor(value: T) { this.value = value; }
  map<U>(f: (t: T) => U): U { return f(this.value); }
}
class Leaf<T> extends Node<T> {
  constructor(value: T) { super(value); }
  override map<U>(f: (t: T) => U): U { console.log("leaf map"); return f(this.value); }
}
class Numbers extends Node<number> {
  constructor(n: number) { super(n); }
  override map<U>(f: (t: number) => U): U { return f(this.value * 10); }
}
function describe(n: Node<number>): string { return n.map<string>((v: number): string => "v=" + v); }
console.log(describe(new Node<number>(1)));
console.log(describe(new Leaf<number>(2)));
console.log(describe(new Numbers(3)));
const ls: Node<string> = new Leaf<string>("abc");
console.log(ls.map<number>((v: string): number => v.length));
//= plain 1 a true 7
//= circle 2 b false 7
//= ring 1 a true 7
//= x
//= v=1
//= leaf map
//= v=2
//= v=30
//= leaf map
//= 3

//# generics completeness, instanceof a generic class tests any instantiation
// spec: VM-LAYOUT-008(4)
class Shape { name(): string { return "shape"; } }
class Box<T> extends Shape { item: T; constructor(item: T) { super(); this.item = item; } }
class Pair<A, B> extends Shape { a: A; b: B; constructor(a: A, b: B) { super(); this.a = a; this.b = b; } }
class Node<T> { value: T; constructor(value: T) { this.value = value; } }
class Wrap<T> extends Node<number> { tag: T; constructor(tag: T) { super(1); this.tag = tag; } }
class Labelled<T> extends Box<T> { label: string; constructor(item: T) { super(item); this.label = "l"; } }
class Circle extends Shape {}
function kinds(s: Shape): string {
  return (s instanceof Box ? "box" : "not-box") + "/" + (s instanceof Labelled ? "labelled" : "plain");
}
function anything(x: Shape): boolean { return x instanceof Pair; }
function wraps(n: Node<number>): boolean { return n instanceof Wrap; }
function generic<T>(x: T): boolean { return x instanceof Box; }
console.log(kinds(new Box<number>(1)));
console.log(kinds(new Box<string>("s")));
console.log(kinds(new Labelled<boolean>(true)));
console.log(kinds(new Circle()));
console.log(anything(new Pair<number, string>(1, "x")));
console.log(anything(new Box<number>(2)));
console.log(anything(new Circle()));
console.log(wraps(new Wrap<string>("t")));
console.log(wraps(new Node<number>(2)));
console.log(generic<Shape>(new Box<Box<number>>(new Box<number>(1))));
console.log(generic<number>(4));
console.log(generic<Circle>(new Circle()));
//= box/plain
//= box/plain
//= box/labelled
//= not-box/plain
//= true
//= false
//= false
//= true
//= false
//= true
//= false
//= false

//# function variance, a union narrows to a function type a closure is callable through
// spec: VM-LAYOUT-010(5)
function run(a: string | ((n: number) => void)): void {
  if (typeof a === "function") a(5);
  else console.log(a);
}
run("text");
run(() => console.log("zero"));
run((n) => console.log(n));
//= text
//= zero
//= 5

//# A class or interface whose '@intrinsic role(Name)' tag names no role TypeScript can declare, or whose shape is not the role's
// spec: VM-LOAD-009(6)
//@ Lib/views.ts
/** @intrinsic role(Uint8Array) */
export class Wrong { length = 0; }
//! declared-intrinsic-role

//# A class or interface whose '@intrinsic role(Name)' tag names no role TypeScript can declare, or whose shape is not the role's
// spec: VM-LOAD-009(6)
//@ Lib/views.ts
/** @intrinsic role(Capability) */
export interface Wrong<T> { a: T; }
//! declared-intrinsic-role

//# A class or interface whose '@intrinsic role(Name)' tag names no role TypeScript can declare, or whose shape is not the role's
// spec: VM-LOAD-009(6)
//@ Lib/two.ts
/** @intrinsic role(Capability) */
export interface One<T> {}
/** @intrinsic role(Capability) */
export interface Other<T> {}
//! declared-intrinsic-role

//# A class or interface whose '@intrinsic role(Name)' tag names no role TypeScript can declare, or whose shape is not the role's
// spec: VM-LOAD-009(6)
//@ Lib/hidden.ts
/** @intrinsic role(Uint8Array) */
class Page {}
export const page = 1;
//! declared-intrinsic-role

//# two effectful files neither of which imports the other, directly or not
// spec: VM-LOAD-012
import { value as j } from "./j.ts";
import { value as k } from "./k.ts";
console.log(j, k);
//@ j.ts
import { degToRad } from "Maths/maths.ts";
export const value = degToRad(3);
//@ k.ts
import { degToRad } from "Maths/maths.ts";
export const value = degToRad(3);
//@ Maths/maths.ts
const HALF_TURN = 180;
export function degToRad(degrees: number): number { console.log(degrees); return degrees * Math.PI / HALF_TURN; }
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

//# inert library call, a library that loses the fact is caught when the program is rebuilt
// spec: VM-LOAD-012
import { value as j } from "./j.ts";
import { value as k } from "./k.ts";
console.log(j, k);
//@ j.ts
import { degToRad } from "Maths/maths.ts";
export const value = degToRad(3);
//@ k.ts
import { degToRad } from "Maths/maths.ts";
export const value = degToRad(3);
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
//= 0.05235987755982988 0.05235987755982988

//# weak collections, weak collections use identity and distinguish presence from absent values
// spec: VM-LOAD-016(4)
interface View { n: number }
class Key { n = 1; }
const first = new Key();
const view: View = first;
const other = new Key();
const map = new WeakMap<View, number | undefined>([[first, 3], [first, 4], [other, undefined]]);
console.log(map.get(view), map.has(other), map.get(other), map.has({ n: 1 }));
console.log(map.set(view, 5) === map, map.get(first));
function fail(_key: View): number { throw new Error("computed on a hit"); }
console.log(map.getOrInsertComputed(other, fail), map.getOrInsert(other, 8));
console.log(map.delete(view), map.delete(first), map.get(first));
console.log(map.getOrInsertComputed(first, key => key.n + 6));

const key = [42];
const set = new WeakSet<number[]>([key]);
console.log(set.add(key) === set, set.has(key), set.has([42]), set.delete(key), set.has(key));
const f = () => 1;
const g = () => 1;
const functions = new WeakSet<() => number>([f]);
console.log(functions.has(f), functions.has(g));
type Identity = <T>(value: T) => T;
function same<T>(value: T): T { return value; }
const alias: Identity = same;
const generic = new WeakSet<Identity>([same]);
console.log(generic.has(alias));
const identity = new WeakSet<object>();
const strong = new Map<string, string>();
const nested = new Set<string>();
const shape = { x: 1 };
identity.add(strong).add(nested).add(shape).add(identity);
console.log(identity.has(strong), identity.has(nested), identity.has(shape), identity.has(identity));
const pairs: ReadonlyArray<readonly [Key, number]> = [[first, 20], [other, 21]];
const source = new Map<Key, number>(pairs);
console.log(new WeakMap(source).get(other));
//= 4 true undefined false
//= true 5
//= undefined undefined
//= true false undefined
//= 7
//= true true false true false
//= true false
//= true
//= true true true true
//= 21

//# alone weak collections, a table returned from a task keeps its entries
class Key { n = 1; }
class Cache {
    key = new Key();
    table = new WeakMap<Key, number>();
}
async function make(): Promise<Cache> {
    const cache = new Cache();
    cache.table.set(cache.key, 12);
    return cache;
}
async function populate(table: WeakMap<Key, Key>): Promise<Key> {
    const key = new Key();
    table.set(key, new Key());
    return key;
}
async function main(): Promise<void> {
    const cache = await make();
    console.log(cache.table.get(cache.key));
    const table = new WeakMap<Key, Key>();
    const key = await populate(table);
    console.log(table.get(key)?.n);
}
await main();
//= 12
//= 1

//# level 3 map and set, identity keys survive a task and large tables rebuild
const big = new Map<number, number>();
for (let i = 0; i < 3000; i++) big.set(i * 37 % 3001, i);
let found = 0;
for (let i = 0; i < 3001; i++) if (big.has(i)) found++;
for (let i = 0; i < 3000; i += 3) big.delete(i * 37 % 3001);
let sum = 0;
for (const [, v] of big) sum += v;
const order: number[] = [...big.keys()].slice(0, 5);
console.log(found + " " + big.size + " " + sum + " " + order.join(","));
class Key { name: string; constructor(name: string) { this.name = name; } }
async function build(keys: Key[]): Promise<Map<Key, number>> {
  const m = new Map<Key, number>();
  for (let i = 0; i < keys.length; i++) m.set(keys[i], i);
  m.set(new Key("made in the task"), 99);
  return m;
}
async function run(): Promise<void> {
  const keys = [new Key("a"), new Key("b"), new Key("c")];
  const m = await build(keys);
  let total = 0;
  for (const k of keys) total += m.get(k)!;
  console.log(total + " " + m.size);
  for (const [k, v] of m) if (v === 99) console.log(k.name + " " + m.has(k));
}
await run();
//= 3000 2000 3000000 37,74,148,185,259
//= 3 4
//= made in the task true

//# level 3 shared binding regression, a callee's write into a caller's binding keeps the value's identity
// spec: CMP-SHARE-007(2)
class Box { value: number = 0; }
async function child(a: (b: Box) => void, c: (b: Box) => void, s: (t: string) => void): Promise<number> {
    const box = new Box();
    a(box); c(box);
    s(`built ${box.value}`);
    box.value = 7;
    return 0;
}
async function run(): Promise<string> {
    let left: Box | null = null;
    let right: Box | null = null;
    let text = "";
    await child(b => { left = b; }, b => { right = b; }, t => { text = t; });
    left!.value += 1;
    return `${left === right} ${right!.value} ${text}`;
}
console.log(await run());
//= true 8 built 0

//# level 3 shared binding regression, a callee appends to a caller's array
// spec: CMP-SHARE-007(1)
class Box { value: number = 0; }
async function child(add: (b: Box) => void): Promise<number> {
    const b = new Box();
    add(b);
    b.value = 9;
    return 0;
}
async function run(): Promise<string> {
    const list: Box[] = [];
    await child(b => { list.push(b); });
    return `${list.length} ${list[0].value}`;
}
console.log(await run());
//= 1 9

//# alone shared binding regression, a task result is the object the task returned
class Box { value: number = 0; }
async function same(b: Box): Promise<Box> { return b; }
async function run(): Promise<string> {
    const x = new Box();
    const y = await same(x);
    y.value = 3;
    return `${x === y} ${x.value}`;
}
console.log(await run());
//= true 3

//# level 3 shared binding regression, a binding outlives the task that declared it
// spec: CMP-SHARE-007(3)
class Reader { call: () => number; constructor(call: () => number) { this.call = call; } }
async function tick(): Promise<number> { return 1; }
async function makeCounter(): Promise<Reader> {
    let n = 0;
    return new Reader(() => { n = n + 1; return n; });
}
async function publisher(publish: (f: Reader) => void): Promise<number> {
    let n = 10;
    publish(new Reader(() => { n += 1; return n; }));
    return 0;
}
async function work(add: (n: number) => void): Promise<number> { await tick(); add(5); return 0; }
async function start(): Promise<Reader> {
    let total = 1;
    const t = work(n => { total += n; });
    return new Reader(() => total);
}
async function run(): Promise<string> {
    const c = await makeCounter();
    const a = c.call();
    const b = c.call();
    let bumper: Reader | null = null;
    await publisher(f => { bumper = f; });
    const d = bumper!.call();
    const e = bumper!.call();
    const r = await start();
    await tick(); await tick(); await tick(); await tick();
    return `${a} ${b} ${d} ${e} ${r.call()}`;
}
console.log(await run());
//= 1 2 11 12 6

//# async scaling, 70000 tasks started in batches
async function square(i: number): Promise<number> { return i * i % 7; }
let total = 0;
for (let batch = 0; batch < 70; batch++) {
  const tasks: Promise<number>[] = [];
  for (let i = 0; i < 1000; i++) { tasks.push(square(batch * 1000 + i)); }
  for (const t of tasks) { total += await t; }
}
console.log(total);
//= 140000

//# async scaling, 100000 awaits one after another
async function id(i: number): Promise<number> { return i; }
let total = 0;
for (let i = 0; i < 100000; i++) { total += await id(i); }
console.log(total);
//= 4999950000

//# alone async scaling, results kept from finished tasks stay intact
// spec: VM-RELOC-001(1)
class Box { n: number; constructor(n: number) { this.n = n; } }
async function make(n: number): Promise<Box> { return new Box(n); }
const kept: Box[] = [];
let total = 0;
for (let i = 0; i < 70000; i++) {
  const b = await make(i);
  if (i % 10000 === 0) { kept.push(b); }
  total += b.n % 3;
}
for (const b of kept) { console.log("box " + b.n); }
console.log(total);
//= box 0
//= box 10000
//= box 20000
//= box 30000
//= box 40000
//= box 50000
//= box 60000
//= 69999

//# level 3 thrown object, a catch still never catches a trap
// spec: VM-TRAP-002(3)
class Signal {}
const xs: number[] = [1];
try {
  if (xs.length > 5) throw new Signal();
  console.log(xs[3]);
} catch (e) {
  console.log("caught");
}
//^ trap InvalidArray: main.ts:5:15: InRange

//# error object, a caught error is the thrown object
// spec: VM-TRAP-007(2)
class Boom extends Error {}
function inner(thrown: Boom): void {
  try { throw thrown; } finally { console.log("cleanup"); }
}
function middle(thrown: Boom): void {
  try { inner(thrown); } catch (e) { console.log("middle saw " + (e === thrown)); throw e; }
}
const thrown = new Boom("deep");
try {
  middle(thrown);
} catch (e) {
  console.log("outer " + (e === thrown) + " " + (e instanceof Boom));
  if (e instanceof Boom) console.log(e.message + " " + e.name);
}
//= cleanup
//= middle saw true
//= outer true true
//= deep Error

//# alone Delegation preserves the caught value through a rethrow
// spec: VM-TRAP-008
function* g() { try { yield 1; } catch (e) { yield* [2]; throw (e); } }
const it = g(), error = new Error("x");
console.log((it.next()).value, (it.throw(error)).value);
try { it.next(); } catch (e) { console.log(e === error); }
//= 1 2
//= true

//# alone Async delegation preserves the caught value through a rethrow
// spec: VM-TRAP-008
async function* g() { try { yield 1; } catch (e) { yield* [2]; throw e; } }
const it = g(), error = new Error("x");
console.log((await it.next()).value, (await it.throw(error)).value);
try { await it.next(); } catch (e) { console.log(e === error); }
//= 1 2
//= true

//# alone A generator can yield while unwinding a throw
// spec: VM-TRAP-008
function* g() { try { yield 1; } finally { yield 2; } }
const it = g(), error = new Error("x");
console.log((it.next()).value, (it.throw(error)).value);
try { it.next(); } catch (e) { console.log(e === error); }
//= 1 2
//= true

//# alone An async generator can yield while unwinding a throw
// spec: VM-TRAP-008
async function* g() { try { yield 1; } finally { yield 2; } }
const it = g(), error = new Error("x");
console.log((await it.next()).value, (await it.throw(error)).value);
try { await it.next(); } catch (e) { console.log(e === error); }
//= 1 2
//= true

//# generator, injected throw enters the catch at the suspension point
// spec: VM-TRAP-008
function* values(original: Error): Generator<number, number, number> {
    try { yield 1; }
    catch (e) {
        if (e !== original) throw e;
        yield 2;
        if (e === original) return 3;
    } finally { console.log("closed"); }
    return 4;
}
const e = new Error("original");
const it = values(e);
console.log(it.next().value);
console.log(it.throw(e).value);
console.log(it.next().value);
try { it.throw(e); } catch (again) { console.log(e === again); }
//= 1
//= 2
//= closed
//= 3
//= true

//# generator, keeps rethrow and fresh throw distinct
// spec: VM-TRAP-008
function* g(flag: boolean, err: Error): Generator<number, number, unknown> {
    try { throw err; }
    catch (e) {
        if (flag) { yield 1; return 3; }
        throw e;
    }
}
function* h(err: Error) {
    try { throw new Error("first"); }
    catch (e) { yield 2; e = err; throw e; }
}
const err = new Error("second");
const i = g(true, err);
console.log(i.next().value, i.next().value);
try { g(false, err).next(); } catch (e) { console.log(e === err); }
const j = h(err);
console.log(j.next().value);
try { j.next(); } catch (e) { console.log(e === err); }
//= 1 3
//= true
//= 2
//= true

//# using, generators dispose on return and injected throw
// spec: VM-TRAP-008
class Resource {
    constructor(public name: string) {}
    [Symbol.dispose](): void { console.log("dispose", this.name); }
}
function* g() {
    using x = new Resource("generator");
    yield 1;
    yield 2;
}
const a = g();
console.log(a.next().value);
a.return(undefined);
const b = g();
console.log(b.next().value);
const error = new Error("injected");
try { b.throw(error); } catch (e) { console.log(e === error); }
//= 1
//= dispose generator
//= 1
//= dispose generator
//= true

//# alone using, rejected cleanup suppresses the pending fault
// spec: VM-TRAP-008
const body = new Error("body"), cleanup = new Error("cleanup");
async function reject(): Promise<void> { throw cleanup; }
class Bad { async [Symbol.asyncDispose](): Promise<void> { await reject(); } }
async function run(): Promise<void> { await using x = new Bad(); throw body; }
try { await run(); } catch (e) {
    if (e instanceof SuppressedError) console.log(e.error === cleanup, e.suppressed === body);
}
//= true true

//# alone using, unhandled result reports its raise site
// spec: VM-TRAP-008
function fail(): void { throw new Error('cleanup'); }
class Bad { [Symbol.dispose](): void { fail();} }
function work(): void {
    using x = new Bad();
    throw new Error('body');
}
work();
//^ trap Caldril.TypeScript.Runtime.Error: An error was suppressed during disposal.

//# alone using, unhandled result reports its raise site
// spec: VM-TRAP-008
function fail(): void { throw new Error('cleanup'); }
class Bad { [Symbol.dispose](): void { fail();} }
function work(): void {
    using x = new Bad();
}
work();
//^ trap Caldril.TypeScript.Runtime.Error: cleanup

//# alone error object, an uncaught error reports the runtime library code
// spec: VM-TRAP-008(5)
class ParseError extends Error {}
console.log("start");
throw new ParseError("no input");
//^ trap Caldril.TypeScript.Runtime.Error: no input

//# alone thrown object, an uncaught object reports its class
// spec: VM-TRAP-008(5)
class Halt {
  constructor(readonly at: number) {}
}
try {
  throw new Halt(4);
} finally {
  console.log("cleanup");
}
//^ trap Caldril.TypeScript.Runtime.Error: Uncaught exception

//# error object, an error subclass with a field is caught as itself
// spec: VM-TRAP-012(3)
class ParseError extends Error {
  line: number;
  constructor(message: string, line: number) {
    super(message);
    this.name = "ParseError";
    this.line = line;
  }
}
function parse(text: string): number {
  if (text === "") throw new ParseError("empty input", 3);
  return text.length;
}
try {
  console.log(parse("abc"));
  parse("");
} catch (e) {
  if (e instanceof ParseError) console.log(e.name + " " + e.message + " " + e.line);
  console.log(e instanceof Error, e instanceof RangeError);
}
//= 3
//= ParseError empty input 3
//= true false

//# thrown object, a signal object is thrown caught and narrowed
// spec: VM-TRAP-012(3)
class ReturnSignal {
  constructor(readonly value: number) {}
}
class Failure extends Error {}
function body(n: number): void {
  if (n < 0) throw new Failure(`negative ${n}`);
  throw new ReturnSignal(n * 2);
}
let depth = 0;
function call(n: number): number {
  depth++;
  try {
    body(n);
  } catch (signal) {
    if (signal instanceof ReturnSignal) {
      return signal.value;
    }
    throw signal;
  } finally {
    depth--;
  }
  return 0;
}
console.log(call(21));
try {
  call(-1);
} catch (e) {
  console.log(e instanceof Failure ? `failed: ${e.message}` : "other");
}
console.log(depth);
//= 42
//= failed: negative -1
//= 0

//# level 3 error object, the librarys failures are range errors and type errors
// spec: VM-TRAP-015(1)
const a = [1, 2];
try {
  a.length = -1;
} catch (e) {
  if (e instanceof RangeError) console.log(e.name + " " + e.message);
}
try {
  const b: number[] = [];
  console.log(b.reduce((x, y) => x + y));
} catch (e) {
  if (e instanceof TypeError) console.log(e.name + ": " + e.message);
  console.log(e instanceof RangeError);
}
//= RangeError Invalid array length
//= TypeError: Reduce of empty array with no initial value
//= false

//# register allocation, conditional arms write the same result register
// spec: VM-VAL-002
function pick(n: number): number { return n > 0 ? n + 1 : -n; }
console.log(pick(2), pick(-7));
//= 3 7

//# function variance, a generic class calls callbacks of fewer parameters
// spec: VM-VER-017(3)
class Pair<T> {
  first: T;
  second: T;
  constructor(first: T, second: T) {
    this.first = first;
    this.second = second;
  }
  each(visit: (item: T, index: number) => void): void {
    visit(this.first, 0);
    visit(this.second, 1);
  }
}
const words = new Pair<string>("x", "y");
words.each((item) => console.log(item));
let ticks = 0;
words.each(() => {
  ticks++;
});
words.each((item, i) => console.log(`${i}:${item}`));
console.log(ticks);
const numbers = new Pair<number>(1.5, 2.5);
let total = 0;
numbers.each((n) => {
  total += n;
});
console.log(total);
//= x
//= y
//= 0:x
//= 1:y
//= 2
//= 4

//# function variance, a generic function calls callbacks of fewer parameters
// spec: VM-VER-017(3)
function twice<T>(x: T, visit: (x: T, index: number) => void): void {
  visit(x, 0);
  visit(x, 1);
}
const seen: string[] = [];
twice("a", (x) => seen.push(x));
twice(5, () => seen.push("n"));
twice(true, (b, i) => seen.push(`${b}${i}`));
console.log(seen.join(","));
//= a,a,n,n,true0,true1

//# function variance, class parameters and results relate without conversion
// spec: VM-VER-017(3)
class Animal {
  name: string;
  constructor(name: string) {
    this.name = name;
  }
}
class Dog extends Animal {
  bark(): string {
    return `${this.name} barks`;
  }
}
const describe = (a: Animal) => `animal ${a.name}`;
const forDogs: (d: Dog) => string = describe;
console.log(forDogs(new Dog("rex")));
console.log(forDogs === describe);
const makeDog = () => new Dog("fido");
const makeAnimal: () => Animal = makeDog;
console.log(makeAnimal().name);
const maybe: ((d: Dog) => string) | null = describe;
if (maybe !== null) console.log(maybe(new Dog("ace")));
//= animal rex
//= true
//= fido
//= animal ace

//# function variance, identical object types in function types are one type
// spec: VM-VER-017(3)
type Listener = (event: { topic: string; data: string }) => void;
function onAny(listener: (event: { topic: string; data: string }) => void): Listener {
  return listener;
}
const seen: string[] = [];
const direct = (e: { topic: string; data: string }) => seen.push(`${e.topic}=${e.data}`);
const l = onAny(direct);
l({ topic: "a", data: "1" });
const m = onAny(() => seen.push("any"));
m({ topic: "b", data: "2" });
console.log(seen.join(","));
console.log(l === onAny(direct));
//= a=1,any
//= true

//# an instance of a generic class with any type arguments is taken by an interface of what is read of it
// spec: VM-LAYOUT-008(4)
interface AnyBad { readonly value: unknown; readonly message: string }
class Bad<T> extends Error { constructor(readonly value: T) { super("bad"); } }
function show(b: AnyBad): string { return `${typeof b.value} ${b.message}`; }
for (const make of [(): Error => new Bad<number>(3), (): Error => new Bad("x"), (): Error => new Bad({ k: 1 }), (): Error => new Error("no")]) {
  try { throw make(); } catch (e) { if (e instanceof Bad) { const l: AnyBad[] = [e]; console.log(show(e), l[0].value); } else console.log("other"); }
}
function exact(b: Bad<unknown>): unknown { return b.value; }
try { throw new Bad<unknown>(4); } catch (e) { if (e instanceof Bad) console.log(exact(e)); }
//= number bad 3
//= string bad x
//= object bad { k: 1 }
//= other
//= 4

//# A caught instance retains its generic payload.
// spec: VM-LAYOUT-008(4)
class Bad<T> extends Error { constructor(readonly value: T) { super("bad"); } }
function show(b: Bad<unknown>): string { return typeof b.value; }
try { throw new Bad<number>(3); } catch (e) { if (e instanceof Bad) console.log(show(e)); }
//= number
