//# alone an `await using` variable named `of` in the head of a for…of
class R { constructor(readonly n: number) {} async [Symbol.asyncDispose](): Promise<void> { console.log("closed", this.n); } }
const list: (R | null)[] = [null, new R(1), new R(2)];
for (await using of of list) console.log("one", of === null ? 0 : of.n);
//= one 0
//= one 1
//= closed 1
//= one 2
//= closed 2

//# using with a type parameter whose constraint declares the method
class A { [Symbol.dispose](): void { console.log("dA"); } } class B { b = 1; [Symbol.dispose](): void { console.log("dB"); } }
function f<T extends Disposable>(x: T): T { using r = x; console.log("body"); return r; }
f(new A()); f({ [Symbol.dispose]() { console.log("literal"); } });
function g<T extends A | B>(x: T | undefined): void { using r = x; console.log("g", r === undefined); } g(new B()); g<A>(undefined);
//= body
//= dA
//= body
//= literal
//= g false
//= dB
//= g true

//# using with a union of classes that each declare the method
class Base { constructor(protected n: string) {} }
class A extends Base { [Symbol.dispose](): void { console.log("dA", this.n); } } class B extends Base { b = 1; [Symbol.dispose](): void { console.log("dB", this.n); } }
class C { c = ""; [Symbol.dispose](): void { console.log("dC"); } }
class B2 extends B { override [Symbol.dispose](): void { console.log("dB2"); } }
function f(x: A | B): void { using r = x, s = new A("s"); console.log("f"); throw new Error("e"); }
try { f(new B2("q")); } catch (e) { console.log("caught"); }
function g(x: B | C | null): void { using r = x; console.log("g", r instanceof C); } g(new C()); g(null); g(new B("b"));
for (using x of [new A("1"), new C()]) console.log("loop");
//= f
//= dA s
//= dB2
//= caught
//= g true
//= dC
//= g false
//= g false
//= dB b
//= loop
//= dA 1
//= loop
//= dC

//# alone await using with a union and a type parameter: each value's own method
class A { async [Symbol.asyncDispose](): Promise<void> { console.log("async A"); } } class B { b = 1; [Symbol.dispose](): void { console.log("B"); } }
class C { c = ""; [Symbol.dispose](): void { console.log("sync C"); } async [Symbol.asyncDispose](): Promise<void> { console.log("async C"); } }
async function f(x: A | B): Promise<void> { await using r = x; console.log("f"); } await f(new A()); await f(new B());
async function g<T extends Disposable>(x: T): Promise<void> { await using r = x; console.log("g"); } await g(new B()); await g(new C());
async function h<T extends A | B | C>(x: T | null): Promise<void> { await using r = x; console.log("h"); } await h(new C()); await h(null);
//= f
//= async A
//= f
//= B
//= g
//= B
//= g
//= async C
//= h
//= async C
//= h

//# Disposal handles both local and imported classes.
import { Lock } from "Locks/lock.ts";
class Door { open = 1; [Symbol.dispose](): void { console.log("closed"); } }
function f(x: Lock | Door): void { using r = x; } f(new Door()); f(new Lock());
//@ Locks/lock.ts
export class Lock { tone = "a"; [Symbol.dispose](): void { console.log("closed"); } }
//= closed
//= closed

//# level 4 a union can select either disposer with no required arguments
class A { [Symbol.dispose](): void { console.log("A"); } } class B { b = 1; [Symbol.dispose](hard: boolean = true): void { console.log("B", hard); } }
function f(x: A | B): void { using r = x; }
f(new A()); f(new B());
//= A
//= B true

//# an arrow function as a branch of a conditional, after a parenthesized branch
type c = number;
const b = (x: number): number => x + 1;
function pick(first: boolean): (x: number) => number { const d = 7; const f = 3; return first ? (b) : c => (d) : e => f; }
console.log(pick(true)(1), pick(false)(1));
//= 7 3

//# catch-variable-initializer: A catch clause variable with an initializer
try { console.log(1); } catch (e: unknown = 1) { console.log(2); }
//! catch-variable-initializer

//# empty-for-declaration-list: an empty variable declaration list in a for…in or for…of head
const xs: number[] = [1]; for (let of xs) { console.log(1); }
//! TS1123

//# level 4 a property name may escape a letter of a reserved word
const o = { \u0063lass: 1 }; console.log(o.class);
//= 1

//# level 4 Spreading a function … into an object
function gear(): void {}
const o = { ...gear, a: 1 };
console.log(o.a);
//! Spreading a function into an object is not in Caldril at level 4. Copy its known properties explicitly or store the function in a named field.

