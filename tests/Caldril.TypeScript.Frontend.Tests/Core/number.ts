//# level 4 A late field and an unmentioned optional member do not prove the required view
// spec: CMP-HIL-006(1,12)
interface Options { x?: number; readonly y?: string }
function show(o: Options): void {
  const r: Options = { ...{ x: 1, y: "y" }, ...o };
  console.log("x" in o, "y" in o, r.x, r.y);
}
class Late { x!: number; }
const late = new Late();
console.log("x" in late);
interface View { readonly x?: number; readonly y?: string }
const seen: View = late;
console.log("x" in seen, "y" in seen);
late.x = 3;
console.log("x" in seen, seen.x);
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read.
//! Assuming an undeclared optional member has the requested type is not in Caldril at level 4. The source type is 'Late' and the destination is 'View'. Declare the optional member in the source type.

//# level 3 A class field assigned later is present before the assignment
// spec: CMP-HIL-006(1,12)
interface Options { x?: number; readonly y?: string }
function show(o: Options): void {
  const r: Options = { ...{ x: 1, y: "y" }, ...o };
  console.log("x" in o, "y" in o, r.x, r.y);
}
class Late { x?: number; declare readonly y?: string; }
const late = new Late();
console.log("x" in late);
interface View { readonly x?: number; readonly y?: string }
const seen: View = late;
console.log("x" in seen, "y" in seen);
late.x = 3;
console.log("x" in seen, seen.x);
//= true
//= true false
//= true 3

//# class presence, a library error has a cause only when it is given
interface Caused { readonly cause?: unknown }
function seen(c: Caused): boolean { return "cause" in c; }
function either(x: Error | number[]): boolean { return "cause" in x; }
class Failure extends Error {}
const failure: Error = new Failure("c", { cause: 1 });
console.log("cause" in new Error("a"), "cause" in new Error("b", { cause: 1 }), "cause" in new RangeError("a"), "cause" in failure);
console.log(seen(new Error("a")), seen(new Error("b", { cause: 1 })), seen(new TypeError("a")));
console.log(either(new Error("a")), either(new Error("b", { cause: 1 })), either([1]));
//= false true false true
//= false true false
//= false true false

//# class presence, a library object has the members its type declares
console.log("message" in new Error("a"), "size" in new Map<string, number>(), "length" in [1], "getTime" in new Date(0), "source" in /a/);
//= true true true true true

//# class presence, an error given an undefined cause has it
interface Caused { readonly cause?: unknown }
function seen(c: Caused): boolean { return "cause" in c; }
class Failure extends Error { code?: number; }
class Bare extends Error { override readonly cause: string | undefined = undefined; }
const held: ErrorOptions = { cause: undefined };
const absent: string | undefined = undefined;
console.log("cause" in new Error("a", { cause: undefined }), "cause" in new Error("a", { cause: null }), "cause" in new Error("a", {}));
console.log("cause" in new RangeError("a", held), "cause" in new Failure("a", held), "cause" in new AggregateError([], "a", { cause: absent }));
console.log(seen(new Error("a", held)), seen(new Failure("a", held)), seen(new Failure("a")), "cause" in new Bare("a"));
//= true true false
//= true true true
//= true true false true

//# class presence, an error has a cause only when it is given
interface Caused { readonly cause?: unknown }
class Failure extends Error { code?: number; }
function show(c: Caused): void { console.log("cause" in c); }
show(new Failure("a"));
show(new Failure("b", { cause: "why" }));
const f = new Failure("c");
console.log("cause" in f, "code" in f);
//= false
//= true
//= false true

