//# array alias write, another name of the list holds the same one
const x = [];
x.push(5);
const y = x;
x.push(7);
y.push(6);
console.log(y === x, x.join(","));
//= true 5,7,6

//# array alias write, another name whose type leaves out what the list holds later is refused
const x = [];
x.push(5);
const y = x;
x.push("s");
y.push(6);
console.log(x.length);
//! untyped-array-read

//# level 3 array method regression, callback iteration captures initial length and sees updated elements
function main(): number {
    const values: number[] = [1, 2];
    const mapped = values.map((value, index) => {
        if (index === 0) { values[1] = 7; values.push(9); }
        return value;
    });
    if (mapped.length !== 2 || mapped[1] !== 7 || values.length !== 3) return 1;
    const empty: string[] = [];
    if (empty.join('/') !== '') return 2;
    return 0;
}
const result = main();
if (result !== 0) throw new Error(`unexpected result ${result}`);

//# array method regression, classes keep their own push method
class Box { push(n: number): number { return n + 1; } }
console.log(new Box().push(8));
//= 9

//# level 3 array method regression, collection callbacks infer types and preserve tuple context
interface Row { readonly name: string; readonly value: number; }
function main(): number {
    const rows: Row[] = [{name: 'a', value: 2}, {name: 'b', value: 3}];
    const pairs: [string, number][] = rows.map(p => [p.name, p.value]);
    if (pairs[1][0] !== 'b' || pairs[0][1] !== 2) return 1;
    const selected = rows.filter(p => p.value > 2);
    if (selected.length !== 1 || selected[0] !== rows[1]) return 2;
    const labels = rows.map((p, index) => p.name + index.toFixed(0));
    if (labels.join('/') !== 'a0/b1' || labels.join() !== 'a0,b1') return 3;
    const values = rows.flatMap(p => [p.value, p.value + 1]);
    if (values.reduce((sum, value) => sum + value, 0) !== 12) return 4;
    return 0;
}
const result = main();
if (result !== 0) throw new Error(`unexpected result ${result}`);

//# array method regression, empty right fold without initial value throws
function main(): number {
    const empty: string[] = [];
    try { empty.reduceRight((acc, term) => acc + term); } catch { return 42; }
    return 1;
}
const result = main();
if (result !== 42) throw new Error(`unexpected result ${result}`);

//# array method regression, entries in a for of binds the index and the element
interface Section { readonly u: number; readonly name: string; }
function main(): number {
    const sections: Section[] = [{ u: 2, name: 'a' }, { u: 3, name: 'b' }, { u: 5, name: 'c' }, { u: 7, name: 'd' }];
    let total = 0;
    let seen = '';
    for (const [i, s] of sections.entries()) {
        if (i === 1) continue;
        if (i === 3) break;
        total += s.u * (i + 1) / 2;
        seen += `${s.name}${i}`;
    }
    if (seen !== 'a0c2') return 1;
    return Math.trunc(total);
}
const result = main();
if (result !== 8) throw new Error(`unexpected result ${result}`);

//# array method regression, indexed callbacks for each and searches follow type script
class Log { lines: string[] = []; }
function main(): number {
    const log = new Log();
    const names: string[] = ['a', 'b', 'c'];
    names.forEach((name) => { log.lines.push(name); });
    names.forEach((name, k) => { log.lines.push(`${name}${k}`); });
    if (log.lines.join(',') !== 'a,b,c,a0,b1,c2') return 1;
    const values: number[] = [5, 6, 7, 8];
    const evens = values.filter((v, k) => k % 2 === 0);
    if (evens.length !== 2 || evens[0] !== 5 || evens[1] !== 7) return 2;
    if (!values.some((v, k) => k === 3 && v === 8) || values.some((v, k) => k > 3)) return 3;
    if (!values.every((v, k) => v === k + 5) || values.every((v, k) => k < 3)) return 4;
    if (values.findIndex((v) => v > 6) !== 2 || values.findIndex((v) => v > 60) !== -1) return 5;
    if (values.indexOf(7) !== 2 || values.indexOf(9) !== -1 || !values.includes(8) || values.includes(4)) return 6;
    if (names.indexOf('c') !== 2 || !names.includes('b')) return 7;
    const flags: boolean[] = [false, true];
    if (flags.indexOf(true) !== 1 || !flags.includes(false)) return 8;
    return 0;
}
const result = main();
if (result !== 0) throw new Error(`unexpected result ${result}`);

//# level 3 array method regression, nested arrays flatten and fold right without reversing or duplicating elements
class Item { value: number = 4; }
function main(): number {
    const item = new Item();
    const nested: Item[][] = [[item], [], [item]];
    const flat = nested.flat();
    if (flat.length !== 2 || flat[0] !== item || flat[1] !== item) return 1;
    flat[0].value = 7;
    if (nested[2][0].value !== 7) return 2;
    const terms: string[][] = [['a', 'b'], ['c']];
    const result = terms.flat().reduceRight((acc, term) => `max(${term}, ${acc})`);
    if (result !== 'max(a, max(b, c))') return 3;
    const values: number[] = [1, 2, 3];
    if (values.reduceRight((acc, term) => acc * 10 + term, 0) !== 321) return 4;
    const empty: number[] = [];
    if (empty.reduceRight((acc, term) => acc + term, 9) !== 9) return 5;
    const single = ['last'];
    if (single.reduceRight((acc, term) => 'called') !== 'last') return 6;
    return 0;
}
const result = main();
if (result !== 0) throw new Error(`unexpected result ${result}`);

//# array method regression, push mutates aliases and collects variadic and spread values once
class Counter { calls: number = 0; }
function receiver(values: number[], counter: Counter): number[] { counter.calls++; return values; }
function value(counter: Counter): number { counter.calls++; return counter.calls; }
function main(): number {
    const counter = new Counter();
    const values: number[] = [10];
    const alias = values;
    const length = receiver(values, counter).push(value(counter), value(counter));
    if (length !== 3 || counter.calls !== 3 || alias.length !== 3 || alias[1] !== 2 || alias[2] !== 3) return 1;
    if (values.push() !== 3) return 2;
    if (values.push(...alias) !== 6 || alias[3] !== 10 || alias[5] !== 3) return 3;
    const words: string[] = [];
    const same = words;
    words.push('a', 'b');
    if (same.length !== 2 || same[1] !== 'b') return 4;
    return 0;
}
const result = main();
if (result !== 0) throw new Error(`unexpected result ${result}`);

//# array method regression, some stops at its first match and includes compares strings by value
const trace: number[] = [];
console.log([1, 2, 3].some(n => { trace.push(n); return n === 2; }));
console.log(trace.join(",")); console.log(["ab"].includes("a" + "b"));
//= true
//= 1,2
//= true

//# array mutation regression, pop mutates the original array
const a = [1, 2]; const b = a; console.log(b.pop(), a.join(","));
//= 2 1

//# level 3 alone async generator, a queued resume runs when the yield before it settles
async function marker(n: number) { console.log("marker", n); }
async function* values() {
    console.log("body", 1);
    yield 1;
    console.log("body", 2);
    void marker(2);
    void it.next();
    yield 2;
    console.log("body", 3);
}
const it = values();
const first = it.next();
void marker(1);
const second = it.next();
console.log("queued");
await second;
await first;
await it.next();
//= body 1
//= marker 1
//= queued
//= body 2
//= marker 2
//= body 3

//# async generator, await yield and return preserve task outcomes
async function* items(err: Error): AsyncGenerator<number, number, unknown> {
    const n = await Promise.resolve(4);
    try { yield new Promise<number>((_, reject) => reject(err)); }
    catch (e) { console.log("same", e === err); }
    yield Promise.resolve(n);
    return Promise.resolve(8);
}
const it = items(new Error("oops"));
const a = it.next();
const b = it.next();
console.log((await a).value, (await b).value, (await it.next()).done);
//= same true
//= 4 8 true

//# alone async generator, delegated throw checks unknown reason
async function* collect() { yield* [1, 2]; }
const it = collect();
await it.next();
function inject(reason: unknown) { return it.throw(reason); }
await inject(3);
//^ trap Caldril.TypeScript.Runtime.Error: Iterator has no throw method

//# alone async generator, delegates to a synchronous iterator whose return takes nothing
class Steps implements Iterator<number, number, unknown> {
    n = 0;
    next(): IteratorResult<number, number> { return this.n < 2 ? { done: false, value: ++this.n } : { done: true, value: 8 }; }
    return(): IteratorResult<number, number> { console.log("closed"); return { done: true, value: 7 }; }
}
class Source { [Symbol.iterator](): Steps { return new Steps(); } }
async function* g(): AsyncGenerator<number, void, unknown> { const end = yield* new Source(); if (typeof end === "number") console.log(end); }
for await (const n of g()) console.log(n);
const it = g();
await it.next();
console.log((await it.return()).done);
//= 1
//= 2
//= 8
//= closed
//= true