//# spreading a class copies its static data members
class C { static a = 1; static b = "x"; static m() { return 1; } static #hidden = 4; z = 1; static copy() { return { ...this }; } }
const o = { ...{ b: "first", z: 0 }, ...C };
C.a = 9;
console.log(o.a, o.b, o.z, Object.keys(o).join(), C.copy().a);
const D = C; const typed: { a: number | string } = { ...D }; typed.a = "s"; console.log(typed.a, D.a);
//= 1 x 0 b,z,a 9
//= s 9

//# level 4 spreading a derived constructor copies its own static fields
class A { static a = 1; } class B extends A { static b = 2; }
const o = { ...B }; console.log(o.b, "a" in o);
//= 2 false

//# spreading one of two classes copies the static data of the one that is chosen
class A { static a = 1; static f = (x: number): number => x + 1; static n?: string; } class B { static a = 2; static f = (x: number): number => x * 3; static n?: string = "b"; }
function pick(first: boolean): boolean { console.log("asked"); return first; }
function copy(first: boolean) { return { z: 0, ...(pick(first) ? A : B) }; }
A.a = 5; const one = copy(true), two = copy(false); one.a++;
console.log(one.a, A.a, one.f(4), one.n, two.a, two.f(4), two.n, Object.keys(two).join());
const some = { ...{ a: 7 }, ...(pick(false) && B) }; console.log(some.a, some.n);
//= asked
//= asked
//= 6 5 5 undefined 2 12 b z,a,f,n
//= asked
//= 7 undefined

//# level 4 a conditional selects a constructor before copying its static fields
class A { static a = 1; } class B { static a = 2; static b = 3; } const first: boolean = [1].length === 1;
const o = { ...(first ? A : B) }; console.log(o.a);
//= 1

//# level 4 a static initializer sees fields already initialized
class A { static a = 1; static b: number = { ...A }.a; } console.log(A.b);
//= 1

//# level 4 a rest of a class in a static block of its own, before it has all its members
class A { static a = 1; static { const { ...r } = A; console.log(r.a); } static b = 2; }
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 4 spreading a function, a class or a value of a type parameter into an object
const y = () => 1, is: boolean = [1].length === 1; const r: { b: number } = { b: 1, ...(is ? y : {}) };
//! Spreading a function into an object is not in Caldril at level 4. Copy its known properties explicitly or store the function in a named field.

//# level 4 a generic spread uses its fallback when the argument is absent
function f<U extends { a: number }>(y: U | undefined) { return { b: 1, ...(y ?? { a: 3 }) }; }
console.log(f({ a: 7 }).a, f(undefined).a);
//= 7 3

//# using-declaration-form: A using declaration names its resource, initializes it and stands in a block, a module file or a for or for…of head
const d: Disposable = { [Symbol.dispose](): void {} }; if (true) using x = d;
//! TS1156

//# function type, a conditional type tells a function from other types
type Kind<T> = T extends Function ? "function" : "value";
type Data<T> = { [K in keyof T as T[K] extends Function ? never : K]: T[K] };
const a: Kind<() => void> = "function"; const b: Kind<number> = "value";
const d: Data<{ a: number; m(): void }> = { a: 1 };
console.log(a, b, d.a);
//= function value 1

//# function type, a function is held as it is
const k = () => 1;
function on(cb?: Function | null): boolean { return !cb ? false : typeof cb === "function"; }
class Holder { constructor(readonly f: Function) {} }
const g: Function = k;
const all: Function[] = [k, (a: number) => a];
const calls = new Map<Function, number>([[k, 2]]);
const mixed: unknown[] = [1, () => 2, "a"];
console.log(typeof g, g === k, new Holder(k).f === k, on(), on(null), on(k), all.length, calls.get(g));
console.log(mixed.filter(x => typeof x === "function").length, typeof mixed.find(x => typeof x === "function"));
//= function true true false false true 2 2
//= 1 function

//# function type, a member the program declares is its own
class C { static name = "n"; static length = 3; static call() { return 1; } }
const o = { name: "x", length: 2, bind: () => 4 };
const { name, length } = o;
console.log(C.name, C.length, C.call(), name, length, o.bind());
//= n 3 1 x 2 4

//# function type, an error class is reached through global this
const e = new globalThis.RangeError("x");
console.log(e.message, e instanceof globalThis.RangeError, e instanceof Error);
//= x true true

//# function type, the object is tested first
const text = (v: { name: string } | (() => string)) => typeof v === "object" ? v.name : v();
console.log(text({ name: "a" }), text(() => "b"));
//= a b

//# thrown object, a caught object is the thrown object
class Point {
  constructor(readonly x: number) {}
}
class Signal {
  constructor(readonly code: number) {}
}
const thrown = new Point(3);
try {
  try {
    throw thrown;
  } catch (inner) {
    console.log(inner === thrown);
    const again = (): void => {
      throw inner;
    };
    again();
  }
} catch (outer) {
  console.log(outer === thrown);
  if (outer instanceof Point) console.log(outer.x);
}
function fail(x: Error | Point | Signal): void {
  throw x;
}
const values = [new Error("e"), new Point(1), new Signal(2)];
for (const v of values) {
  try {
    fail(v);
  } catch (e) {
    if (e instanceof Error) console.log(`error ${e.message} ${e === v}`);
    else if (e instanceof Point) console.log(`point ${e.x} ${e === v}`);
    else if (e instanceof Signal) console.log(`signal ${e.code} ${e === v}`);
  }
}
//= true
//= true
//= 3
//= error e true
//= point 1 true
//= signal 2 true

//# alone thrown object, a caught variable is unknown
class Signal {}
function test(replace: boolean): void {
  try {
    throw new Signal();
  } catch (e) {
    if (replace) e = 5;
    throw e;
  }
}
try {
  test(false);
} catch (e) {
  console.log(e instanceof Signal);
}
test(true);
//^ trap Caldril.TypeScript.Runtime.Error: Uncaught exception

//# thrown object, a generic error keeps its message and identity
class Fault<T> extends Error {
  constructor(readonly detail: T) { super("fault"); }
}
const fault = new Fault<number>(42);
console.log(String(fault) + " " + fault.toString());
try { throw fault; } catch (e) {
  if (e instanceof Error) console.log(`${e === fault} ${e.message}`);
}
//= Error: fault Error: fault
//= true fault

//# thrown object, assigning the catch binding in a loop replaces the thrown object
class A {}
class B {}
try {
  try { throw new A(); }
  catch (e) {
    for (e of [new B()]) {}
    throw e;
  }
} catch (e) { console.log(e instanceof B); }
//= true

//# alone thrown object, objects cross an await and generic ones are thrown
class Signal {
  constructor(readonly code: number) {}
}
class Carrier<T> {
  constructor(readonly payload: T) {}
}
async function work(): Promise<number> {
  throw new Signal(9);
}
async function run(): Promise<void> {
  try {
    await work();
  } catch (e) {
    if (e instanceof Signal) console.log(`async ${e.code}`);
  }
}
await run();
function carry(text: string): void {
  throw new Carrier<string>(text);
}
try {
  carry("cargo");
} catch (e) {
  if (e instanceof Carrier) console.log("carried");
}
//= async 9
//= carried

//# alone thrown object, throwing unknown checks its value
class Signal {}
function fail(value: unknown): void { throw value; }
const signal = new Signal();
try { fail(signal); } catch (e) {
  console.log(e === signal);
  e = undefined;
  console.log(e == null);
}
fail(null);
//^ trap Caldril.TypeScript.Runtime.Error: Uncaught exception

//# alone using, async disposal prefers actual async hook and awaits it
class Resource {
    constructor(public name: string) {}
    [Symbol.dispose](): void { console.log("dispose", this.name); }
}
async function later(): Promise<void> { console.log("awaited"); }
class Both extends Resource {
    async [Symbol.asyncDispose](): Promise<void> { await later(); console.log("async", this.name); }
}
async function work(x: Disposable): Promise<void> {
    await using a = new Resource("fallback"), b = x;
    console.log("body");
}
await work(new Both("preferred"));
//= body
//= awaited
//= async preferred
//= dispose fallback

//# using, disposal errors nest with their original objects
class Reason { constructor(public n: number) {} }
class Bad {
    constructor(public why: Reason) {}
    [Symbol.dispose](): void { throw this.why; }
}
const first = new Reason(1), second = new Reason(2), body = new Error("body");
try {
    using a = new Bad(first), b = new Bad(second);
    throw body;
} catch (e) {
    if (e instanceof SuppressedError) {
        console.log(e.name, e.error === first);
        const inner = e.suppressed;
        if (inner instanceof SuppressedError) console.log(inner.error === second, inner.suppressed === body);
    }
}
//= SuppressedError true
//= true true

//# alone using, files dispose at the end of their own construction
import { Resource } from "./lib.ts";
await using main = new Resource("main");
console.log("ready");
//@ lib.ts
class Resource {
    constructor(public name: string) {}
    [Symbol.dispose](): void { console.log("dispose", this.name); }
}
using file = new Resource('lib'); export { Resource };
//= dispose lib
//= ready
//= dispose main

//# using, generator registers only after its initializer resumes
class Resource {
    constructor(public name: string) {}
    [Symbol.dispose](): void { console.log("dispose", this.name); }
}
function* g(): Generator<number, void, Resource> {
    using a = new Resource("first"), b = yield 1;
    yield 2;
}
const early = g();
early.next();
early.return(undefined);
const later = g();
later.next();
later.next(new Resource("second"));
later.return(undefined);
//= dispose first
//= dispose second
//= dispose first

//# using, labelled continue awaits each iteration
async function work(): Promise<void> {
    outer: for (await using x of [
        { async [Symbol.asyncDispose]() { console.log("first"); } },
        { async [Symbol.asyncDispose]() { console.log("second"); } }
    ]) {
        for (const n of [1]) {
            using y = { [Symbol.dispose]() { console.log("inner"); } };
            continue outer;
        }
    }
}
await work();
//= inner
//= first
//= inner
//= second

//# using, loop heads clean up on continue and break
class Resource {
    constructor(public name: string) {}
    [Symbol.dispose](): void { console.log("dispose", this.name); }
}
let i = 0;
for (using outer = new Resource("loop"); i < 2; i++) {
    for (using item of [new Resource("a"), new Resource("b")]) {
        if (item.name === "a") continue;
        break;
    }
    if (i === 0) continue;
    break;
}
//= dispose a
//= dispose b
//= dispose a
//= dispose b
//= dispose loop

//# alone using, optional async method uses actual presence
class Resource {
    constructor(public name: string) {}
    [Symbol.dispose](): void { console.log("dispose", this.name); }
}
class Maybe extends Resource { [Symbol.asyncDispose]?(): Promise<void>; }
class Present extends Maybe {
    override async [Symbol.asyncDispose](): Promise<void> { console.log("async"); }
}
async function work(x: Maybe): Promise<void> { await using a = x; }
await work(new Maybe("fallback"));
await work(new Present("preferred"));
//= dispose fallback
//= async

//# alone using, return adopts after disposal and return await joins inside
class Resource {
    constructor(public name: string) {}
    [Symbol.dispose](): void { console.log("dispose", this.name); }
}
async function child(): Promise<number> { console.log("child"); await Promise.resolve(); console.log("child ends"); return 7; }
async function run(join: boolean): Promise<number> {
    using a = new Resource("scope");
    if (join) return await child();
    return child();
}
console.log(await run(false), await run(true));
//= child
//= dispose scope
//= child ends
//= child
//= child ends
//= dispose scope
//= 7 7

//# using, suppressed error is the shared error subclass
const cause = new Error("first");
const e = new SuppressedError(7, cause, "combined");
console.log(e instanceof Error, e instanceof SuppressedError, e.name, e.message,
    e.error === 7, e.suppressed === cause);
//= true true SuppressedError combined true true

//# level 3 well known iterator, annotated iterator results preserve omitted done and exhaustion
class Cursor {
    n = 0;
    next(): IteratorResult<number> {
        this.n++;
        console.log("next", this.n);
        if (this.n < 2) return { value: 3 };
        return { done: true, value: 99 };
    }
}
class Source { [Symbol.iterator]() { return new Cursor(); } }
const [a, b = 5, ...rest] = new Source();
console.log(a, b, rest.length);
//= next 1
//= next 2
//= 3 5 0

//# well known iterator, closing a narrowed cursor uses the actual object
interface Step { done: boolean; value: number }
interface Narrow { next(): Step }
class Cursor {
    next(): Step { return { done: false, value: 7 }; }
    return(): Step { console.log("closed"); return { done: true, value: 0 }; }
}
class Values { [Symbol.iterator](): Narrow { return new Cursor(); } }
function first(): number { for (const n of new Values()) return n; return 0; }
console.log(first());
//= closed
//= 7

//# well known iterator, closing preserves the pending exception
class Cursor {
    next() { return { done: false, value: 1 }; }
    return() { console.log("close"); if (1 < 2) throw new Error("cleanup"); return { done: true, value: 0 }; }
}
const source = { [Symbol.iterator]() { return new Cursor(); } };
try { for (const n of source) { throw new Error("body"); } }
catch (e) { if (e instanceof Error) console.log(e.message); }
try { for (const n of source) break; }
catch (e) { if (e instanceof Error) console.log(e.message); }
//= close
//= body
//= close
//= cleanup

//# well known iterator, collections and delegation consume each step in order
class Numbers {
    *[Symbol.iterator]() { yield 4; yield 4; yield 8; return 17; }
}
class Pairs {
    *[Symbol.iterator](): Generator<[number, number], void, unknown> {
        const p: [number, number] = [1, 4];
        yield p;
        p[0] = 2;
        p[1] = 8;
        yield p;
    }
}
function* delegate() { const result = yield* new Numbers(); console.log(result); }
const set = new Set<number>(new Numbers());
const map = new Map<number, number>(new Pairs());
console.log(set.size, map.get(1), map.get(2));
console.log([...delegate()].join(","));
//= 2 4 8
//= 17
//= 4,4,8

//# well known iterator, delegation forwards next throw and return arguments
interface Step { done: boolean; value: number }
class Cursor {
    next(n?: number): Step { return { done: false, value: n ?? 1 }; }
    return(n?: number): Step { return { done: false, value: n ?? 0 }; }
    throw(e: unknown): Step { return { done: true, value: e instanceof Error ? 42 : 0 }; }
}
class Source { [Symbol.iterator]() { return new Cursor(); } }
function* run(): Generator<number, number, number> {
    const result = yield* new Source();
    return typeof result === "number" ? result : 0;
}
const g = run();
console.log(g.next().value);
console.log(g.next(9).value);
console.log(g.return(17).value);
console.log(g.throw(new Error("x")).value);
//= 1
//= 9
//= 17
//= 42

//# well known iterator, explicit iterable and iterator use the library result
class Cursor {
    n = 0;
    next(): IteratorResult<number> { this.n++; return this.n < 3 ? { value: this.n } : { done: true, value: 0 }; }
    return(): IteratorResult<number> { console.log("closed"); return { done: true, value: 0 }; }
}
class Source { [Symbol.iterator](): Iterator<number> { return new Cursor(); } }
function first(s: Iterable<number>): void { for (const n of s) { console.log(n); break; } }
first(new Source());
//= 1
//= closed

//# well known iterator, labelled continue and step faults do not close
class Cursor {
    n = 0;
    next() { this.n++; return { done: this.n === 3, value: this.n }; }
    return() { console.log("closed"); return { done: true, value: 0 }; }
}
const source = { [Symbol.iterator]() { return new Cursor(); } };
outer: for (const n of source) { console.log(n); if (n === 1) continue outer; break outer; }
class BadStep { done = false; get value(): number { throw new Error("value"); } }
const bad = { [Symbol.iterator]() { return {
    next() { return new BadStep(); },
    return() { console.log("unexpected"); return { done: true, value: 0 }; }
}; } };
try { for (const n of bad) console.log(n); }
catch (e) { if (e instanceof Error) console.log(e.message); }
//= 1
//= 2
//= closed
//= value

//# well known iterator, length mapper checks for a hidden iterator
interface Sized { [i: number]: unknown; length: number }
function map(x: Sized): number[] { return Array.from(x, (_, i) => i + 10); }console.log(map({ length: 2 }).join(','));
//= 10,11

//# Array.from uses the iterator before length.
interface Sized { readonly [i: number]: unknown; length: number }
function map(x: Sized): number[] { return Array.from(x, (_, i) => i + 10); }const x = { length: 2, *[Symbol.iterator]() { yield 5; } };
console.log(map(x).join(","));
//= 10

//# level 4 a length-only parameter reads numbered entries as it reaches them
const x = { length: 2, 0: 11, 1: 22 };
function copy(source: { length: number }): unknown[] {
    return Array.from(source, (item, i) => { x[1] = 37; x.length = 1; return item; });
}
console.log(copy(x).join());
//= 11,37

//# level 4 Array.from copies the items of a length view without a callback
function copy(source: { length: number }) { return Array.from(source); }
const x = { length: 2, 0: 11, 1: 22 };
console.log(copy(x).join(), copy([1, 2, 3]).join());
//= 11,22 1,2,3

//# level 4 Array.from acquires an iterator once and ignores length
class Input {
    get length(): number { console.log("length"); return 2; }
    *[Symbol.iterator](): Generator<number> { console.log("open"); yield 5; yield 9; }
}
function copy(source: { get length(): number; }) {
    return Array.from(source, (item, i) => { console.log("at", i); return item; });
}
console.log(copy(new Input()).join());
//= open
//= at 0
//= at 1
//= 5,9

//# level 4 Array.from uses the hidden iterator of an imported class view
import { make } from "Parts/collection.ts";
console.log(Array.from(make(), (_, i) => i).join());
//@ Parts/collection.ts
class Items { length = 4; *[Symbol.iterator]() { yield 5; yield 6; } }
export function make(): { length: number } { return new Items(); }
//= 0,1

//# level 4 the iterator does not license writes through an unmentioned numeric index
interface Sized { [i: number]: unknown; length: number }
function map(x: Sized): number[] { return Array.from(x, (_, i) => i + 10); }
const x = { length: 2, *[Symbol.iterator]() { yield 5; } };
console.log(map(x).join(","));
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is '{ length: number; [Symbol.iterator](): Generator<number, void, unknown>; }' and the destination is 'Sized'. Expose a readonly view or copy the fields.

//# well known iterator, yield star closes a delegate without throw
interface Step { done: boolean; value: number }
class Cursor {
    next(): Step { return { done: false, value: 7 }; }
    return(): Step { console.log("closed"); return { done: true, value: 31 }; }
}
class Range { [Symbol.iterator]() { return new Cursor(); } }
function* run(): Generator<number, number, unknown> {
    const result = yield* new Range();
    return typeof result === "number" ? result : 0;
}
const a = run();
console.log(a.next().value, a.return(12).value);
const b = run();
console.log(b.next().value);
try { b.throw(new Error("x")); } catch (e) { console.log(e instanceof TypeError); }
//= closed
//= 7 31
//= 7
//= closed
//= true

//# level 4 compile an unused overload set requires no executable body
interface F { (n: string): number; (...n: number[]): number } function f(x: F) {}

//# level 4 compile a callable interface can also declare fields
interface F { (): number; x: number } function f(x: F) {}

//# A template substitution accepts an object whose type explicitly declares `toString(): string`.
class P { toString(): string { return "P"; } }
console.log(`p = ${new P()}`);
//= p = P

//# A leading UTF-8 byte-order mark is optional
﻿console.log(1);
//= 1

//# level 4 a catch receives a thrown string
try { throw "boom"; } catch (e) { console.log(e); }
//= boom

//# Throw an `Error` or another class object.
class Mine { constructor(readonly n: number) {} }
try { throw new Mine(7); } catch (e) { if (e instanceof Mine) console.log(e.n); }
//= 7

//# level 4 A base computed by a call (extends mixin(Base))
class Base {} function make() { return { Base }; } class D extends make().Base {}
//! Choosing a base class at run time is not in Caldril at level 4. Extend a named class or a const alias of it.

//# level 4 A base computed by a call (extends mixin(Base))
class A { n = 1; }
function mixin(b: typeof A): typeof A { return b; }
class B extends mixin(A) { }
console.log(new B().n);
//! Choosing a base class at run time is not in Caldril at level 4. Extend a named class or a const alias of it.

//# A method belongs to its class or interface and is not replaced on one object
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
const result = register(token, () => ({ send: (to) => "to " + to }));
result.send = (to) => to;
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. The source type is 'Token<Mailer>' and the destination is 'Token<{ send: (to: string) => string; }>' at 'value.send'. Call it on its receiver inside an arrow function.

//# A method belongs to its class or interface and is not replaced on one object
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
const result = register(token, () => ({ send: (to) => "to " + to }));
result['send'] = (to) => to;
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. The source type is 'Token<Mailer>' and the destination is 'Token<{ send: (to: string) => string; }>' at 'value.send'. Call it on its receiver inside an arrow function.

//# A method belongs to its class or interface and is not replaced on one object
class Counter { add(n: number): number { return n; } }
const c = new Counter();
c.add = (n: number): number => n + 1;
console.log(c.add(1));
//! Replacing a method at run time is not in Caldril at level 4. Pass the replacement as a callback.

//# A method belongs to its class or interface and is not replaced on one object
class A { static f(): number { return 1; } }
A.f = () => { console.log("x"); return 2; };
console.log(A.f());
//! Replacing a method at run time is not in Caldril at level 4. Pass the replacement as a callback.

//# A method belongs to its class or interface and is not replaced on one object
class C<T> { f(x: T) { return x; } } const c = new C<number>(); c.f = n => n;
//! Replacing a method at run time is not in Caldril at level 4. Pass the replacement as a callback.

//# A method belongs to its class or interface and is not replaced on one object
class A { m(): number { return 1; } } const a = new A(); [a.m] = [(): number => 2];
//! Replacing a method at run time is not in Caldril at level 4. Pass the replacement as a callback.

//# level 4 A method belongs to its class or interface and is not replaced on one object
(globalThis.Math as Math).abs = x => x;
//! Replacing a method at run time is not in Caldril at level 4. Pass the replacement as a callback.

//# a parenthesized … base class
class Gear { n = 1; }
class Small extends (Gear) {}
console.log(new Small().n);
//= 1

//# level 2 Refused for defining a class inside a function — a base class in parentheses, of every kind
class A { x = 1; m(): string { return "a"; } } class B extends (A) { y = 2; override m(): string { return super.m() + "b"; } } console.log(new B().m(), new B() instanceof A);
class G<T> { constructor(readonly v: T) {} } class H extends (G)<number> { z = this.v + 1; } console.log(new H(4).z);
class E1 extends (Error) { code = 3; } try { throw new E1("bad"); } catch (e) { if (e instanceof E1) console.log(e.message, e.code); }
class C extends ((B)) { static s = 1; } console.log(new C().y, C.s);
function f(): number { class L extends (A) { q = 5; } return new L().q + new L().x; } console.log(f());
namespace N { export class P { p = 7; } } class Q extends (N.P) {} console.log(new Q().p);
const X = class extends (A) { w = 8; }; console.log(new X().w);
abstract class Ab { abstract t(): number; } class Im extends (Ab) { t(): number { return 9; } } console.log(new Im().t());
const K = A; class M extends (K) {} console.log(new M().x);
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# parentheses do not make a base class out of an expression
class A { x = 1; } const m = { A }; namespace N { export class C { x = 1; } }
class B extends (m.A) {}
class D extends (N["C"]) {}
//! Choosing a base class at run time is not in Caldril at level 4. Extend a named class or a const alias of it.
//! Choosing a base class at run time is not in Caldril at level 4. Extend a named class or a const alias of it.

//# gap sweep expressions, small forms are lowered
declare interface Named { name: string }
class Box { size = 3; }
console.log("a\x41\u00e9\u{1F600}\uD83D\uDE00|tab\tend|q\"q\\");
const words = ["pear", "Apple", "fig", "apple"];
words.sort((a, b) => a < b ? -1 : a > b ? 1 : 0);
console.log(`${words.join(",")} ${"a" <= "a"} ${"b" >= "c"} ${"é" > "z"}`);
const p = { name: "p" } satisfies Named;
console.log(p.name);
const n = 4;
console.log(+n, -+n);
const box = new Box;
console.log(box.size);
let x = 1;
(x) = 5;
console.log(x);
//= aAé😀😀|tab	end|q"q\
//= Apple,apple,fig,pear true false true
//= p
//= 4 -4
//= 3
//= 5

//# `class`: fields
class C { a = 1; b: number = 2; }
const c = new C();
console.log(c.a, c.b);
//= 1 2

//# methods
class C { add(a: number, b: number): number { return a + b; } }
console.log(new C().add(1, 2));
//= 3

//# level 2 Refused for declaring getters or setters in object literals — a getter and a setter of an object literal, with `this`
const o = { first: "a", last: "b", get full(): string { return this.first + this.last; }, set full(v: string) { this.first = v; } };
console.log(o.full);
o.full = "z";
o.full += "!";
console.log(o.full, o.first);
const later = { v: 1, get read() { return () => this.v; } };
const { read } = later;
later.v = 4;
console.log(read());
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# level 2 Refused for declaring getters or setters in object literals — an accessor of an object literal uses the variables around it
let n = 0;
const c = { get next() { return ++n; } };
console.log(c.next, c.next, n);
function early() { const o = { get v() { return late(); } }; function late() { return 4; } return o.v; }
console.log(early());
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# a member with a getter alone is readonly
const o = { get x() { return 1; } };
o.x = 2;
//! TS2540

//# level 2 Refused for declaring getters or setters in object literals — the names of accessors
const K = "kk";
const o = { get "a b"() { return 1; }, get 5() { return 2; }, get [K]() { return 3; } };
console.log(o["a b"], o[5], o.kk);
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# level 2 Refused for declaring getters or setters in object literals — an object with accessors where an interface is expected
interface P { x: number; readonly y: string }
interface Q { readonly x: number | string }
let log = "";
function make(k: number): P { let h = k; return { get x() { log += "r"; return h; }, set x(v) { log += "w"; h = v; }, get y() { return "y" + h; } }; }
const p = make(2);
p.x = p.x * 3;
p.x++;
console.log(p.x, p.y, log);
const q: Q = p;
console.log(q.x);
class K { get x() { return 1; } }
const all: Q[] = [new K(), { x: 5 }, { get x() { return "s"; } }];
console.log(all.map(o => o.x).join());
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'K' and the destination is 'Q' at 'x'. Declare the accessor in the exposed type.
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# level 2 Refused for declaring getters or setters in object literals — optional members that are accessors
interface O { x?: number; readonly z?: number }
let held: number | undefined = undefined;
let reads = 0;
const o: O = { get x(): number | undefined { reads++; return held; }, set x(v: number | undefined) { held = v; }, get z() { return 9; } };
console.log("x" in o, "z" in o, reads);
o.x = 3;
console.log(o.x, o.z);
o.x = undefined;
console.log("x" in o, o.x === undefined);
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# level 2 Refused for declaring getters or setters in object literals — a pair with different types, where an interface gives the member one
interface N { x: number }
let store = 0;
const n: N = { get x(): number { return store; }, set x(v: number | string) { store = typeof v === "string" ? v.length : v; } };
n.x = 4;
n.x += 1;
console.log(n.x);
interface W { x: number | string }
let kept = "";
const w: W = { get x(): number { return kept.length; }, set x(v: number | string) { kept = `${v}`; } };
const read = (o: W) => o.x;
w.x = "abc";
console.log(read(w));
w.x = 12;
console.log(read(w));
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# level 4 a setter that does not take what the interface lets be written
interface W { x: number | string }
const w: W = { get x(): number { return 1; }, set x(v: number) { console.log(v); } };
//! Declaring getters or setters in object literals is not in Caldril at level 4. Use a class getter or an explicit method.

//# level 2 Refused for declaring getters or setters in object literals — a getter that gives an array of another element type
const a: number[] = [1];
const o: { readonly a: readonly (number | string)[] } = { get a() { return a; } };
a.push(2);
console.log(o.a.join(), o.a[1] === 2);
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# level 4 a getter alone where the member is writable
const o: { x: number } = { get x() { return 1; } };
//! Declaring getters or setters in object literals is not in Caldril at level 4. Use a class getter or an explicit method.

//# level 2 Refused for declaring getters or setters in object literals — accessors in generic code
interface Cell<T> { value: T; readonly twice: T[] }
function cell<T>(v: T): Cell<T> { let h = v; return { get value() { return h; }, set value(x) { h = x; }, get twice() { return [h, h]; } }; }
const a = cell(3);
a.value = a.value + 1;
console.log(a.value, a.twice.join());
const b = cell("s");
b.value += "t";
console.log(b.value, b.twice.join());
function own<T>(v: T) { return { v, get same() { return this.v; } }; }
console.log(own(4).same + 1, own("k").same + "!");
class Box<T> { constructor(public v: T) {} view() { const self = this; return { get v(): T { return self.v; }, set v(x: T) { self.v = x; } }; } }
const box = new Box(5);
box.view().v = 6;
console.log(box.v);
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# level 2 Refused for declaring getters or setters in object literals — accessors made in a loop
const all: { readonly i: number; readonly square: number }[] = [];
for (let i = 0; i < 4; i++) all.push({ i, get square() { return i * this.i; } });
console.log(all.map(o => o.square).join());
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# level 2 Refused for declaring getters or setters in object literals — accessors in a union of objects
type U = { kind: "a"; readonly v: number } | { kind: "b"; readonly w: string };
const both: U[] = [{ kind: "a", get v() { return 3; } }, { kind: "b", get w() { return "w"; } }];
for (const u of both) console.log(u.kind === "a" ? u.v : u.w);
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# level 2 Refused for declaring getters or setters in object literals — a spread, a rest, a pattern and JSON read a getter's value once
let n = 0;
const o = { a: 1, get x() { return ++n; } };
const copy = { ...o };
copy.x += 10;
console.log(copy.x, copy.x, n);
console.log({ ...o, x: 100 }.x, n);
const { a, ...rest } = o;
console.log(a, rest.x, rest.x, n);
const { x } = o;
console.log(x, n);
let y = 0;
({ x: y } = o);
console.log(y, n);
console.log(JSON.stringify(o), n);
console.log(JSON.stringify({ k: 1, get z() { return ++n; } }), n);
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# level 2 Refused for declaring getters or setters in object literals — JSON writes a pair of accessors once, at its first place, and leaves out an absent value
const o = { b: 1, set c(v: number) { this.b = v; }, a: 2, get c() { return this.b; }, get none(): string | undefined { return undefined; } };
console.log(JSON.stringify(o));
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# level 2 Refused for declaring getters or setters in object literals — a pattern's default and nested pattern over accessors
let reads = 0;
const o = { get inner() { reads++; return { q: 1, r: [1, 2] }; }, get opt(): number | undefined { reads++; return undefined; } };
const { inner: { q, r: [, second] }, opt = 9 } = o;
console.log(q, second, opt, reads);
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# level 2 Refused for declaring getters or setters in object literals — accessors after a spread
const o = { ...{ q: 1, p: 0 }, get p(): number { return this.q + 1; }, set p(v) { this.q = v; } };
o.p = 8;
console.log(o.p, o.q);
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# level 2 Refused for declaring getters or setters in object literals — an accessor that a later spread replaces
const more = { x: 3 };
const o = { get x() { return 1; }, ...more };
console.log(o.x);
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# level 2 Refused for declaring getters or setters in object literals — an accessor that a later spread's object replaces, which its type does not say
const both = { x: 1, y: "s" };
const named: { y: string } = both;
const o = { get x() { return 9; }, ...named };
console.log(o.x);
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# level 2 Refused for declaring getters or setters in object literals — a value tested at one read of an accessor is not known at the next
let n = 0;
const o = { get x(): string | undefined { return n++ === 0 ? "one" : undefined; } };
if (o.x !== undefined) console.log(o.x.length);
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# level 2 Refused for declaring getters or setters in object literals — a read of an accessor can change a variable
let v: string | undefined = "b";
const o = { get x() { v = undefined; return 1; } };
if (v !== undefined) {
    const { x } = o;
    console.log(v.length);
}
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# level 2 Refused for declaring getters or setters in object literals — what a getter of an object literal throws
const o = { get v(): number { throw new Error("boom"); } };
try { o.v; } catch (e) { if (e instanceof Error) console.log(e.message); }
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# level 2 Refused for declaring getters or setters in object literals — a value written to an accessor is the member's type at the next read, as with a class
interface W { x: number | string }
const w: W = { get x(): number { return 3; }, set x(v: number | string) {} };
w.x = "abc";
console.log(w.x);
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# level 4 an accessor in a dictionary
const d: Record<string, number> = { get x() { return 1; } };
//! Declaring getters or setters in object literals is not in Caldril at level 4. Use a class getter or an explicit method.

//# level 4 an accessor for a method of an interface
interface M { m(): number }
const o: M = { get m() { return () => 1; } };
//! Declaring getters or setters in object literals is not in Caldril at level 4. Use a class getter or an explicit method.

//# level 4 `super` in an accessor of an object literal
const o = { get x() { return super.toString(); } };
//! Declaring getters or setters in object literals is not in Caldril at level 4. Use a class getter or an explicit method.
//! Using a value of type `any` without narrowing it is not in Caldril at level 4. Give the value a concrete type or narrow it from unknown before use.

//# level 2 Refused for declaring getters or setters in object literals — an object with accessors from another file
import { counter } from "./counter";
counter.n += 2;
console.log(counter.n, counter.twice);
//@ counter.ts
let held = 1;
export const counter = { get n() { return held; }, set n(v) { held = v; }, get twice() { return this.n * 2; } };
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# level 2 Refused for declaring getters or setters in object literals — an object with accessors from another project
import { counter, make } from "Lib/lib.ts";
counter.n += 2;
console.log(counter.n, counter.twice);
const { n } = counter;
const copy = { ...counter };
console.log(n, copy.twice, JSON.stringify({ n: counter.n }));
const c = make("a");
c.value += "b";
console.log(c.value);
//@ Lib/lib.ts
let held = 1;
export const counter = { get n() { return held; }, set n(v) { held = v; }, get twice() { return this.n * 2; } };
export function make<T>(v: T): { value: T } { let h = v; return { get value() { return h; }, set value(x) { h = x; } }; }
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# alone decorators
function mark(target: unknown, context: unknown): void {}
@mark class C { n = 1; }
console.log(new C().n);
//! Applying a decorator is not in Caldril at level 4. Write the call in the method or use a table for registration.

//# level 4 a base computed by a call (`extends mixin(Base)`)
class Base { n = 1; }
function mixin(b: typeof Base): typeof Base { return b; }
class C extends mixin(Base) {}
console.log(new C().n);
//! Choosing a base class at run time is not in Caldril at level 4. Extend a named class or a const alias of it.

//# assigning to a method (`o.m = f`
class C { m(): number { return 1; } }
const o = new C();
o.m = () => 2;
console.log(o.m());
//! Replacing a method at run time is not in Caldril at level 4. Pass the replacement as a callback.

//# delete, except of a dictionary's key
const m: Record<'a' | 'b', number | undefined> = { a: 1, b: 2 }; delete m['a'];
//! Deleting a property with `delete` is not in Caldril at level 4. Use a Map with delete or assign undefined to an optional slot.

//# Object literals as fixed-shape objects
const o = { a: 1, b: "b" };
console.log(o.a, o.b);
//= 1 b

//# indexing by a closed set of property names (below)
const o = { a: 1, b: 2 };
const keys: ("a" | "b")[] = ["a", "b"];
console.log(o[keys[0]], o[keys[1]]);
//= 1 2

//# level 4 typeof selects a callable or a record
const v: { name: string } | (() => string) = Math.max(1, 2) > 1 ? { name: 'a' } : () => 'b'; console.log(typeof v === 'function' ? v() : v.name);
//= a

//# level 4 A call of a value of the type Function
function f(cb?: Function) { cb?.(); } f();
//! = Caldril cannot yet compile a call without a function signature. Write a function with the exact parameter and return types required here and call the original inside it.

//# writing a static field through a subclass preserves the declaring class's value
class A { static n = 1; } class B extends A {} B.n = 2;
console.log(A.n, B.n);
//= 1 2

//# functions as property bags (fn.x = 1)
function f() {} interface WithField { (): void; x: number; } const g: WithField = f;
//! TS2741

//# level 4 what a function carries as an object
class C { m() {} } function f(a: number) { return a; } const r = f.bind(null, 1);
//! = Caldril cannot yet compile `CallableFunction.bind`. Write a function with the exact parameter and return types required here and call the original inside it.

//# the name of a method
class C { m() {} } console.log(new C().m.name);
//= m

//# level 4 a binding pattern reads the arity of a function
function f(a: number) { return a; } const { length: n } = f; console.log(n);
//= 1

//# level 4 an assignment pattern reads a function name
function f(a: number) { return a; } let n = ''; ({ name: n } = f); console.log(n);
//= f

//# level 3 A trap terminates the affected isolate, skipping every `catch` and `finally` on the way.
const xs = [1];
let i = 5;
try { console.log(xs[i]); } catch (e) { console.log("caught"); } finally { console.log("finally"); }
console.log("after");
//^ trap InvalidArray: main.ts:3:19: InRange

//# Functions
function add(a: number, b: number): number { return a + b; }
console.log(add(1, 2));
//= 3

//# arrow functions
const add = (a: number, b: number): number => a + b;
console.log(add(1, 2));
//= 3

//# level 4 Functions as property bags (`fn.x = 1`)
function fn(): number { return 1; }
fn.x = 1;
console.log(fn());
//! = Caldril cannot yet compile a member of a Function. Write a function with the exact parameter and return types required here and call the original inside it.

//# level 4 `call`
function f(n: number): number { return n; }
console.log(f.call(undefined, 1));
//! = Caldril cannot yet compile `CallableFunction.call`. Write a function with the exact parameter and return types required here and call the original inside it.

//# level 4 compile the compiler checks an uncalled function taking Function
function run(f: Function): void { f(); }

//# `arguments`
function f(): string { return typeof arguments; }
console.log(f());
//! The implicit `arguments` object is not in Caldril at level 4. Declare a rest parameter.

//# level 4 `new.target`
class C { made: boolean; constructor() { this.made = new.target === C; } }
console.log(new C().made);
//! = Caldril cannot yet compile `new.target`. Split the expression into explicitly typed local variables and perform each operation separately.

//# A variable, parameter, field, result, member or expression whose type the compiler cannot represent is refused where it is declared or used
class A{static x=1;} class B extends A{static f=function(){return super.x;};}
//! TS2660

//# an interface with a class's name
class A{} interface A{x:number} console.log(new A().x);
//! interface-class-merge

//# declare on a value
declare const n: Record<string, number>; const d: Readonly<Record<string, string>> = n;
//! TS2322

//# declare on a value
declare const a: boolean;
declare const b: () => number;
const f = a ? (b) : c => (d) : e => f;
//! TS7022
//! TS7006
//! TS2304
//! TS2304
//! TS7006
//! TS7024

//# level 4 declare on a value
declare const token: unique symbol; type M = { [K in 'a' as typeof token]: number }; function f(x: M) {}
//! Using unbound 'token' is not in Caldril at level 4. Supply an implementation or import a declared binding.

//# line break not permitted here
throw
a;
//! TS1142
//! TS2304
//! TS7027

//# string literal expected
namespace N{export * from A;}
//! TS1141

//# super calls are not permitted outside constructors or in nested functions inside constructors
class A{} class B extends A{m(){super();}}
//! TS2337

//# level 4 a super getter can return a function to call
class A{get m(){return ()=>1;}} class B extends A{f(){return super.m();}}
console.log(new B().f());
//= 1

//# var (scoped to its whole function, hoisted, declarable twice)
var x = 1; console.log(x); var y = 1; console.log(y);
//! A var declaration is not in Caldril at level 4. Use let or const and declare the binding before its first use.
//! A var declaration is not in Caldril at level 4. Use let or const and declare the binding before its first use.

//# `let`, `const`
let a = 1;
const b = 2;
a = a + b;
console.log(a);
//= 3

//# `using`
{
  using r = { [Symbol.dispose]() { console.log("disposed"); } };
  console.log("body");
}
//= body
//= disposed

//# level 4 `declare` on a value
declare const a: number;
console.log(a);
//! Using unbound 'a' is not in Caldril at level 4. Supply an implementation or import a declared binding.

//# level 4 invalid escapes in a template piece
function tag(s: TemplateStringsArray) { return s[0]; }
tag`\xZZ`;
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.

//# Untagged template literals
console.log(`a${1}b`);
//= a1b

//# tagged calls
function tag(pieces: TemplateStringsArray, n: number): string { return `${pieces.join("|")} ${n}`; }
console.log(tag`a${1}b`);
//= a|b 1

//# level 4 Invalid escapes in a template piece
function tag(pieces: TemplateStringsArray): number { return pieces.length; }
console.log(tag`\unicode`);
//! = Caldril cannot yet compile an undefined cooked template piece. Use a valid escape or escape the backslash in the template.

//# the library's `RangeError`, `SyntaxError` and `TypeError`) are caught as usual
try { (1).toFixed(200); } catch (e) { if (e instanceof RangeError) console.log("RangeError"); }
try { JSON.parse("{"); } catch (e) { if (e instanceof SyntaxError) console.log("SyntaxError"); }
const none: number[] = [];
try { none.reduce((a, b) => a + b); } catch (e) { if (e instanceof TypeError) console.log("TypeError"); } finally { console.log("finally"); }
//= RangeError
//= SyntaxError
//= TypeError
//= finally

//# Spread…where the shape is static
const o = { a: 1 };
const p = { ...o, b: 2 };
console.log(p.a, p.b);
const xs = [1, 2];
console.log([0, ...xs].join(","));
//= 1 2
//= 0,1,2

//# level 4 a dictionary spread keeps the explicitly added member
const d: Record<string, number> = { a: 1 };
const o = { ...d, b: 2 };
console.log(o.b);
//= 2

//# level 4 spreading a value whose type has methods
class C { n = 1; m(): number { return 1; } }
const o = { ...new C() };
console.log(o.n);
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 3 well known iterator, generator method supplies the protocol
class Numbers {
    start = 4;
    *[Symbol.iterator]() {
        try { yield this.start; yield this.start + 1; }
        finally { console.log("closed"); }
    }
}
const source = new Numbers();
for (const n of source) { console.log(n); break; }
console.log([...source].join(","));
const [first] = source;
console.log(first);
console.log(source[Symbol.iterator]().next().value);
const literal = { *[Symbol.iterator]() { yield 6; } };
console.log([...literal].join(","));
//= 4
//= closed
//= closed
//= 4,5
//= closed
//= 4
//= 4
//= 6

//# File-scope unique symbol constants
const key: unique symbol = Symbol("key");
const o = { [key]: 1 };
console.log(o[key]);
//= 1

//# statically resolved symbol-keyed members
const key = Symbol("key");
class C { [key](): number { return 2; } }
console.log(new C()[key]());
//= 2

//# level 4 Open or reflected symbol keys.
function f(k: symbol): number { const o = { [k]: 1 }; return 1; }
console.log(f(Symbol("k")));
//! = Caldril cannot yet compile a symbol property absent from the declared object type. Use a declared symbol constant or a named text property.

//# Unions, including of primitives (`number | string`), narrowed by `typeof`
function f(v: number | string): number { return typeof v === "string" ? v.length : v; }
console.log(f("abc"), f(2));
//= 3 2

//# `instanceof`
class A { a = 1; }
class B { b = 2; }
function f(v: A | B): number { return v instanceof A ? v.a : v.b; }
console.log(f(new A()), f(new B()));
//= 1 2

//# `async`/`await`
async function f(): Promise<number> { return 1; }
console.log(await f() + 1);
//= 2

//# `Promise` as a task type
async function f(): Promise<number> { return 1; }
const p: Promise<number> = f();
console.log(await p);
//= 1

//# A let, const or function declared directly in a case clause used in another clause
function k(n: number): number { switch (n) { case 0: const z = 1; return z; default: { const f = (): number => z; return f(); } } }
//! case-clause-declaration

//# A let, const or function declared directly in a case clause used in another clause
function g(k: number): number { switch (k) { case 0: const [x] = [3]; return x!; case 1: const f = () => x; return f() ?? 8; default: return 0; } } console.log(g(1));
//! case-clause-declaration

//# for…of iterates arrays, strings, Map, Set, generator objects and represented user iterables, and no other primitive
const n: number = 1; for (const x of n) { console.log(x); }
//! TS2488

//# level 4 return, break or continue out of a finally (it would override the pending completion)
for (let i = 0; i < 1; i++) { try { } finally { continue; } }
//! = Caldril cannot yet compile a jump from finally. Save the result in a local variable and leave the loop after the finally block.

//# level 4 a string can cross a call as an exception
function fail(): never { throw "text"; }
try { fail(); } catch (e) { console.log(e); }
//= text

//# level 4 a thrown function keeps its identity
const f = (): number => 1; try { throw f; } catch (e) { console.log(e === f); }
//= true

//# level 4 a thrown null stays null
class S {} function f(s: S | null): void { throw s; } try { f(null); } catch (e) { console.log(e === null); }
//= true

//# `for`
for (let i = 0; i < 2; i++) console.log(i);
//= 0
//= 1

//# `for…of` over arrays
for (const n of [1, 2]) console.log(n);
//= 1
//= 2

//# level 4 `return`…out of a `finally`
function f(): number { try { return 1; } finally { return 2; } }
console.log(f());
//! = Caldril cannot yet compile a jump from finally. Save the result in a local variable and leave the loop after the finally block.

//# a `let`…declared directly in a `case` clause used in another clause
function f(n: number): void {
  switch (n) {
    case 1: let a: number; a = 1; console.log(a); break;
    case 2: a = 2; console.log(a); break;
  }
}
f(2);
//! case-clause-declaration
//! case-clause-declaration

//# `const`…declared directly in a `case` clause used in another clause
function f(n: number): void {
  switch (n) {
    case 1: const a = 1; console.log(a); break;
    case 2: console.log(() => a); break;
  }
}
f(1);
//! case-clause-declaration

//# A thrown string reaches catch.
function fail(v: Error | string): void { throw v; }
try { fail("text"); } catch { console.log("caught"); }
//= caught

//# ES modules over listed project files
import { a } from "./a.ts";
import b from "./b.ts";
console.log(a, b());
//@ a.ts
export const a = 1;
//@ b.ts
export default function b(): number { return 2; }
//= 1 2

//# the TypeScript runtime library
import { write } from "caldril:console";
write("a\n");
//= a

//# level 4 an import alias resolves a nested namespace
namespace N { export namespace M { export const n = 1; } }
import x = N.M;
console.log(x.n);
//= 1

//# dynamic `import()`
const a = await import("./a.ts");
console.log(1);
//@ a.ts
export const n = 1;
//! Dynamic import with `import()` is not in Caldril at level 4. Use a static import declaration.

//# `declare module` augmentation
import { A } from "./a.ts";
declare module "./a.ts" { interface A { b?: number } }
const a: A = { a: 1 };
console.log(a.a);
//@ a.ts
export interface A { a: number }
//! Adding members with 'declare module' is not in Caldril at level 4. Define and export the members in the module itself.

//# level 4 a triple-slash comment beside an included file introduces no executable statement
/// <reference path="./a.ts" />
console.log(1);
//@ a.ts
export const n = 1;
//= 1

//# An instance of a class or an object literal: each keeps its own members, and what the literal leaves out is undefined
class Dog { name = "d"; age?: number; readonly legs: number = 4; speak(): string { return this.name + "!"; } get tag(): string { return "t" + this.name; } }
function f(b: boolean): void {
    const x = b ? new Dog() : { name: "l", legs: 3, tag: "q", speak() { return "lit"; } };
    console.log(x.name, x.age, x.legs, x.speak(), x.tag, x instanceof Dog); x.name = "w"; x.age = 2; console.log(x.name, x.age, x.speak());
    if (x instanceof Dog) console.log("dog", x.tag); else console.log("literal", x.tag);
}
f(true); f(false);
//= d undefined 4 d! td true
//= w 2 w!
//= dog tw
//= l undefined 3 lit q false
//= w 2 lit
//= literal q

//# `??` with an instance of a class and an object literal, also one that a variable holds or a join gives
class Dog { name: string = "d"; age?: number; } class Puppy extends Dog { small = true; }
const bare = { name: "b" };
function f(d: Dog | undefined, p: Puppy | null, b: boolean): void {
    const x = d ?? { name: "n", age: 7 }; const y = p ?? { name: "e" }; const z = b ? d : bare; const w = d ?? (b ? { name: "i" } : { name: "j", age: 9 });
    console.log(x.name, x.age, y.name, z?.name, w.name, w.age); bare.name = "ch"; console.log(z?.name, z === bare, z === d);
}
f(undefined, null, false); f(new Dog(), new Puppy(), true); f(undefined, null, true);
//= n 7 e b j 9
//= ch true false
//= d undefined d d d undefined
//= d false true
//= n 7 e undefined i undefined
//= undefined false true

//# An instance of a generic class, and one that a library's function gives, beside a literal
import { pick } from "Cats/cat.ts";
class Box<T> { constructor(public v: T) {} }
function g<T>(b: boolean, t: T) { return b ? new Box(t) : { v: t }; } console.log(g(true, 3).v, g(false, "s").v);
class Link<T> { n?: number; constructor(public v: T, public next: Link<T> | null = null) {} get(): T { return this.v; } }
function h<T>(b: boolean, t: T) { return b ? new Link(t) : { v: t, next: null, get() { return t; }, n: 4 }; }
const p = h(true, 3); const q = h(false, "s"); console.log(p.v + 1, p.n, q.v.length, q.n, q.get()); p.next = new Link(9); console.log(p.next.v);
console.log(pick(true).name, pick(false).name, pick(false).lives);
//@ Cats/cat.ts
export class Cat { name: string = "cat"; lives?: number; } export function pick(b: boolean) { return b ? new Cat() : { name: "p", lives: 2 }; }
//= 3 s
//= 4 undefined 1 4 s
//= 9
//= cat p 2

//# An instance of a library's class beside a literal
import { Cat } from "Cats/cat.ts";
const c = (1 > 2) ? new Cat() : { name: "lit" }; console.log(c.name);
//@ Cats/cat.ts
export class Cat { name: string = "cat"; lives?: number; }
//= lit

//# An instance of a library's class, or an object literal where it is absent
import { Cat } from "Cats/cat.ts";
function f(cat: Cat | undefined): void { const c = cat ?? { name: "lit" }; console.log(c.name); } f(new Cat()); f(undefined);
//@ Cats/cat.ts
export class Cat { name: string = "cat"; lives?: number; }
//= cat
//= lit

//# An instance of a library's class beside a literal, with an interface for both
import { Cat, Named } from "Cats/cat.ts";
function f(cat: Cat | undefined): void { const c: Named = cat ?? { name: "lit" }; console.log(c.name); } f(new Cat()); f(undefined);
//@ Cats/cat.ts
export interface Named { name: string } export class Cat implements Named { name: string = "cat"; lives?: number; }
//= cat
//= lit

//# level 3 A joined value in an array, a map, a spread, a pattern and beside another instance
class Dog { name = "d"; age?: number; } abstract class Form { name = "form"; abstract area(): number; } class Square extends Form { area(): number { return 4; } }
const x = (1 > 2) ? new Dog() : { name: "l", age: 1 };
const xs = [x, new Dog()]; console.log(xs.length, xs[0].name, xs[1].name); const m = new Map([["a", x]]); console.log(m.get("a")?.age);
const c = { ...x, z: 1 }; const { name, ...rest } = x; console.log(c.name, c.age, c.z, name, rest.age); const y = (1 > 2) ? x : new Dog(); console.log(y.name);
function g(b: boolean) { if (b) return x; return new Dog(); } console.log(g(true).name, g(false).name);
function f(q: Form, b: boolean) { return b ? q : { name: "made", area: () => 7 }; } console.log(f(new Square(), true).area(), f(new Square(), false).area());
//= 2 l d
//= 1
//= l 1 1 l 1
//= d
//= l d
//= 4 7

//# level 4 a conditional reads a common member of a class and a record
class Dog { name: string = "d"; age?: number; } const given = { name: "o", age: 1 };
function f(d: Dog, b: boolean): void { const z = b ? d : given; console.log(z.name); }
f(new Dog(), true); f(new Dog(), false);
//= d
//= o

//# level 2 Refused for declaring getters or setters in object literals — An instance beside a literal with accessors
class Dog { name = "d"; age?: number; get tag(): string { return "t" + this.name; } }
class Cell { raw = 1; get n(): number { return this.raw; } set n(x: number) { this.raw = x * 2; } }
let store = 5;
function f(b: boolean): void {
    const x = b ? new Dog() : { name: "l", get tag(): string { return "lit " + this.name; } };
    console.log(x.tag, x.age); x.name = "w"; console.log(x.tag); const { tag, ...rest } = x; console.log(tag, rest.name);
    const c = b ? new Cell() : { raw: 0, get n(): number { return store; }, set n(v: number) { store = v + 1; } };
    c.n = 10; console.log(c.n); c.n += 1; console.log(c.n, c.raw);
}
f(true); f(false);
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# level 2 Refused for a `for...in` loop — The names and the rest of an instance beside a literal, each in its own order
class Dog { b = 1; a = 2; } class Puppy extends Dog { z = 3; }
function f(d: Dog, b: boolean): void {
    const x = b ? d : { a: 5, b: 6 }; console.log(Object.keys(x).join(), Object.values(x).join()); for (const k in x) console.log(k);
    const { b: q, ...rest } = x; console.log(q, rest.a, Object.keys(rest).join());
}
f(new Puppy(), true); f(new Dog(), false);
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.

//# level 2 Refused for declaring getters or setters in object literals — A dictionary with keys of its own types beside a literal
type Named = { a: number; [name: string]: number }; type Mixed = { readonly a: number; readonly [name: string]: number | string };
type Open = { a?: number; [name: string]: number | undefined }; type Keyed = { [k: `id-${string}`]: number; [k: `n-${string}`]: string };
function f(b: boolean, n: Named, m: Mixed, o: Open, k: Keyed): void {
    const x = b ? n : { a: "s", c: true }; console.log(x.a, x.c ?? "none", "c" in x);
    const y = b ? m : { a: true }; if (typeof y.a === "number") console.log(y.a + 1); else console.log(y.a);
    const z = b ? o : { a: "z" }; console.log(z.a); const w = b ? k : { "id-1": "t", "n-1": 5 }; console.log(w["id-1"], w["n-1"] ?? "none");
    const v = b ? n : { get a(): string { return "got"; } }; console.log(v.a);
}
f(true, { a: 1, b: 2 }, { a: 3, q: "x" }, {}, { "id-1": 1 }); f(false, { a: 1 }, { a: 3 }, {}, {});
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# level 4 Object.keys of a dictionary or a literal
const d: Record<string, number> = { a: 1 }; const y = d.a > 1 ? d : { a: "s", b: true };
console.log(Object.keys(y).join());
//! A lookup that assumes the key exists is not in Caldril at level 4. Check key in object before reading object[key], or handle undefined at the read.

//# level 3 Rest retains the other member of the selected union arm.
const d: Record<string, number> = { a: 1 }; const y = d.a > 1 ? d : { a: "s", b: true };
const { a, ...rest } = y; console.log(rest.b);
//= true

//# level 4 The join of an instance and a literal is no instance of the class
class Dog { name: string = "d"; age?: number; }
const c = true as boolean; const x = c ? new Dog() : { name: "x", age: 1 };
const d: Dog = x;
//! Using a plain object as a class instance is not in Caldril at level 4. The source type is '{ name: string; age?: number | undefined; }' and the destination is 'Dog'. Construct an instance with new.

//# level 3 A dictionary or an object literal whose values are of other types: each member is read where it is
const d: Record<string, number> = { a: 1, b: 2 }; const none = undefined as Record<string, number> | undefined;
function f(b: boolean): void {
    const y = b ? d : { a: "s", n: 5 }; console.log(y.a, y["a"], y === d, "a" in y, "n" in y);
    if (typeof y.a === "string") console.log(y.a.length); else console.log(y.a + 1);
    const { a, n = 7 } = y; console.log(a, n, y.n ?? "none", y.n === undefined);
}
f(true); f(false);
const o = { a: 5, c: 8 }; const z = none ?? o; console.log(z.a, z.c, z === o); const w = d ?? o; console.log(w.a, w === d);
const p = none ?? { a: { n: 1 } }; if (typeof p.a !== "number") console.log(p.a.n);
const q = none ? d : { a: undefined, b: null }; console.log(q.a, q.b);
//= 1 1 true true false
//= 2
//= 1 7 none true
//= s s false true true
//= 1
//= s 5 5 false
//= 5 8 true
//= 1 true
//= 1
//= undefined null

//# level 3 A dictionary or a literal that a function, an array or an optional chain gives
const d: Record<string, number> = { a: 1 }; const u = undefined as Record<string, number> | undefined;
const pick = (b: boolean) => b ? d : { a: "p" }; console.log(pick(true).a, pick(false).a);
for (const v of [1, 2].map(n => n === 1 ? d : { a: "s", n })) console.log(v.a);
const m = (d.a > 0 ? u : { a: true }); console.log(m?.a, m?.["a"]);
//= 1 p
//= 1
//= s
//= undefined undefined

//# A dictionary of T beside a literal in generic code
function f<T>(d: Record<string, T> | undefined, t: T) { const y = d ?? { a: t, b: 1 }; return y.a; }
console.log(f({ a: 2 }, 3), f(undefined, "s"));
//= 2 s

//# a linked result can join a dictionary and a literal
import { pick } from "Picks/pick.ts";
console.log(pick(true).a);
//@ Picks/pick.ts
const d: Record<string, number> = { a: 1 }; export function pick(b: boolean) { return b ? d : { a: "p" }; }
//= 1

//# level 3 A member that the dictionary does not have is no value
const d: Record<string, number> = { b: 2 }; const y = d.b > 1 ? d : { a: "s" };
console.log(y.a);
//^ trap TypeMismatch: main.ts:2:13: expected Object

//# The join of a dictionary and a literal is not written
const d: Record<string, number> = { a: 1 }; const y = d.a > 1 ? d : { a: "s" };
y.a = "x";
//! A lookup that assumes the key exists is not in Caldril at level 4. Check key in object before reading object[key], or handle undefined at the read.

//# The join of a dictionary and a literal is not written by a key
const d: Record<string, number> = { a: 1 }; const y = d.a > 1 ? d : { a: "s" };
y["a"] = "x";
//! A lookup that assumes the key exists is not in Caldril at level 4. Check key in object before reading object[key], or handle undefined at the read.

//# level 4 The join of a dictionary and a literal is read by the name of one member
const d: Record<string, number> = { a: 1 }; const y = d.a > 1 ? d : { a: "s", b: 1 }; const k = d.a > 1 ? "a" : "b";
console.log(y[k]);
//! A lookup that assumes the key exists is not in Caldril at level 4. Check key in object before reading object[key], or handle undefined at the read.
//! A lookup that assumes the key exists is not in Caldril at level 4. Check key in object before reading object[key], or handle undefined at the read.

//# level 4 a generic logical expression preserves the absent branch
function f<T extends object | undefined>(t: T) { return t && 5; }
console.log(f({}), f(undefined));
//= 5 undefined

//# level 4 a nullish fallback can join arrays of different element types for length
function t<T extends readonly (string | number)[]>(x: T | undefined) { const e: never[] = []; return (x ?? e).length; }
console.log(t([1, 2]), t(undefined));
//= 2 0

//# A conditional (?:) or ?? whose branches have no common representation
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
function f(open?: Record<string, number>): void { Generators.pick(open ?? { kind: 'row', id: 'a' }); }
//! = This record is beside a dictionary. To preserve their types, pass the two in calls of their own.

//# alone NEXT LINE (U+0085) separates tokens without ending a comment
const a = 1;const b = 2; // noteconsole.log(0);
console.log(a + b);
//= 3

//# alone U+2028 in a block comment supplies a line terminator
const a = 1 /* x y */ const b = 2;
console.log(a + b);
//= 3

//# alone U+2029 ends a line comment
const a = 1; // note const b = 2;
console.log(a + b);
//= 3

//# a conditional (`?:`) or `??` whose branches have no common representation
class Dog { name = "d"; }
const flag: boolean = 1 > 2;
const x = flag ? new Dog() : { name: "x" };
console.log(x.name);
//= x

//# alone A synchronous function may use await as a parameter
function f(await: number): void { console.log(await); }
f(7);
//= 7

//# alone An async function cannot use await as a parameter
async function f(await: number): Promise<void> {}
//! TS1359

//# alone Strict mode reserves yield in a parameter list
function f(yield: number): void {}
//! TS1214

//# alone grammar gaps, await and yield are still property names
const o = { await: 1, yield: 2 };
class C { await(): number { return 3; } }
console.log(o.await + o.yield + new C().await());
//= 6

//# Identifiers in Unicode's ID_Start and ID_Continue, in every plane
const größe = 1;
const 名前 = 2;
const 𝒳 = 3;
console.log(größe + 名前 + 𝒳);
//= 6

//# arrow functions as a conditional's branches (`c ? x => x : y => y`)
function pick(c: boolean): (n: number) => number { return c ? x => x + 1 : y => y; }
console.log(pick(true)(1), pick(false)(1));
//= 2 1

//# grammar gaps, a nested conditionals branch ends at the outer colon
function pick(a: boolean, b: boolean, one: (n: number) => number, two: (n: number) => number): (n: number) => number {
  return a ? b ? one : (two) : n => n * 3;
}
const one = (n: number) => 1;
const two = (n: number) => 2;
console.log(pick(true, true, one, two)(5));
console.log(pick(true, false, one, two)(5));
console.log(pick(false, true, one, two)(5));
//= 1
//= 2
//= 15

//# grammar gaps, a parenthesised true branch is not an arrow functions parameters
const twice = (n: number) => n * 2;
function pick(flag: boolean, f: (n: number) => number): (n: number) => number {
  return flag ? (f) : n => n * 10;
}
function wrap(flag: boolean, k: number): (n: number) => number {
  return flag ? (n) => (n + k) : n => n - k;
}
console.log(pick(true, twice)(4));
console.log(pick(false, twice)(4));
console.log(wrap(true, 1)(4));
console.log(wrap(false, 1)(4));
//= 8
//= 40
//= 5
//= 3

//# grammar gaps, an arrow function is a true branch whose body a colon ends
type Boxed = { v: number };
function choose(flag: boolean): (v: number) => Boxed {
  return flag ? v => ({ v: v }) : w => ({ v: w * 2 });
}
console.log(choose(true)(3).v);
console.log(choose(false)(3).v);
//= 3
//= 6

//# level 4 compile a local name in a synchronous function does not introduce an await expression
function f(): void { const await = 1; }

//# == and != (no coercing equality)
function f(x: number | string): boolean { return x == 1; }
//! Loose equality (`==` or `!=`) is not in Caldril at level 4. Use === or !==.

//# level 2 Refused for loose equality (`==` or `!=`) — == between two numbers is ===
let n = 1; if (n == 1) { console.log(n); }
//! Loose equality (`==` or `!=`) is not in Caldril at level 2. Use === or !==.

//# Use `at()` when the index may be out of range.
const xs = [1];
console.log(xs.at(5));
//= undefined

//# `===`, `!==`
const a: number = 1;
const b: number = 2;
console.log(a === 1, a !== b);
//= true true

//# Enums
enum Color { Red, Green }
console.log(Color.Red, Color.Green);
//= 0 1

//# `const` enums
const enum Color { Red, Green }
console.log(Color.Red, Color.Green);
//= 0 1

//# level 4 merged enum declarations contribute both members
enum E { A = 1 }
enum E { B = 2 }
console.log(E.A, E.B);
//= 1 2

//# level 4 a computed enum member evaluates its initializer
function f(): number { return 1; }
enum E { A = f() }
console.log(E.A);
//= 1

//# level 3 an enum with number members and string members, and the name of a member by its value
enum Mixed { Zero, One, Text = "t" }
console.log(Mixed.One, Mixed.Text, Mixed[0], Mixed[1]);
//= 1 t Zero One

//# the enum used as a value
enum E { A }
const e = E;
console.log(e.A);
//= 0

//# A `using` declaration … on a type parameter
function f<T extends Disposable>(make: () => T): void { using x = make(); }
class R { [Symbol.dispose](): void { console.log("gone"); } }
f(() => new R());
//= gone

//# level 4 using selects the disposable value of a union
class A { [Symbol.dispose](): void { console.log("disposed"); } }
{ using a: A | (() => void) = new A(); }
//= disposed

//# Await using calls an imported asynchronous disposer with no argument
import { A } from "L/a.ts"; async function f(): Promise<void> { await using a = new A(); } await f();
//@ L/a.ts
export class A { async [Symbol.asyncDispose](x?: number): Promise<void> { console.log(x); } }
//= undefined

//# The optional parameter of a detached imported disposer receives undefined
import { A } from "L/a.ts"; const g = new A()[Symbol.asyncDispose]; await g();
//@ L/a.ts
export class A { async [Symbol.asyncDispose](x?: number): Promise<void> { console.log(x); } }
//= undefined

//# Await using cannot call a disposer with a required argument
import { A } from "L/a.ts"; await using a = new A();
//@ L/a.ts
export class A { async [Symbol.asyncDispose](x: number): Promise<void> { console.log(x); } }
//! TS2851

//# level 4 a generic dictionary read preserves absence
function f<T extends Record<string, number>>(x: T): number | undefined { return x["a"]; }
console.log(f({ a: 3 }), f({}));
//= 3 undefined

//# A write through a closed key requires every candidate to be writable and the stored value to be assignable to each one
interface X { a: 0 | 1 } function f(x: X, k: keyof X) { x[k]++; }
//! keyed-write

//# level 4 a library can await disposal at file scope
import { n } from './lib.ts'; console.log(n);
//@ lib.ts
await using x = null; export const n = 1;
//= 1

//# cannot assign to 'n' because it is a constant
const n = 0; for ({n} of [{n: 2}]) {}
//! TS2588

//# alone decorators (they rewrite a class or member as it is defined)
class Gauge { @((read, context) => { const reading = read(); return read; }) get size() { return 42; } }
//! Applying a decorator is not in Caldril at level 4. Write the call in the method or use a table for registration.

//# decorators (they rewrite a class or member as it is defined)
console.log("a");
@d class A { }
//! TS2304

//# decorators (they rewrite a class or member as it is defined)
class C { @d f(@p x: number) {} }
//! TS2304
//! TS1206

//# in K extends keyof T, a key may name a member that T's constraint does not
interface X { x: number } class G<T extends X> { read<K extends keyof T>(o: T, k: K): T[K] { return o[k]; } } console.log(new G<{x: number; y: boolean}>().read({x: 1, y: true}, 'y'));
//= true

//# type 'string' is not assignable to type 'number'
let n = 0; for (n of new Set<string>()) {}
//! TS2322

//# alone for await of, generator bodies resume and dispose before closing
class Resource {
    constructor(readonly n: number) {}
    [Symbol.dispose](): void { console.log("sync", this.n); }
    async [Symbol.asyncDispose](): Promise<void> { console.log("async", this.n); }
}
async function* resources(): AsyncGenerator<Resource, void, void> {
    try { yield new Resource(1); yield new Resource(2); }
    finally { console.log("closed"); }
}
async function* values(): AsyncGenerator<number, void, void> {
    loop: for await (await using item of resources()) {
        yield item.n;
        if (item.n === 1) continue loop;
    }
}
const it = values();
console.log((await it.next()).value);
console.log((await it.next()).value);
await it.return();
for await (using item of [new Resource(3)]) console.log(item.n);
//= 1
//= async 1
//= 2
//= async 2
//= closed
//= 3
//= sync 3

//# local pattern, collection loop target
let k = "";
let v = 0;
const m = new Map<string, number>();
m.set("x", 3);
for ([k, v] of m) console.log(`${k} ${v}`);
for (v of new Set<number>([4])) console.log(v);
//= x 3
//= 4

//# local pattern, object loop target
let n = 0;
for ({n} of [{n: 3}, {n: 4}]) console.log(n);
//= 3
//= 4

//# using, blocks and functions dispose in reverse order
class Resource {
    constructor(public name: string) {}
    [Symbol.dispose](): void { console.log("dispose", this.name); }
}
function fail(): Resource { throw new Error("init"); }
function work(): string {
    using a = new Resource("outer");
    { using b = new Resource("left"), c = new Resource("right"); }
    try { using d = new Resource("first"), e = fail(); }
    catch (e) { if (e instanceof Error) console.log(e.message); }
    return a.name;
}
console.log(work());
//= dispose right
//= dispose left
//= dispose first
//= init
//= dispose outer
//= outer

//# An ordinary object supports `o[k]` when the type of `k` at the access is a string literal
const o = { a: 1 };
const k = "a";
console.log(o[k]);
//= 1

//# a union of string literals naming accessible members of the object
class C { a = 1; b = 2; }
function f(c: C, k: "a" | "b"): number { return c[k]; }
console.log(f(new C(), "a"), f(new C(), "b"));
//= 1 2

//# level 4 a literal bracket access resolves the named TypeScript property
class C { private a = 1; b = 2; read(): number { return this.a; } }
function f(c: C): number { const k: "a" = "a"; return c[k]; }
console.log(f(new C()));
//= 1

//# level 4 a key union can name text and numeric members
class C { 0 = "a"; b = "b"; }
function f(c: C, k: 0 | "b"): string { return c[k]; }
console.log(f(new C(), 0), f(new C(), "b"));
//= a b

//# level 3 A key outside the proved set traps, including when a user-defined predicate gave an incorrect answer.
const o = { a: 1, b: 2 };
function isKey(k: string): k is "a" | "b" { return true; }
function f(k: string): number { return isKey(k) ? o[k] : 0; }
console.log(f("c"));
//^ trap TypeMismatch: main.ts:3:40: PredicateHolds

//# a keyed access by a `K extends keyof T` needs no constraint on `T`
function get<T, K extends keyof T>(o: T, k: K): T[K] { return o[k]; }
console.log(get({ a: 1, b: 2 }, "a"));
//= 1

//# level 4 a runtime string can test an object key
function f(k: string, o: { a: number }): boolean { return k in o; }
console.log(f("a", { a: 1 }), f("b", { a: 1 }));
//= true false

//# level 4 a key absent from every union arm is absent at runtime
function f(v: { a: number } | { b: number }): boolean { return "c" in v; }
console.log(f({ a: 1 }));
//= false

//# level 4 a TypeScript private field is present at runtime
class C { private a = 1; read(): number { return this.a; } }
console.log("a" in new C());
//= true

//# level 4 using calls the disposer without supplying an optional argument
class C { [Symbol.dispose](n?: number): void { console.log(n); } }
{ using a = new C(); }
//= undefined

//# level 4 an importing file waits for top-level async disposal
import { n } from "./lib.ts";
console.log(n);
//@ lib.ts
await using a = null;
export const n = 1;
//= 1

//# Binding patterns…are refused.
{ using a = null, [b] = [null]; }
//! TS1492

//# level 3 a wrong assertion between two classes of a union
class A { a = 1; }
class B { b = 2; }
function f(u: A | B): number { return (u as A).a; }
console.log(f(new B()));
//^ trap TypeMismatch: main.ts:3:40: expected a value of type A

//# comma, both operands run and the right one gives the value
function a(): number { console.log("a"); return 1; }
function b(): string { console.log("b"); return "x"; }
const r: string = (a(), b());
console.log(r);
//= a
//= b
//= x

//# blocks and else, a block hides an outer name and else belongs to the nearest if
function f(a: boolean, b: boolean): string { if (a) if (b) return "both"; else return "a only"; return "none"; }
console.log(f(true, true), f(true, false), f(false, true));
const x = 1;
{ const x = 2; console.log(x); }
console.log(x);
//= both a only none
//= 2
//= 1

//# finally, it runs before an error goes on, and a later error replaces an earlier one
function text(e: unknown): string { return e instanceof Error ? e.message : "?"; }
try { try { throw new Error("first"); } finally { console.log("finally"); } } catch (e) { console.log(text(e)); }
try { try { throw new Error("first"); } catch { throw new Error("second"); } } catch (e) { console.log(text(e)); }
try { try { throw new Error("first"); } finally { throw new Error("third"); } } catch (e) { console.log(text(e)); }
function f(): number { try { return 1; } finally { console.log("left"); } }
console.log(f());
//= finally
//= first
//= second
//= third
//= left
//= 1

//# loops, while tests first, do while runs once, and each part of for can be left out
let n = 0;
while (n > 0) console.log("never");
do { console.log("once"); } while (n > 0);
let k = 0;
do { k++; if (k === 1) continue; console.log("round", k); } while (k < 3);
for (;;) { n++; if (n === 2) break; }
console.log(n);
//= once
//= round 2
//= round 3
//= 2

//# line ends, a line that starts with a parenthesis or a bracket goes on with the one before
function g(x: number): number { return x + 40; }
const a = g
(1)
const xs = [3]
const b = xs
[0]
console.log(a, b)
//= 41 3

//# functions, a top-level function is called before its declaration
console.log(three());
function three(): number { return 3; }
//= 3

//# source files, comments
/* one
   two */ console.log(1 /* in between */ + 1); // the end
//= 2

//# conditional expression, only the chosen branch runs, and the branches may have different types
function say<T>(name: string, value: T): T { console.log(name); return value; }
function pick(c: boolean): number | string { return c ? say("yes", 1) : say("no", "a"); }
console.log(pick(true), pick(false));
//= yes
//= no
//= 1 a

//# level 2 Refused for a `for...in` loop — for…in over a dictionary
const d: Record<string, number> = { b: 2, a: 1 };
d.c = 3;
for (const k in d) console.log(k, d[k]);
for (const k in d) { if (k === "b") delete d.a; if (k === "c") d.z = 1; console.log(k); }
console.log(Object.keys(d).join());
outer: for (const k in d) { for (const l in d) { if (l === "c") continue outer; if (k === "z") break outer; console.log(k, l); } }
let key = "";
for (key in d) if (key === "c") break;
console.log(key);
const fs: (() => string)[] = [];
for (let k in d) { k += "!"; fs.push(() => k); }
console.log(fs.map((f) => f()).join());
let calls = 0;
function source(): Record<string, number> { calls++; return d; }
for (const _ in source()) { }
console.log(calls);
const empty: Record<string, number> = {};
for (const k in empty) console.log("never", k);
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.

//# level 2 Refused for a `for...in` loop — for…in over an object with declared members gives the names of Object.keys
interface Options { a?: number; b?: number; c: number }
const o: Options = { c: 3, a: 1 };
for (const k in o) console.log(k);
o.b = 2;
const names: string[] = [];
for (const k in o) names.push(k);
console.log(names.join(), names.join() === Object.keys(o).join());
function count(x: { p: string; q: string }): number { let n = 0; for (const _ in x) n++; return n; }
console.log(count({ q: "", p: "" }));
class C { u = 1; v = "v"; }
for (const k in new C()) console.log(k);
for (const k in { y: 1, x: 2 }) console.log(k);
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.

//# level 2 Refused for a `for...in` loop — for…in with a yield and an await in its body
const d: Record<string, number> = { a: 1, b: 2, c: 3 };
function* names(o: { x: number; y: number }): Generator<string> { for (const k in o) { yield k; } }
function* live(): Generator<string> { for (const k in d) { yield k; console.log("after", k); } }
console.log([...names({ y: 1, x: 2 })].join());
for (const k of live()) { console.log(k); delete d.b; }
async function later(): Promise<void> { for (const k in d) { await Promise.resolve(); console.log("later", k); } }
await later();
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.

//# level 3 a constant key in a pattern
const k = "x", n = 1;
const { [k]: v } = { x: 1 };
console.log(v);
const o: { x?: number; y: { z: string } } = { y: { z: "deep" } };
const { [k]: w = 5, ["y"]: { [`z`]: z } } = o;
console.log(w, z);
let t = 0; ({ [k]: t } = { x: 7 });
console.log(t);
const { [k]: gone, ...rest } = { x: 1, y: 2 };
console.log(gone, Object.keys(rest).join());
const { [n]: one } = { 1: "one" };
console.log(one);
const d: Record<string, number> = { x: 4 };
const { [k]: entry = 0 } = d;
console.log(entry);
function f({ [k]: a }: { x: number }): number { return a; }
console.log(f({ x: 3 }));
const names = { first: "x" } as const;
const { [names.first]: viaMember } = { x: "m" };
console.log(viaMember);
function key(): "x" { console.log("key"); return "x"; }
const { [key()]: called } = { x: 8 };
console.log(called);
for (const { [k]: each } of [{ x: 1 }, { x: 2 }]) console.log(each);
class S { x = 3; m(): string { return "m" + this.x; } static s = 6; }
const { [k]: field } = new S();
const st = "s"; const { [st]: stat } = S;
console.log(field, stat);
//= 1
//= 5 deep
//= 7
//= 1 y
//= one
//= 4
//= 3
//= m
//= key
//= 8
//= 1
//= 2
//= 3 6

//# for…in over an array is refused
const xs = [1]; for (const i in xs) console.log(i);
//! A `for...in` loop is not in Caldril at level 4. Iterate over Object.keys with for of.

//# for…in over a string is refused
for (const i in "ab") console.log(i);
//! TS2407

//# for…in over a Map is refused
for (const i in new Map<string, number>()) console.log(i);
//! A `for...in` loop is not in Caldril at level 4. Iterate over Object.keys with for of.

//# for…in over a typed array is refused
for (const i in new Uint8Array(1)) console.log(i);
//! A `for...in` loop is not in Caldril at level 4. Iterate over Object.keys with for of.

//# for…in over a union of objects, one with a method, is refused
function f(o: { a: number } | { b(): string }): void { for (const k in o) console.log(k); }
//! A `for...in` loop is not in Caldril at level 4. Iterate over Object.keys with for of.

//# level 2 Refused for a `for...in` loop — for…in over a union of objects goes through the names of the one that it is
function f(o: { a: number } | { b: string }): void { for (const k in o) console.log(k); }
f({ a: 1 }); f({ b: "x" });
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.

//# for…in over a dictionary that can be absent is refused
function f(o: Record<string, number> | undefined): void { for (const k in o) console.log(k); }
//! A `for...in` loop is not in Caldril at level 4. Iterate over Object.keys with for of.

//# level 2 Refused for a `for...in` loop — for…in over a type parameter's value goes through the names of the type that it is given
function f<T extends { a: number }>(o: T): void { for (const k in o) console.log(k); }
f({ a: 1, b: "x" });
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.

//# for…in takes no pattern
for (const [a] in { a: 1 }) console.log(a);
//! TS2491

//# for…in takes no annotation
for (const a: string in { a: 1 }) console.log(a);
//! TS2404

//# for…in assigns text
let n = 0; for (n in { a: 1 }) console.log(n);
//! TS2405

//# level 3 a key in a pattern over a dictionary can be known when the program runs, and a rest leaves its entry out
const d: Record<string, number> = { a: 1, b: 2 }; let n = 0; const next = (): string => (n++, "a");
const { [next()]: v, ...rest } = d; const { ["z" + n]: z = 9, ...all } = d;
console.log(v, rest, n, z, all, d);
rest.b = 7; d.a = 8; console.log(v, d, rest);
type S = { byId: Record<string, { name: string }>; n: number };
const remove = (s: S, id: string): S => { const { [id]: _gone, ...byId } = s.byId; return { ...s, byId }; };
const s: S = { byId: { x: { name: "X" }, y: { name: "Y" } }, n: 1 };
const removed = remove(s, "x");
console.log(removed.n, Object.keys(removed.byId).join(), removed.byId.y === s.byId.y, remove(s, "nope").byId.x === s.byId.x);
const f = <T>(o: Record<string, T>, k: string) => { const { [k]: v, ...others } = o; return { v, others }; };
console.log(f({ a: 1, b: 2 }, "a"), f({ a: "s" }, "a"));
let w: number, r: Record<string, number>; const k: string = "b"; ({ [k]: w, ...r } = d); console.log(w, r);
for (const { [k]: q } of [d]) console.log(q);
//= 1 { b: 2 } 1 9 { a: 1, b: 2 } { a: 1, b: 2 }
//= 1 { a: 8, b: 2 } { b: 7 }
//= 1 y true true
//= { v: 1, others: { b: 2 } } { v: "s", others: {} }
//= 2 { a: 8 }
//= 2

//# level 3 an entry that a pattern takes by a key and reads has to be there
const d: Record<string, number> = { a: 1 }, k: string = "zz";
const { [k]: v } = d; console.log(v);
//^ trap TypeMismatch: main.ts:2:9: KeyPresent

//# a key in a pattern over an object can be one of the names of its fields
const f = (o: { a?: number; b: string }, k: "a" | "b") => { const { [k]: v } = o; return v; };
console.log(f({ a: 1, b: "s" }, "a"), f({ b: "s" }, "a"), f({ b: "s" }, "b"));
class C { a = 1; get b(): number { return this.a + 5; } }
const g = (c: C, k: "a" | "b"): number => { const { [k]: v } = c; return v + 1; };
console.log(g(new C(), "b"), g(new C(), "a"));
let v = 0; const p = { x: 1, y: 2 }; for (const axis of ["x", "y"] as const) { ({ [axis]: v } = p); console.log(v); }
//= 1 undefined s
//= 7 2
//= 1
//= 2

//# level 4 a rest of an object beside such a key is refused: TypeScript does not say which members it has
function f(k: "x" | "y", d: { x: number; y: number }): void { const { [k]: v, ...rest } = d; console.log(v, rest); }
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 3 a name that is there only to leave an entry out needs no such entry
const d: Record<string, number> = { a: 1 }; const { gone: _, ...rest } = d; console.log(rest);
//= { a: 1 }

//# level 3 ignoring a computed dictionary entry still evaluates the key once
const entries: Record<string, number> = { a: 1, b: 2 };
let calls = 0;
function omit(name: string) {
    const { [(calls++, name)]: ignored, ...rest } = entries;
    return rest;
}
console.log(omit("a"), omit("absent"), calls);
//= { b: 2 } { a: 1, b: 2 } 2

//# level 3 a dictionary entry used in a closure still requires a value beside a rest
const d: Record<string, number> = {};
const { gone: _, ...rest } = d;
const get = () => _;
console.log(rest, get());
//^ trap TypeMismatch: main.ts:2:9: KeyPresent

//# level 3 an entry in a shorthand property is read even beside a rest
const d: Record<string, number> = {};
const { missing, ...rest } = d;
console.log({ missing }, rest);
//^ trap TypeMismatch: main.ts:2:9: KeyPresent

//# level 3 an entry exported under another name is read even beside a rest
const d: Record<string, number> = {};
const { missing, ...rest } = d;
export { missing as value };
console.log(rest);
//^ trap TypeMismatch: main.ts:2:9: KeyPresent

//# level 4 a constant position of an array in an object pattern is refused
const xs = [1]; const { [0]: v } = xs; console.log(v);
//! Destructuring a property that might be absent is not in Caldril at level 4. Give the binding a default value, as in const { price = 0 } = prices.

//# a constant key in a pattern names a member that the type has
const k = "z"; const o = { x: 1 }; const { [k]: v } = o; console.log(v);
//! TS2339

//# level 4 a symbol as a key in a pattern is refused
const { [Symbol.iterator]: it } = [1]; console.log(typeof it);
//! Destructuring a property that might be absent is not in Caldril at level 4. Give the binding a default value, as in const { price = 0 } = prices.

//# an enum member as a key in a pattern
enum E { A = "a" } enum F { B = 1 }
const { [E.A]: a, [F.B]: b } = { a: "x", 1: "y" }; console.log(a, b);
//= x y

//# level 3 a constant key in a pattern takes a method, a static method and a length
// spec: CMP-HIL-014(1)
const m = "m", l = "length"; class C { n = 1; m(): number { return this.n; } static s(a: number, b = 2): number { return a + b; } }
const obj = new C();
const { [m]: f } = obj; const { ["s"]: g } = C; const { [l]: size } = [1, 2, 3];
try { console.log(f(), g(1), size); } catch (e) { console.log(e instanceof TypeError); }
console.log(obj[m](), g(1), size);
//= true
//= 1 3 3

//# level 2 Refused for a `for...in` loop — for…in over a dictionary made by a spread, and the order of a generic class's fields
class A<T> { p: T; b = 1; constructor(p: T) { this.p = p; } }
class D<T> extends A<T> { c = 2; a = 3; }
const s = { ...new D("t"), z: 1, b: 9 }; console.log(Object.keys(s).join(), s.b);
const { b, ...r } = new D(5); console.log(Object.keys(r).join());
interface W { b: number; a: number } function g(w: W): W { return { ...w, a: 0 }; }
const w = g({ a: 1, b: 2 }); console.log(Object.keys(w).join()); for (const k in g(w)) console.log(k);
const d: Record<string, number> = { c: 0, ...g({ a: 3, b: 1 }) }; for (const k in d) { console.log(k, d[k]); delete d["b"]; }
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.
//! Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.

//# level 2 Refused for deleting a property with `delete` — a let without a type, accessors, rests, constant keys and for…in used together
[1].forEach((a, b, c, d?: number) => { console.log(a, d === undefined); });
[1].forEach((a, b, c, d = 4) => { console.log(a, d); });
type R = { [key: string]: number | undefined; size?: number };
function del(r?: R): number { delete r?.["size"]; delete r?.a; return Object.keys(r ?? {}).length; } console.log(del({ a: 1, size: 2, w: 1 }), del());
let ev; ev = { b: 1, a: 2, get c(): number { return 3; } }; const { b, ...rest } = ev;
const d: Record<string, number> = { z: 0, ...rest, ...{ y: 1 } }; for (const k in d) console.log(k, d[k]);
const key = "a"; const { [key]: got, ...left } = d; console.log(got, Object.keys(left).join());
const { [key]: ga, ...gl } = ev; console.log(ga, Object.keys(gl).join());
function opt(o: { q: number; p?: number }, more = Object.keys(o).join()): string { return more; }
const f: (o: { q: number; p?: number }) => string = opt; console.log(f({ p: 1, q: 2 }));
//! Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.
//! Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.
//! A `for...in` loop is not in Caldril at level 2. Iterate over Object.keys with for of.

//# level 2 Refused for declaring getters or setters in object literals — a required member of a later spread takes the place of an accessor, which never runs
const given = { size: 9 }; const box = { get size(): number { console.log("ran"); return 1; }, name: "box", ...given }; console.log(box.size, box.name, Object.keys(box).join()); box.size = 4; console.log(box.size);
let n = 0; const b2 = { get size(): number { return 1; }, set size(v: number) { n = v; }, ...given, z: 1 }; b2.size = 5; console.log(n, b2.size, b2.z);
interface Z { readonly size: number; readonly name: string } const z: Z = { get size() { return 1; }, name: "q", ...given }; console.log(z.size, z.name);
class C { size = 3; get name() { return "c"; } } const c = { get size(): number { return 1; }, ...new C() }; console.log(c.size);
const str = { size: "s" }; const w = { a: 0, get size(): number { return 1; }, k: 2, ...str }; console.log(w.size, Object.keys(w).join());
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# level 4 an optional member of a later spread may take the place of an accessor or not
const given: { size?: number } = { size: 9 }; const box = { get size(): number { return 1; }, ...given }; console.log(box.size);
//! Declaring getters or setters in object literals is not in Caldril at level 4. Use a class getter or an explicit method.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# typeof narrows a member that every type of a union has at another type
type O = { k: string } | { k: number };
function member(o: O): number { return typeof o.k === "string" ? o.k.length : o.k + 1; }
function keyed(o: O): number { return typeof o["k"] === "string" ? o["k"].length : o["k"] + 1; }
class A { constructor(public k: string) {} } class B { constructor(public k: number) {} }
function classes(o: A | B): number { return typeof o.k === "string" ? o.k.length : o.k + 1; }
type P = [string, boolean] | [number, boolean];
function pair(p: P): number { return typeof p[0] === "string" ? p[0].length : p[0] + 1; }
console.log(member({ k: "abc" }), member({ k: 1 }), keyed({ k: "ab" }), keyed({ k: 2 }));
console.log(classes(new A("abcd")), classes(new B(3)), pair(["abc", true]), pair([4, true]));
//= 3 2 2 3
//= 4 4 3 5

//# `ok && log()` as the body of an arrow whose result nobody reads
const log = (s: string): void => console.log(s);
[1, 2, 3].forEach(x => x > 1 && log("big " + x)); [1, 2].forEach(x => x > 1 ? log("yes") : undefined);
const run = (f: () => void) => f(); run(() => false || log("or"));
//= big 2
//= big 3
//= yes
//= or

//# level 4 a short-circuit expression preserves the result of a void call
const log = (s: string): void => console.log(s);
const f = (x: number) => x > 1 && log("big"); const r = f(2); console.log(r);
//= big
//= undefined

//# A function given as Symbol.dispose in a literal is the method that `using` calls
const log: string[] = [];
const on = (name: string): Disposable => ({ [Symbol.dispose]: () => { log.push(`off ${name}`); } });
function run(): void { using _a = on("a"); using _b = on("b"); log.push("run"); }
run(); console.log(log.join());
const later = (): AsyncDisposable => ({ [Symbol.asyncDispose]: async () => { log.push("closed"); } });
{ await using _c = later(); } console.log(log.at(-1));
//= run,off b,off a
//= closed

//# A value of a union that instanceof narrows to a class outside it is still held as the union, however its member is read
class Other { value = 5; }
class Box<T> { constructor(public value: T) {} }
class Near { value = 7; a = 8; }
type U = { value: number; a: number } | { value: string; b: string };
const make = (k: number): U => k === 0 ? { value: 11, a: 1 } : k === 1 ? { value: "sh", b: "b" } : new Near();
const maybe = (k: number): U | undefined => k > 2 ? undefined : make(k);
for (const k of [0, 1, 2, 3]) {
  const v = make(k), o = maybe(k), h = { u: v };
  if (v instanceof Box) console.log("no"); else console.log(v.value, v["value"]);
  if (o instanceof Other) console.log(o?.value, "no"); else console.log(typeof o?.value);
  if (h.u instanceof Other) { const { value } = h.u; console.log(value + 1, "no"); } else { const { value } = h.u; console.log(value); }
}
//= 11 11
//= number
//= 11
//= sh sh
//= string
//= sh
//= 7 7
//= number
//= 7
//= 7 7
//= undefined
//= 7

//# level 4 a failed instanceof test leaves the class-only branch unexecuted
class Other { value = 5; only = 3; }
const make = (k: number): { value: number; a: number } | { value: string; b: string } => k === 0 ? { value: 11, a: 1 } : { value: "sh", b: "b" };
const v = make(0); if (v instanceof Other) console.log(v["only"]); else console.log(v.value);
//= 11

//# A write through a value that instanceof narrowed has to fit every type that the value is held as
class Box<T> { constructor(public value: T) {} }
const make = (k: number): { value: number; a: number } | { value: string; b: string } => k === 0 ? { value: 11, a: 1 } : { value: "sh", b: "b" };
const v = make(0); if (v instanceof Box) v.value = 9;
//! union-write