//# level 4 The library cannot add an unmentioned optional field to the result view
// spec: CMP-HIL-006(1,12)
import { type Options, Base, Box, make, show } from "Lib/base.ts";
class Derived extends Base { readonly y?: string; }
class Plain extends Base { other = 1; }
class Named extends Box<string> { x?: number; }
function here(o: Options): string { return `${"x" in o} ${"y" in o}`; }
console.log(here(make()), show(make()));
console.log(here(new Derived()), show(new Derived()));
console.log(here(new Plain()), show(new Plain()));
console.log(here(new Named("n")), show(new Named("n")));
console.log("x" in new Base(), "x" in new Derived());
//@ Lib/base.ts
export interface Options { x?: number; readonly y?: string }
export class Base { x?: number; }
export class Box<T> { constructor(readonly held: T) {} }
export function show(o: Options): string { return `${"x" in o} ${"y" in o}`; }
export function make(): Options { return new Base(); }
//! Assuming an undeclared optional member has the requested type is not in Caldril at level 4. The source type is 'Base' and the destination is 'Options'. Declare the optional member in the source type.

//# level 4 An imported declaration for an optional field does not initialize it
// spec: CMP-HIL-006(1,12)
import { type Options, Base, Box, make, show } from "Lib/base.ts";
class Derived extends Base { override readonly y?: string = undefined; }
class Plain extends Base { other = 1; }
class Named extends Box<string> { declare readonly y?: string; x?: number; }
function here(o: Options): string { return `${"x" in o} ${"y" in o}`; }
console.log(here(make()), show(make()));
console.log(here(new Derived()), show(new Derived()));
console.log(here(new Plain()), show(new Plain()));
console.log(here(new Named("n")), show(new Named("n")));
console.log("x" in new Base(), "x" in new Derived());
//@ Lib/base.ts
export interface Options { x?: number; readonly y?: string }
export class Base { declare readonly y?: string; x?: number; }
export class Box<T> { constructor(readonly held: T) {} }
export function show(o: Options): string { return `${"x" in o} ${"y" in o}`; }
export function make(): Options { return new Base(); }
//= true false true false
//= true true true true
//= true false true false
//= true false true false
//= true true

//# level 4 Refuse the unchecked spread and missing optional field in the class views
// spec: CMP-HIL-006(1,12)
interface Options { x?: number; readonly y?: string }
function show(o: Options): void {
  const r: Options = { ...{ x: 1, y: "y" }, ...o };
  console.log("x" in o, "y" in o, r.x, r.y);
}
class Base { x?: number; }
class Derived extends Base { readonly y?: string; }
class Box<T> { x?: number; held?: T; }
class Named extends Box<string> { readonly y?: string; }
class Computed { x?: number; get y(): string | undefined { return undefined; } }
const base: Base = new Derived();
show(base);
show(new Box<string>());
show(new Named());
const holder: { held?: string } = new Box<string>();
console.log("held" in holder, "held" in new Box<number>());
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Assuming an undeclared optional member has the requested type is not in Caldril at level 4. The source type is 'Base' and the destination is 'Options'. Declare the optional member in the source type.
//! Assuming an undeclared optional member has the requested type is not in Caldril at level 4. The source type is 'Box<string>' and the destination is 'Options'. Declare the optional member in the source type.

//# level 3 Enumerate generic and derived class members including declared optional fields
// spec: CMP-HIL-006(1,12)
interface Options { x?: number; readonly y?: string }
function show(o: Options): void {
  const r: Options = { ...{ x: 1, y: "y" }, ...o };
  console.log("x" in o, "y" in o, r.x, r.y);
}
class Base { declare readonly y?: string; x?: number; }
class Derived extends Base { override readonly y?: string = undefined; }
class Box<T> { declare readonly y?: string; x?: number; held?: T; }
class Named extends Box<string> { override readonly y?: string = undefined; }
class Computed { x?: number; get y(): string | undefined { return undefined; } }
const base: Base = new Derived();
show(base);
show(new Box<string>());
show(new Named());
const holder: { held?: string } = new Box<string>();
console.log("held" in holder, "held" in new Box<number>());
//= true true undefined undefined
//= true false undefined y
//= true true undefined undefined
//= true true

//# alone class presence, writing a cause creates it
interface Caused { cause?: unknown }
class Failure extends Error {}
const named = new Failure("a");
console.log("cause" in named);
named["cause"] = undefined;
const error = new Error("a");
error.cause = undefined;
const viewed: Caused = new Error("a");
viewed.cause = undefined;
console.log("cause" in named, "cause" in error, "cause" in viewed, error.cause === undefined);
//= false
//= true true true true

