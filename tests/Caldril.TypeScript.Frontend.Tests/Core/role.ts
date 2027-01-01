//# intrinsic function, an i32 argument keeps its value
/** @intrinsic bigint_parse */
declare function parse(text: string, radix: number): bigint | number;
const radix = "ff".length * 8;
console.log(parse("ff", 16) === 255n, parse("ff", radix) === 255n);
//= true true

//# alone intrinsic function, an i32 argument must be an integer in range
/** @intrinsic regex_match */
declare function regexMatch(pattern: string, flags: string, text: string, start: number, mode: number): number[] | undefined;
regexMatch("b", "", "abba", 2147483648, 0);
//^ trap IntegerOverflow: regexMatch: argument 'start' must be an integer from -2147483648 to 2147483647, not 2147483648

//# alone intrinsic function, an i32 argument must be an integer in range
/** @intrinsic regex_match */
declare function regexMatch(pattern: string, flags: string, text: string, start: number, mode: number): number[] | undefined;
regexMatch("b", "", "abba", 1.5, 0);
//^ trap IntegerOverflow: regexMatch: argument 'start' must be an integer from -2147483648 to 2147483647, not 1.5

//# intrinsic function, any file calls an intrinsic it declares
/** @intrinsic regex_match */
declare function regexMatch(pattern: string, flags: string, text: string, start: number, mode: number): number[] | undefined;
/** @intrinsic bigint_parse */
declare function parse(text: string, radix: number): bigint | number;
console.log(regexMatch("b+", "", "abba", 0, 0)?.join(), regexMatch("c", "", "abba", 0, 0) === undefined);
const small = parse("12", 10);
console.log(typeof small === "bigint" ? small * 2n : 0n, parse("1z", 10) === 2);
//= 1,0,3,1,1,3 true
//= 24n true

//# alone intrinsic function, bytes that are not the intrinsics trap
/** @intrinsic string_from_bytes_utf8 */
declare function f(b: Uint8Array): string;
f(new Uint8Array([195]));
//^ trap InvalidString: string is not well-formed UTF-8

//# alone type script composition, a program composes its own interface
import { add, type Maker } from "./contract.ts";
class Seven implements Maker { make(): number { return 7; } }
class Odd implements Maker { x = 1; make(): number { return this.x; } }
console.log(await add(new Seven(), 1));
const odd: Maker[] = [new Odd()];
await add(odd[0]!, 1);
//@ contract.ts
export interface Maker { make(): number; }
/** @composes maker */
export async function add(maker: Maker, n: number): Promise<number> { await Promise.resolve(); return maker.make() + n; }
//^ trap TypeMismatch: The class 'Odd' cannot be given to 'Maker': it has the instance field 'x', and 'Maker' has no read property.

//# type script composition, an ineligible generator traps at the composition call
import { compose, type IGenerator } from "Contract/contract.ts";
class Own implements IGenerator { readonly inputs: readonly string[] = []; n = 1; generate(): string { return "own"; } }
const g: IGenerator = { inputs: [], generate() { return ''; } }; console.log('start'); compose('x', g);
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
//^ trap TypeMismatch: class does not implement interface

//# type script composition, an ineligible generator traps at the composition call
import { compose, type IGenerator } from "Contract/contract.ts";
class Own implements IGenerator { readonly inputs: readonly string[] = []; n = 1; generate(): string { return "own"; } }
import { Counting } from "Parts/parts.ts";
console.log('start'); console.log([new Counting()].map(g => compose('x', g)).length);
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
//^ trap TypeMismatch: The class 'Counting' cannot be given to 'IGenerator': it has the instance field 'count', and only 'inputs' can be read when the program is built.

//# type script composition, eligible generators compose across projects
import { build, compose, Generators, type IGenerator } from "Contract/contract.ts";
import { Child, Counting, Good } from "Parts/parts.ts";
class Own implements IGenerator { readonly inputs: readonly string[] = []; generate(): string { return "own"; } }
console.log(compose("a", new Good()), compose("b", new Child(), 3), compose("c", new Own()));
console.log(build(new Counting()));
console.log(providers(Generators).count());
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
//= a(w,h)=good1 b(w,h)=child3 c()=own
//= counting1
//= 2

//# alone whose class has no members, type parameters, base or interfaces
/** @intrinsic role(Uint8Array) */
export class Page { size = 0; }
console.log(1);
//! declared-intrinsic-role

//# A 'declare function' whose '@intrinsic name' tag names no intrinsic TypeScript can declare, whose signature is not the intrinsic's, or that is …
//@ Lib/library.ts
/** @intrinsic json_parse */
declare function f(text: string): number | Uint8Array; class Uint8Array { x = 1; }
export const x = 1;
//! declared-intrinsic-function

//# A 'declare function' whose '@intrinsic name' tag names no intrinsic TypeScript can declare, whose signature is not the intrinsic's, or that is …
//@ Lib/library.ts
/** @intrinsic regex_check */
declare function f(...both: string[]): number;
export const x = 1;
//! declared-intrinsic-function

//# A top-level `declare function` with the documentation tag `@intrinsic name` is the VM intrinsic of that name, in any TypeScript module, and each …
/** @intrinsic bigint_parse */
declare function parse(text: string, radix: number): bigint | number;
console.log(String(parse("ff", 16)));
//= 255