//# alone async generator, delegation selects async hook and forwards completions
class Source {
    *[Symbol.iterator]() { yield 99; }
    async *[Symbol.asyncIterator](): AsyncGenerator<number, number, number> {
        try { const n = yield 3; return n; }
        catch (e) { yield 4; return 5; }
        finally { console.log("closed"); }
    }
}
async function* outer(): AsyncGenerator<number, number, number> {
    const n = yield* new Source();
    return n + 10;
}
const a = outer();
console.log(a === a[Symbol.asyncIterator]());
console.log((await a.next()).value, (await a.next(2)).value);
const b = outer(); await b.next();
console.log((await b.throw(new Error("x"))).value, (await b.next()).value);
const c = outer(); await c.next();
console.log((await c.return(9)).value);
//= true
//= closed
//= 3 12
//= closed
//= 4 15
//= closed
//= 9

//# async generator, idle resume enters the body at the call
async function* values() { console.log("entered"); yield 1; }
const iterator = values();
console.log("created");
const request = iterator.next();
console.log("queued");
console.log((await request).value);
//= created
//= entered
//= queued
//= 1

//# level 3 alone async generator, later request leaves ignored rejection unobserved
async function* values(): AsyncGenerator<number, void, unknown> {
    yield 1;
    throw new Error("request failed");
}
const it = values();
await it.next();
void it.next();
console.log((await it.next()).done);
//^ trap Caldril.TypeScript.Runtime.Error: request failed

//# alone async generator, leaving disposes resources before the request settles
class Sync { constructor(readonly name: string) {} [Symbol.dispose]() { console.log("dispose", this.name); } }
async function pause(): Promise<void> {}
class Async {
    constructor(readonly name: string) {}
    async [Symbol.asyncDispose](): Promise<void> { await pause(); console.log("async dispose", this.name); }
}
async function* values(): AsyncGenerator<number, number, void> {
    using a = new Sync("a");
    await using b = new Async("b");
    yield 1;
    yield 2;
    return 3;
}
const ended = values();
for (let step = await ended.next(); !step.done; step = await ended.next()) console.log(step.value);
console.log("ended");
const closed = values();
await closed.next();
console.log((await closed.return(9)).value);
const thrown = values();
await thrown.next();
try { await thrown.throw(new Error("stop")); } catch (e) { console.log(e instanceof Error ? e.message : "?"); }
//= 1
//= 2
//= async dispose b
//= dispose a
//= ended
//= async dispose b
//= dispose a
//= 9
//= async dispose b
//= dispose a
//= stop

//# async generator, promised return is unwrapped at the suspension point
async function* g(err: Error): AsyncGenerator<number, number, unknown> {
    try { console.log("enter"); yield 1; }
    catch (e) { console.log(e === err); yield 2; }
    finally { console.log("finally"); }
    return 3;
}
const e = new Error("reason");
const closed = g(e);
console.log((await closed.return(Promise.resolve(9))).value, (await closed.next()).done);
const it = g(e);
await it.next();
const bad = new Promise<number>((_, reject) => reject(e));
const a = it.return(bad);
const b = it.next();
console.log((await a).value, (await b).value);
try { await it.throw(e); } catch (err) { console.log(e === err); }
console.log((await it.return(Promise.resolve(4))).value);
//= 9 true
//= enter
//= true
//= finally
//= 2 3
//= true
//= 4

//# alone async generator, rejected disposal suppresses the body error
class Bad { async [Symbol.asyncDispose](): Promise<void> { console.log("dispose"); throw new Error("cleanup"); } }
async function make(): Promise<Bad> { return new Bad(); }
async function* values(): AsyncGenerator<number, void, void> {
    for (const n of [1]) {
        await using bad = await make();
        yield n;
        throw new Error("body");
    }
}
const it = values();
console.log((await it.next()).value);
try { await it.next(); } catch (e) {
    if (e instanceof SuppressedError) console.log(e.error instanceof Error ? e.error.message : "?", e.suppressed instanceof Error ? e.suppressed.message : "?");
}
console.log((await it.next()).done);
//= 1
//= dispose
//= cleanup body
//= true

//# async generator, rejection does not consume later requests
async function* g(e: Error): AsyncGenerator<number, number, unknown> {
    console.log("entered"); yield 1; throw e;
}
const reason = new Error("reason");
const unopened = g(reason);
try { await unopened.throw(reason); } catch (e) { console.log(e === reason); }
console.log((await unopened.next()).done);
const it = g(reason);
const a = it.next();
const fault = it.next();
const end = it.next();
console.log((await end).done, (await a).value);
try { await fault; } catch (e) { console.log(e === reason); }
//= true
//= true
//= entered
//= true 1
//= true

//# alone async generator, return at a delegated yield awaits its value
async function* inner(): AsyncGenerator<number, void, unknown> { try { yield 1; yield 2; } finally { log.push("inner"); } }
class Bare {
    [Symbol.asyncIterator]() { let n = 0; return { async next(): Promise<IteratorResult<number, undefined>> { return { done: false, value: ++n }; } }; }
}
const log: string[] = [];
async function* g(): AsyncGenerator<number, number, unknown> {
    try { yield* new Bare(); } catch (e) { log.push("caught"); } finally { log.push("outer"); }
    return 0;
}
async function count(): Promise<void> { for (let i = 1; i < 4; i++) { await ready; log.push("" + i); } }
const ready = Promise.resolve();
async function stop(value: number | Promise<number>): Promise<string> {
    const it = g();
    await it.next();
    log.length = 0;
    const r = await (typeof value === "number" ? it.return(value) : it.return(value));
    return log.join(" ") + " " + r.value + " " + (await it.next()).done;
}
console.log(await stop(9));
console.log(await stop(Promise.resolve(8)));
console.log(await stop(Promise.reject<number>(new Error())));
const it = g();
await it.next();
log.length = 0;
const counting = count();
await it.return(9);
await counting;
console.log(log.indexOf("outer"));
//= outer 9 true
//= outer 8 true
//= caught outer 0 true
//= 2

//# alone async generator, return at a delegated yield awaits its value
async function* inner(): AsyncGenerator<number, void, unknown> { try { yield 1; yield 2; } finally { log.push("inner"); } }
class Bare {
    [Symbol.asyncIterator]() { let n = 0; return { async next(): Promise<IteratorResult<number, undefined>> { return { done: false, value: ++n }; } }; }
}
const log: string[] = [];
async function* g(): AsyncGenerator<number, number, unknown> {
    try { yield* new Map([[1, 1]]).keys(); } catch (e) { log.push("caught"); } finally { log.push("outer"); }
    return 0;
}
async function count(): Promise<void> { for (let i = 1; i < 4; i++) { await ready; log.push("" + i); } }
const ready = Promise.resolve();
async function stop(value: number | Promise<number>): Promise<string> {
    const it = g();
    await it.next();
    log.length = 0;
    const r = await (typeof value === "number" ? it.return(value) : it.return(value));
    return log.join(" ") + " " + r.value + " " + (await it.next()).done;
}
console.log(await stop(9));
console.log(await stop(Promise.resolve(8)));
console.log(await stop(Promise.reject<number>(new Error())));
const it = g();
await it.next();
log.length = 0;
const counting = count();
await it.return(9);
await counting;
console.log(log.indexOf("outer"));
//= outer 9 true
//= outer 8 true
//= caught outer 0 true
//= 2

//# alone async generator, structural async delegate awaits steps and close
class Cursor {
    async next() { return {done: false, value: 6}; }
    async return() { await Promise.resolve(1); console.log("closed"); return {done: true, value: 7}; }
}
class Data { [Symbol.asyncIterator]() { return new Cursor(); } }
async function* outer(): AsyncGenerator<number, void, unknown> {
    try { yield* new Data(); } catch (e) { console.log(e instanceof TypeError); }
}
const it = outer();
console.log((await it.next()).value, (await it.throw(new Error("x"))).done);
//= closed
//= true
//= 6 true

//# async generator, sync delegation awaits promises and closes on rejection
function* inner(fail: boolean): Generator<Promise<number>, Promise<number>, unknown> {
    try {
        yield Promise.resolve(4);
        if (fail) yield new Promise<number>((_, reject) => reject(new Error("bad")));
        return Promise.resolve(7);
    } finally { console.log("close"); }
}
async function* outer(fail: boolean): AsyncGenerator<number, number, unknown> {
    try { const v = yield* inner(fail); return v + 10; }
    catch (e) { return 11; }
}
const a = outer(false);
console.log((await a.next()).value, (await a.next()).value);
const b = outer(true);
console.log((await b.next()).value, (await b.next()).value);
//= close
//= 4 17
//= close
//= 4 11

//# async generator, union operands and promised next keep their distinct semantics
async function* g(x: number | Promise<number>): AsyncGenerator<number, number, Promise<number>> {
    const sent = await (yield x);
    return sent;
}
const a = g(3);
const b = g(Promise.resolve(4));
const one = a.next(); const two = b.next();
console.log((await one).value, (await two).value);
console.log((await a.next(Promise.resolve(5))).value);
function stop(x: number | Promise<number>) { return b.return(x); }
console.log((await stop(Promise.resolve(8))).value);
//= 3 4
//= 5
//= 8