//# slice one, block scoped declarations shadow and void functions return early
function report(n: number): void {
  if (n > 1) {
    console.log("big");
    return;
  }
  console.log("small");
}
const x = 1;
{
  const x = 2;
  console.log(x);
}
console.log(x);
report(5);
report(0);
//= 2
//= 1
//= big
//= small

//# slice one, booleans strings and operators behave as written
function describe(n: number): string {
  return n % 2 === 0 ? "even" : "odd";
}
const greeting = "hello" + ", " + "world";
console.log(greeting);
console.log(greeting === "hello, world");
console.log(greeting !== "hello, world");
console.log(describe(3) + "/" + describe(4));
function flag(value: boolean): boolean { return value; }
const t = flag(true);
const f = flag(false);
console.log(t && !f);
console.log(f || f);
console.log(t === f);
console.log(t !== f);
let s = "a";
s += "b";
console.log(s);
//= hello, world
//= true
//= false
//= odd/even
//= true
//= false
//= false
//= true
//= ab

//# slice one, functions recurse and return numbers
function fib(n: number): number {
  if (n < 2) {
    return n;
  }
  return fib(n - 1) + fib(n - 2);
}
console.log(fib(20));
//= 6765

//# slice one, loops break and continue and for steps run on continue
let total = 0;
for (let i = 0; i < 10; i++) {
  if (i === 7) continue;
  if (i === 9) break;
  total += i;
}
console.log(total);
let x = 100;
while (true) {
  x = x / 2;
  if (x < 1) break;
}
console.log(x);
let count = 0;
for (;;) { count++; if (count === 3) { break; } }
console.log(count);
//= 29
//= 0.78125
//= 3

//# slice one, numbers are binary64
console.log(0.1 + 0.2);
console.log(1 / 3);
console.log(2 ** 10);
console.log(-7 % 3);
console.log(7 / 2);
console.log(2 ** 53 + 1);
console.log(1e21);
console.log(0xff + 0b101 + 0o17);
console.log(1_000_000);
//= 0.30000000000000004
//= 0.3333333333333333
//= 1024
//= -1
//= 3.5
//= 9007199254740992
//= 1e+21
//= 275
//= 1000000

//# slice one, short circuit skips the right operand
function loud(value: boolean): boolean {
  console.log("evaluated");
  return value;
}
console.log(false && loud(true));
console.log(true || loud(true));
console.log(true && loud(false));
//= false
//= true
//= evaluated
//= false

//# Unary `+` takes a number (and is that number)
const n = 5;
console.log(+n);
//= 5

//# Unary `+` gives the number of a text or a boolean, as `Number` does
type Digit = "1" | "2";
const digit: Digit = "2" as Digit;
const num = (v: string | number | boolean): number => +v;
const of = <T extends string>(t: T): number => +t;
let sum = 1;
sum += +digit;
console.log(+"10:20".split(":")[0]! + 1, +"", +" 12 ", +"x", +"0x1f", +"1e3", +(digit === "2"));
console.log(num("5"), num(6), num(true), of("8"), sum, -(+"3"), [..."123"].map(x => +x).join());
//= 11 0 12 NaN 31 1000 1
//= 5 6 1 8 3 -3 1,2,3

//# Unary `+` of a value that may be something else
const read = (v: unknown): number => +(v as number | string[]);
console.log(read(1));
//! Implicitly converting an object to text or a number is not in Caldril at level 4. Read a field or call a conversion method explicitly.
//! Accessing an object through `any` or `unknown` is not in Caldril at level 4. Check the fields and construct a typed object.

//# `number` is IEEE binary64 wherever it is observable (`0.1 + 0.2`, large integers, division)
console.log(0.1 + 0.2, 9007199254740992 + 1, 7 / 2);
//= 0.30000000000000004 9007199254740992 3.5