//# alone The compiler lists the intrinsics TypeScript can declare
/** @intrinsic regex_test */
declare function test(a: string): string;
console.log(test("a"));
//! declared-intrinsic-function

//# an absent result is
/** @intrinsic bigint_from_f64 */
declare function fromNumber(value: number): bigint | undefined;
console.log(fromNumber(1.5) === undefined, String(fromNumber(2)));
//= true 2

//# alone `string_from_bytes_utf8`, which traps `InvalidString` for bytes that are not UTF-8
/** @intrinsic string_from_bytes_utf8 */
declare function decode(b: Uint8Array): string;
console.log(decode(new Uint8Array([195, 169])));
decode(new Uint8Array([195]));
//^ trap InvalidString: string is not well-formed UTF-8

//# the tag @composes names the parameter of a function declaration that takes a generator, whose interface has one method and at most one readonly …
//@ Other/other.ts
export interface Plain { run(): void; } export const Plains: Provision<Plain> = Symbol('plains');
//@ Lib/api.ts
export interface G { run(): void; }
export interface Two { run(): void; stop(): void; }
export interface Writable { run(): void; size: number; }
export class C { /** @composes g */ f(g: G): void {} }
//! composes-tag

//# the tag @composes names the parameter of a function declaration that takes a generator, whose interface has one method and at most one readonly …
//@ Other/other.ts
export interface Plain { run(): void; } export const Plains: Provision<Plain> = Symbol('plains');
//@ Lib/api.ts
export interface G { run(): void; }
export interface Two { run(): void; stop(): void; }
export interface Writable { run(): void; size: number; }
import type { Plain } from "Other/other.ts"; /** @composes g */ export function f(g: Plain): void {}
//! composes-tag

//# A concrete, closed class qualifies as a generator if its constructor chain is implicit and parameterless, every class of that chain is declared in …
interface Maker { readonly inputs: readonly string[]; make(): string; }
/** @composes maker */
function compose(maker: Maker): string { return maker.make(); }
class Gear implements Maker { readonly inputs = ["w"]; make(): string { return "made"; } }
console.log(compose(new Gear()));
//= made

//# if its constructor chain is implicit and parameterless
interface Maker { readonly inputs: readonly string[]; make(): string; }
/** @composes maker */
function compose(maker: Maker): string { return maker.make(); }
class Gear implements Maker { readonly inputs: string[] = []; constructor() {} make(): string { return "made"; } }
compose(new Gear());
//! composition-eligibility

//# while a constant that holds a primitive is eligible
interface Maker { readonly inputs: readonly string[]; make(): string; }
/** @composes maker */
function compose(maker: Maker): string { return maker.make(); }
const name = "w";
class Gear implements Maker { readonly inputs = [name]; make(): string { return "made"; } }
console.log(compose(new Gear()));
//= made

//# alone or from a `const` binding
interface Maker { readonly inputs: readonly string[]; make(): string; }
/** @composes maker */
function compose(maker: Maker): string { return maker.make(); }
class Gear implements Maker { readonly inputs: string[] = []; n = 1; make(): string { return "made"; } }
let gear = new Gear();
compose(gear);
//^ trap TypeMismatch: The class 'Gear' cannot be given to 'Maker': it has the instance field 'n', and only 'inputs' can be read when the program is built.

//# composes the generator its parameter `name` takes
interface Maker { make(): string; }
/** @composes other */
function compose(maker: Maker): string { return maker.make(); }
console.log(typeof compose);
//! composes-tag

//# with one signature
interface Maker { make(): string; }
/** @composes maker */
function compose(maker: Maker): string;
function compose(maker: Maker, n: number): string;
function compose(maker: Maker, n = 0): string { return maker.make() + n; }
console.log(typeof compose);
//! composes-tag

//# A generic class that declares it is refused.
interface Maker { readonly inputs: readonly string[]; make(): string; }
/** @composes maker */
function compose(maker: Maker): string { return maker.make(); }
class Gear<T> implements Maker { readonly inputs: string[] = []; make(): string { return "made"; } }
console.log(new Gear<string>().make());
//! composed-interface-class

//# alone A class with the role Map or Providers and other members than the role requires, in a program no module imports
/** @intrinsic role(Map) */
export class M<K, V> { a = 1; }
/** @intrinsic role(Providers) */
export class P<T> { count(): number { return 1; } at(i: number): T { throw new Error("x"); } }
//! declared-intrinsic-role
//! declared-intrinsic-role

//# alone An intrinsic with a numeric literal instead of number is refused
/** @intrinsic bigint_from_f64 */
declare function f(value: 10): bigint | undefined;
//! declared-intrinsic-function

//# alone An intrinsic with an enum instead of number is refused
enum E { A, B }
/** @intrinsic bigint_parse */
declare function m(text: string, radix: E): bigint | number;
//! declared-intrinsic-function
//# any module may declare an intrinsic, whatever its name
import { hex } from "Anything/a.ts";
console.log(hex("ff"));
//@ Anything/a.ts
/** @intrinsic bigint_parse */
declare function other(text: string, radix: number): bigint | number;
export function hex(text: string): string { return String(other(text, 16)); }
//= 255

//# a tag in a comment that is no documentation comment declares nothing
// @intrinsic bigint_parse
declare function parse(text: string, radix: number): bigint | number;
console.log(String(parse("11", 10)));
//! Using unbound 'parse' is not in Caldril at level 4. Supply an implementation or import a declared binding.