//# alone async store regression, async source functions can store their values in module state
class Box { value: number; constructor(value: number) { this.value = value; } }
const boxes: Box[] = [];
async function remember(value: number): Promise<number> {
    boxes.push(new Box(value));
    return value;
}
async function main(): Promise<number> { return (await remember(3)) as number; }
const result = await main();
if (result !== 3) throw new Error(`unexpected result ${result}`);

//# level 3 async store regression, async source functions read module state and return new values
class Box {
    key: string;
    value: number;
    constructor(key: string, value: number) { this.key = key; this.value = value; }
}
const SCALE = [2, 3, 5];
async function make(key: string, index: number): Promise<Box> {
    return new Box(key, key.length * SCALE[index]);
}
async function run(): Promise<number> {
    const boxes: Box[] = [];
    for (let index = 0; index < 3; index++) boxes.push(await make('ab', index));
    return boxes[0].value + boxes[1].value + boxes[2].value === 20 && boxes[2].key === 'ab' ? 0 : 1;
}
async function main(): Promise<number> { return (await run()); }
const result = await main();
if (result !== 0) throw new Error(`unexpected result ${result}`);

//# big int, big int conversions and mixed comparisons preserve precision
const huge = 9_007_199_254_740_993n;
console.log(huge > 9007199254740992, 9007199254740992 < huge, huge <= 9007199254740992);
console.log(huge < NaN, NaN <= huge, huge >= NaN, NaN > huge);
console.log(1n < 1.25, -1n > -1.25, 0n >= -0, huge < Infinity);
console.log(BigInt(true), BigInt(false), BigInt("  0xFf "), BigInt("0o777"), BigInt("0b11"), BigInt(1048576));
console.log(Number(huge), Number(huge + 2n), Number(1n << 1024n));
console.log(BigInt.asUintN(64, -1n), BigInt.asIntN(64, 0xffffffffffffffffn), BigInt.asIntN(0, 17n));
console.log((1n << 1_048_575n) >> 1_048_575n);
try { BigInt("0xGG"); } catch (err) { console.log(err instanceof SyntaxError); }
try { BigInt(1.5); } catch (err) { console.log(err instanceof RangeError); }
try { 1n / 0n; } catch (err) { console.log(err instanceof RangeError); }
try { 2n ** -1n; } catch (err) { console.log(err instanceof RangeError); }
try { 1n << 1_048_576n; } catch (err) { console.log(err instanceof RangeError); }
try { (1n).toString(37); } catch (err) { console.log(err instanceof RangeError); }
//= true true false
//= false false false false
//= true true true true
//= 1n 0n 255n 511n 3n 1048576n
//= 9007199254740992 9007199254740996 Infinity
//= 18446744073709551615n -1n 0n
//= 1n
//= true
//= true
//= true
//= true
//= true
//= true

//# level 3 big int, erased and generic carriers compare and hash by value
class Box { value: bigint = 4n; }
function equal<T>(a: T, b: T): boolean { return a === b; }
function name(value: unknown): string {
    if (typeof value === "bigint") return `${value + 1n}`;
    return typeof value;
}
function same(a: unknown, b: unknown): boolean { return a === b; }
function key(a: number | string | bigint | null | Box): unknown { return a; }
const p: [bigint, string] = [BigInt("4"), "four"];
const c = new Box();
const dict: Record<string, bigint> = { x: c.value };
const values: bigint[] = [p[0]];
const empty = new Array<bigint>(2).fill(0n);
const set = new Set<bigint>();
const map = new Map<bigint | number, string>();
set.add(dict["x"]!);
map.set(c.value, p[1]);
map.set(4, "number");
const capture = () => c.value;
console.log(values.includes(BigInt("4")), values.indexOf(BigInt("4")), set.has(BigInt("4")), set.size, empty.join(","));
console.log(map.get(BigInt("4")), map.get(4), equal(capture(), BigInt("4")));
console.log(same(key(4n), key(BigInt("4"))), same(key(4n), key(4)),
    name(capture()), name("4"), name(null), name(c));
//= true 0 true 1 0,0
//= four number true
//= true false 5 string object object

//# big int, linked bigints and split mix64
import { splitMix64 } from "BigIntProducer/values.ts";
console.log(splitMix64(0n, 0).toString(16));
//@ BigIntProducer/values.ts
const mask = (1n << 64n) - 1n;
export function splitMix64(seed: bigint, draw: number): bigint {
    let z = (seed + (BigInt(draw) + 1n) * 0x9e3779b97f4a7c15n) & mask;
    z = ((z ^ (z >> 30n)) * 0xbf58476d1ce4e5b9n) & mask;
    z = ((z ^ (z >> 27n)) * 0x94d049bb133111ebn) & mask;
    return z ^ (z >> 31n);
}
//= e220a8397b1dcdaf