//# A nested object must have a verified JSON view
// spec: CMP-HIL-006(3)
type A = { kind: "a"; x: number };
type B = { kind: "b"; y: string };
type Rule = A | B;
function emit(v: JsonValue): void { console.log(JSON.stringify(v)); }
const rule: Rule = { kind: "a", x: 1 };
emit({ rule });
//! Using an object whose members cannot be verified against the requested type is not in Caldril at level 4. The source type is 'A' and the destination is 'JsonValue | undefined'. Construct an object with the declared fields.

//# json, json alias and function cross project boundary
export type J = null | boolean | number | string | J[] | { [key: string]: J | undefined };
export function echo(value: J): J { return value; }
const j: J = { n: [1] };
console.log(JSON.stringify(echo(j)));
//= {"n":[1]}

//# json, json alias and function cross project boundary
import { type J, echo } from "Lib/lib.ts";
const j: J = { n: [1] };
console.log(JSON.stringify(echo(j)));
//@ Lib/lib.ts
export type J = null | boolean | number | string | J[] | { [key: string]: J | undefined };
export function echo(value: J): J { return value; }
//= {"n":[1]}

//# level 4 console output preserves the sign of negative zero
console.log(123456789012345680000);
console.log(10 ** 21);
console.log(1 / 10000000);
console.log(-1 / 2);
console.log(-0);
//= 123456789012345680000
//= 1e+21
//= 1e-7
//= -0.5
//= -0

//# The profile uses the same number notation for `console.log`, `String(x)`, templates, `+` and `join`.
const n = 1e21;
console.log(n);
console.log(String(n));
console.log(`${n}`);
console.log("" + n);
console.log([n].join(","));
//= 1e+21
//= 1e+21
//= 1e+21
//= 1e+21
//= 1e+21

//# Examples are `1000000`, `0.1`, `1e+21`, and `1e-7`.
console.log(1000000, 0.1, 1e21, 0.0000001);
//= 1000000 0.1 1e+21 1e-7

//# A chain such as `n?.toFixed(digits())` tests presence before unboxing the number or evaluating arguments. An absent receiver yields absence.
function digits(): number { console.log("digits"); return 2; }
function text(n: number | undefined): string | undefined { return n?.toFixed(digits()); }
console.log(text(undefined));
console.log(text(1.5));
//= undefined
//= digits
//= 1.50

//# `Number(x)` preserves a number, maps false to 0 and true to 1, and parses a whole string.
console.log(Number(1.5), Number(false), Number(true), Number("12"), Number("12a"));
//= 1.5 0 1 12 NaN

//# `Number(x)` preserves a number
console.log(Object.is(Number(-0), -0), Number.isNaN(Number(NaN)));
//= true true

//# `Number.parseFloat` skips leading whitespace and accepts the longest initial substring matching that decimal or infinity grammar.
console.log(Number.parseFloat("  1.5abc"), Number.parseFloat("1e+x"), Number.parseFloat("-Infinityx"), Number.parseFloat("1.2.3"), Number.parseFloat("5."), Number.parseFloat("0x10"));
//= 1.5 1 -Infinity 1.2 5 0

//# `Number.parseFloat` skips leading whitespace
console.log(parseFloat(" 1.5px"));
//= 1.5

//# Trimming recognizes U+0009 through U+000D, U+0020, U+00A0, U+1680, U+2000 through U+200A, U+2028, U+2029, U+202F, U+205F, U+3000 and U+FEFF.
let n = 0, left = 0, wrong = 0;
const spaces = [9, 10, 11, 12, 13, 0x20, 0xA0, 0x1680, 0x2000, 0x2001, 0x2002, 0x2003, 0x2004, 0x2005, 0x2006, 0x2007, 0x2008, 0x2009, 0x200A, 0x2028, 0x2029, 0x202F, 0x205F, 0x3000, 0xFEFF];
for (let code = 0; code <= 0xFFFF; code++) {
    if (code >= 0xD800 && code <= 0xDFFF) continue;
    const trimmed = String.fromCodePoint(code).trim() === "";
    if (trimmed) n++;
    if (trimmed !== spaces.includes(code)) wrong++;
}
for (const code of spaces) left += Number.isNaN(Number(String.fromCodePoint(code) + "1")) ? 1 : 0;
console.log(n, left, wrong);
//= 25 0 0

//# runtime library, number reads empty text and radix prefixes
const numbers = (texts: string[]) => texts.map(t => Number(t)).join(" ");
console.log(numbers(["", "  ", "\u00a0\ufeff\n"]));
console.log(numbers(["0x10", "0XfF", "0o17", "0B101", " 0x1f\t", "0x0000000000000000001"]));
console.log(numbers(["-0x10", "+0x10", "0x", "0b2", "0o8", "0x1g", "0x 1", "0x1.8", "+", "-", ".", "1e", "1_000", "infinity"]));
console.log(numbers(["010", "5.", "+.5e1", "+Infinity", "-Infinity"]), Object.is(Number(" -0 "), -0));
console.log(numbers(["0x20000000000001", "0x20000000000003", "0x3fffffffffffff", "0b1" + "0".repeat(1023), "0x1" + "0".repeat(256)]));
const convert: (value: string) => number = Number;
const mixed: (string | number)[] = ["", "0x10", 3];
console.log(convert("0b11"), convert(" "), mixed.map(v => Number(v)).join(" "));
//= 0 0 0
//= 16 255 15 5 31 1
//= NaN NaN NaN NaN NaN NaN NaN NaN NaN NaN NaN NaN NaN NaN
//= 10 5 5 Infinity -Infinity true
//= 9007199254740992 9007199254740996 18014398509481984 8.98846567431158e+307 Infinity
//= 3 0 0 16 3

//# `n.toString()` and radix 10 use the profile's decimal text
console.log((1.5).toString(), (1e21).toString(), (1.5).toString(10), (1000000).toString());
//= 1.5 1e+21 1.5 1000000

//# Other radices write finite integers with lowercase digits, a minus sign for negative values, and `0` for either zero.
console.log((255).toString(16), (-5).toString(2), (35).toString(36), (0).toString(2), (-0).toString(2));
//= ff -101 z 0 0

//# take an integer from 0 through 100 and write exactly d fractional digits.
console.log((1.5).toFixed(2), (1.5).toFixed(0), (1.5).toExponential(4), (1.5).toExponential(0), (1).toFixed(100).length, (1).toExponential(100).length);
//= 1.50 2 1.5000e+0 2e+0 102 105

//# `toFixed()` uses zero.
console.log((1.6).toFixed());
//= 2

//# Each read of a function of `Math` or `Number` gives the same function
const same = (a: unknown, b: unknown): boolean => a === b;
console.log(same(Math.max, Math.max), same(Math.hypot, Math.hypot), same(Math.fround, Math.fround), same(Math.sin, Math.sin), same(Number.isInteger, Number.isInteger));
const max = Math.max; class K { f = Math.max; }
console.log(new Set<unknown>([max, Math.max, new K().f, Math.min]).size, max(1, 5, 3), same(Math.max, Math.min));
//= true true true true true
//= 2 5 false
//# negative zero has no sign, a number rounded to zero keeps its own
console.log((-0).toFixed(1), (-0).toExponential(0), (-0.01).toFixed(1), (-0).toString());
//= 0.0 0e+0 -0.0 0

//# Number of an element or a default of another type
const a = "a=4".split("="); console.log(Number(a[1] ?? 0), Number(a[5] ?? 0), Number((a[7] ?? true)), Number(a[7] ?? "x"));
let i = 0; const next = (): string[] => { i++; return ["12"]; }; console.log(Number(next()[0] ?? 0), Number(next()[1] ?? 0), i);
const m = [1]; console.log(Number(m[3] ?? "7"), Number(m[0] ?? "7")); const b = [true]; console.log(Number(b[4] ?? "9"), Number(b[0] ?? 3n), Number(b[1] ?? 3n));
//= 4 0 1 NaN
//= 12 0 2
//= 7 1
//= 9 1 3

//# A comparison cannot implicitly convert a number or a string
// spec: CMP-HIL-006(3)
const f = (x: string | number, y: string | number): boolean => x < y;
console.log(f(1, 2));
//! Arithmetic that implicitly converts its operands is not in Caldril at level 4. Convert each operand to a number first.