//# alone big int, objects optionals generators and tasks carry bigints
interface Pair { x?: bigint; y: bigint | null }
const literal = { a: 1n, b: 2n };
literal.a += literal.b;
literal.a++;
const pair: Pair = { y: null };
console.log(literal.a, literal.b, pair.x === undefined, pair.y === null);
pair.x = 3n;
pair.y = 3n;
console.log(pair.x === pair.y, (pair.x ?? 5n) + 1n);
class Counter {
    static readonly mask = (1n << 64n) - 1n;
    #value = 0n;
    next(): bigint { this.#value += 1n; return this.#value & Counter.mask; }
}
const counter = new Counter();
counter.next();
console.log(Counter.mask, counter.next());
function* fibonacci(): Generator<bigint> {
    let a = 0n, b = 1n;
    while (a < 1_000_000_000_000_000_000_000n) { yield a; [a, b] = [b, a + b]; }
}
let last = 0n;
for (const value of fibonacci()) last = value;
console.log(last);
async function twice(value: bigint): Promise<bigint> { return value * 2n; }
console.log(await twice(21n));
switch (literal.a) { case 4n: console.log("four"); break; default: console.log("other"); }
console.log([3n, 1n, 2n].sort((a, b) => a < b ? -1 : a > b ? 1 : 0).join(), [1n, 2n].map(x => x * x).join());
console.log(9_007_199_254_740_991n, 9_007_199_254_740_992n, 0x1f_ffff_ffff_ffffn, 0x20_0000_0000_0001n);
//= 4n 2n true true
//= true 4n
//= 18446744073709551615n 2n
//= 927372692193078999176n
//= 42n
//= four
//= 1,2,3 1,4
//= 9007199254740991n 9007199254740992n 9007199254740991n 9007199254740993n

//# big int, operators and radices preserve every limb
let value = 0xFFFF_FFFFn + 0b1n;
value *= 0o10n;
value += 13n;
console.log(value, value / -8n, value % -8n, -value / 8n, -value % 8n);
console.log((-3n) ** 5n, ~value, (value & 255n), (value | 255n), (value ^ 15n));
console.log(-value >> 32n, -value << -32n, 1n << 64n, 1n >> -64n);
const before = value++;
const after = --value;
console.log(before === after, value !== after, value.toString(16), value.toString(2));
console.log(String(5n), `${5n}`, "value=" + 5n, 5n + " units");
//= 34359738381n -4294967297n 5n -4294967297n -5n
//= -243n -34359738382n 13n 34359738623n 34359738370n
//= -9n -9n 18446744073709551616n 18446744073709551616n
//= true false 80000000d 100000000000000000000000000000001101
//= 5 5 value=5 5 units

//# builtin array regression, array named imports and parameters keep their own methods
class Factory { from(n: number): number { return 2 * n; } }
function call(Array: Factory): number { return Array.from(4); }
console.log(call(new Factory()));
//= 8

//# level 3 capability, a form whose branch is gone runs
let calls = 0;
const list = [1, 2, 3], at = () => { calls++; return list; };
if (at().length > 0) at().length--;
console.log(list.length, calls);
//= 2 2

//# capability, a form whose branch is gone runs
function f<T extends Iterable<number>>(items: T): string { const hook = items[Symbol.iterator]; return typeof hook; }
console.log(f([1]));
function* g(): Generator<number> { yield 1; }
for (const x of g()[Symbol.iterator]()) console.log(x);
//= function
//= 1

//# captured narrowing regression, immutable guard facts hold in lambdas created after the guard
interface Point { x: number; y: number; }
interface Vertex { point?: Point; }
function nearAny(vertex: Vertex, targets: number[]): boolean {
    const a = vertex.point;
    if (a === undefined) return false;
    return targets.some((t) => Math.abs(a.x - t) < 0.5 && targets.every((u) => a.y > u - 100));
}
function makeReader(vertex: Vertex): () => number {
    const a = vertex.point;
    if (a === undefined) return () => -1.5;
    return () => a.x + a.y;
}
function main(): number {
    const vertex: Vertex = { point: { x: 2, y: 3 } };
    const empty: Vertex = {};
    if (!nearAny(vertex, [7, 2.25])) return 1;
    if (nearAny(vertex, [7])) return 2;
    if (nearAny(empty, [2])) return 3;
    const read = makeReader(vertex);
    const readers = [read, makeReader(empty)];
    if (read() !== 5 || read() !== 5) return 4;
    if (readers[1]() !== -1.5) return 5;
    return 0;
}
const result = main();
if (result !== 0) throw new Error(`unexpected result ${result}`);

//# captured narrowing regression, string and undefined unions join text by their runtime alternative
interface Result { feature: string; message?: string; }
function describe(r: Result): string { return `${r.feature}: ${r.message}`; }
function append(text: string, extra: string | undefined): string { let result = text; result = result + extra; return result; }
function maybe(value: string | undefined | null): string { return 'value=' + value; }
function main(): number {
    if (describe({ feature: 'f1', message: 'bad edge' }) !== 'f1: bad edge') return 1;
    if (describe({ feature: 'f2' }) !== 'f2: undefined') return 2;
    if (append('a', 'b') !== 'ab' || append('a', undefined) !== 'aundefined') return 3;
    if (maybe(null) !== 'value=null' || maybe(undefined) !== 'value=undefined' || maybe('x') !== 'value=x') return 4;
    return 0;
}
const result = main();
if (result !== 0) throw new Error(`unexpected result ${result}`);

//# captured narrowing regression, union and string choice captures use their runtime carrier
type Mode = 'fast' | 'slow';
function probe(mode: Mode, value: string | undefined): () => string {
    return () => mode + ':' + (typeof value === 'undefined' ? 'none' : value);
}
function main(): number {
    if (probe('slow', undefined)() !== 'slow:none') return 1;
    if (probe('fast', 'abc')() !== 'fast:abc') return 2;
    return 0;
}
const result = main();
if (result !== 0) throw new Error(`unexpected result ${result}`);

//# level 2 Refused for treating a readonly member as writable — class view and union read, reading a narrow cause checks the shared cell
class E extends Error {
  override readonly cause: number | undefined = 1;
}
function replace(e: Error): void { e.cause = "outside the declared type"; }
function read(e: E): unknown { return e.cause; }
const e = new E();
replace(e);
console.log(typeof read(e));
//! Treating a readonly member as writable is not in Caldril at level 2. The source type is 'E' and the destination is 'Error' at 'cause'. Make a writable copy first.

//# class view and union read, runs
interface Entry<T> { value: T; get(): T }
class Cell<T> {
  value: T;
  constructor(value: T) { this.value = value; }
  get(): T { return this.value; }
}
function enter<T>(c: Cell<T>): Entry<T> { return c; }
const c = new Cell(1);
const e = enter(c);
e.value = 12;
interface Indexed { get(i: number): number }
function first(x: Indexed): number { return x.get(0); }
console.log(e === c, first(c), enter(new Cell("s")).get());
//= true 12 s

//# level 3 class view and union read, runs
type Column = { kind: "text"; values: readonly string[] } | { kind: "number"; values: readonly number[] };
let reads = 0;
function column(x: Column): Column { reads++; return x; }
function index(): number { reads++; return 0; }
function print(c: Column): void {
  const { values } = column(c);
  console.log(values.length, values[index()]);
}
print({kind: "number", values: [5]}); print({kind: "text", values: ["s"]});
console.log(reads);
//= 1 5
//= 1 s
//= 4

//# level 3 code point string, an index loop over ascii is linear
const s = "abababababababab";
let count = 0;
let same = 0;
let codes = 0;
for (let i = 0; i < s.length; i++) {
    if (s.charAt(i) === "a") count++;
    if (s[i] === s.at(i - s.length)) same++;
    codes += s.codePointAt(i)!;
}
console.log(count === 8, same === 16, codes === 1560);
//= true true true

//# code point string, positions count UTF-16 units while iteration counts code points
const t = "é😀".repeat(5000);
let wide = 0;
for (let i = 0; i < t.length; i++) { if (t.charAt(i) === "😀") wide++; }
console.log(`${t.length} ${wide}`);
console.log(`${t.indexOf("😀é", 9000)} ${t.lastIndexOf("é")} ${t.slice(-3)} ${t.substring(14997)} ${t.split("😀").length}`);
let points = 0;
for (const c of t) { points += c.codePointAt(0) === 0x1F600 ? 1 : 0; }
console.log(points);
//= 15000 0
//= 9001 14997 é😀 é😀 5001
//= 5000

//# level 3 code point string, searches over a long string find positions
const s = "x".repeat(50000) + "needle" + "y".repeat(50000);
console.log(`${s.indexOf("needle")} ${s.lastIndexOf("y")} ${s.includes("needlex")} ${s.includes("needle", 50000)} ${s.includes("needle", 50001)}`);
console.log(`${s.split("e").length} ${s.indexOf("y", 60000)} ${s.lastIndexOf("x", 10)} ${s.lastIndexOf("needle", 49999)} ${s.lastIndexOf("needle", 50000)}`);
const parts = s.split("ee");
console.log(`${parts.length} ${parts[0].length} ${parts[1].slice(0, 5)} ${parts[1].length + parts[0].length}`);
console.log(`${"aaa".lastIndexOf("aa")} ${"abc".lastIndexOf("")} ${"abc".lastIndexOf("", 1)} ${"abcabc".lastIndexOf("abc", 2)} ${"abcabc".lastIndexOf("abc", 3)}`);
console.log(`${"".split(",").length} ${"a,b,".split(",").length} ${"abc".indexOf("", 10)} ${"abc".indexOf("c", -3)} ${"a,b,c".split(",", 2).length}`);
//= 50000 100005 false true false
//= 4 60000 10 -1 50000
//= 2 50001 dleyy 100004
//= 1 3 1 0 3
//= 1 3 3 2 2

//# collection regression, map get boxes scalars and keeps reference identity
class Cell { count: number = 0; }
function main(): number {
    const cells = new Map<string, Cell>();
    const cell = new Cell();
    cells.set('a', cell);
    const found = cells.get('a');
    if (found === undefined) return 1;
    found.count = 5;
    if (cell.count !== 5 || found !== cell) return 2;
    const flags = new Map<number, boolean>([[1, true], [2, false]]);
    const two = flags.get(2);
    if (two === undefined || two) return 3;
    if (flags.get(3) !== undefined) return 4;
    return 0;
}
const result = main();
if (result !== 0) throw new Error(`unexpected result ${result}`);

//# compound carrier, absence in witnessed parameters and results
class Slot<T> {
  items: (T | undefined)[] = [];
  pick(value?: T): T | undefined { if (value !== undefined) return value; return undefined; }
  read(value?: { item: T }): T | undefined { return value?.item; }
  empty(): T | undefined { let x: T | undefined; return x; }
}
function check<T>(s: Slot<T>, value: T): void {
  console.log(s.pick() === undefined, s.pick(value) === value,
    s.read() === undefined, s.read({item: value}) === value, s.empty() === undefined);
}
check(new Slot<number>(), 0);
check(new Slot<string>(), "");
//= true true true true true
//= true true true true true

//# compound carrier, caller supplies compound storage across modules
import { Field, make, pass, nested, visit } from "./library.ts";
import type { Payload } from "./library.ts";
class Item { id = 42; }

function primitive(value: number): void {
  const inspect = (p: Payload<number>): boolean => p.item === value;
  const original = make<number>(value);
  const parameter = pass<number>(original);
  const box = nested<number>(original);
  const field = new Field<number>(value).item;
  console.log(inspect(original), inspect(field), inspect(parameter), original === parameter, box.item === original,
    visit<number>(() => box.item, p => p === original && inspect(p)));
}
primitive(0);

function union(value: number | string): void {
  const inspect = (p: Payload<number | string>): boolean => p.item === value;
  const original = make<number | string>(value);
  const parameter = pass<number | string>(original);
  const box = nested<number | string>(original);
  const field = new Field<number | string>(value).item;
  console.log(inspect(original), inspect(field), inspect(parameter), original === parameter, box.item === original,
    visit<number | string>(() => box.item, p => p === original && inspect(p)));
}
union('word');

function instance(value: Item): void {
  const inspect = (p: Payload<Item>): boolean => p.item === value;
  const original = make<Item>(value);
  const parameter = pass<Item>(original);
  const box = nested<Item>(original);
  const field = new Field<Item>(value).item;
  console.log(inspect(original), inspect(field), inspect(parameter), original === parameter, box.item === original,
    visit<Item>(() => box.item, p => p === original && inspect(p)));
}
instance(new Item());
//@ library.ts
export class Cell<T> {
  item: T;
  constructor(item: T) { this.item = item; }
}
export type Payload<T> = { item: T | undefined };
export function make<T>(v: T): Payload<T> { return { item: v }; }
export class Field<T> {
  item: Payload<T>;
  constructor(v: T) { this.item = make<T>(v); }
}
export function pass<T>(p: Payload<T>): Payload<T> { return p; }
export function nested<T>(p: Payload<T>): Cell<Payload<T>> {
  return new Cell<Payload<T>>(p);
}
export function visit<T>(create: () => Payload<T>, inspect: (p: Payload<T>) => boolean): boolean {
  return inspect(create());
}
//= true true true true true true
//= true true true true true true
//= true true true true true true

//# compound carrier, caller supplies compound storage across modules
import { Field, make, pass, nested, visit } from "./library.ts";
import type { Payload } from "./library.ts";
class Item { id = 42; }

function primitive(value: number): void {
  const inspect = (p: Payload<number>): boolean => p.get('x')?.[0] === 17 && p.get('x')?.[1] === value;
  const original = make<number>(value);
  const parameter = pass<number>(original);
  const box = nested<number>(original);
  const field = new Field<number>(value).item;
  console.log(inspect(original), inspect(field), inspect(parameter), original === parameter, box.item === original,
    visit<number>(() => box.item, p => p === original && inspect(p)));
}
primitive(0);

function union(value: number | string): void {
  const inspect = (p: Payload<number | string>): boolean => p.get('x')?.[0] === 17 && p.get('x')?.[1] === value;
  const original = make<number | string>(value);
  const parameter = pass<number | string>(original);
  const box = nested<number | string>(original);
  const field = new Field<number | string>(value).item;
  console.log(inspect(original), inspect(field), inspect(parameter), original === parameter, box.item === original,
    visit<number | string>(() => box.item, p => p === original && inspect(p)));
}
union('word');

function instance(value: Item): void {
  const inspect = (p: Payload<Item>): boolean => p.get('x')?.[0] === 17 && p.get('x')?.[1] === value;
  const original = make<Item>(value);
  const parameter = pass<Item>(original);
  const box = nested<Item>(original);
  const field = new Field<Item>(value).item;
  console.log(inspect(original), inspect(field), inspect(parameter), original === parameter, box.item === original,
    visit<Item>(() => box.item, p => p === original && inspect(p)));
}
instance(new Item());
//@ library.ts
export class Cell<T> {
  item: T;
  constructor(item: T) { this.item = item; }
}
export type Payload<T> = Map<string, [number, T | undefined]>;
export function make<T>(v: T): Payload<T> { return new Map<string, [number, T | undefined]>().set('x', [17, v]); }
export class Field<T> {
  item: Payload<T>;
  constructor(v: T) { this.item = make<T>(v); }
}
export function pass<T>(p: Payload<T>): Payload<T> { return p; }
export function nested<T>(p: Payload<T>): Cell<Payload<T>> {
  return new Cell<Payload<T>>(p);
}
export function visit<T>(create: () => Payload<T>, inspect: (p: Payload<T>) => boolean): boolean {
  return inspect(create());
}
//= true true true true true true
//= true true true true true true
//= true true true true true true

//# compound carrier, finite recursive call can permute nested carrier arguments
function check<A, B>(a: A, b: B, swap: boolean): boolean {
  const pair: [A[], number[]] = [[a], [1]];
  return swap ? check<B, A>(b, a, false) : pair[0][0] === a;
}
console.log(check<number, string>(0, "s", true), check<string, number>("s", 0, true));
//= true true

//# compound carrier, generic override builds the base slots carrier
class Base {
  build<T>(value: T): [number, T] { return [1, value]; }
}
class Derived extends Base {
  override build<U>(value: U): [number, U] { return [2, value]; }
}
function check(base: Base): void {
  const pair = base.build(0);
  console.log(pair[0], pair[1], base.build("s")[1]);
}
check(new Base());
check(new Derived());
//= 1 0 s
//= 2 0 s

//# compound carrier, local generic arrow forwards carriers through its capture
class Slot<T> {
  items: (T | undefined)[];
  constructor(value: T) { this.items = [value]; }
}
function check<T>(value: T): boolean {
  let calls = 0;
  const get = <U>(slot: Slot<U>): (U | undefined)[] => { calls++; return slot.items; };
  const slot = new Slot<T>(value);
  const result = get(slot);
  return result === slot.items && result[0] === value && calls === 1;
}
console.log(check("text"), check(0));
//= true true

//# compound carrier, operators inspect the value inside a witnessed union
type Step<T> = { kind: "ok"; value: T } | { kind: "end"; stop: boolean };
class Checks<T> {
  step: Step<T>;
  data: T[] | string;
  constructor(step: Step<T>, data: T[] | string) { this.step = step; this.data = data; }
  show(): void { console.log("value" in this.step, Array.isArray(this.data)); }
}
new Checks<number>({kind: "ok", value: 0}, [0]).show();
new Checks<string>({kind: "end", stop: true}, "").show();
//= true true
//= false false

//# console regression, console log writes one text line and evaluates it once
let count = 0; function next(): string { ++count; return "line"; }
console.log(next()); console.log(count);
//= line
//= 1

//# constructor value, class identity survives storage
class Part {}
function identity(c: typeof Part): typeof Part { return c; }
const parts = new Set<typeof Part>();
parts.add(identity(Part));
console.log(parts.has(Part), identity(Part) === Part);
//= true true

//# constructor value, construct imported class value
import { Part, get } from "Parts/part.ts";
const f: new () => Part = Part;
console.log(new f().size, f === get());
//@ Parts/part.ts
export class Part { size: number = 7; }
export function get(): typeof Part { return Part; }
//= 7 true

//# constructor value, generic factory infers its result
class Shaft { size = 6; }
function make<T>(c: new () => T): T { return new c(); }
console.log(make(Shaft).size);
//= 6

//# constructor value, overloaded class takes the contexts signature
class Part {
  readonly text: string;
  constructor();
  constructor(n: number);
  constructor(s: string);
  constructor(x?: string | number) { this.text = x === undefined ? "none" : typeof x === "number" ? `n${x}` : `s${x}`; }
}
function byNumber(c: new (n: number) => Part): string { return new c(1).text; }
function byString(c: new (s: string) => Part): string { return new c("a").text; }
const plain: new () => Part = Part;
const a: new (n: number) => Part = Part;
const b: new (n: number) => Part = Part;
console.log(`${byNumber(Part)} ${byString(Part)} ${new plain().text} ${new a(7).text} ${a === b}`);
//= n1 sa none n7 true

//# constructor value, static method uses exact class
class Part { static create(): number { return 12; } }
function get(): typeof Part { console.log("get"); return Part; }
console.log(get().create());
//= get
//= 12

//# constructor value, stored constructor runs initializers
class Part { size = 2; constructor(n: number) { this.size += n; } }
class LongPart extends Part { constructor(n: number) { super(n * 2); } }
class Jig { part: new (n: number) => Part = Part; }
const jig = new Jig();
jig.part = LongPart;
console.log(new jig.part(5).size);
//= 12

//# constructor value, stored constructor tests its class
class Shape { name = "shape"; }
class Circle extends Shape { r = 1; }
class Square extends Shape { side = 2; }
class Bolt extends Square { thread = 7; }
function isA(x: Shape, c: new () => Shape): boolean { return x instanceof c; }
function thread(xs: Shape[], c: new () => Bolt): number { for (const x of xs) { if (x instanceof c) return x.thread; } return -1; }
function log<T>(s: string, v: T): T { console.log(s); return v; }
const kinds: (new () => Shape)[] = [Circle, Square, Shape];
const items = [new Circle(), new Bolt(), new Shape()];
console.log(items.map(item => kinds.map(k => isA(item, k) ? "1" : "0").join("")).join(" "));
console.log(thread(items, Bolt), log("left", new Circle()) instanceof log("right", Circle));
//= 101 011 001
//= left
//= right
//= 7 true

//# constructor value, stored library constructor tests its class
import { Base, Named, hidden, makeHidden } from "Kinds/kinds.ts";
function isBase(x: Base, c: new () => Base): boolean { return x instanceof c; }
function isNamed(x: Base, c: new () => Named): boolean { return x instanceof c; }
console.log(isNamed(new Named(), Named), isNamed(new Base(), Named), isBase(makeHidden(), Base));
console.log(isBase(makeHidden(), hidden()));
//@ Kinds/kinds.ts
export class Base { tag = 1; }
export class Named extends Base {}
class Hidden extends Base {}
export function hidden(): new () => Base { return Hidden; }
export function makeHidden(): Base { return new Hidden(); }
//= true false true
//= true

//# contract regression, exported optional defaults survive separate compilation
import { missing } from "Options/options.ts";
console.log(missing({}), missing({title: "present"}), missing({count: 0}));
//@ Options/options.ts
export interface Options { title?: string; count?: number; }
export function missing(value: Options): boolean {
  return value.title === undefined && value.count === undefined;
}
//= true false false

//# level 3 crash regression, ordinary code works
interface F { f(): number } const o = [{ f: () => 1 }] satisfies F[]; console.log(o[0]!.f());
//= 1

//# crash regression, ordinary code works
class C { x = 1; } const o = { c: new C() } satisfies { c: { x: number } }; console.log(o.c instanceof C);
//= true

//# cross module presence, another project tells null from undefined
import { type Entry, type Kind, entry, text, pick, seen } from "Nulls/nulls.ts";
function here(e: Entry): string { return `${"v" in e} ${e.v === null} ${e.v === undefined} ${typeof e.v}`; }
for (const kind of ["null", "undefined", "missing"] as Kind[]) {
  const e = entry(kind), copy: Entry = { v: 1, ...e };
  console.log(text(e), here(e) === text(e), here(copy) === text(copy), copy.v);
}
console.log(text({ v: null }), "|", text({ v: undefined }), "|", text({}));
console.log(pick(null), pick(undefined), pick(2), seen([null, undefined, null, 1]));
//@ Nulls/nulls.ts
export interface Entry { v?: number | null }
export type Kind = "null" | "undefined" | "missing";
export function entry(kind: Kind): Entry {
  return kind === "null" ? { v: null } : kind === "undefined" ? { v: undefined } : {};
}
export function text(e: Entry): string { return `${"v" in e} ${e.v === null} ${e.v === undefined} ${typeof e.v}`; }
export function pick(v: number | null | undefined = 7): string { return `${v}`; }
export function seen(vs: (number | null | undefined)[]): string { return `${new Set(vs).size} ${vs.indexOf(undefined)}`; }
export function nothing(): number | null { return null; }
export function unset(): number | undefined { return undefined; }
export function report(a: Entry, b: Entry, c: Entry, n: number | null, u: number | undefined): string {
  return [text(a), text(b), text(c), `${n === null} ${u === undefined} ${n} ${u} ${JSON.stringify({ n, u })}`].join("\n");
}
// CrossModulePresenceTests.AnotherProjectTellsNullFromUndefined checks the same copy at level 3.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 3 cross module presence, another projects view asks for its own members
import { ask } from "Lib/ask.ts";
interface Narrow { n: number }
interface Loose { readonly t?: string; readonly n: number; readonly s?: string; readonly u?: number }
const narrow: Narrow = { n: 1 };
const loose: Loose = { n: 1, u: undefined };
const other: Loose = { n: 1, t: undefined };
console.log(ask(narrow));
console.log(ask(loose));
console.log(ask(other));
//@ Lib/ask.ts
export interface Wide { readonly s?: string; readonly t?: string; readonly n: number }
export function ask(w: Wide): string { return `${"s" in w} ${"t" in w} ${{ ...{ s: "d" }, ...w }.s}`; }
//! Keeping a narrowed object type while another reference can change it is not in Caldril at level 3. The source type is 'Narrow' and the destination is 'Wide' at 's'. Use a readonly view with stable member types.

//# declaration policy, it runs
const out: number[] = []; for (const i of [1, 2]) { const g = (): number => x + i; const x: number = 1; out.push(g()); } console.log(out.join(" "));
//= 2 3

//# alone declaration policy, it runs
export interface Part { size: number; } export const Parts: Provision<Part> = Symbol("parts"); export class A implements Part { size: number = 1; } const B = A; provide(Parts, B); export default Parts; export { Parts as Named }; export function n(): number { return 1; }

//# declaration syntax parity, a binding hole still consumes the corresponding value
const [, second] = [1, 2]; console.log(second);
//= 2

//# level 3 default gap regression, defaults run only when omitted after explicit arguments and allocate fresh arrays
function tick(label: string): number { console.log(label); return 3; }
function value(x: number, y: number = tick("default")): number { return x + y; }
function fresh(xs: number[] = [1]): number { xs[0] += 1; return xs[0]; }
function main(): number {
  if (value(tick("explicit")) !== 6) return 1;
  if (value(1, 2) !== 3) return 2;
  if (fresh() !== 2 || fresh() !== 2) return 3;
  return 0;
}
const result = main();
if (result !== 0) throw new Error(`unexpected result ${result}`);
//= explicit
//= default

//# default gap regression, earlier parameter closures and nested default calls keep their own values
function copy(value: number, result: number = value + 1): number { return result; }
function compute(value: number, next: number = copy(value), result: number = copy(next)): number { return result; }
function invoke(value: number, fn: () => number = (): number => value): number { return fn(); }
function main(): number {
  const value: number = 99;
  if (compute(4) !== 6 || invoke(7) !== 7 || invoke(8) !== 8) return 1;
  return value === 99 ? 0 : 2;
}
const result = main();
if (result !== 0) throw new Error(`unexpected result ${result}`);

//# level 3 default gap regression, earlier parameters and chained defaults use saved values in declaration scope
function tick(value: number): number { console.log(value); return value; }
function mutate(values: number[]): number { values[0] = 9; return 2; }
function observed(first: number, second: number, third: number = first): number { return first * 100 + second * 10 + third; }
function value(first: number, second: number = tick(first + 1), third: number = second + first, ...rest: number[]): number {
  return first * 100 + second * 10 + third + rest.length;
}
function main(): number {
  const first: number = 99;
  const second: number = 88;
  if (value(tick(2)) !== 235) return 1;
  if (value(tick(4), tick(5)) !== 459) return 2;
  if (value(tick(6), tick(7), tick(8), tick(9)) !== 679) return 3;
  const source: number[] = [1];
  if (observed(source[0], mutate(source)) !== 121 || source[0] !== 9) return 5;
  return first === 99 && second === 88 ? 0 : 4;
}
const result = main();
if (result !== 0) throw new Error(`unexpected result ${result}`);
//= 2
//= 3
//= 4
//= 5
//= 6
//= 7
//= 8
//= 9

//# dictionary regression, dictionary access preserves missing values and evaluates assignments once
interface Pt {x: number; y: number;}
class Counter { value: number = 0; }
function main(): number {
  const points: Record<string, Pt | undefined> = {};
  const counter = new Counter();
  const target = (): Record<string, Pt | undefined> => { counter.value += 1; return points; };
  const key = (): string => { counter.value += 10; return 'first'; };
  const point = (): Pt => { counter.value += 100; return {x: 5, y: 6}; };
  const written = (target()[key()] = point());
  if (counter.value !== 111) return (20 + counter.value) as number;
  if (written.x !== 5) return 1;
  points.extra = {x: 7, y: 8};
  const first = points['first'];
  if (first === undefined) return 2;
  if (first.y !== 6) return 3;
  const extra = points.extra;
  if (extra === undefined) return 4;
  if (extra.x !== 7 || points.missing !== undefined) return 5;
  const numeric: Record<string, number | undefined> = {};
  numeric['answer'] = 9007199254740991;
  const answer = numeric.answer;
  if (typeof answer !== 'number') return 6;
  if (answer !== 9007199254740991 || typeof numeric.absent !== 'undefined') return 7;
  return Object.entries(points).length === 2 ? 0 : 8;
}
const result = main();
if (result !== 0) throw new Error(`unexpected result ${result}`);

//# erased carrier and open method, nested pair built and opened inside a generic callback
function pair<A, B>(a: A, b: B): [A, B] { return [a, b]; }
function map<T, U>(value: T, transform: (value: T) => U): U { return transform(value); }
function three<A, B, C>(a: A, b: B, c: C): [A, B, C] {
  return map(pair(pair(a, b), c), ([[x, y], z]): [A, B, C] => [x, y, z]);
}
console.log(three(1, 2, 3).join(","));
console.log(three("left", false, "right").join(","));
//= 1,2,3
//= left,false,right

//# level 3 erased carrier and open method, nested parameter and loop patterns read the instantiated position
type Row<A, B> = [[A, B], string];
function first<A, B>([[a], label]: Row<A, B>): A {
  console.log(label);
  return a;
}
function seconds<A, B>(rows: Row<A, B>[]): B[] {
  const result: B[] = [];
  for (const [[, b], label] of rows) { console.log(label); result.push(b); }
  return result;
}
const numbers: Row<number, number> = [[1, 2], "numbers"];
const mixed: Row<string, boolean> = [["yes", false], "mixed"];
console.log(first(numbers), first(mixed));
console.log(seconds([numbers])[0], seconds([mixed])[0]);
//= numbers
//= mixed
//= 1 yes
//= numbers
//= mixed
//= 2 false

//# erased carrier and open method, nullable argument of returned class keeps its nominal instantiation
class Cell<T> {
  value: T;
  constructor(v: T) { this.value = v; }
  optional(): Cell<T | undefined> { return new Cell<T | undefined>(this.value); }
}
const cell = new Cell("hello").optional();
console.log(cell.value);
//= hello

//# level 3 erased carrier and open method, nullable element witness reaches a constrained method read
interface Rows<A> { read(): (A | undefined)[]; }
function first<A, C extends Rows<A>>(v: C): A | undefined {
  const get = v.read;
  return get()[0];
}
class Items { read(): (string | undefined)[] { return ["ok"]; } }
console.log(first<string, Items>(new Items()));
//= ok

//# level 3 erased carrier and open method, optional method in field and required method as callback keep their signatures
interface Action<T> { apply(value: T): T; undo?(value: T): T; }
class Saved<T> {
  readonly undo: ((value: T) => T) | undefined;
  readonly apply: (value: T) => T;
  constructor(action: Action<T>) { this.undo = action.undo; this.apply = action.apply; }
}
function apply<T>(action: Action<T>, values: T[]): T[] { return values.map(action.apply); }
function getUndo<T, C extends Action<T>>(action: C): ((v: T) => T) | undefined {
  const { undo } = action;
  return undo;
}
function undo<T>(action: Action<T>, values: T[]): T[] {
  const callback = action.undo;
  return callback === undefined ? values : values.map(callback);
}
const n: Action<number> = { apply(v) { return v + 1; }, undo(v) { return v - 1; } };
const s: Action<string> = { apply(v) { return v + "!"; } };
console.log(`${apply(n, [1, 2]).join(",")} ${apply(s, ["hi"])[0]}`);
console.log(new Saved(n).undo?.(5), getUndo<string, Action<string>>(s) === undefined);
console.log(getUndo<number, Action<number>>(n)?.(9), new Saved(s).apply("ok"));
console.log(`${undo(n, [7])[0]} ${undo(s, ["unchanged"])[0]}`);
//= 2,3 hi!
//= 4 true
//= 8 ok!
//= 6 unchanged

//# level 3 A constrained method read evaluates the receiver once and returns the same unbound function
// spec: CMP-HIL-014(1)
interface Reader<T> { read(value: T): T; }
class Source { value = 2; read(n: number): number { return this.value + n; } }
function pick<T, C extends Reader<T>>(next: () => C): (v: T) => T { return next().read; }
const source = new Source();
let reads = 0;
function next(): Source { reads++; return source; }
const a = pick<number, Source>(next);
const b = pick<number, Source>(next);
const alias = a;
source.value = 5;
try { a(3); } catch (e) { console.log(e instanceof TypeError); }
try { b(2); } catch (e) { console.log(e instanceof TypeError); }
console.log(source.read(3), source.read(2), reads, a === alias, a === b);
//= true
//= true
//= 8 7 2 true true

//# level 3 erased carrier and open method, tuple carriers in constraints reach method and field reads
interface Rows<A, B> { row: [A, B]; read(): [A, B]; }
function first<A, B, C extends Rows<A, B>>(rows: C): A {
  const get = rows.read;
  const [a] = get();
  return a;
}
function second<A, B, C extends Rows<A, B>>({row: [, b]}: C): B { return b; }
function forwarded<A, B, C extends Rows<A, B>>(rows: C): A { return first<A, B, C>(rows); }
class Numbers {
  row: [number, number] = [1, 2];
  read(): [number, number] { return [3, 4]; }
}
const rows = new Numbers();
console.log(forwarded<number, number, Numbers>(rows), second<number, number, Numbers>(rows));
//= 3 2

//# error object, a caught error is an ordinary value
const kept: Error[] = [];
function describe(e: Error): string {
  return e.name + ": " + e.message;
}
try { throw new TypeError("first"); } catch (e) { if (e instanceof Error) { kept.push(e); console.log(describe(e)); } }
try {
  throw new Error("one");
} catch (e) {
  const again = (): void => { throw e; };
  try { again(); } catch (f) { console.log(f === e, f === kept[0]); }
}
try {
  throw new Error("a");
} catch (e) {
  e = new Error("b");
  try { throw e; } catch (f) { if (f instanceof Error) console.log(f.message); }
}
//= TypeError: first
//= true false
//= b

//# alone error object, an error object crosses an await
class Oops extends Error {
  code: number;
  constructor(code: number) {
    super("oops");
    this.code = code;
  }
}
async function work(): Promise<number> {
  throw new Oops(7);
}
async function run(): Promise<void> {
  try {
    await work();
  } catch (e) {
    if (e instanceof Oops) console.log(e.code + " " + e.message);
  }
}
await run();
//= 7 oops

//# error object, names and messages follow the constructing class
class Plain extends Error {}
const errors: Error[] = [new Error("a"), new Plain("b"), new RangeError("c"), new TypeError(), new Error()];
for (const e of errors) console.log("[" + e.name + "] [" + e.message + "]");
const r = new RangeError("r");
console.log(r instanceof Error, r instanceof RangeError, r instanceof TypeError);
//= [Error] [a]
//= [Error] [b]
//= [RangeError] [c]
//= [TypeError] []
//= [Error] []
//= true true false

//# Both an Error and a number retain their value through catch.
function rethrow(x: Error | number): void { throw x; }
try { rethrow(new Error("fine")); } catch (e) { if (e instanceof Error) console.log(e.message); }
try { rethrow(5); } catch (e) { console.log(e === 5); }
//= fine
//= true

//# exception lowering, a caught error is thrown again unchanged
function nested(): void {
  try {
    try {
      throw new Error("inner");
    } catch (e) {
      if (e instanceof Error) console.log("first: " + e.message);
      throw e;
    } finally {
      console.log("inner finally");
    }
  } catch (e) {
    if (!(e instanceof Error)) throw e;
    console.log("second: " + e.message);
  }
}
nested();
let tries = 0;
while (true) {
  tries++;
  try {
    if (tries < 3) throw new Error("attempt " + tries);
    console.log("succeeded on " + tries);
    break;
  } catch (e) {
    if (e instanceof Error) console.log(e.message + " failed");
  }
}
//= first: inner
//= inner finally
//= second: inner
//= attempt 1 failed
//= attempt 2 failed
//= succeeded on 3

//# exception lowering, a closure keeps the error its catch caught
let saved: () => string = () => "none";
try { throw new Error("kept"); } catch (e) {
  saved = () => e instanceof Error ? e.message : "?";
}
console.log(saved());
let again: () => void = () => { };
try { throw new Error("later"); } catch (e) { again = () => { throw e; }; }
try { again(); } catch (f) { if (f instanceof Error) console.log("again: " + f.message); }
let chain: () => string = () => "end";
for (let i = 0; i < 3; i++) {
  try { if (i !== 1) throw new Error("e" + i); } catch (e) {
    const before = chain;
    chain = () => (e instanceof Error ? e.message : "?") + " " + before();
  }
}
console.log(chain());
//= kept
//= again: later
//= e2 e0 end

//# exception lowering, a finally runs on every way out of its try
function steps(n: number): number {
  let total = 0;
  for (let i = 0; i < n; i++) {
    try {
      if (i === 1) continue;
      if (i === 3) break;
      total += 10;
    } finally {
      total += 1;
      console.log("finally " + i);
    }
  }
  return total;
}
console.log(steps(5));
function early(): string {
  try {
    return "from try";
  } finally {
    console.log("cleanup");
  }
}
console.log(early());
function throwing(): void {
  try {
    throw new Error("from try");
  } catch (e) {
    throw new Error("from catch");
  } finally {
    console.log("finally after the catch threw");
  }
}
try { throwing(); } catch (e) { if (e instanceof Error) console.log(e.message); }
function replaced(): void {
  try {
    throw new Error("pending");
  } finally {
    throw new Error("replacement");
  }
}
try { replaced(); } catch (e) { if (e instanceof Error) console.log(e.message); }
//= finally 0
//= finally 1
//= finally 2
//= finally 3
//= 24
//= cleanup
//= from try
//= finally after the catch threw
//= from catch
//= replacement

//# exception lowering, a function that only throws needs no return
function fail(message: string): never { throw new Error(message); }
function check(n: number): number {
  if (n < 0) fail("negative: " + n);
  return n * 2;
}
function positive(n: number): number {
  if (n > 0) return n;
  throw new Error("not positive: " + n);
}
function name(n: number): string {
  switch (n) {
    case 1: return "one";
    case 2: return "two";
    default: throw new Error("no name for " + n);
  }
}
const quit = () => { throw new Error("from an arrow"); };
console.log(check(4));
try { check(-1); } catch (e) { if (e instanceof Error) console.log(e.message); }
console.log(positive(5));
try { positive(0); } catch (e) { if (e instanceof Error) console.log(e.message); }
console.log(name(2));
try { name(3); } catch (e) { if (e instanceof Error) console.log(e.message); }
try { quit(); } catch (e) { if (e instanceof Error) console.log(e.message); }
//= 8
//= negative: -1
//= 5
//= not positive: 0
//= two
//= no name for 3
//= from an arrow

//# exception lowering, a try works in closures methods and constructors
const safe = (n: number): string => {
  try {
    if (n < 0) throw new Error("neg");
    return "ok " + n;
  } catch (e) {
    return e instanceof Error ? "bad " + e.message : "?";
  } finally {
    console.log("closure finally " + n);
  }
};
console.log(safe(1)); console.log(safe(-1));
class Account {
  balance: number = 0;
  constructor(start: number) {
    if (start < 0) throw new Error("negative start");
    this.balance = start;
  }
  withdraw(amount: number): number {
    try {
      if (amount > this.balance) throw new Error("insufficient: " + this.balance);
      this.balance -= amount;
      return this.balance;
    } catch (e) {
      if (e instanceof Error) console.log(e.message);
      return -1;
    }
  }
}
const account = new Account(10);
console.log(account.withdraw(3)); console.log(account.withdraw(30));
try { new Account(-5); } catch (e) { if (e instanceof Error) console.log("ctor: " + e.message); }
function both(): void {
  try {
    throw new Error("both");
  } catch (e) {
    const peek = () => e instanceof Error ? e.message : "?";
    console.log("peek " + peek());
    throw e;
  }
}
try { both(); } catch (e) { if (e instanceof Error) console.log("outer " + e.message); }
function ret(): string { try { return "r"; } catch (e) { return "c"; } finally { console.log("f"); } }
console.log(ret());
//= closure finally 1
//= ok 1
//= closure finally -1
//= bad neg
//= 7
//= insufficient: 7
//= -1
//= ctor: negative start
//= peek both
//= outer both
//= f
//= r

//# exception lowering, an error is a value before it is thrown
function make(message: string): Error { return new Error(message); }
const err = make("built");
console.log(err.message);
console.log(err.name);
console.log(err instanceof Error);
const same = err;
console.log(same === err);
console.log(make("a") === make("a"));
try { throw err; } catch (e) { if (e instanceof Error) console.log("thrown: " + e.message); }
class Holder { last: Error = new Error("none yet"); }
const holder = new Holder();
holder.last = new Error("held");
console.log(holder.last.message);
class Box { v: number = 1; }
console.log(new Box() instanceof Error);
//= built
//= Error
//= true
//= true
//= false
//= thrown: built
//= held
//= false

//# exception lowering, an error thrown across a call is caught and read through its message
function divide(a: number, b: number): number {
  if (b === 0) throw new Error("division by zero");
  return a / b;
}
try {
  console.log(divide(6, 3));
  console.log(divide(1, 0));
  console.log("not reached");
} catch (e) {
  if (e instanceof Error) console.log("caught: " + e.message);
}
try { throw new Error(); } catch (e) { if (e instanceof Error) console.log("[" + e.message + "]"); }
try { throw new Error("unbound"); } catch { console.log("caught without a binding"); }
console.log("after");
//= 2
//= caught: division by zero
//= []
//= caught without a binding
//= after

//# exception lowering, an uncaught error ends the run after the finallies it leaves
function fail(): void { throw new Error("escapes"); }
console.log("before");
try {
  fail();
} finally {
  console.log("on the way out");
}
console.log("not reached");
//^ trap Caldril.TypeScript.Runtime.Error: escapes

//# execution regression, a conditional has one result type and evaluates one result
let calls = 0; function tick(n: number): number { ++calls; return n; }
function pick(b: boolean): number { return b ? tick(1) : tick(2); }
console.log(pick(true), pick(false), calls);
//= 1 2 2

//# execution regression, a property read is a field or a parameterless call
interface Named { readonly name: string; readonly size: number; }
function main(): number {
  const xs: number[] = [4, 5, 6];
  const named: Named = { name: "abcd", size: 10 };
  return xs.length + named.name.length + named.size;
}
const result = main();
if (result !== 17) throw new Error(`unexpected result ${result}`);

//# execution regression, a reserved word can name a property
interface Input { readonly name: string; readonly default: number; }
function main(): number {
  const input: Input = { name: "spurT", default: 8 };
  return input.default as number;
}
const result = main();
if (result !== 8) throw new Error(`unexpected result ${result}`);

//# execution regression, a three clause for loop runs its parts
function main(): number {
  let count: number = 0;
  let i: number = 10;
  for (i = 0; i < 5; i++) {
    count += 2;
  }
  for (;;) {
    break;
  }
  return count + i;
}
const result = main();
if (result !== 15) throw new Error(`unexpected result ${result}`);

//# execution regression, a try whose every path returns ends the function
function read(b: boolean): number { try { if (b) throw new Error("x"); return 2; } catch { return 3; } }
console.log(read(false), read(true));
//= 2 3

//# level 3 execution regression, absent values are tested and read through
interface Point { readonly x: number; readonly y: number; }
interface Shape { readonly name: string; readonly origin: Point | null; readonly weight: number | undefined; }
function describe(s: Shape | null): string { return s?.name ?? "none"; }
function absent(): Shape | null { return null; }
const a: Shape = { name: "a", origin: { x: 1, y: 2 }, weight: 3 };
const b: Shape = { name: "b", origin: null, weight: undefined };
const none = absent();
console.log(describe(a) + " " + describe(none));
const ax = a.origin?.x ?? -1;
const bx = b.origin?.x ?? -1;
const w = (a.weight ?? 0) + (b.weight ?? 10);
const len = none?.name.length;
console.log(`ax=${ax} bx=${bx} w=${w} len=${len == null} ${len === undefined}`);
const sure = a.origin!.y;
let maybe: number | undefined = undefined;
if (maybe == null) { maybe = 4; }
console.log("sure " + sure + " maybe " + maybe);
//= a none
//= ax=1 bx=-1 w=13 len=true true
//= sure 2 maybe 4

//# level 3 execution regression, an f64 index that is an integer indexes
function main(): number {
  const xs: number[] = [10, 20, 30];
  let at: number = 2;
  return xs[at];
}
const result = main();
if (result !== 30) throw new Error(`unexpected result ${result}`);

//# execution regression, an object literal builds the record its context expects
interface Point { readonly x: number; readonly y: number; }
interface Segment { readonly from: Point; readonly to: Point; readonly name: string; }

function length(s: Segment): number {
  const dx = s.to.x - s.from.x;
  const dy = s.to.y - s.from.y;
  return Math.sqrt(dx * dx + dy * dy);
}

function origin(): Point { return { y: 0, x: 0 }; }

function main(): number {
  const segments: Segment[] = [
    { name: "a", from: origin(), to: { x: 3, y: 4 } },
    { to: { y: 1, x: 1 }, from: { x: 1, y: 0 }, name: "b" },
  ];
  let total = 0;
  for (const s of segments) total += length(s);
  let last: Point = origin();
  last = { x: total, y: 0 };
  return last.x as number;
}
const result = main();
if (result !== 6) throw new Error(`unexpected result ${result}`);

//# execution regression, classes construct and call instance and static methods
class Counter {
    value: number = 0;
    constructor(value: number) { this.value = value; }
    add(delta: number): number { this.value += delta; return this.value; }
    static seed(): number { return 4; }
}
function main(): number {
    const counter = new Counter(Counter.seed());
    return counter instanceof Counter ? counter.add(3) as number : 99;
}
const result = main();
if (result !== 7) throw new Error(`unexpected result ${result}`);

//# execution regression, closures function types destructuring and object types execute
type Point = { readonly x: number; readonly y: number; };
enum Mode { First, Second = 3, Third }
function apply(f: (x: number) => number, x: number): number { return f(x); }
function main(): number {
    const offset = 4;
    const point: Point = { x: 2, y: 3 };
    const { x, y: second } = point;
    const [first, , third] = [1, 2, 3];
    const double = (n: number): number => n * 2;
    const add = function(n: number): number { return n + offset; };
    console.log(`${apply(n => double(n) + add(n), x)}:${second}:${first + third}`);
    return (2 ** 3) as number;
}
const result = main();
if (result !== 8) throw new Error(`unexpected result ${result}`);
//= 10:3:4

//# execution regression, exported destructuring evaluates once
let calls = 0; function both(): [number, number] { ++calls; return [2,3]; }
export const [a,b] = both(); console.log(calls, a, b);
//= 1 2 3

//# execution regression, for of visits each element
function main(): number {
  let sum: number = 0;
  for (const x of [1, 2, 3]) {
    sum += x;
  }
  return sum;
}
const result = main();
if (result !== 6) throw new Error(`unexpected result ${result}`);

//# level 3 execution regression, generic property interfaces substitute through multiple bases
interface Value<T> { readonly value: T; }
interface Values<U> extends Value<U[]> { readonly name: string; }
interface NamedValues extends Values<number> { readonly count: number; }
function main(): number {
    const item: NamedValues = {value: [2, 3], name: "x", count: 2};
    return (item.value[0] + item.value[1] + item.count) as number;
}
const result = main();
if (result !== 7) throw new Error(`unexpected result ${result}`);

//# execution regression, number null comparisons preserve the value
function present(n: number): number { return n != null ? n : 99; } console.log(present(3));
//= 3

//# execution regression, object literal values are evaluated in source order
const order: number[] = []; function note(n: number): number { order.push(n); return n; }
const pair = { second: note(2), first: note(1) };
console.log(order.join(",")); console.log(pair.first, pair.second);
//= 2,1
//= 1 2

//# execution regression, property interfaces extend and method interfaces dispatch
interface Base { readonly x: number; }
interface Point extends Base { readonly y: number; }
interface Value { get(): number; }
class Constant implements Value { get(): number { return 5; } }
function read(value: Value): number { return value.get(); }
function main(): number {
    const point: Point = { x: 2, y: 3 };
    return (point.x + point.y + read(new Constant())) as number;
}
const result = main();
if (result !== 10) throw new Error(`unexpected result ${result}`);

//# execution regression, satisfies checks without converting or narrowing the value
class Base { base(): number { return 1; } }
class Derived extends Base { own(): number { return 3; } }
function main(): number {
    const input: number = 4;
    const numberCheck: number = input satisfies number;
    const derived = new Derived() satisfies Base;
    return numberCheck + derived.own();
}
const result = main();
if (result !== 7) throw new Error(`unexpected result ${result}`);
