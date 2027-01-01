//# alone Parentheses keep the Promise.reject receiver
const r = (Promise.reject)(new Error());
try { await r; } catch (reason) { console.log(reason instanceof Error); }
//= true

//# alone async fault, await delivers the original object
class Lost extends Error { detail: number = 37; }
const thrown = new Lost("lost");
async function bad(): Promise<void> { throw thrown; }
async function other(): Promise<void> { console.log("other work"); }
const task = bad();await other();
try { await task; } catch (e) {
  if (e instanceof Lost) console.log(e === thrown, e instanceof Error, e.detail, e.message);
} finally { console.log("finally"); }
//= other work
//= true true 37 lost
//= finally

//# alone async fault, fault report follows delivery
async function bad(): Promise<void> { throw new Error("lost"); }
try { throw new Error("local"); } catch {} await bad();
//^ trap Caldril.TypeScript.Runtime.Error: lost

//# level 3 async fault, fault report follows delivery
async function bad(): Promise<void> { throw new Error("lost"); }
async function second(): Promise<void> { throw new Error("second"); } void bad(); void second();
//^ trap Caldril.TypeScript.Runtime.Error: lost

//# alone async fault, two waiters receive the same fault from a passed promise
const thrown = new Error("shared");
async function pause(): Promise<void> {}
async function bad(): Promise<number> { await pause(); throw thrown; }
async function observe(p: Promise<number>, label: string): Promise<void> {
  try { await p; } catch (e) {
    if (e instanceof Error) console.log(`${label} ${e === thrown} ${e.message}`);
  }
}
const p = bad();
const a = observe(p, "first");
const b = observe(p, "second");
await a;
await b;
await observe(p, "late");
//= first true shared
//= second true shared
//= late true shared

//# async lowering, a finished task can be awaited again
async function tag(name: string): Promise<string> { console.log("ran " + name); return name; }
const first = tag("first");
console.log("awaited " + await first);
const second = tag("second");
console.log("awaited again " + await first);
const third = tag("third");
console.log("then " + await second + " and " + await third);
//= ran first
//= awaited first
//= ran second
//= awaited again first
//= ran third
//= then second and third

//# async lowering, a task of a union gives either member
function show(v: number | string): void { if (typeof v === "string") { console.log(v); } else { console.log(v); } }
async function f(): Promise<number | string> { return 1; }
async function g(flag: boolean): Promise<number | string> { return flag ? "yes" : 2; }
show(await f());
show(await g(true));
show(await g(false));
//= 1
//= yes
//= 2

//# level 3 async lowering, a task started by a task runs at its call
async function tag(s: string): Promise<void> { console.log(s); }
async function parent(): Promise<void> {
  void tag("child");
  console.log("parent body");
}
await parent();
console.log("main");
//= child
//= parent body
//= main

//# level 3 async lowering, an async closure shares a cell with its caller
let count = 0;
const bump = async (by: number): Promise<number> => { count += by; return count; };
const p1 = bump(1);
const p2 = bump(10);
console.log(count);
console.log(await p2);
console.log(await p1);
console.log(count);
void bump(100);
console.log("main ends with " + count);
//= 11
//= 11
//= 1
//= 11
//= main ends with 111

//# async lowering, an async function returning a promise adopts it
async function inner(): Promise<number> { console.log("inner"); return 7; }
async function outer(): Promise<number> { return inner(); }
async function tag(s: string): Promise<void> { console.log(s); }
async function relay(): Promise<void> { return tag("relayed"); }
const outerArrow = async () => inner();
const relayArrow = async () => tag("relayed by an arrow");
console.log(await outer());
await relay();
console.log(await outerArrow());
await relayArrow();
console.log("done");
//= inner
//= 7
//= relayed
//= inner
//= 7
//= relayed by an arrow
//= done

//# async lowering, an await in a loop catches each tasks error
async function check(n: number): Promise<number> {
  if (n === 2) throw new Error("bad " + n);
  return n;
}
let sum = 0;
for (let i = 0; i < 4; i++) {
  try {
    sum += await check(i);
  } catch (e) {
    if (e instanceof Error) console.log(e.message);
  }
}
console.log(sum);
//= bad 2
//= 4

//# async lowering, an error in a task is caught by the awaiters try
async function fails(n: number): Promise<number> {
  console.log("task body runs");
  if (n > 0) throw new Error("no luck");
  return n;
}
try {
  await fails(1);
  console.log("not reached");
} catch (e) {
  if (e instanceof Error) console.log("caught " + e.message);
} finally {
  console.log("finally");
}
console.log("after");
//= task body runs
//= caught no luck
//= finally
//= after

//# async lowering, an error passes through an awaiting task
async function inner(n: number): Promise<number> {
  if (n > 0) throw new Error("deep");
  return n;
}
async function middle(): Promise<number> {
  let v = 0;
  try {
    v = await inner(1);
  } finally {
    console.log("middle's finally");
  }
  return v + 1;
}
try {
  await middle();
} catch (e) {
  if (e instanceof Error) console.log("caught " + e.message);
}
//= middle's finally
//= caught deep

//# alone async lowering, an uncaught error ends the run at its await
async function fails(n: number): Promise<void> {
  if (n > 0) throw new Error("nobody catches this");
}
console.log("before");
await fails(1);
console.log("not reached");
//^ trap Caldril.TypeScript.Runtime.Error: nobody catches this

//# alone async lowering, async arrows and function expressions are async closures
const double = async (x: number) => x * 2;
const quad = async (x: number) => await double(await double(x));
const greet = async function (name: string): Promise<string> { return "hello " + name; };
const block = async (x: number): Promise<number> => { const y = await double(x); return y + 1; };
console.log(await quad(3));
console.log(await greet("caldril"));
console.log(await block(20));
function apply(f: (n: number) => Promise<number>, n: number): Promise<number> { return f(n); }
console.log(await apply(double, 50));
console.log(await apply(async (n) => n - 1, 50));
async function named(n: number): Promise<number> { return n * 100; }
const asValue: (n: number) => Promise<number> = named;
console.log(await asValue(3));
function makeCounter(): () => Promise<number> {
  let n = 0;
  return async () => { n += 1; return n; };
}
const next = makeCounter();
await next();
console.log(await next());
class Shape { area(): number { return 0; } }
class Square extends Shape {
  side: number;
  constructor(side: number) { super(); this.side = side; }
  override area(): number { return this.side * this.side; }
}
const make: (side: number) => Promise<Shape> = async (side) => new Square(side);
const makeBlock: (side: number) => Promise<Shape> = async (side) => { return new Square(side + 1); };
console.log((await make(3)).area() + (await makeBlock(3)).area());
//= 12
//= hello caldril
//= 41
//= 100
//= 49
//= 300
//= 2
//= 25

//# async lowering, async functions recurse and chain
async function fib(n: number): Promise<number> {
  return n < 2 ? n : (await fib(n - 1)) + (await fib(n - 2));
}
console.log(await fib(15));
async function leaf(s: string) { return s + "1"; }
async function middle(s: string) { return (await leaf(s)) + "2"; }
async function top(s: string) { return (await middle(s)) + "3"; }
const t = top("0");
console.log(await t);
console.log(await t);
//= 610
//= 0123
//= 0123

//# alone async lowering, async methods dispatch virtually on their receiver
class Counter {
  total: number = 0;
  async add(by: number): Promise<number> { this.total += by; return this.total; }
  async twice(by: number) { await this.add(by); return await this.add(by); }
}
class Loud extends Counter {
  override async add(by: number): Promise<number> {
    console.log("adding " + by);
    this.total += by * 10;
    return this.total;
  }
}
class Lazy { task: Promise<number> = new Counter().add(5); }
const c: Counter = new Counter();
console.log(await c.add(5));
console.log(await c.twice(2));
const l: Counter = new Loud();
console.log(await l.twice(1));
console.log(l.total);
console.log(await new Lazy().task);
//= 5
//= 9
//= adding 1
//= adding 1
//= 20
//= 20
//= 5

//# alone async lowering, await gives the result of every kind
class Box { n: number; constructor(n: number) { this.n = n; } }
async function half(x: number): Promise<number> { return x / 2; }
async function isEven(x: number) { return x % 2 === 0; }
async function shout(s: string): Promise<string> { return s + "!"; }
async function box(n: number) { return new Box(n); }
async function adder(k: number): Promise<(x: number) => number> { return (x: number) => x + k; }
async function nothing(): Promise<void> { console.log("void task ran"); }
async function implicit() { console.log("implicit void"); }
console.log(await half(21));
console.log(await isEven(4));
console.log(await shout("hi"));
console.log((await box(7)).n);
console.log((await adder(10))(5));
await nothing();
await implicit();
//= 10.5
//= true
//= hi!
//= 7
//= 15
//= void task ran
//= implicit void

//# async lowering, await runs in loop bodies and conditions
async function square(x: number) { return x * x; }
async function below(i: number, n: number) { return i < n; }
let total = 0;
for (let i = 0; i < 5; i++) total = total + await square(i);
console.log(total);
let i = 0;
while (await below(i, 3)) { console.log(i); i = i + 1; }
i = 0;
while (true) {
  i = i + 1;
  if (await below(i, 3)) continue;
  if (await below(5, i)) break;
  console.log(i);
}
async function sumTo(n: number): Promise<number> {
  let sum = 0;
  for (let k = 1; k <= n; k++) {
    if (k % 2 === 0) continue;
    sum += await square(k);
    if (sum > 100) break;
  }
  return sum;
}
console.log(await sumTo(4));
console.log(await sumTo(100));
let read: () => number = () => -1;
for (let j = 0; j < 3; j++) {
  const v = await square(j);
  if (v === 1) { read = () => j; }
}
console.log(read());
async function tick(): Promise<void> { }
async function counter(start: number): Promise<number> {
  const bump = () => { start += 1; };
  bump();
  await tick();
  bump();
  return start;
}
console.log(await counter(10));
//= 30
//= 0
//= 1
//= 2
//= 3
//= 4
//= 5
//= 10
//= 165
//= 1
//= 12

//# async lowering, awaiting started tasks in turn gives their values
async function fetch(name: string, n: number): Promise<number> {
  console.log("fetching " + name);
  return n;
}
const a = fetch("a", 1);
const b = fetch("b", 2);
const c = fetch("c", 3);
console.log("started");
const ra = await a;
const rb = await b;
const rc = await c;
console.log(ra + rb + rc);
//= fetching a
//= fetching b
//= fetching c
//= started
//= 6

//# alone async lowering, promises are values
class Holder { pending: Promise<number>; constructor(p: Promise<number>) { this.pending = p; } }
async function value(n: number): Promise<number> { return n; }
const p = value(3);
const q = p;
const h = new Holder(p);
console.log(p === q);
console.log(h.pending === p);
console.log(value(3) === p);
console.log(await p + await q + await h.pending);
async function consume(task: Promise<number>): Promise<number> { return (await task) * 2; }
console.log(await consume(value(21)));
//= true
//= true
//= false
//= 9
//= 42

//# level 3 async lowering, tasks run in the order they were started awaited or not
async function tag(name: string): Promise<void> { console.log(name); }
const a = tag("a");
const b = tag("b");
void tag("c");
console.log("main");
await b;
console.log("b done");
await a;
console.log("a done");
void tag("late");
console.log("main ends");
//= a
//= b
//= c
//= main
//= b done
//= a done
//= late
//= main ends

//# async lowering, the body runs at the call up to its first await
async function work(name: string): Promise<number> {
  console.log("body of " + name);
  return 1;
}
console.log("before call");
const p = work("a");
console.log("after call");
console.log("awaited " + await p);
//= before call
//= body of a
//= after call
//= awaited 1

//# async lowering, top level await evaluates in order
async function num(n: number): Promise<number> { console.log("num " + n); return n; }
function log(s: string): number { console.log(s); return 1; }
const sum = log("left") + await num(2);
console.log(sum);
const either = (await num(0)) === 0 || (await num(1)) === 1;
console.log(either);
const pick = sum > 2 ? await num(10) : await num(20);
console.log(pick);
let k = 0;
while (k < 2) { k = k + await num(1); }
console.log("k " + k);
//= left
//= num 2
//= 3
//= num 0
//= true
//= num 10
//= 10
//= num 1
//= num 1
//= k 2

//# level 3 async order, a generators first next enters its body and a later one waits
let release: () => void = () => {};
const gate = new Promise<void>(resolve => { release = () => resolve(); });
async function* values(): AsyncGenerator<number, void, void> {
    console.log("enter");
    await gate;
    console.log("resume");
    yield 1;
    console.log("again");
    yield 2;
}
const it = values();
const first = it.next();
console.log("first asked");
const second = it.next();
console.log("second asked");
void first.then(step => console.log("first settled"));
release();
console.log("released");
await second;
console.log("second settled");
//= enter
//= first asked
//= second asked
//= released
//= resume
//= again
//= first settled
//= second settled

//# level 3 async order, a promise settles after the languages number of turns
const ready = Promise.resolve(1);
class R { [Symbol.dispose](): void {} } async function f(): Promise<number> { await using r = new R(); return 1; }
async function count(): Promise<void> {
    for (let n = 1; n <= 5; n++) { await ready; console.log(n); }
}
const promise = f();
void promise.then(() => console.log("settled"));
void count();
//= 1
//= settled
//= 2
//= 3
//= 4
//= 5

//# level 3 async order, a promise settles after the languages number of turns
const ready = Promise.resolve(1);

async function count(): Promise<void> {
    for (let n = 1; n <= 5; n++) { await ready; console.log(n); }
}
const promise = Promise.all([ready, ready]);
void promise.then(() => console.log("settled"));
void count();
//= 1
//= settled
//= 2
//= 3
//= 4
//= 5

//# level 3 async order, a reaction registered in an eager body keeps its place
const settled = Promise.resolve(1);
async function f(): Promise<void> {
    void settled.then(() => console.log("inner reaction"));
    await settled;
    console.log("inner await");
}
void f();
void settled.then(() => console.log("outer reaction"));
await settled;
console.log("outer await");
//= inner reaction
//= inner await
//= outer reaction
//= outer await

//# async order, a returned promise is adopted after the function is left
async function late(): Promise<number> { await Promise.resolve(); console.log("late"); throw new Error("late"); }
function* one(): Generator<number, void, void> { try { yield 1; } finally { console.log("closed"); } }
async function f(): Promise<number> { try { return Promise.reject<number>(new Error("now")); } catch { return 0; } }
try { console.log(await f()); } catch (e) { console.log("out: " + (e instanceof Error ? e.message : "")); }
//= out: now

//# async order, a returned promise is adopted after the function is left
async function late(): Promise<number> { await Promise.resolve(); console.log("late"); throw new Error("late"); }
function* one(): Generator<number, void, void> { try { yield 1; } finally { console.log("closed"); } }
async function f(): Promise<number> { try { for (const n of one()) { if (n > 0) return late(); } } catch { return 0; } return 0; }
try { console.log(await f()); } catch (e) { console.log("out: " + (e instanceof Error ? e.message : "")); }
//= closed
//= late
//= out: late

//# async order, a returned promise is adopted after the function is left
async function late(): Promise<number> { await Promise.resolve(); console.log("late"); throw new Error("late"); }
function* one(): Generator<number, void, void> { try { yield 1; } finally { console.log("closed"); } }
async function f(): Promise<number> { try { try { return late(); } finally { console.log(1); } } catch { return 0; } finally { console.log(2); } }
try { console.log(await f()); } catch (e) { console.log("out: " + (e instanceof Error ? e.message : "")); }
//= 1
//= 2
//= late
//= out: late

//# alone async order, promise jobs run before the next timer
import { nowMs } from "caldril:clock";
setTimeout(() => console.log("first"), 1);
const start = nowMs();
while (nowMs() - start < 5) {}
setTimeout(() => console.log("second"), 0);
//= first
//= second

//# level 3 async order, promise jobs run before the next timer
let open: () => void = () => {};
const gate = new Promise<void>(resolve => { open = () => resolve(); });
setTimeout(() => console.log("timer"), 0);
async function f(): Promise<void> { await gate; console.log("gate"); await gate; console.log("again"); }
void f();
void Promise.reject<number>(new Error("x")).catch(() => { console.log("catch"); open(); return 1; }).finally(() => console.log("finally"));
//= catch
//= gate
//= finally
//= again
//= timer

//# level 3 promise combinator, aggregate constructor copies errors and preserves cause
const cause = new Error("cause");
const items: unknown[] = [cause];
const aggregate = new AggregateError(items, "failed", { cause });
items.length = 0;
const typed = [new Error("old")];
function message() { typed[0] = cause; return "typed"; }
const copied = new AggregateError(typed, message());
typed.length = 0;
console.log(copied.errors.length, copied.errors[0] === cause);
console.log(aggregate.name, aggregate.message, aggregate.cause === cause, aggregate.errors[0] === cause);
//= 1 true
//= AggregateError failed true true

//# promise combinator, all settled uses exact discriminated records
const reason = new Error("bad");
const tasks: Promise<number>[] = [Promise.resolve(4), Promise.reject<number>(reason)];
const outcomes = await Promise.allSettled(tasks);
for (const item of outcomes) {
  console.log("value" in item, "reason" in item);
  if (item.status === "fulfilled") console.log(item.status, item.value);
  else console.log(item.status, item.reason === reason);
}
const onlyRejected = [Promise.reject(reason), Promise.reject(reason)];
const rejected = await Promise.allSettled(onlyRejected);
console.log(rejected.length, rejected[0] !== rejected[1]);
for (const item of rejected) if (item.status === "rejected") console.log(item.reason === reason);
//= true false
//= fulfilled 4
//= false true
//= rejected true
//= 2 true
//= true
//= true

//# alone promise combinator, any preserves rejection objects by input position
class Reason { n = 4; }
const first = new Reason();
const second = new Error("second");
let fail: (value: Reason) => void = v => {};
const pending = new Promise<number>((yes, no) => { fail = no; });
const result = Promise.any([pending, Promise.reject<number>(second), pending]);
fail(first);
try { await result; }
catch (e) {
  if (e instanceof AggregateError)
    console.log(e instanceof Error, e.errors.length, e.errors[0] === first,
                e.errors[1] === second, e.errors[2] === first);
}
console.log(await Promise.any([Promise.reject(second), 12]));
//= true 3 true true true
//= 12

//# level 3 promise combinator, empty inputs follow their own settlement rules
void Promise.race([]).finally(() => console.log("never"));
async function later(): Promise<void> { console.log("later"); }
void later();
try { await Promise.any([]); }
catch (e) { if (e instanceof AggregateError) console.log(e.name, e.errors.length); }
console.log((await Promise.allSettled([])).length);
const empty: never[] = [];
console.log((await Promise.allSettled(empty)).length);
//= later
//= AggregateError 0
//= 0
//= 0

//# alone promise combinator, empty race deadlocks when awaited
await Promise.race([]);
//^ trap InvalidIntrinsic: deadlock/no runnable fibers

//# level 3 promise combinator, ignored reject reports original message
void Promise.reject(new Error('unobserved reason'));
//^ trap Caldril.TypeScript.Runtime.Error: unobserved reason

//# promise combinator, linked reasons and aggregates keep identity
import { Ticket, aggregate, fromLibrary } from "Reasons/api.ts";
console.log(fromLibrary instanceof AggregateError, fromLibrary.message);
const ticket = new Ticket();
try { await Promise.reject(ticket); } catch (e) { console.log(e === ticket, e instanceof Ticket); }
try { await aggregate(false, ticket); }
catch (e) { if (e instanceof AggregateError) console.log(e instanceof Error, e.errors[0] === ticket); }
try { await aggregate(true, ticket); }
catch (e) { if (e instanceof AggregateError) console.log(e.name, e.errors.length); }
//@ Reasons/api.ts
export class Ticket { number = 7; }
const seed: unknown[] = [];
export const fromLibrary = new AggregateError(seed, "library");
export function aggregate(empty: boolean, ticket: Ticket): Promise<number> {
  return empty ? Promise.any<number>([]) : Promise.any([Promise.reject<number>(ticket)]);
}
//= true library
//= true true
//= true true
//= AggregateError 0

//# level 3 promise combinator, race registers in order and joins the loser
class Reason { detail = 9; }
const reason = new Reason();
let late: (x: Reason) => void = x => {};
const loser = new Promise<number>((yes, no) => { late = no; });
const inputs = [loser, new Promise<number>(yes => yes(7))];
const raced = globalThis.Promise.race(inputs);
inputs.length = 0;
void raced.then(n => console.log("won", n));
late(reason);
console.log(await raced);
try { await Promise.race([Promise.reject<number>(reason), 3]); }
catch (e) { console.log(e === reason); }
//= won 7
//= 7
//= true

//# level 3 promise combinator, reject evaluates reason before creating task
const cause = new Error("operand");
let evaluations = 0;
function reason(): Error { evaluations++; throw cause; }
try { void Promise.reject(reason()); } catch (e) { console.log(e === cause, evaluations); }
//= true 1

//# alone promise combinator, reject retains original class across joins
class Specific extends Error {}
const reason = new Specific("bad");
const task = Promise.reject<number>(reason);
try { await task; } catch (e) { console.log(e === reason); }
try { await task; } catch (e) { console.log(e === reason); }
try { await task; } catch (e) { console.log(e instanceof Specific); }
//= true
//= true
//= true

//# promise combinator, settled tuple has checked position types
const [numberItem, textItem] = await Promise.allSettled([Promise.resolve(2), "message"]);
if (numberItem.status === "fulfilled") console.log(numberItem.value + 1);
if (textItem.status === "fulfilled") console.log(textItem.value.length);
//= 3
//= 7

//# promise combinator, settled void slots exist and repeated tasks produce distinct records
const ready = Promise.resolve();
const result = await Promise.allSettled([ready, ready]);
console.log(result.length, result[0] !== result[1]);
for (const item of result) {
  const hasReason = "reason" in item;
  if (item.status === "fulfilled") console.log("value" in item, typeof item.value, hasReason);
}
//= 2 true
//= true undefined false
//= true undefined false

//# level 3 promise combinator, settlement order and sibling reactions
let a: (x: number) => void = x => {};
let b: (x: number) => void = x => {};
const first = new Promise<number>(yes => { a = x => yes(x); });
const second = new Promise<number>(yes => { b = x => yes(x); });
void second.then(v => console.log("before", v));
const result = Promise.race([first, second]);
void second.then(v => console.log("after", v));
void result.then(v => console.log("winner", v));
b(2);
a(1);
console.log("joined", await result);
console.log(await Promise.race([first, second]), await Promise.race([second, first]));

let finish: (x: number) => void = x => {};
const source = new Promise<number>(yes => { finish = x => yes(x); });
async function watch(label: string) { console.log(label, await source); }
void watch("early await");
await Promise.resolve();
void source.then(v => console.log("early reaction", v));
const raced = Promise.race([source]);
void source.then(v => console.log("late reaction", v));
void watch("late await");
await Promise.resolve();
void raced.then(v => console.log("result reaction", v));
finish(9);
console.log("result await", await raced);
//= before 2
//= after 2
//= winner 2
//= joined 2
//= 1 2
//= early await 9
//= early reaction 9
//= late reaction 9
//= late await 9
//= result reaction 9
//= result await 9

//# promise combinator, stored mixed inputs and sets register ready values in iteration order
const mixed: (number | Promise<number>)[] = [new Promise<number>(() => {}), 3];
console.log(await Promise.race<number>(mixed), await Promise.any(mixed));
const values = new Set<number>([4, 2]);
console.log(await Promise.race(values), await Promise.any("🌿x"));
//= 3 3
//= 4 🌿

//# promise executor, adoption forwards the original fault after claim
const reason = new Error("source");
async function fail(): Promise<number> { throw reason; }
const p = new Promise<number>((resolve, reject) => {
    resolve(fail());
    reject(new Error("too late"));
    throw new Error("also too late");
});
try { await p; } catch (e) { console.log(e === reason); }
//= true

//# alone promise executor, an executor names the class it rejects with
import { Reason, Failure } from "Lib/lib";
class Closer extends Reason {}
class Own { constructor(public n: number) {} }
const closer = new Closer("c");
type Resolve = (value: number) => void;
const show = (e: unknown) => { console.log(e === closer, e instanceof Failure, e instanceof Own); return 0; };
await new Promise<number>((resolve: Resolve, reject: (e: Reason) => void) => { reject(closer); }).catch(show);
await new Promise<number>((resolve: Resolve, reject: (e: Failure) => void) => { reject(new Failure("f")); }).catch(show);
await new Promise<number>((resolve: Resolve, reject: (e: Own) => void) => { reject(new Own(1)); }).catch(show);
await new Promise<number>((resolve: Resolve, reject: (e: Closer) => void) => { reject(closer); }).catch(show);
console.log(await new Promise<number>((resolve: Resolve, reject: (e: Reason) => void) => { resolve(4); }));
//@ Lib/lib.ts
export class Reason { constructor(public text: string) {} } export class Failure extends Error {}
//= true false false
//= false true false
//= false false true
//= true false false
//= 4

//# alone promise executor, awaiting unclaimed task deadlocks at quiescence
console.log("waiting");
await new Promise<number>(() => {});
console.log("resumed");
//^ trap InvalidIntrinsic: deadlock/no runnable fibers

//# level 3 promise executor, escaped resolver adopts and wakes in registration order
let finish: (value: number | Promise<number>) => void = value => {};
const p = new Promise<number>(resolve => { finish = resolve; });
void p.then(n => console.log("first", n));
async function observe(): Promise<void> { console.log("second", await p); }
void observe();
async function settle(): Promise<void> {
    void p.then(n => console.log("third", n));
    finish(Promise.resolve(6));
    finish(9);
}
void settle();
//= first 6
//= second 6
//= third 6

//# level 3 promise executor, executor runs inline and the first call wins
async function later(): Promise<void> { console.log("later"); }
void later();
const p = new Promise<number>((resolve, reject) => {
    console.log("executor");
    resolve(7);
    reject(new Error("late"));
    resolve(9);
    throw new Error("later still");
});
console.log(await p);
//= later
//= executor
//= 7

//# alone promise executor, named executor and nullable values preserve identity
class Box { value = 42; }
const box = new Box();
function start(yes: (value: Box) => void): Promise<number> { yes(box); return Promise.resolve(13); }
console.log((await new globalThis.Promise<Box>(start)) === box);
const absent = new Promise<number | undefined>(yes => yes(undefined));
console.log((await absent) === undefined);
const source = Promise.resolve();
await new Promise<void>(yes => yes(source));
console.log("joined");
const record = await new Promise<{ n: number }>(yes => yes({ n: 5 }));
console.log(record.n);
let fail: (reason: Error) => void = e => {};
const failed = new Promise<number>((yes, no) => { fail = no; });
const reason = new Error("escaped");
fail(reason);
try { await failed; } catch (e) { console.log(e === reason); }
//= true
//= true
//= joined
//= 5
//= true

//# alone promise executor, reject and executor throw keep original object
class Reason { value = 8; }
const reason = new Reason();
const a = new Promise<number>((resolve, reject) => { reject(reason); resolve(0); });
const b = new Promise<number>(() => { throw reason; });
try { await a; } catch (e) { console.log(e === reason); }
try { await b; } catch (e) { console.log(e === reason); }
//= true
//= true

//# promise executor, self resolution rejects with type error
let finish: (value: number | Promise<number>) => void = value => {};
const p = new Promise<number>(resolve => { finish = resolve; });
finish(p);
try { await p; } catch (e) { console.log(e instanceof TypeError); }
//= true

//# level 3 promise executor, unclaimed task permits entry to finish
void new Promise<number>(() => {}).then(n => console.log(n));
console.log("finished");
//= finished

//# alone promise executor, void resolution and unobserved rejection
const done = new Promise<void>(resolve => resolve());
await done;
console.log("done");
new Promise<number>((resolve, reject) => reject(new Error("lost")));
//^ trap Caldril.TypeScript.Runtime.Error: lost

//# promise reaction, absent handlers forward and throwing cleanup overrides fulfillment
function maybe(handler?: (n: number) => number) {
    return Promise.resolve(3).then(handler);
}
console.log(await maybe(n => n + 2));
const task = maybe().then(undefined, null).catch().finally(null);
console.log(await task);
const reason = new Error("cleanup");
const failed = task.finally(() => { throw reason; });
console.log(await failed.catch(e => e === reason ? 17 : 0));
async function never(): Promise<never> { throw reason; }
console.log(await never().catch<number>(() => 21));
console.log(await Promise.resolve().then<string>(unit => typeof unit));
//= 5
//= 3
//= 17
//= 21
//= undefined

//# level 3 promise reaction, earlier reaction precedes await on pending source
async function pending(): Promise<number> {
    await Promise.resolve();
    return 3;
}
const task = pending();
void task.then(n => console.log("reaction", n));
console.log("await", await task);
//= reaction 3
//= await 3

//# alone promise reaction, recovery and cleanup preserve or replace original object
class Reason { n = 10; }
const original = new Reason();
const replacement = new Error("replacement");
async function fail(): Promise<number> { throw original; }
const source = fail();
console.log(await source.then<number, number>(null, e => e === original ? 1 : 0));
const forwarded = source.finally(() => console.log("cleanup"));
console.log(await forwarded.catch(e => e === original ? 2 : 0));
const changed = source.finally(async () => { throw replacement; });
console.log(await changed.catch(e => e === replacement ? 3 : 0));
const thrown = Promise.resolve(0).then((n): number => { throw original; }, () => 99);
console.log(await thrown.catch(e => e === original ? 4 : 0));
//= 1
//= cleanup
//= 2
//= 3
//= 4

//# level 3 promise reaction, registrations from two fibers preserve order
async function gateTask(): Promise<number> { await Promise.resolve(); return 3; }
const gate = gateTask();
const sources: Promise<number>[] = [];
async function later(): Promise<void> {
    await gate;
    void sources[0].then(n => console.log("second", n));
}
void later();
async function pending(): Promise<number> { return await gate; }
const source = pending();
sources.push(source);
void source.then(n => console.log("first", n));
//= first 3
//= second 3

//# level 3 promise reaction, self resolution rejects with type error
const tasks: Promise<number>[] = [];
tasks.push(Promise.resolve(2).then(() => tasks[0]));
console.log(await tasks[0].catch(e => e instanceof TypeError ? 42 : 0));
//= 42

//# level 3 promise reaction, settled source schedules in order and adopts callback task
const source = Promise.resolve(3);
await source;
const result = source.then(async n => { console.log("first"); return n + 2; });
void source.then(n => console.log(n));
console.log("registered");
console.log(await result.finally(() => Promise.resolve(99)));
//= registered
//= first
//= 3
//= 5

//# promised context, a function returning a promise gives the call its promised type
interface X { x: "x"; }
const show = (value: X) => console.log(value.x);
function made(): Promise<X> { return new Promise(resolve => resolve({ x: "x" })); }
function resolved(): Promise<X> { return Promise.resolve({ x: "x" }); }
const constant: Promise<X> = new Promise(resolve => resolve(Promise.resolve({ x: "x" })));
show(await made());
show(await resolved());
show(await constant);
//= x
//= x
//= x

//# alone promised context, a promised array is built at its destination
interface X { x: "x"; }
const show = (value: X) => console.log(value.x);
interface Shape { area(): number; }
class Circle implements Shape { constructor(readonly r: number) {} area() { return this.r; } }
class Square implements Shape { constructor(readonly s: number) {} area() { return this.s * this.s; } }
async function none(): Promise<number[]> { return Promise.all([]); }
async function empty(): Promise<string[]> { return Promise.resolve([]); }
async function shapes(): Promise<Shape[]> {
    const circle = Promise.resolve(new Circle(2)), square = Promise.resolve(new Square(3));
    return Promise.all([circle, square]);
}
function plain(): Promise<string[]> { return Promise.all([]); }
const mixed: (number | string)[] = await Promise.resolve([1]);
const a = await none(), b = await empty(), c = await shapes(), d = await plain();
a.push(1);
b.push("b");
c.push(new Circle(1));
d.push("d");
mixed.push("m");
console.log(a.join(), b.join(), c.map(shape => shape.area()).join(), d.join(), mixed.join());
//= 1 b 2,9,1 d 1,m

//# promised context, a reactions handler is given the promised type
interface X { x: "x"; }
const show = (value: X) => console.log(value.x);
const one = Promise.resolve(1);
const failed = (): Promise<X> => Promise.reject(new Error("no"));
async function thenAsync(): Promise<X> { return one.then(() => ({ x: "x" })); }
async function thenPromise(): Promise<X> { return one.then(() => Promise.resolve({ x: "x" })); }
async function thenMade(): Promise<X> { return one.then(() => new Promise(resolve => resolve({ x: "x" }))); }
async function thenBody(): Promise<X> { return one.then(async () => ({ x: "x" })); }
async function caught(): Promise<X> { return failed().catch(() => Promise.resolve({ x: "x" })); }
async function caughtAsync(): Promise<X> { return await failed().catch(() => ({ x: "x" })); }
async function rejected(): Promise<X> { return failed().then(v => v, () => ({ x: "x" })); }
for (const make of [thenAsync, thenPromise, thenMade, thenBody, caught, caughtAsync, rejected])
    show(await make());
//= x
//= x
//= x
//= x
//= x
//= x
//= x

//# level 3 promised context, a returned literal is built at the promised type
interface X { x: "x"; }
const show = (value: X) => console.log(value.x);
interface R { a: number | string; xs: (number | string)[]; m: { q: number | null }; }
async function record(): Promise<R> { return { a: 1, xs: [1], m: { q: 1 } }; }
async function list(first: boolean): Promise<(number | string)[]> { return first ? [1] : ["a"]; }
const arrow = async (): Promise<Record<string, number | string>> => ({ a: 1 });
async function maybe(ok: boolean): Promise<R | null> { return ok ? { a: 1, xs: [1], m: { q: 1 } } : null; }
const r = await record(), l = await list(true), d = await arrow(), held = await maybe(true);
held?.xs.push("w");
r.a = "s";
r.xs.push("t");
r.m.q = null;
l.push("u");
d.b = "v";
console.log(r.a, r.xs.join(), r.m.q, l.join(), d.a, d.b, held === null ? "" : held.xs.join(), await maybe(false) === null);
//= s 1,t null 1,u 1 v 1,w true

//# level 3 promised context, an async return gives the call its promised type
interface X { x: "x"; }
const show = (value: X) => console.log(value.x);
async function resolved(): Promise<X> { return Promise.resolve({ x: "x" }); }
async function made(): Promise<X> { return new Promise(resolve => resolve({ x: "x" })); }
async function awaited(): Promise<X> { return await new Promise(resolve => { resolve({ x: "x" }); }); }
const arrow = async (): Promise<X> => Promise.resolve({ x: "x" });
const typed: () => Promise<X> = async () => { return new Promise(resolve => resolve({ x: "x" })); };
async function map(): Promise<Map<string, X>> { return Promise.resolve(new Map([["a", { x: "x" }]])); }
async function letter(): Promise<"a" | "b"> { return Promise.resolve("a"); }
async function maybe(): Promise<X | undefined> { return new Promise(resolve => resolve(undefined)); }
async function nothing(): Promise<void> { return new Promise(resolve => resolve()); }
async function add(): Promise<(n: number) => number> { return Promise.resolve(n => n + 1); }
async function either(fail: boolean): Promise<X> { return fail ? Promise.reject(new Error("no")) : Promise.resolve({ x: "x" }); }
for (const make of [resolved, made, awaited, arrow, typed]) show(await make());
show((await map()).get("a")!);
console.log(await letter(), await maybe() === undefined, (await add())(1));
await nothing();
show(await either(false));
//= x
//= x
//= x
//= x
//= x
//= x
//= a true 2
//= x

//# level 3 alone promised context, an open awaited result is stored as its parameter
interface X { x: "x"; }
const show = (value: X) => console.log(value.x);
function wrap<T>(value: T): Promise<T> { return Promise.resolve(value); }
async function both<A, B>(a: Promise<A>, b: Promise<B>): Promise<[A, B]> { return Promise.all([a, b]); }
async function twice<T>(values: Promise<T>[]): Promise<T[]> {
    const all = await Promise.all(values);
    all.push(all[0]!);
    return all;
}
async function inferred<T>(value: Promise<T>) { return Promise.all([value]); }
const [n, s] = await both(wrap(1), wrap("two"));
console.log(n + 1, s.length, (await twice([wrap(3)])).join(), (await inferred(wrap(4)))[0] + 1);
//= 2 3 3,3 5

//# level 3 alone promised context, generic code holds a promise it does not promise
function hold<T>(v: T): T[] { return [v]; }
class Queue<T> { items: T[] = []; add(v: T): this { this.items.push(v); return this; } }
function either<T>(v: T | Promise<T>): Promise<T> { return Promise.resolve(v); }
async function all<T>(ps: Promise<T>[]): Promise<T[]> { return Promise.all(ps); }
const p: Promise<number> = Promise.resolve(3);
const q = new Queue<Promise<number>>().add(p).add(Promise.resolve(5));
console.log(await hold(p)[0]!, (await all(q.items)).join(), await either(p), await either(7));
//= 3 3,5 3 7

//# level 3 promised context, promise all is given the promised element type
interface X { x: "x"; }
const show = (value: X) => console.log(value.x);
async function mapped(): Promise<X[]> { return Promise.all([1, 2].map(async n => ({ x: "x" }))); }
async function settle(): Promise<void> {}
async function settled(): Promise<void[]> { return Promise.all([1, 2].map(() => settle())); }
const none: number[] = await Promise.all([]);
none.push(5);
console.log((await mapped()).length, (await mapped())[1]!.x, (await settled()).length, none.join());
//= 2 x 2 5

//# + with an object
let s = ""; s += { x: 1 };
//! Implicitly converting an object to text or a number is not in Caldril at level 4. Read a field or call a conversion method explicitly.

//# alone An unchecked JSON assertion cannot justify a nested index read
const m: number[][] = [[1, 0], [0, 1]];
const c = JSON.parse(JSON.stringify(m)) as number[][];
console.log(c[0][0]);
//! Accessing an object through `any` or `unknown` is not in Caldril at level 4. Check the fields and construct a typed object.
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.

//# A resolver whose result type declares `then` … is refused until the compiler can tell the two apart.
class Later { then(): number { return 1; } }
const p = new Promise<Later>(resolve => resolve(new Later()));
await p;
//! TS1320

//# argument of type 'string' is not assignable to parameter of type 'number'
function f(n?: number) { return n?.toFixed("1"); }
//! TS2345

//# level 3 await follows Caldril
async function work() { await console.log(4); console.log(5); } void work(); console.log("after");
//= 4
//= after
//= 5

//# level 3 await follows Caldril
async function work() { console.log(await 4); } void work(); console.log("after");
//= after
//= 4

//# alone Await rejects a then method that does not implement PromiseLike
class T { then(f: (v: number) => void): void { f(1); } } async function g() { console.log(await new T()); }
await g();
//! = Caldril cannot yet compile await on an object whose then method does not match PromiseLike<T>. Implement PromiseLike<T> with both callbacks or wrap the operation in a Promise.

//# alone A reaction that returns a promise needs a handler
type U = { a: number; b?: string } | { a: number; c?: boolean };
async function f(): Promise<number> { const u: U = await { a: 1 }; return u.a; }
f().then((n) => console.log(n));
//! Ignoring a promise without handling it is not in Caldril at level 4. Await the promise or use void to mark an intentional discard.

//# alone An awaited object can satisfy a union of optional shapes
type U = { a: number; b?: string } | { a: number; c?: boolean };
async function f(): Promise<number> { const u: U = await { a: 1 }; return u.a; }
await f().then((n) => console.log(n));
//= 1

//# level 3 The executor is a parameter, a field, or a function that names what it resolves with
class G { n = 4; }
function make(run: (resolve: (v: number) => void, reject: (e: Error) => void) => void): Promise<number> { return new Promise<number>(run); }
console.log(await make(r => r(1)), await make(async r => { await Promise.resolve(); r(2); }));
for (const run of [(_: (v: number) => void, no: (e: Error) => void): void => no(new Error("no")), (): void => { throw new Error("thrown"); }])
    try { await make(run); } catch (e) { console.log((e as Error).message); }
class Start { constructor(readonly run: (done: () => void) => void) {} go(): Promise<void> { return new Promise<void>(this.run); } }
await new Start(done => done()).go();
const either = (r: (v: string | Promise<number>) => void): void => r(Promise.resolve(3));
const object = (r: (v: G) => void): void => r(new G());
console.log(await new Promise<number | string>(either), (await new Promise<{ n: number }>(object)).n);
//= 1 2
//= no
//= thrown
//= 3 4

//# alone A dependency finishes its top-level for await loop before entry
import './library.ts';
//@ library.ts
for await (const n of [1]) console.log(n);
//= 1

//# empty iteration source, fresh empty arrays exhaust without visiting or suspending
async function work(): Promise<number> { await Promise.resolve(); console.log("task"); return 42; }
const pending = work();
for await (const x of []) { console.log("unexpected async visit"); }
for (const x of []) { console.log("unexpected sync visit"); }
console.log("exhausted");
console.log(await pending);
//= task
//= exhausted
//= 42

//# for await of, awaits sync values with declarations and assignments
async function f(): Promise<void> {
    const xs: Promise<number>[] = [];
    for await (const x of xs) { console.log(x); }
}
async function assign(xs: Promise<number>[]): Promise<void> {
    let n: number;
    for await (n of xs) { console.log(n); }
}
async function task(n: number): Promise<number> { console.log("task", n); return n; }
const mixed: (Promise<number> | number | undefined)[] = [1, task(2), undefined];
for await (let x of mixed) console.log(x);
await f();
await assign([task(3)]);
//= task 2
//= 1
//= 2
//= undefined
//= task 3
//= 3

//# json, narrowing the parsed matrix checks each level
const m: number[][] = [[1, 0], [0, 1]];
const value = JSON.parse(JSON.stringify(m));
if (Array.isArray(value)) {
    const row = value[0];
    if (Array.isArray(row)) {
        const cell = row[0];
        if (typeof cell === "number") console.log(cell);
    }
}
//= 1

//# local pattern, optional number method
let calls = 0;
function digits(): number { calls++; return 1; }
function format(n?: number): void {
    console.log(`${n?.toFixed(digits())} ${calls}`);
}
format();
format(2);
//= undefined 0
//= 2.0 1

//# level 3 local pattern, printable append
function add(value: number | string | undefined): void {
    const target = ["x"];
    let i = 0;
    target[i++] += value;
    console.log(`${target[0]} ${i}`);
}
add(undefined);
add(7);
//= xundefined 1
//= x7 1

//# level 3 alone promise combinator, resolve of a promise at a wider result settles as that promise
interface Named { name: string }
class Dog { constructor(public name: string, public age: number) {} }
async function fails(): Promise<never> { throw new Error("boom"); }
function optional<T>(p: Promise<T>): Promise<T | undefined> { return Promise.resolve<T | undefined>(p); }
function base<T extends number>(p: Promise<T>): Promise<number> { return Promise.resolve<number>(p); }
function either(x: number | Promise<number>): Promise<number | string> { return Promise.resolve<number | string>(x); }
const p = Promise.resolve(3);
const none: Promise<undefined> = Promise.resolve(undefined);
console.log(Promise.resolve(p) === p);
const wide = await Promise.resolve<number | string>(p);
console.log(typeof wide, wide);
await Promise.resolve<void>(none);
console.log((await Promise.resolve<Named>(Promise.resolve(new Dog("Rex", 3)))).name);
console.log(await optional(Promise.resolve("s")), await base(p), await either(1), await either(p));
await Promise.resolve<number>(fails()).catch(e => { console.log(e instanceof Error ? e.message : "?"); return 0; });
await Promise.resolve<void>(fails()).catch(e => { console.log(e instanceof Error ? e.message : "?"); });
//= true
//= number 3
//= Rex
//= s 3 1 3
//= boom
//= boom

//# Calling an async function runs its body at once, up to its first suspension or its end, and then returns its task
async function f(): Promise<void> { console.log("body"); await Promise.resolve(); console.log("resumed"); }
const task = f();
console.log("after call");
await task;
//= body
//= after call
//= resumed

//# A body that throws before it suspends returns a faulted task: the throw never reaches the caller's own stack.
async function f(): Promise<void> { throw new Error("bad"); }
const task = f();
console.log("returned");
try { await task; } catch (e) { console.log("caught"); }
//= returned
//= caught

//# level 3 An unobserved task fault fails the run at quiescence (Task faults below).
async function f(): Promise<void> { throw new Error("bad"); }
void f();
console.log("end");
//^ trap Caldril.TypeScript.Runtime.Error: bad

//# alone a value that is not a promise is awaited as itself
const n = 1;
console.log(await n);
//= 1

//# alone An imported binding is available after top-level await
import { one } from "./other.ts";
console.log(one);
//@ other.ts
export const one = await Promise.resolve(1);
//= 1

//# alone A promise can settle from an async executor
const task = new Promise<number>(async resolve => { resolve(5); });
console.log(await task);
//= 5

//# level 3 A promise that is held as unknown is waited for, and any other unknown value is given as it is
const u = (x: unknown): unknown => x;
const map = new Map([[1, 2]]);
const seen: unknown[] = [];
const given: unknown[] = [Promise.resolve(5), "s", null, map, [1]];
for (const x of given) seen.push(await new Promise<unknown>(r => r(u(x))), await Promise.resolve(u(x)), await Promise.resolve(1).then(() => u(x)));
console.log(seen.map(x => x === 5 ? "5" : x === "s" ? "s" : x === null ? "null" : x === map ? "map" : Array.isArray(x) ? "array" : "other").join());
try { await new Promise<unknown>(r => r(u(Promise.reject(new Error("lost"))))); } catch (e) { console.log((e as Error).message); }
await Promise.resolve(1).finally((): unknown => Promise.resolve(3));
try { await Promise.resolve(1).finally((): unknown => Promise.reject(new Error("cleanup"))); } catch (e) { console.log((e as Error).message); }
//= 5,5,5,s,s,s,null,null,null,map,map,map,array,array,array
//= lost
//= cleanup

//# alone Resolving unknown cannot hide a callable then member
console.log(await new Promise<unknown>(resolve => resolve({ then(done: (value: number) => void) { done(1); } })));
//^ trap TypeMismatch: main.ts:1:19: A promise is given an object whose type does not show that it has a 'then' method.

//# alone async fault, an awaited foreign code runs finally and no catch
import { fail } from "Faults/faults.ts";
async function bad(): Promise<number> { return fail(); }
try { console.log(await bad()); }
catch (e) { console.log("caught"); }
finally { console.log("finally"); }
//@ Faults/faults.ts
/** @intrinsic string_unit_slice */
declare function units(s: string, from: number, to: number): string;
/** @intrinsic render_value */
declare function render(value: unknown, names: unknown, gap: string, style: number, level: number): unknown;
export function fail(): number {
    render(units("😀", 0, 1), null, "", 0, 0);
    return 0;
}
//^ trap InvalidArray: unhandled exception

//# Every await of a faulted task receives the original exception, even after other work or in a different caller.
const error = new Error("bad");
async function f(): Promise<void> { throw error; }
const task = f();
async function other(): Promise<void> { try { await task; } catch (e) { console.log(e === error); } }
try { await task; } catch (e) { console.log(e === error); }
await Promise.resolve();
try { await task; } catch (e) { console.log(e === error); }
await other();
//= true
//= true
//= true

//# alone A TypeScript catch receives the same object, with its class, fields and identity (P-3).
class Bad extends Error { constructor(readonly code: number) { super("bad"); } }
const error = new Bad(5);
async function f(): Promise<void> { throw error; }
try { await f(); } catch (e) { if (e instanceof Bad) console.log(true, e.code, e === error); }
//= true 5 true

//# level 3 An uncaught rethrow reports the original raise site followed by the awaiter's frames.
async function raise(): Promise<void> { await Promise.resolve(); throw new Error("bad"); }
const task = raise();
async function waiter(): Promise<void> { await task; }
void waiter();
//^ trap Caldril.TypeScript.Runtime.Error: bad

//# alone A dictionary literal with a method is unsupported
const d: Record<string, () => number> = { size() { return 1; } };
//! = Caldril cannot yet compile a dictionary spread. List the fields to copy explicitly or append each item in a loop.

//# element implicitly has an 'any' type because expression of type 'number' can't be used to index type 'Record<E, string>'
enum E { A, B } function f(r: Record<E, string>, k: number): string { return r[k]; }
//! TS7053

//# element implicitly has an 'any' type because expression of type 'string' can't be used to index type 'P'
class P { x = 1; }
const p = new P();
function get(k: string) { return p[k]; }
//! TS7053

//# level 3 library and values, object values preserves references and stored absent values
class Box { constructor(public n: number) {} }
interface Boxes { [key: string]: Box | undefined }
const box = new Box(1);
const boxes: Boxes = { first: box, absent: undefined, again: box };
const values = Object.values(boxes);
boxes.first = new Box(2);
box.n = 7;
console.log(values.length, values[0] === values[2], values[0]!.n, values[1] === undefined);
//= 3 true 7 true

//# level 3 profile refusal batch, empty array constructor string identity and empty spread run
const rows = new Array<number[]>();
rows.push([1, 2]);
const s = "Ab";
const o = { ...{}, a: 1 };
console.log(rows.length, rows[0][1], s.toString(), o.a);
//= 1 2 Ab 1

//# project export, arrays of imported instances are searched by identity
import { A, Box } from "Lib/lib";
class B extends A {}
const a = new A("a"), b = new A("a"), c = new B("c"), x = new Box(1);
const plain: A[] = [a, c, a];
console.log(plain.includes(a), plain.includes(b), plain.indexOf(c), plain.lastIndexOf(a), plain.indexOf(a, 1));
const optional: (A | undefined)[] = [a, undefined];
console.log(optional.includes(undefined), optional.includes(a), optional.includes(b), optional.indexOf(undefined));
const nullable: readonly (A | null)[] = [null, a];
console.log(nullable.includes(null), nullable.indexOf(a), nullable.lastIndexOf(b));
console.log([x].includes(x), [x].indexOf(new Box(1)));
//@ Lib/lib.ts
export class A { constructor(public name: string) {} } export class Box<T> { constructor(public value: T) {} }
//= true false 1 2 2
//= true true false 1
//= true 1 -1
//= true -1

//# symbol token, imported symbol selects the exporters member
import { key as alias, entry, counter, read, type Entry } from "SymbolSource/keys.ts";
const object = entry();
const k: typeof alias = alias;
const copy: Entry = { [k]: 3, value: 4 };
console.log(object[alias], object.value, counter()[alias], counter()[read](), copy[k]);
//@ SymbolSource/keys.ts
export const key: unique symbol = Symbol("value");
export const read = Symbol("value");
export class Counter { [key] = 10; [read](): number { return this[key] + 1; } }
export function counter(): Counter { return new Counter(); }
export interface Entry { [key]: number; value: number }
export function entry(): Entry { return { [key]: 6, value: 2 }; }
//= 6 2 10 11 3

//# level 3 symbol token, symbol members coexist with their descriptions
const key: unique symbol = Symbol("name");
interface Pair { name: number; [key]: number }
const pair: Pair = { name: 1, [key]: 2 };
const alias: typeof key = key;
pair[alias] += 5;
const copy: Pair = { ...pair };
const dictionary: Record<string, number> = { ["þ@key@1"]: 4 };
console.log(copy.name, copy[key], dictionary["þ@key@1"]);
//= 1 7 4

//# `Promise.resolve(task)` preserves identity where the call's type stores the result as the task does.
async function one(): Promise<number> { return 1; }
const task = one();
console.log(Promise.resolve(task) === task);
//= true

//# A resolver whose result type declares then, or whose representation cannot distinguish a task from a fulfillment value, is refused until the …
class Later { then(f: () => void): void { f(); } } await Promise.all([Promise.resolve(1), new Later()]);
//! Passing a thenable without the PromiseLike signature to Promise.all is not in Caldril at level 4. Implement PromiseLike<T> with both callbacks or wrap the operation in a Promise.

//# level 3 alone An object that is known only by an interface or a base class is a value that is ready
// spec: CMP-HIL-014(1)
interface A { n: number }
class One { n = 1; }
abstract class Base { abstract n(): number; }
class Two extends Base { n(): number { return 2; } }
class Three extends Base { n(): number { return 3; } then(f: () => void): void { f(); } }
async function read(x: A | Promise<A>): Promise<number> { return (await x).n; }
async function base(x: Base | Promise<Base>): Promise<number> { return (await x).n(); }
const as: A[] = [{ n: 5 }, new One()];
const hide = (x: A): A => x;
console.log(await read({ n: 4 }), await read(new One()), await read(Promise.resolve({ n: 6 })), await base(new Two()));
console.log((await new Promise<A>(r => r(hide(as[0])))) === as[0], (await Promise.resolve(as[1])) === as[1]);
console.log((await Promise.all([Promise.resolve(1), as[0]]))[1].n, (await Promise.race(as)).n, (await Promise.any(as)).n);
for (const r of await Promise.allSettled(as)) if (r.status === "fulfilled") console.log(r.value.n);
const resolve: (x: A | Promise<A>) => Promise<A> = x => Promise.resolve(x);
console.log((await resolve(as[1])).n);
//= 4 1 6 2
//= true true
//= 5 5 5
//= 5
//= 1
//= 1

//# alone An object whose `then` its type does not show, traps where a promise is given it
interface A { n: number }
class Bad { n = 1; then(f: () => void): void { f(); } }
async function read(x: A | Promise<A>): Promise<number> { return (await x).n; }
await read(new Bad());
//^ trap TypeMismatch: main.ts:3:67: A promise is given an object whose type does not show that it has a 'then' method.

//# level 3 alone An object literal whose `then` its type does not show, traps where a promise is resolved with it
const o = { n: 1, then(f: () => void): void { f(); } };
const hide = (x: { n: number }): { n: number } => x;
await new Promise<{ n: number }>(r => r(hide(o)));
//^ trap TypeMismatch: main.ts:3:7: A promise is given an object whose type does not show that it has a 'then' method.

//# level 3 alone An object of another project whose `then` its type does not show, traps there
import { f } from "Lib/a.ts";
class Bad { x = 1; then(f: () => void): void { f(); } }
console.log(await f({ x: 2 }), await f(Promise.resolve({ x: 3 })));
await f(new Bad());
//@ Lib/a.ts
export interface R { x: number }
export async function f(x: R | Promise<R>): Promise<number> { return (await Promise.resolve(x)).x; }
//^ trap TypeMismatch: Lib_0/a.ts:2:77: A promise is given an object whose type does not show that it has a 'then' method.

//# alone An async executor through a void callback can resolve the promise
const f: (r: (v: number) => void) => void = async r => { r(1); }; console.log(await new Promise<number>(f));
//= 1

//# alone A named async executor can resolve the promise
async function exec(r: (v: number) => void) { r(1); } console.log(await new Promise<number>(exec));
//= 1

//# alone An optional computed call retains the Object.keys receiver
const d: Record<string, number> = {}; console.log(Object['keys']?.(d).length);
//= 0

//# alone Optional global access does not handle the promise returned by all
globalThis['Promise']?.all([Promise.resolve(1)]);
//! Ignoring a promise without handling it is not in Caldril at level 4. Await the promise or use void to mark an intentional discard.

//# alone An optional chain cannot materialize the global Promise constructor
console.log((await globalThis['Promise']?.all([Promise.resolve(1)])).join());
//! = Caldril cannot yet compile `Promise`. Use a Promise with one explicit result type and return a value without a custom then method.

//# `Promise.resolve<number | string>(p)` of a `Promise<number>` settles as `p` does
async function one(): Promise<number> { return 1; }
async function fail(): Promise<number> { throw new Error("late"); }
const wide: Promise<number | string> = Promise.resolve<number | string>(one());
console.log(await wide);
try { await Promise.resolve<number | string>(fail()); } catch (error) { if (error instanceof Error) console.log(error.message); }
//= 1
//= late

//# level 3 It is the same promise, so its reactions run among the others of `p`
async function tick(): Promise<void> {}
const task: Promise<number> = Promise.resolve(1);
const wide = Promise.resolve<number | string>(task);
console.log(wide === task);
void wide.then(() => { console.log("wide"); });
void task.then(() => { console.log("task"); }).then(() => { console.log("after"); });
await tick(); await tick(); await tick(); await tick();
//= true
//= wide
//= task
//= after

//# A handler gives a promise or another value
const twice = (x: number): number | Promise<number> => x > 1 ? Promise.resolve(x * 2) : x;
let sum = 0;
const add = (x: number): Promise<void> | undefined => { sum += x; return x > 1 ? Promise.resolve() : undefined; };
console.log(await Promise.resolve(1).then(twice), await Promise.resolve(4).then(twice), await Promise.reject<number>(new Error("x")).catch(() => twice(3)));
await Promise.resolve(1).then(add); await Promise.resolve(2).then(add);
console.log(sum);
const order: string[] = [];
const a = Promise.resolve(1).then(twice).then(() => { order.push("value"); });
const b = Promise.resolve(2).then(twice).then(() => { order.push("promise"); });
let turn = Promise.resolve();
for (let i = 0; i < 6; i++) turn = turn.then(() => { order.push(`${i}`); });
await a; await b; await turn;
console.log(order.join());
//= 1 8 6
//= 3
//= 0,value,1,2,promise,3,4,5

//# alone An omitted reaction still returns a promise that needs a handler
Promise.resolve(1).then<string>();
//! Ignoring a promise without handling it is not in Caldril at level 4. Await the promise or use void to mark an intentional discard.

//# alone An omitted reaction cannot change the type of the promise's value
const t: string = await Promise.resolve(1).then<string>();
console.log(typeof t);
//^ trap TypeMismatch: main.ts:1:25: expected String

//# level 3 dictionary read, a literal enters a collection of dictionaries
const h: Record<string, number | null>[] = [{ a: 1 }];
h.push({ b: 2 });
h.push({ c: null }, { d: 4 });
h.unshift({ z: 0 });
const byName = new Map<string, Record<string, number | null>>();
byName.set("x", { e: 5 });
const all = new Set<Record<string, number | null>>();
all.add({ f: 6 });
console.log(h.length, h[0]["z"], h[2]["b"], h[3]["c"], h[4]["d"], byName.get("x")?.["e"], [...all][0]["f"]);
//= 5 0 2 null 4 5 6

//# alone promise combinator, all is built at the element type of its destination
abstract class Shape { abstract area(): number; }
class One extends Shape { area() { return 1; } }
class Two extends Shape { area() { return 2; } }
async function id<T>(value: T): Promise<T> { return value; }
const shapes: Shape[] = await Promise.all([id(new One()), id(new One())]);
shapes.push(new Two());
console.log(shapes.map(s => s.area()).join());
async function both(): Promise<Shape[]> { return await Promise.all([id(new One()), id(new Two())]); }
const joined = await both();
joined.push(new One());
console.log(joined.length);
const mixed: (number | string)[] = await Promise.all([id(1), id(2)]);
mixed.push("x");
console.log(mixed.join());
const any: unknown[] = await Promise.all([id(1), id("x")]);
console.log(any.length);
const rows: { k: string }[] = await Promise.all([id({ k: "a" }), id({ k: "b" })]);
rows.push({ k: "c" });
console.log(rows.map(r => r.k).join());
//= 1,1,2
//= 3
//= 1,2,x
//= 2
//= a,b,c

//# level 3 alone promise combinator, all joins tasks of different types
interface User { name: string; }
class Animal { kind = "animal"; }
class Dog extends Animal { bark(): string { return "woof"; } }
async function getUser(): Promise<User> { console.log("user"); return { name: "ann" }; }
async function getPosts(): Promise<string[]> { console.log("posts"); return ["p", "q"]; }
async function save(): Promise<void> { console.log("saved"); }
async function maybe(): Promise<User | null> { return null; }
async function dog(): Promise<Dog> { return new Dog(); }
async function animal(): Promise<Animal> { return new Animal(); }
const [user, posts] = await Promise.all([getUser(), getPosts()]);
console.log(user.name.toUpperCase(), posts.join());
const [, count] = await Promise.all([save(), Promise.resolve(4)]);
console.log(count + 1);
const [one, none] = await Promise.all([getUser(), maybe()]);
console.log(one.name, none === null);
const [rex, any] = await Promise.all([dog(), animal()]);
console.log(rex.bark(), any.kind);
const [plain, text, flag] = await Promise.all([1, Promise.resolve("x"), true]);
console.log(plain + 1, text.length, flag);
function cached(hit: boolean): number | Promise<number> { return hit ? 3 : Promise.resolve(9); }
const [hit, miss, last] = await Promise.all([cached(true), cached(false), "z"]);
console.log(hit + miss, last);
const [rows, link] = await Promise.all([Promise.resolve([[1, 2], [3]]), Promise.resolve(() => 5)]);
console.log(rows[1].length, link());
//= user
//= posts
//= ANN p,q
//= saved
//= 5
//= user
//= ann true
//= woof animal
//= 2 1 true
//= 12 z
//= 1 5

//# level 3 promise combinator, all of different types rejects with the first error in time
const first = new Error("first"), second = new Error("second");
let fail: (e: Error) => void = e => {};
const pending = new Promise<number>((yes, no) => { fail = no; });
async function bad(): Promise<string> { throw second; }
async function late(): Promise<boolean> { await Promise.resolve(); console.log("late"); return true; }
const joined = Promise.all([pending, bad(), late()]);
fail(first);
try { await joined; } catch (e) { console.log(e === second); }
const one = Promise.resolve(1), text = Promise.resolve("t");
const all = Promise.all([one, text]).then(() => console.log("all"));
void one.then(() => console.log("one"));
await all;
//= late
//= true
//= one
//= all

//# A value of type `T | Promise<T>` gives the promise itself when it is one, and otherwise a task returning the value.
const task: Promise<number> = Promise.resolve(2);
function of(value: number | Promise<number>): Promise<number> { return Promise.resolve(value); }
console.log(of(task) === task);
console.log(await of(3));
//= true
//= 3

//# `await` takes the same union by the same rule
async function read(value: number | Promise<number>): Promise<number> { return await value; }
console.log(await read(1), await read(Promise.resolve(2)));
//= 1 2

//# alone A rejection reason can come from an optional Error binding
const e: Error | undefined = 1 > 2 ? undefined : new Error("x");
function f(e: Error | undefined): Promise<never> { return Promise.reject(e); }
try { await f(e); } catch { console.log("caught"); }
//= caught

//# alone A stored reject callback can reject with a string
try { await new Promise<number>((resolve, reject) => { const alias = reject; alias('bad'); }); } catch (reason) { console.log(typeof reason); }
//= string

//# alone A missing rejection reason arrives as undefined
try { await new Promise<number>((resolve, reject) => { reject(); }); } catch (reason) { console.log(typeof reason); }
//= undefined

//# alone A spread rejection still requires a handler
const reasons: [Error] = [new Error()]; Promise.reject(...reasons);
//! Ignoring a promise without handling it is not in Caldril at level 4. Await the promise or use void to mark an intentional discard.

//# alone A spread rejection reaches its handler
const reasons: [Error] = [new Error()]; try { await Promise.reject(...reasons); } catch (r) { console.log(r === reasons[0]); }
//= true

//# alone Null can be a rejection reason
function refuse(e: Error | null) { return Promise.reject(e); }
try { await refuse(null); } catch (reason) { console.log(reason === null); }
//= true

//# alone A promise executor can reject with an object
try { await new Promise<number>((resolve, reject) => { reject({ value: 1 }); }); } catch (reason) { console.log(typeof reason); }
//= object

//# alone A symbol rejection still requires a handler
const reason = Symbol(); Promise.reject(reason);
//! Ignoring a promise without handling it is not in Caldril at level 4. Await the promise or use void to mark an intentional discard.

//# alone A rejected symbol keeps its identity
const reason = Symbol(); try { await Promise.reject(reason); } catch (r) { console.log(r === reason); }
//= true

//# alone An object rejection still requires a handler
Promise.reject({ n: 1 } as object)
//! Ignoring a promise without handling it is not in Caldril at level 4. Await the promise or use void to mark an intentional discard.

//# alone A rejected object can be caught
try { await Promise.reject({ n: 1 } as object); } catch (r) { console.log(typeof r); }
//= object

//# promise executor, reject keeps an imported class object
import { Reason } from "Reasons/reason.ts";
const reason = new Reason();
const failed = new Promise<number>((resolve, reject) => reject(reason));
try { await failed; } catch (e) { console.log(e === reason); }
//@ Reasons/reason.ts
export class Reason { n = 3; }
//= true

//# level 3 `Promise.reject(reason)` evaluates its one argument and immediately rejects a fresh task with that throwable class object
const reason = new RangeError("no");
function make(): Error { console.log("evaluated"); return reason; }
const task = Promise.reject<number>(make());
const other = Promise.reject<number>(reason);
void other.catch(() => 0);
try { await task; } catch (error) { console.log(task === other, error === reason); }
//= evaluated
//= false true

//# alone A record rejection still requires a handler
Promise.reject({ n: 1 });
//! Ignoring a promise without handling it is not in Caldril at level 4. Await the promise or use void to mark an intentional discard.

//# alone A rejected record keeps its identity
const reason = { n: 1 };
try { await Promise.reject(reason); } catch (r) { console.log(r === reason); }
//= true

//# accepted forms, an aggregate error copies a union of arrays
const make = (errors: Error[] | string[]) => new AggregateError(errors).errors.length;
console.log(make([new Error("a")]), make(["x", "y"]));
//= 1 2

//# promise combinator, all gives the values in input order
async function after(turns: number, value: number): Promise<number> { for (let i = 0; i < turns; i++) await Promise.resolve(); return value; }
async function text(turns: number): Promise<string> { for (let i = 0; i < turns; i++) await Promise.resolve(); return "t"; }
console.log((await Promise.all(new Set([after(3, 1), after(1, 2)]))).join());
//= 1,2

//# promise combinator, all gives the values in input order
async function after(turns: number, value: number): Promise<number> { for (let i = 0; i < turns; i++) await Promise.resolve(); return value; }
async function text(turns: number): Promise<string> { for (let i = 0; i < turns; i++) await Promise.resolve(); return "t"; }
console.log((await Promise.all([after(3, 1), text(1), 9])).join());
//= 1,t,9

//# alone promise combinator, all rejects at the first failure
const never = new Promise<number>(() => {});
async function after(turns: number, message: string): Promise<number> {
    for (let i = 0; i < turns; i++) await Promise.resolve();
    throw new Error(message);
}
async function text(message: string): Promise<string> { throw new Error(message); }
async function nothing(): Promise<void> { throw new Error("nothing"); }
function* each(): Generator<Promise<number>, void, void> { yield never; yield after(1, "bad"); }
async function generic<T>(x: Promise<T>, y: Promise<T>): Promise<T[]> { return await Promise.all([x, y]); }
async function genericPair<A, B>(x: Promise<A>, y: Promise<B>): Promise<[A, B]> { return await Promise.all([x, y]); }
try { await genericPair(never, text("bad")); console.log("joined"); }
catch (e) { console.log(e instanceof Error ? e.message : "?"); }
for (let i = 0; i < 8; i++) await Promise.resolve();
console.log("end");
//= bad
//= end

//# alone promise combinator, all rejects at the first failure
const never = new Promise<number>(() => {});
async function after(turns: number, message: string): Promise<number> {
    for (let i = 0; i < turns; i++) await Promise.resolve();
    throw new Error(message);
}
async function text(message: string): Promise<string> { throw new Error(message); }
async function nothing(): Promise<void> { throw new Error("nothing"); }
function* each(): Generator<Promise<number>, void, void> { yield never; yield after(1, "bad"); }
async function generic<T>(x: Promise<T>, y: Promise<T>): Promise<T[]> { return await Promise.all([x, y]); }
async function genericPair<A, B>(x: Promise<A>, y: Promise<B>): Promise<[A, B]> { return await Promise.all([x, y]); }
try { await Promise.all(new Set([never, after(1, "bad"), after(2, "later")])); console.log("joined"); }
catch (e) { console.log(e instanceof Error ? e.message : "?"); }
for (let i = 0; i < 8; i++) await Promise.resolve();
console.log("end");
//= bad
//= end

//# level 3 alone promise combinator, all takes the errors of inputs given before its source threw
async function bad(turns: number): Promise<number> { for (let i = 0; i < turns; i++) await Promise.resolve(); console.log("ran " + turns); throw new Error("input"); }
function* part(turns: number): Generator<Promise<number>, void, void> { yield bad(turns); throw new Error("source"); }
async function generic<T>(items: Iterable<Promise<T>>): Promise<T[]> { return await Promise.all(items); }
try { await Promise.all(part(4)); } catch (e) { console.log((e as Error).message); }
for (let i = 0; i < 9; i++) await Promise.resolve();
//= source
//= ran 4

//# level 3 alone promise combinator, all takes the errors of inputs given before its source threw
async function bad(turns: number): Promise<number> { for (let i = 0; i < turns; i++) await Promise.resolve(); console.log("ran " + turns); throw new Error("input"); }
function* part(turns: number): Generator<Promise<number>, void, void> { yield bad(turns); throw new Error("source"); }
async function generic<T>(items: Iterable<Promise<T>>): Promise<T[]> { return await Promise.all(items); }
try { await generic(part(0)); } catch (e) { console.log((e as Error).message); }
for (let i = 0; i < 9; i++) await Promise.resolve();
//= ran 0
//= source

//# `Promise.race`, `Promise.any` and `Promise.allSettled` consume their inputs at the call and register reactions in iteration order.
function tasks(): Promise<string>[] { return [Promise.resolve("first"), Promise.resolve("second")]; }
const a = tasks(), b = tasks(), c = tasks();
const race = Promise.race(a), any = Promise.any(b), all = Promise.allSettled(c);
a.pop(); b.pop(); c.pop();
console.log(a.length, b.length, c.length);
console.log(await race, await any, (await all).map(r => r.status === "fulfilled" ? r.value : "?").join());
//= 1 1 1
//= first first first,second

//# A plain value is ready for fulfillment.
const never = new Promise<number>(() => {});
const settled = await Promise.allSettled([7]);
console.log(await Promise.race([never, 5]), await Promise.any([never, 6]), settled[0].status);
//= 5 6 fulfilled

//# alone The promise returned by allSettled requires a handler
let b: boolean = true; Promise.allSettled([Promise.resolve(b ? new Map<string, number>() : "s")]); console.log(1);
//! Ignoring a promise without handling it is not in Caldril at level 4. Await the promise or use void to mark an intentional discard.

//# alone Awaiting allSettled accepts the conditional result
let b: boolean = true; await Promise.allSettled([Promise.resolve(b ? new Map<string, number>() : "s")]); console.log(1);
//= 1

//# promise combinator, all of different types crosses projects
import { load } from "Loads/load.ts";
const [, count, text] = await load();
console.log(count + 1, text.length);
//@ Loads/load.ts
async function save(): Promise<void> {}
export async function load() { return Promise.all([save(), Promise.resolve(4), Promise.resolve("t")]); }
//= 5 1

//# readonly array parameter, iterators consume the actual array
function walk<T extends (number | string)[]>(p: T): void {
  let pairs = "";
  for (const [i, x] of p.entries()) pairs += String(i) + String(x);
  console.log(pairs, [...p.values()].join(","), Array.from(p.keys()).join(","));
}
const xs: number[] = [4, 5];
walk(xs);
//= 0415 4,5 0,1

//# These three combinators accept dense arrays and fixed array literals
const tasks: Promise<number>[] = [Promise.resolve(1)];
console.log(await Promise.race(tasks), await Promise.any(tasks), (await Promise.allSettled(tasks)).length);
console.log(await Promise.race([Promise.resolve(1)]), await Promise.any([Promise.resolve(1)]), (await Promise.allSettled([Promise.resolve(1)])).length);
//= 1 1 1
//= 1 1 1

//# strings in code-point order
const all = await Promise.allSettled("😀b");
console.log(await Promise.race("😀b"), await Promise.any("😀b"), all.map(r => r.status === "fulfilled" ? r.value : "?").join(""));
//= 😀 😀 😀b

//# profile audit, generic main awaits its mapped tasks in order
async function main<T>(values: T[], f: (v: T) => Promise<T>): Promise<T[]> {
  return await Promise.all(values.map(v => f(v)));
}
console.log((await main([3, 2, 1], async n => n * 2)).join(","));
console.log((await main(["a", "b"], async s => s + "!")).join(","));
//= 6,4,2
//= a!,b!

//# level 3 alone promise combinator, all takes tuples and gives arrays where one is wanted
class Dog { d = 1; }
class Cat { c = 2; }
async function number(n: number): Promise<number> { return n; }
async function id<T>(value: T): Promise<T> { return value; }
const pair: [Promise<number>, Promise<string>] = [number(8), id("w")];
const [a, b] = await Promise.all(pair);
console.log(a + 1, b);
const fixed = [number(8), id("v")] as const;
const joined = await Promise.all(fixed);
console.log(joined[0] + 1, joined[1], joined.length);
async function both<A, B>(x: A, y: B): Promise<[A, B]> { return await Promise.all([id(x), id(y)]); }
const [c, d] = await both(1, "two");
console.log(c + 1, d.length);
async function same<T>(x: T, y: T): Promise<T[]> { return Promise.all([id(x), id(y)]); }
console.log((await same("p", "q")).join());
const list: number[] = await Promise.all([number(1), number(2)]);
list.push(3);
console.log(list.join());
const pets: (Dog | Cat)[] = await Promise.all([id(new Dog()), id(new Cat())]);
for (const pet of pets) console.log(pet instanceof Dog ? "dog" : "cat");
void Promise.all([number(1), id("c")]).then(([x, y]) => console.log(x, y));
//= 9 w
//= 9 v 2
//= 2 3
//= p,q
//= 1,2,3
//= dog
//= cat
//= 1 c

//# Awaiting a task of open result type `T` in a generic body yields its declared result `T`.
async function read<T>(work: Promise<T>): Promise<T> { const value: T = await work; return value; }
console.log(await read(Promise.resolve(1)), await read(Promise.resolve("a")));
//= 1 a

//# level 3 The `Awaited<T>` that a library call such as `Promise.resolve` or `Promise.all` gives for an open `T` is stored as `T`.
async function first<T>(tasks: Promise<T>[]): Promise<T> { const all = await Promise.all(tasks); const one: T = all[0]; return one; }
console.log(await first([Promise.resolve(1)]), await first([Promise.resolve("a")]));
//= 1 a

//# alone `resolve` takes a promise of a narrower result
const inner = Promise.resolve(1);
const p = new Promise<number | string>(resolve => resolve(inner));
console.log(await p);
class A { a = 0; } class B extends A { b = 1; }
console.log((await new Promise<A>(resolve => resolve(Promise.resolve(new B())))).a);
const either = (b: boolean): string | Promise<number> => b ? "a" : Promise.resolve(3);
for (const b of [true, false]) console.log(await new Promise<number | string>(resolve => resolve(either(b))));
//= 1
//= 0
//= a
//= 3

//# A `Promise<number>` is used where a `Promise<number | string>` is expected, and stays the same promise
type Wide = Promise<number | string>;
const p: Promise<number> = Promise.resolve(1);
const w: Wide = p;
function same(a: Wide, b: Wide): boolean { return a === b; }
function back(): Wide { return p; }
const o: { readonly p: Wide } = { p };
const list: Wide[] = [p, Promise.resolve("a")];
const set = new Set<Wide>([p, w]);
const map = new Map<Wide, string>([[p, "one"]]);
console.log(w === p, same(p, w), back() === p, o.p === p, list.includes(p), list.indexOf(w), set.size, map.get(w));
console.log(await w, await o.p, await list[0], await list[1]);
const u: unknown = p;
console.log(u === w);
//= true true true true true 0 1 one
//= 1 1 1 a
//= true

//# alone A promise that is used as one of a wider result settles once, and so does its error
class Oops extends Error {}
const oops = new Oops("no");
const p: Promise<number> = Promise.reject(oops);
const w: Promise<number | null> = p;
for (const each of [w, p]) try { await each; } catch (e) { console.log(e === oops); }
const o: Promise<{ readonly n: number | null }> = Promise.resolve({ n: 1 });
console.log((await o).n, (await o) === (await o));
//= true
//= true
//= 1 true

//# alone Await cannot widen an aliased writable field
const p: Promise<{ k: number }> = Promise.resolve({ k: 1 });
const w: Promise<{ k: number | null }> = p;
(await w).k = null; console.log((await p).k);
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is '{ k: number; }' and the destination is '{ k: number | null; }' at 'k'. Write through the original type or make a separate copy.

//# An async handler that returns only null or undefined
const p = Promise.resolve(1);
console.log((await p.then<number[] | null>(async () => null)) === null, await p.then<string | undefined>(async () => undefined));
console.log(await p.then<number | null>(() => Promise.resolve(null)), await Promise.reject<number | null>(new Error("x")).catch(async () => null));
//= true undefined
//= null null

//# A handler's new object and its Set are made as the call wants them
const fail = (): Promise<{ k: number | null }> => Promise.reject(new Error("x"));
const o = await fail().catch<{ k: number | null }>(() => ({ k: 1 }));
o.k = null;
console.log(o.k);
const items = await Promise.resolve(1).then<number[] | Iterable<number>>(() => new Set([1, 2]));
let sum = 0;
for (const n of items) sum += n;
console.log(sum);
//= null
//= 3

//# `Promise.resolve` and `await` of a value that may be a promise of another type
const either = (b: boolean): string | Promise<number> => b ? "a" : Promise.resolve(1);
for (const b of [true, false]) console.log(await either(b), await Promise.resolve(either(b)));
const p = Promise.resolve(1);
const same = (x: string | Promise<number>): boolean => Promise.resolve(x) === x;
console.log(same(p), same("a"));
const two = (b: boolean): Promise<string> | Promise<number> => b ? Promise.resolve("s") : Promise.resolve(2);
console.log(await two(true), await two(false));
//= a a
//= 1 1
//= true false
//= s 2

//# `await` of a value that may be a promise, null or undefined
async function some(p: Promise<number> | null): Promise<number | null> { return await p; }
async function maybe(x?: number | Promise<number>): Promise<number | undefined> { return await Promise.resolve(x); }
let done = 0;
async function wait(p?: Promise<void>): Promise<void> { await p; done++; }
console.log(await some(Promise.resolve(1)), await some(null), await maybe(1), await maybe(Promise.resolve(2)), await maybe());
await wait(); await wait(Promise.resolve());
console.log(done);
//= 1 null 1 2 undefined
//= 2

//# alone A generic promise adoption exposes the resolved value
const p: Promise<number> = Promise.resolve(3); async function f<T>(v: T): Promise<number> { const x: unknown = await Promise.resolve(v); return typeof x === 'number' ? x : -1; } console.log(await f(p));
//= 3

//# alone Awaiting a generic async method adopts the promise supplied as its type parameter
const p: Promise<number> = Promise.resolve(3); class Base<T> { constructor(readonly v: T) {} async get(): Promise<T> { return this.v; } } class D extends Base<Promise<number>> { constructor() { super(p); } } console.log(await new D().get());
//= 3

//# alone Adoption cannot widen an aliased array for writing
const p = Promise.resolve([1]); void Promise.resolve<(number | string)[]>(p);
//! Leaving a promise unawaited is not in Caldril at level 4. Await the promise.
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is 'number[]' and the destination is '(string | number)[]'. Expose a readonly view or copy the fields.

//# pass the awaited value, or declare the parameter as `T | Promise<T>`
function later<T>(value: T | Promise<T>): Promise<T> { return Promise.resolve(value) as Promise<T>; }
console.log(await later(1), await later(await Promise.resolve(1)));
//= 1 1

//# accepted forms, in tests a union with an array
const a = (x: { a: number } | number[]) => "a" in x;
console.log(a([1]), a({ a: 1 }));
const sized = (x: { a: number; length?: number } | number[]) => "length" in x;
console.log(sized([1]), sized({ a: 1 }), sized({ a: 1, length: 2 }));
//= false true
//= true false true

//# representation join, a coalesced literal can be another member
interface Named { name: string; size: number; }
function pick(value: Named | null) { return value ?? { code: 2 }; }
const missing = pick(null), present = pick({ name: "n", size: 1 });
if ("code" in missing) console.log(missing.code);
if ("name" in present) console.log(present.name);
function named(value: Named | null) { const held = value ?? { name: "d", size: 5 }; return held.name; }
console.log(named(null));
//= 2
//= n
//= d

//# level 2 Refused for asserting an object type without a distinguishing tag — type representations continued, checked assertions can select a compatible union member or subclass
function first(value: number[] | string): number { return (value as number[])[0]; }
class Base { a = 2; }
class Derived extends Base { b = 3; }
function read(value: Base | string): number { return (value as Derived).b; }
function nominal(value: { a: number } | string): number { return (value as Derived).b; }
function firstText(value: string[] | number): string | null {
    return (value as readonly (string | null)[])[0];
}
function noArgument(value: ((input: number | boolean) => number) | string): number {
    return (value as (input: number) => number)(0);
}
console.log(first([4]), read(new Derived()));
console.log(nominal(new Derived()), firstText(["text"]) ?? "absent");
console.log(noArgument(() => 7));
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Asserting that a value is callable is not in Caldril at level 2. Pass a function with a declared signature.

//# a primitive, an object type (absent or not), an array, a fixed tuple, a union, a `Map` or `Set`, a function
interface O { readonly n: number }
const num: Promise<number> = Promise.resolve(1);
const obj: Promise<O> = Promise.resolve<O>({ n: 2 });
const none: Promise<O | null> = Promise.resolve<O | null>(null);
const arr: Promise<number[]> = Promise.resolve([1]);
const tup: Promise<[number, string]> = Promise.resolve<[number, string]>([1, "b"]);
const uni: Promise<number | string> = Promise.resolve<number | string>("s");
const map: Promise<Map<string, number>> = Promise.resolve(new Map([["a", 1]]));
const set: Promise<Set<number>> = Promise.resolve(new Set([1]));
const fun: Promise<() => number> = Promise.resolve(() => 9);
console.log(await num); console.log((await obj).n); console.log((await none) === null); console.log((await arr).length); console.log((await tup)[1]);
console.log(await uni); console.log((await map).size); console.log((await set).size); console.log((await fun)());
//= 1
//= 2
//= true
//= 1
//= b
//= s
//= 1
//= 1
//= 9

//# An object type's member may be a promise
interface O { readonly p: Promise<number> }
const o: O = { p: Promise.resolve(1) };
console.log(await o.p);
//= 1

//# alone a handler's result is stored as the type argument of then and catch, as a mapper's is
interface Named { readonly name: string; }
class Cat { name = "cat"; }
const p = Promise.resolve(1);
const wide = await p.then<readonly (number | string)[]>(() => [1, 2]);
const make = (): Cat => new Cat();
const named = await p.then<Named>(make);
const caught = await Promise.reject<Named>(new Error("x")).catch<Named>(() => new Cat());
console.log(wide.join(), named.name, caught.name);
//= 1,2 cat cat

//# level 3 an array of numbers is the wider readonly array that a promise holds: then, catch and resolve
const xs: number[] = [1];
const f = (): number[] => xs;
const p = Promise.resolve(1);
type Wide = readonly (number | string)[];
const a = await p.then<Wide>(() => xs);
const b = await p.then<Wide>(f);
const c = await Promise.reject<Wide>(new Error("x")).catch<Wide>(() => xs);
const d = await new Promise<Wide>(go => go(xs));
const e = [1].map<Wide>(f);
xs.push(2);
console.log(a[1], b[1], c[1], d[1], e[0]![1]);
//= 2 2 2 2 2

//# then takes an Iterable from a function that says so
const p = Promise.resolve(1);
console.log([...await p.then<Iterable<number>>((): Iterable<number> => new Set([1]))].join());
console.log([...await p.then<Iterable<number>>(() => new Set([2]))].join());
//= 1
//= 2

//# An async generator and `for await` take a value that may be a promise of another type, or of several
async function* g(x: string | Promise<number>): AsyncGenerator<string | number> { yield x; }
for await (const v of g("a")) console.log(v);
for await (const v of g(Promise.resolve(1))) console.log(v);
const xs: (Promise<number> | Promise<string> | null)[] = [Promise.resolve(1), Promise.resolve("s"), null];
for await (const v of xs) console.log(v);
//= a
//= 1
//= 1
//= s
//= null

//# level 3 alone Promise combinators and reject passed through typed callbacks
// spec: CMP-HIL-014(1)
class Bad extends Error {}
const r: (e: Error) => Promise<number> = e => Promise.reject(e);
try { await r(new Error("x")); } catch (e) { if (e instanceof Error) console.log("caught", e.message); }
async function fail(make: (reason: Bad) => Promise<string>): Promise<string> {
    try { return await make(new Bad("no")); } catch (e) { return e instanceof Bad ? "bad " + e.message : "other"; }
}
console.log(await fail(reason => Promise.reject(reason)));
const race: (xs: Promise<number>[]) => Promise<number> = xs => Promise.race(xs);
const any: (xs: Promise<number>[]) => Promise<number> = xs => Promise.any(xs);
const settled: (xs: Promise<number>[]) => Promise<PromiseSettledResult<number>[]> = xs => Promise.allSettled(xs);
console.log(await race([Promise.resolve(1), Promise.resolve(2)]), await any([Promise.reject(new Error("a")), Promise.resolve(3)]));
console.log((await settled([Promise.resolve(1), r(new Error("y"))])).map(x => x.status).join());
//= caught x
//= bad no
//= 1 3
//= fulfilled,rejected

//# alone An unbound Promise.reject loses its receiver
const r: (e: string) => Promise<number> = Promise.reject;
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.

//# await, a try around return await receives the error and one around return does not
async function inside(): Promise<number> { try { return await Promise.reject<number>(new Error("x")); } catch { return 2; } }
async function outside(): Promise<number> { try { return Promise.reject<number>(new Error("x")); } catch { return 2; } }
console.log(await inside());
try { await outside(); } catch { console.log("caught by the caller"); }
//= 2
//= caught by the caller

//# level 3 alone Promise.resolve rejects a then method hidden by the base type
class A { n = 1; }
class B extends A { then(f: (x: number) => void): void { console.log("called"); f(5); } }
const a: A = new B();
console.log((await Promise.resolve(a)) === a, (await Promise.resolve(1).then((): A => a)) === a);
//^ trap TypeMismatch: main.ts:4:20: A promise is given an object whose type does not show that it has a 'then' method.

//# alone async functions, each form of a function and this in an arrow
class A {
    n = 1;
    async method(): Promise<number> { return this.n; }
    static async fixed(): Promise<number> { return 9; }
    arrow(): Promise<number> { const f = async () => { await Promise.resolve(); return this.n + 1; }; return f(); }
}
const expression = async function (x: number) { return x; };
console.log(await new A().method(), await new A().arrow(), await expression(3), await A.fixed());
//= 1 2 3 9

//# level 3 alone async fault, an error of the program file ends the run before an unhandled one
async function fail(): Promise<void> { throw new Error("unobserved"); }
void fail();
await Promise.resolve();
throw new Error("entry");
//^ trap Caldril.TypeScript.Runtime.Error: entry

//# A combinator takes values, promises and unions of them, in an array, a set or an array that nothing else holds
const xs: (string | Promise<number>)[] = ["a", Promise.resolve(1)];
console.log(await Promise.race(xs), await Promise.any(xs));
for (const r of await Promise.allSettled(xs)) if (r.status === "fulfilled") console.log(r.value);
for (const v of await Promise.all(xs)) console.log(v);
let sum = 0;
const mixed: (number | Promise<number>)[] = [1, Promise.resolve(2)];
for (const v of await Promise.all(mixed)) sum += v;
for (const v of await Promise.all([10, 20])) sum += v;
for (const v of await Promise.all(new Set([100, 200]))) sum += v;
console.log(sum);
const none: (string | Promise<number>)[] = [];
console.log((await Promise.all(none)).length, (await Promise.allSettled(none)).length);
try { await Promise.any(none); } catch (e) { console.log(e instanceof AggregateError); }
const unknowns: unknown[] = [Promise.resolve(1), 2];
for (const v of await Promise.all(unknowns)) console.log(v === 1, v === 2);
console.log(await Promise.race<number | string>([1, 2].map(x => Promise.resolve(x))));
//= a a
//= a
//= 1
//= a
//= 1
//= 333
//= 0 0
//= true
//= true false
//= false true
//= 1

//# A combinator reads an array at the call, before a change to it
const xs: (number | Promise<number>)[] = [1, Promise.resolve(2)];
const all = Promise.all(xs), settled = Promise.allSettled(xs);
xs[0] = 5; xs.push(6);
console.log((await all).join(), (await settled).length);
//= 1,2 2

//# A combinator takes a tuple, and gives each position its type
const t: [Promise<number>, string, Promise<string>] = [Promise.resolve(1), "p", Promise.resolve("s")];
const [a, b, c] = await Promise.all(t);
console.log(a + 1, b, c, await Promise.race(t), await Promise.any(t));
const [x, y, z] = await Promise.allSettled(t);
if (x.status === "fulfilled" && y.status === "fulfilled" && z.status === "fulfilled") console.log(x.value + 1, y.value, z.value);
//= 2 p s 1 1
//= 2 p s

//# level 3 alone A combinator takes an iterable and a generator, and what it throws rejects the promise
function* g(): Generator<Promise<number>> { yield Promise.resolve(1); yield Promise.resolve(2); }
console.log(await Promise.race(g()), await Promise.any(g()));
async function each(xs: Iterable<number | Promise<number>>): Promise<number> {
    let sum = 0;
    for (const v of await Promise.all(xs)) sum += v;
    return sum + await Promise.race(xs) + (await Promise.allSettled(xs)).length;
}
console.log(await each([1, Promise.resolve(2)]), await each(new Set([3])));
class R { *[Symbol.iterator]() { yield Promise.resolve(7); } }
console.log(await Promise.race(new R()));
function* mixed(): Generator<number | Promise<string>> { yield 1; yield Promise.resolve("two"); }
for (const v of await Promise.all<number | string>(mixed())) console.log(v);
function* bad(): Generator<Promise<number>> { yield Promise.reject(new Error("first")); throw new Error("stop"); }
for (const f of [() => Promise.race(bad()), () => Promise.any(bad())]) try { await f(); } catch (e) { console.log((e as Error).message); }
try { await Promise.allSettled(bad()); } catch (e) { console.log((e as Error).message); }
//= 1 1
//= 6 7
//= 7
//= 1
//= two
//= stop
//= stop
//= stop

//# level 3 alone A combinator takes an array of a type parameter
function race<T>(xs: T[]) { return Promise.race(xs); }
async function first<T>(xs: Promise<T>[]): Promise<T> { return await Promise.race(xs); }
async function any<T>(xs: readonly (T | Promise<T>)[]): Promise<T> { return Promise.any(xs); }
async function all<T>(xs: (T | Promise<T>)[]): Promise<T[]> { return await Promise.all(xs); }
async function plain<T>(xs: T[]): Promise<T[]> { return await Promise.all(xs); }
async function iterate<T>(xs: Iterable<T | Promise<T>>): Promise<T[]> { return await Promise.all(xs); }
async function settled<T>(xs: Promise<T>[]): Promise<T[]> {
    const out: T[] = [];
    for (const r of await Promise.allSettled(xs)) if (r.status === "fulfilled") out.push(r.value);
    return out;
}
function fail<T>(m: string): Promise<T> { return Promise.reject(new Error(m)); }
console.log(await race([1, 2]), await race(["a"]), await first([Promise.resolve(3)]), await any([1, Promise.resolve(3)]), await any([Promise.resolve("z")]));
console.log((await all([1, Promise.resolve(2)])).join(), (await all(["a"])).join(), (await plain([1, 2])).join(), (await iterate([1, Promise.resolve(2)])).join());
console.log((await settled([Promise.resolve("a"), Promise.reject<string>(new Error("x"))])).join());
try { await fail<number>("boom"); } catch (e) { console.log((e as Error).message); }
//= 1 a 3 1 z
//= 1,2 a 1,2 1,2
//= a
//= boom

//# alone Stored arrays and generators cannot publish incompatible writable items to combinators
class B { n = 2; }
const bs = [new B()];
void Promise.race<{ n: number | string }>(bs);
function* g(): Generator<B> { yield new B(); }
void Promise.any<{ n: number | string }>(g());
//! Leaving a promise unawaited is not in Caldril at level 4. Await the promise.
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is 'B[]' and the destination is 'Iterable<PromiseLike<{ n: string | number; }> | { n: string | number; }>' at 'n'. Expose a readonly view or copy the fields.
//! Leaving a promise unawaited is not in Caldril at level 4. Await the promise.
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is 'Generator<B, any, any>' and the destination is 'Iterable<PromiseLike<{ n: string | number; }> | { n: string | number; }>' at 'n'. Expose a readonly view or copy the fields.

//# level 3 The items of a stored array are given as a wider type
interface N { readonly n: number | string }
class B { n = 2; }
const bs = [new B()];
console.log((await Promise.race<N>(bs)).n, (await Promise.any<N>(bs.map(async b => b))).n, (await Promise.all<N>(bs.map(async b => b)))[0].n);
for (const r of await Promise.allSettled<N>(bs)) if (r.status === "fulfilled") console.log(r.value.n);
//= 2 2 2
//= 2

//# level 3 alone A reaction in an optional chain is made where the promise is there
const pick = (x: number): Promise<number> | null => x < 2 ? Promise.reject(new Error("x")) : null;
const seen: string[] = [];
console.log(await pick(1)?.catch(() => 3).finally(() => { seen.push("f"); }), await pick(2)?.catch(() => { seen.push("not here"); return 3; }), seen.join());
class H { p: Promise<number> | undefined; constructor(private make?: () => Promise<number>) {} run(): Promise<number> | undefined { return this.make?.().then(x => x * 2); } }
const h = new H();
void console.log(h.p?.then(x => x) === undefined);
h.p = Promise.resolve(4);
const find = (x: number): H | null => x > 0 ? h : null;
console.log(await h.p?.then(x => `${x}`), await find(1)?.p?.then(x => x).then(x => x + 1), await find(0)?.p?.then(x => x));
void h.p?.then(x => { console.log("effect", x); });
await Promise.resolve();
console.log(await new H(async () => 4).run(), await new H().run());
//= 3 undefined f
//= true
//= 4 5 undefined
//= effect 4
//= 8 undefined

//# level 3 alone Generic code makes a promise, and reacts to one
function made<T>(x: T): Promise<T> { return new Promise<T>(r => r(x)); }
function run<T>(start: (r: (x: T) => void, no: (e: Error) => void) => void): Promise<T> { return new Promise<T>(start); }
class Deferred<T> {
    readonly promise: Promise<T>;
    resolve!: (v: T | Promise<T>) => void;
    reject!: (e: Error) => void;
    constructor() { this.promise = new Promise<T>((a, b) => { this.resolve = a; this.reject = b; }); }
}
function map<T, U>(p: Promise<T>, f: (x: T) => U | Promise<U>): Promise<U> { return p.then(f); }
async function chain<T>(p: Promise<T> | undefined): Promise<T | undefined> { return await p?.then(x => x); }
const orElse = <T>(p: Promise<T>, x: T): Promise<T> => p.catch(() => x).finally(() => {});
function next<P extends Promise<number>>(p: P): Promise<number> { return p.then(x => x + 1); }
console.log(await made(4), await made("s"), await run<number>(r => r(5)));
try { await run<number>((_, no) => no(new Error("no"))); } catch (e) { console.log((e as Error).message); }
const a = new Deferred<number>(), b = new Deferred<number>(), c = new Deferred<string>();
a.resolve(3); b.resolve(Promise.resolve(8)); c.reject(new Error("lost"));
console.log(await a.promise, await b.promise);
try { await c.promise; } catch (e) { console.log((e as Error).message); }
console.log(await map(Promise.resolve(2), x => "a" + x), await map(Promise.resolve(2), async x => x + 1));
console.log(await chain(Promise.resolve("q")), await chain<number>(undefined), await orElse(Promise.reject<number>(new Error("x")), 9), await next(Promise.resolve(1)));
//= 4 s 5
//= no
//= 3 8
//= lost
//= a2 3
//= q undefined 9 2

//# level 3 alone A field of a generic class holds a promise or null
class Lazy<T> {
    private p: Promise<T> | null = null;
    constructor(private make: () => T | Promise<T>) {}
    get(): Promise<T> { return this.p ??= new Promise<T>((r, no) => { try { r(this.make()); } catch (e) { no(e as Error); } }); }
}
class Cache<T> { p: Promise<T> | null = null; constructor(private v: T) {} fill(): void { this.p ??= Promise.resolve(this.v); } }
let calls = 0;
const lazy = new Lazy(() => { calls++; return 5; });
console.log(await lazy.get(), lazy.get() === lazy.get(), calls, await new Lazy(async () => "z").get());
const cache = new Cache(4);
console.log(cache.p === null); cache.fill(); console.log(cache.p === null, await cache.p);
//= 5 true 1 z
//= true
//= false 4

//# alone A type parameter whose constraint is a promise is awaited and reacted to
class A { n = 1; }
class B extends A { m = 2; }
async function read<P extends Promise<A>>(p: P): Promise<number> { const a = await p; return a.n; }
async function kind<P extends Promise<unknown>>(p: P): Promise<string> { return typeof await p; }
function react<P extends Promise<unknown>>(p: P): Promise<string> { return p.then(v => typeof v); }
async function wait<P extends Promise<number>>(p: P): Promise<P[]> { await p; return [p]; }
const given = Promise.resolve(3);
console.log(await read(Promise.resolve(new B())), await kind(given), await react(given), (await wait(given))[0] === given);
//= 1 number number true

//# alone A promise returned from a generic read must be awaited
async function read<P extends Promise<unknown>>(p: P) { const v = await p; return [v]; }
void read(Promise.resolve(3));
//! Leaving a promise unawaited is not in Caldril at level 4. Await the promise.

//# alone Awaiting a bounded generic promise gives its result
async function read<P extends Promise<unknown>>(p: P) { const v = await p; return [v]; }
console.log((await read(Promise.resolve(3))).join());
//= 3

//# alone A combinator inside a generic call does not handle the returned promise
async function f<P extends Promise<unknown>>(p: P): Promise<number> { return (await Promise.all([p])).length; }
void f(Promise.resolve(3));
//! Leaving a promise unawaited is not in Caldril at level 4. Await the promise.

//# alone A promise combinator accepts a bounded generic promise
async function f<P extends Promise<unknown>>(p: P): Promise<number> { return (await Promise.all([p])).length; }
console.log(await f(Promise.resolve(3)));
//= 1

//# alone A handler without a result gives undefined beside the promise's own result
async function f(x: number): Promise<number | void> { if (x > 1) return x; } console.log(await f(2), await f(0));
const pv: Promise<void> = Promise.resolve(1).then(() => {}); const r: Promise<number | void> = pv; console.log(await r === undefined);
console.log((await Promise.all([pv, Promise.resolve(2)]))[1]);
const e = await Promise.race([Promise.resolve(2), pv]); console.log(e);
const q = Promise.reject<number>(new Error("m")).catch((e) => console.log("c")).finally(() => console.log("f")); console.log(await q);
const s = await Promise.resolve(4).then(x => x + 1, () => {}); console.log(s);
const t = await Promise.resolve(4).then(x => { if (x > 9) return x; return; }); console.log(t);
const w = await Promise.resolve(4).then<number | void>(async () => {}); console.log(w);
const v = await pv.catch(() => 3); console.log(v); const v2 = await pv.then(() => 3, () => {}); console.log(v2);
const n = await new Promise<number | void>(r => r()); console.log(n); const al = await Promise.all([1, 2].map(async x => { if (x > 1) return x; return; })); console.log(al.length);
const c = await Promise.reject<number>(new Error("m")).catch(async () => { console.log("a"); }); console.log(c);
//= 2 undefined
//= true
//= 2
//= 2
//= c
//= f
//= undefined
//= 5
//= undefined
//= undefined
//= undefined
//= 3
//= undefined
//= 2
//= a
//= undefined

//# level 3 alone A promise that only reports its fault, and one of generic code
const load = (): Promise<number> => Promise.resolve(3);
void load().catch(e => console.log(e));
async function g<T>(p: Promise<T>): Promise<T | void> { return p.catch(() => { console.log("c"); }); }
console.log(await g(Promise.reject<number>(new Error("x"))), await g(Promise.resolve("s")));
//= c
//= undefined s

//# `void | Promise<number>` is awaited and tested
const cb: () => void | Promise<number> = () => {}; const cd: () => void | Promise<number> = async () => 4;
console.log(await cb(), await cd()); const r = cb(); if (r) console.log(await r); else console.log("no"); const q = cd(); if (q !== undefined) console.log(await q);
const h: { on?: (n: number) => void | boolean } = { on: n => n > 1 }; console.log(h.on?.(2), h.on?.(0)); h.on = () => { console.log("e"); }; const w = h.on?.(1); console.log(w ?? "z");
//= undefined 4
//= no
//= 4
//= true false
//= e
//= z

//# level 3 alone `Awaited<T>` is written for a type parameter
async function f<T>(x: T | Promise<T>): Promise<Awaited<T>> { return await x; } console.log(await f(3), await f(Promise.resolve("s")));
class Cache<T> { value: Awaited<T> | null = null; async fill(p: Promise<T>): Promise<Awaited<T>> { const v = await p; this.value = v; return v; } } const c = new Cache<number>(); console.log(await c.fill(Promise.resolve(4)), c.value);
async function mapAll<T, R>(xs: T[], f: (x: T) => Promise<R>): Promise<Awaited<R>[]> { return Promise.all(xs.map(f)); } console.log((await mapAll([1], async x => x + 1))[0]);
type R<T> = { ok: Awaited<T> };
async function g<T>(p: Promise<T>): Promise<R<T>> { return { ok: await p }; }
console.log((await g(Promise.resolve(2))).ok);
//= 3 s
//= 4 4
//= 2
//= 2

//# alone An Awaited type in a record exposes the value of a promise
type R<T> = { ok: Awaited<T> };
function g<T>(r: R<T>): number { return r.ok === undefined ? 0 : 1; }
console.log(g<Promise<number>>({ ok: 5 }));
//= 1

//# alone In generic code the combinators take promises that are made in the call
async function f_r2<T>(x: T): Promise<T> { const p = Promise.resolve(x); const [a] = await Promise.all([p]); return a; } console.log(await f_r2(3));
async function f_r7<T, U>(x: T, y: U): Promise<U> { const [a, b] = await Promise.all([Promise.resolve(x), Promise.resolve(y)]); return b; } console.log(await f_r7(3, "u"));
class B<T> { constructor(private v: T) {} async get(): Promise<T> { const r = await Promise.all([Promise.resolve(this.v)]); return r[0]; } } console.log(await new B(4).get());
async function f_r4<T>(x: T): Promise<T> { const a = await Promise.race([Promise.resolve(x)]); return a; } console.log(await f_r4(3));
async function any<T>(x: T): Promise<T> { const a = await Promise.any([Promise.resolve(x)]); return a; } console.log(await any("s"));
async function settled<T>(x: T): Promise<T | null> { const [a] = await Promise.allSettled([Promise.resolve(x)]); return a.status === "fulfilled" ? a.value : null; } console.log(await settled(3));
async function f<T>(x: T): Promise<T[]> { const ps = [Promise.resolve(x)]; const a = await Promise.all(ps); return a; } console.log((await f(3)).join()); async function g<T>(x: T): Promise<T> { return await Promise.resolve(Promise.resolve(x)); } console.log(await g(5)); async function h<T>(xs: T[]): Promise<T[]> { return Promise.all(xs.map(async x => x)); } console.log((await h([1, 2])).join());
//= 3
//= u
//= 4
//= 3
//= s
//= 3
//= 3
//= 5
//= 1,2

//# alone an optional method that returns a promise is awaited where it is there
class Plugin { onLoad?(): Promise<void>; }
class Loud extends Plugin { override async onLoad(): Promise<void> { console.log("loaded"); } }
async function load(p: Plugin): Promise<void> { await p.onLoad?.(); console.log("done"); }
await load(new Loud());
await load(new Plugin());
//= loaded
//= done
//= done

//# alone an awaited value that is no promise gives itself, absent included
class Row { constructor(readonly id: number) { } }
async function text(p: Promise<number> | undefined | null): Promise<string> { const v = await p; return v === null ? "null" : v === undefined ? "undefined" : String(v + 1); }
async function kind(x: string | Promise<number>): Promise<string> { const v = await x; return `${typeof v} ${v}`; }
async function id(x: Row | Promise<Row | undefined> | undefined): Promise<number> { return (await x)?.id ?? 0; }
async function size(p: Promise<number[]> | null): Promise<number> { return (await p)?.length ?? -1; }
console.log(await text(undefined), await text(null), await text(Promise.resolve(1)));
console.log(await kind("a"), await kind(Promise.resolve(1)));
console.log(await id(new Row(4)), await id(Promise.resolve(new Row(5))), await id(Promise.resolve(undefined)), await id(undefined));
console.log(await size(Promise.resolve([1, 2])), await size(null));
const held = new Map<string, Promise<string>>([["a", Promise.resolve("x")]]);
console.log(await held.get("a"), await held.get("b"));
//= undefined null 2
//= string a number 1
//= 4 5 0 0
//= 2 -1
//= x undefined

//# an awaited value that is no promise waits one turn
const log: string[] = [];
async function step(p: Promise<number> | undefined): Promise<void> { log.push("in"); await p; log.push("out"); }
const a = step(undefined);
const t = Promise.resolve().then(() => { log.push("tick"); });
const u = step(Promise.resolve(1));
log.push("sync");
await a;
await t;
await u;
console.log(log.join(" "));
//= in in sync out tick out

//# a rejected promise that may be absent throws where it is awaited
async function bad(): Promise<number> { throw new Error("no"); }
async function told(p: Promise<number> | undefined): Promise<string> { try { return `${await p}`; } catch (e) { return e instanceof Error ? e.message : "?"; } }
console.log(await told(bad()), await told(undefined));
//= no undefined

//# alone a promise that may be absent is awaited in generic code
class Box<T> { constructor(readonly v: T) { } async get(p?: Promise<T>): Promise<T> { return (await p) ?? this.v; } }
async function last<T>(x: T | Promise<T> | undefined): Promise<T | undefined> { return await x; }
async function given<T>(x: Promise<T> | undefined): Promise<T | undefined> { return await x; }
console.log(await new Box(1).get(), await new Box("a").get(Promise.resolve("b")));
console.log(await last(1), await last(Promise.resolve("s")), await given(Promise.resolve(true)), await given<number>(undefined));
//= 1 b
//= 1 s true undefined

//# alone a value that cannot be a promise is awaited as itself, absent or not
const n: number | undefined = [1].at(0), none: number | undefined = [1].at(4);
console.log(await n, await none);
//= 1 undefined

//# alone A union with a promise cannot hide an invalid then method
class T { then(f: (v: number) => void): void { f(1); } }
async function g(x: T | Promise<number>): Promise<void> { console.log(await x); }
await g(new T()); await g(Promise.resolve(2));
//! = Caldril cannot yet compile await on an object whose then method does not match PromiseLike<T>. Implement PromiseLike<T> with both callbacks or wrap the operation in a Promise.

//# a pattern over Promise.all of calls that can give null
async function make(n: number): Promise<number | null> { return n > 0 ? n : null; } const [one, two] = await Promise.all([make(4), make(0)]); console.log(one, two);
//= 4 null

//# patterns over Promise.all of calls with one union type
async function f(n: number): Promise<number | string | null> { return n > 0 ? n : n < 0 ? "s" : null; }
const [a, b, c] = await Promise.all([f(1), f(0), f(-1)]); console.log(a, b, c);
async function u(n: number): Promise<boolean | undefined> { return n > 0 ? true : undefined; }
let x: boolean | undefined, y: boolean | undefined; [x, y] = await Promise.all([u(1), u(0)]); console.log(x, y);
const [s, t = 5] = await Promise.all([f(1), f(0)]); console.log(s, t);
//= 1 null s
//= true undefined
//= 1 null

//# alone An optional method that may give a promise is awaited, alone and in Promise.all
class Plugin { onLoad?(): void | Promise<void>; }
class Loud extends Plugin { override async onLoad(): Promise<void> { console.log("async"); } }
class Quick extends Plugin { override onLoad(): void { console.log("quick"); } }
async function start(ps: Plugin[]): Promise<void> { for (const p of ps) await p.onLoad?.(); await Promise.all(ps.map(p => p.onLoad?.())); console.log("done"); }
await start([new Loud(), new Quick(), new Plugin()]);
//= async
//= quick
//= async
//= quick
//= done

//# level 3 alone The promise of an overload is one of a wider type, and stays the same
function pick(x: number): Promise<number>; function pick(x: string): Promise<string>;
function pick(x: number | string): Promise<number | string> { return Promise.resolve(x); }
const a = await pick(1), b = await pick("s"); console.log(a + 1, b.length);
const p = pick(2); const w: Promise<number | string> = p; console.log(await w, w === p);
console.log((await Promise.all([pick(1), pick("t")])).length, await Promise.race([pick(4)]));
//= 2 1
//= 2 true
//= 2 4

//# A combinator takes a kept iterator of a collection
const m = new Map<string, number | Promise<number>>([["a", 1], ["b", Promise.resolve(2)]]);
const it = m.values(); const first = it.next(); if (!first.done) console.log(await first.value);
for await (const v of m.values()) console.log(v); console.log((await Promise.all(m.values())).join());
const s = new Set<Promise<number>>([Promise.resolve(5)]); const vals = s.values(); console.log(await Promise.race(vals));
//= 1
//= 1
//= 2
//= 1,2
//= 5

//# A union of functions gives a value or a promise, which is awaited; a union of promises too
type Loader = (() => Promise<string>) | (() => string);
const ls: Loader[] = [() => "a", async () => "b"];
for (const l of ls) console.log(await l());
console.log((await Promise.all(ls.map(l => l()))).join());
async function two(x: Promise<number> | Promise<string>) { const v = await x; return typeof v; }
console.log(await two(Promise.resolve(1)), await two(Promise.resolve("s")));
//= a
//= b
//= a,b
//= number string

//# A promise stands beside a collection, and a combinator takes both
async function f(x: Map<string, number> | Promise<Map<string, number>>): Promise<number> { return (await x).size; } console.log(await f(new Map([["a", 1]])), await f(Promise.resolve(new Map<string, number>()))); for (const r of await Promise.all([new Map([["b", 2]]), Promise.resolve(3)])) console.log(typeof r); const xs: (Set<number> | Promise<Set<number>>)[] = [new Set([1])]; console.log((await Promise.race(xs)).size);
//= 1 0
//= object
//= number
//= 1

//# An async function adopts the promise returned by the callback.
async function withLock<T>(f: () => T): Promise<T> { return f(); }
console.log(await withLock(async () => 3));
//= 3

//# alone Generic code takes a function that may be async where it says T | Promise<T>
async function withLock<T>(f: () => T | Promise<T>): Promise<T> { return await f(); }
console.log(await withLock(async () => 3), await withLock(() => "s"));
//= 3 s

//# level 3 alone A generic async function gives the promise of an element for a union of keys
type Columns<E> = { [P in keyof E]: E[P][] };
type Row = { n: number; s: string };
async function first<E, K extends keyof E>(m: Columns<E>, k: K): Promise<E[K]> { await Promise.resolve(); return m[k][0]!; }
const m: Columns<Row> = { n: [1], s: ["x", "y"] };
async function f(k: keyof Row): Promise<void> { const v = await first<Row, keyof Row>(m, k); console.log(v, typeof v); const p: Promise<number | string> = first<Row, keyof Row>(m, k); console.log((await p) === v); }
await f("n"); await f("s");
//= 1 number
//= true
//= x string
//= true

//# level 3 alone Promise.all and an executor give arrays of a narrower element type where wider ones are read
async function f(x: Promise<number[]>[]): Promise<void> { const r = await Promise.all<readonly (number | string)[]>(x); console.log(r[0]![0], r.length, r[1]!.length); }
await f([Promise.resolve([1, 2]), Promise.resolve([])]);
async function g(x: Promise<{ a: number }>[]): Promise<void> { const s = await Promise.all<{ readonly a: number | string }>(x); console.log(s[0]!.a); }
await g([Promise.resolve({ a: 1 })]);
function wideOf(a: string[]): readonly (string | number)[] { return a; }
const u = await Promise.all(wideOf(["x", "y"])); console.log(u.length, u[0]);
const p = new Promise<readonly (string | number)[]>(done => done(wideOf(["z"]))); console.log((await p)[0]);
class A { m(): void { console.log("a"); } } class B { m(): Promise<number> { return Promise.resolve(2); } }
async function h(x: A | B) { const v = await x.m(); console.log(v); } await h(new A()); await h(new B());
//= 1 2 0
//= 1
//= 2 x
//= z
//= a
//= undefined
//= 2

//# alone A place for a promise or nothing keeps null and undefined apart
interface Slot { next: Promise<number> | null | undefined }
const b: Slot = { next: null }; const p: Promise<number | string> | null | undefined = b.next; console.log(p, p === null, p === undefined);
const c: Slot = { next: undefined }; const q: Promise<number | string> | null | undefined = c.next; console.log(q === null, q === undefined);
function cell<T>(init: T | null): { next: Promise<T> | null; all: (Promise<T> | null | undefined)[] } { return { next: init === null ? null : Promise.resolve(init), all: [null, undefined] }; }
console.log(cell<number>(null).next === null, await cell(3).next, cell(1).all.map(x => x === null).join(), cell("s").all);
const m = new Map<string, Promise<number> | null>([["a", null]]); console.log(m.get("a") === null, m.get("b") === undefined);
//= null true false
//= false true
//= true 3 true,false [null, undefined]
//= true true

//# level 3 a promise that a literal or a function gives at a wider type is the same promise
const p = Promise.reject<number>(new Error("x"));
const o: { p: Promise<number | string>; n: number } = { p, n: 1 };
await p.catch(() => 0);
console.log("end", o.n);
const c = new Map<string, Promise<number>>();
const load = (k: string): Promise<number> => { const p = c.get(k) ?? Promise.resolve(k.length); c.set(k, p); return p; };
const g: (k: string) => Promise<number | null> = load;
console.log(load("a") === load("a"), g("a") === g("a"), await g("abc"));
const l: string[] = []; const q = Promise.resolve(1); const r: { q: Promise<number | string> } = { q };
void r.q.then(() => { l.push("r"); }); void q.then(() => { l.push("q"); });
await Promise.resolve(); await Promise.resolve(); await Promise.resolve();
console.log(l.join());
const fail = async (): Promise<never> => { throw new Error("never"); };
const f: () => Promise<number> = fail; try { await f(); } catch (e) { console.log((e as Error).message); }
//= end 1
//= true true 3
//= r,q
//= never

//# level 3 An async arrow function gives the promise that its place asks for among other types.
interface Reply { readonly status: number; readonly body?: string; }
type Handler = (path: string) => Reply | Promise<Reply>;
const handlers: Handler[] = [async path => ({ status: 200, body: path }), path => ({ status: 404 }), async () => { throw new Error("gone"); }];
async function answer(handler: Handler): Promise<Reply> { return handler("/a"); }
for (const handler of handlers) {
  try { const reply = await answer(handler); console.log(reply.status, reply.body ?? "-"); } catch (error) { console.log((error as Error).message); }
}
//= 200 /a
//= 404 -
//= gone

//# Handlers that may give a promise run together, and one of type void gives undefined.
type Handler = (n: number) => void | Promise<void>;
const seen: string[] = [];
const handlers: Handler[] = [n => { seen.push(`a${n}`); }, async n => { await Promise.resolve(); seen.push(`b${n}`); }];
await Promise.all(handlers.map(handler => handler(1)));
await Promise.all(handlers.map(async handler => handler(2)));
const nothing: Promise<unknown> = (async () => {})();
console.log(seen.join(), await nothing);
//= a1,b1,a2,b2 undefined

//# level 3 A weak collection finds a promise that is used at another type
const p: Promise<number> = Promise.resolve(3);
const wide: Promise<number | null> = p;
const text: Promise<number | string> = p;
const notes = new WeakMap<object, string>([[p, "first"]]);
console.log(notes.get(wide), notes.has(text), new WeakSet<object>([wide]).has(p));
notes.set(text, "second");
console.log(notes.get(p), notes.delete(wide), notes.has(p), notes.has(Promise.resolve(3)));
//= first true true
//= second true false false

//# level 3 alone A promise of an object enters a union as the promise that the union holds
interface Reading { readonly in: { readonly n: number | null } }
const p = Promise.resolve({ in: { n: 1 } });
const read = async (x: Reading | Promise<Reading>): Promise<number | null> => (await x).in.n;
const same = async <T>(x: T | Promise<T>): Promise<T> => await x;
console.log(await read(p), await read({ in: { n: 2 } }), (await same<Reading>(p)).in.n);
console.log((await new Promise<Reading>(resolve => resolve(p))).in.n, (await Promise.race<Reading>([p])).in.n);
const maybe: Promise<{ in: { n: number } }> | undefined = Math.max(1, 2) > 1 ? p : undefined;
const all: (Reading | Promise<Reading> | undefined)[] = [maybe, undefined];
all.push(maybe);
for (const each of all) console.log((await each)?.in.n, each === p);
class Box<X> { constructor(public x: X) {} }
const boxed: Promise<{ readonly x: number | string }> = new Promise(resolve => resolve(Promise.resolve(new Box(3))));
console.log((await boxed).x);
//= 1 2 1
//= 1 1
//= 1 true
//= undefined false
//= 1 true
//= 3

//# level 3 A readonly member gives a promise as one of a wider object type
interface Reading { readonly in: { readonly n: number | null } }
const { a, ...rest } = { a: 1, v: Promise.resolve({ in: { n: a0() } }) };
function a0(): number { return 7; }
const one: { readonly v: Promise<Reading> } = rest;
const either: { readonly v?: Reading | Promise<Reading> } = rest;
console.log((await one.v).in.n, (await either.v)?.in.n, one.v === either.v);
//= 7 7 true

//# level 3 A promise of an object with an array enters a union with the array at a wider element type
interface Lists { readonly l: readonly (number | string)[] }
const p = Promise.resolve({ l: [1, 2] });
const lists = await new Promise<Lists>(resolve => resolve(p));
console.log(lists.l.length, lists.l[1], lists.l);
//= 2 2 [1, 2]

//# Reading the size of a promised set through a wider view preserves its contents.
interface Lists { readonly l: Set<number | string> }
const p = Promise.resolve({ l: new Set([1]) });
console.log((await new Promise<Lists>(resolve => resolve(p))).l.size);
//= 1

//# level 3 A promise of an object with an array enters a union as a promise of one with a readonly array of a wider type
interface Lists { readonly l: readonly (number | string)[] }
const p = Promise.resolve({ l: [1, 2] });
const r = await new Promise<Lists>(resolve => resolve(p)); console.log(r.l.length, r.l[0], typeof r.l[1]);
//= 2 1 number

//# The characters of a string in Promise.all, and an executor that resolves an unknown with a promise
console.log((await Promise.all("ab")).join(), (await Promise.all<string | number>("cd")).length);
const p = Promise.resolve(3);
const start = (resolve: (x: number | Promise<number>) => void): void => resolve(p);
console.log(await new Promise<unknown>(start) === 3);
const noted: { a: number; b?: number | null } = { a: 1, b: null };
console.log(noted, { a: 2 } as { a: number; b?: number | null });
//= a,b 2
//= true
//= { a: 1, b: null } { a: 2 }

//# alone An omitted reaction preserves the iterable result
const p = Promise.resolve(new Set([1]));
const q: Promise<Iterable<number>> = p.then(null);
console.log(typeof q);
console.log([...await q].join());
//= object
//= 1

//# alone The result of a fulfilled void promise is undefined
const p: Promise<void> = Promise.resolve();
console.log(typeof await p);
//= undefined

//# alone await of a T gives what is left of it
async function one<T>(x: T): Promise<Awaited<T>> { return await x; }
console.log(await one(1), await one("s"), await one(Promise.resolve(2)), await one(Promise.resolve("p")));
console.log(await one<number | Promise<number>>(3), await one<number | Promise<number>>(Promise.resolve(4)));
const o = { k: 1 };
console.log((await one(o)) === o, (await one(Promise.resolve(o))) === o, await one(undefined), await one(null));
async function outer<U>(u: U): Promise<Awaited<U>> { const r = await one(u); return r; }
console.log(await outer(5), await outer(Promise.resolve(6)));
async function retry<T>(times: number, run: () => T): Promise<Awaited<T>> {
  for (let i = 1; ; i++) { try { return await run(); } catch (e) { if (i === times) throw e; } }
}
let k = 0;
console.log(await retry(3, async () => { if (++k < 3) throw new Error("again"); return k; }));
async function pair<A, B>(a: A, b: B): Promise<[Awaited<A>, Awaited<B>, Awaited<A> | string]> { const x = await a; return [x, await b, x]; }
const [n, s, u] = await pair(1, Promise.resolve("z"));
console.log(n + 1, s.length, u);
class Box<T> { async take<U>(x: U, t: T): Promise<{ u: Awaited<U>; t: T }> { return { u: await x, t }; } }
console.log((await new Box<string>().take(Promise.resolve(1), "t")).u + 1);
//= 1 s 2 p
//= 3 4
//= true true undefined null
//= 5 6
//= 3
//= 2 1 1
//= 2

//# alone await of a T takes one turn, for a value and for a promise
async function w<T>(x: T, name: string, log: string[]): Promise<void> { await x; log.push(name); }
const log: string[] = [];
const a = w(1, "a", log), b = w(Promise.resolve(2), "b", log), c = Promise.resolve().then(() => { log.push("c"); });
log.push("sync");
await Promise.all([a, b, c]);
console.log(log.join());
//= sync,a,b,c

//# level 3 alone Promise.all, race, any and allSettled of a T[]
async function all<T>(xs: T[]): Promise<Awaited<T>[]> { return await Promise.all(xs); }
console.log((await all([1, 2])).join(), (await all([Promise.resolve("a"), Promise.resolve("b")])).join(), (await all([1, Promise.resolve(5)])).join());
async function race<T>(xs: T[]): Promise<Awaited<T>> { return await Promise.race(xs); }
console.log(await race([1, 2]), await race([Promise.resolve("a")]));
async function any<T>(xs: T[]): Promise<Awaited<T>> { return await Promise.any(xs); }
console.log(await any([Promise.reject(new Error("x")), Promise.resolve(3)]), await any([4]));
async function good<T>(xs: T[]): Promise<Awaited<T>[]> {
  const out: Awaited<T>[] = [];
  for (const r of await Promise.allSettled(xs)) if (r.status === "fulfilled") out.push(r.value);
  return out;
}
console.log((await good([1, Promise.reject(new Error("x")), Promise.resolve(2)])).join(), (await good([Promise.resolve("s")]))[0]!.length);
//= 1,2 a,b 1,5
//= 1 a
//= 3 4
//= 1,2 1

//# level 3 await of a T in an arrow function, a function in a function, and a function that is a value
const wait = async <T>(x: T) => { const v = await x; return [v]; };
console.log((await wait(Promise.resolve(4)))[0] + 1, (await wait("s"))[0].length);
const get = async <T>(x: T): Promise<Awaited<T>> => await x;
async function held<T>(x: T): Promise<Awaited<T>> { const v = await x; return v; }
const f: (x: Promise<number>) => Promise<number> = held, g = held as (x: string) => Promise<string>, h = held<Promise<number>>;
console.log((await f(Promise.resolve(1))) + 1, (await g("s")).length, (await h(Promise.resolve(2))) + 1);
console.log((await Promise.all([Promise.resolve(5), Promise.resolve(6)].map(held))).join(), (await Promise.all(["a"].map(get)))[0].length);
const fs: ((x: string) => Promise<string>)[] = [held, async (x) => x + "?"]; console.log((await fs[0]("q")).length);
const same = held, o = { held, get };
console.log((await same(Promise.resolve(7))) + 1, (await o.held(Promise.resolve(8))) + 1, (await o.get("z")).length);
function inside<U>(us: U[]) { const k = "k"; async function one<T>(x: T): Promise<Awaited<T>[]> { console.log(k, us.length); return [await x]; } return one(us[0]); }
console.log((await inside([Promise.resolve(2)]))[0] + 1);
//= 5 1
//= 2 1 3
//= 5,6 1
//= 1
//= 8 9 1
//= k 1
//= 3

//# level 3 alone await of a class's own T
interface Source<T> { get(): Promise<Awaited<T>>; }
class Box<T> implements Source<T> { constructor(readonly x: T) { } async get(): Promise<Awaited<T>> { return await this.x; } }
class Loud<T> extends Box<T> { async both() { return [await this.get(), await this.x]; } }
class Num extends Box<Promise<number>> { async more() { return (await this.get()) + 1; } }
class Holder<U> { private readonly b: Box<U>; constructor(u: U) { this.b = new Box(u); } async out(): Promise<Awaited<U>> { return await this.b.get(); } }
class Queue<T> { private items: T[] = []; add(x: T): this { this.items.push(x); return this; } async all() { return await Promise.all(this.items); } async drain() { const out = []; for (const i of this.items) out.push(await i); return out; } }
class Lazy<T> { private value: Awaited<T> | undefined; constructor(private readonly make: () => T) { } async get(): Promise<Awaited<T>> { if (this.value === undefined) this.value = await this.make(); return this.value; } }
function make<U>(u: U) { return new Box(u); }
function read<U>(b: Box<U>): Promise<Awaited<U>> { return b.get(); }
const r = await new Loud(Promise.resolve(3)).both(); console.log(r[0] + r[1], await new Num(Promise.resolve(8)).more());
const b: Box<Promise<string>> = new Loud(Promise.resolve("zz")), s: Source<Promise<number>> = new Box(Promise.resolve(3));
console.log((await b.get()).length, (await s.get()) + 1, (await new Holder(Promise.resolve(4)).out()) + 1);
console.log((await make(Promise.resolve(1)).get()) + 1, await make("m").get(), (await read(new Box(Promise.resolve(6)))) + 1);
const q = new Queue<number | Promise<number>>().add(1).add(Promise.resolve(2)), d = await q.drain(); console.log(d[0] + d[1], (await q.all()).join());
let n = 0; const l = new Lazy(async () => { n++; return "v"; }); console.log(await l.get(), await l.get(), n, (await new Lazy(() => 5).get()) + 1);
//= 6 9
//= 2 4 5
//= 2 m 7
//= 3 1,2
//= v v 1 6

//# alone A generic function value can await a caller's promise
async function held<T>(x: T): Promise<Awaited<T>> { return await x; }
function id<F>(f: F): F { return f; }
const g = id(held);
console.log(await g(Promise.resolve(1)));
//= 1

//# alone Either generic function value awaits its input
async function held<T>(x: T): Promise<Awaited<T>> { return await x; }
async function other<T>(x: T): Promise<Awaited<T>> { throw new Error("no"); }
const either = [1].length > 0 ? held : other;
console.log(await either(Promise.resolve(1)));
//= 1

//# alone A generic await returns its resolved value
async function g<T>(x: T) { return await x; }
console.log(await g("s"));
//= s

//# alone an async function that returns an unknown or a T gives what the promise in it gives
const p: unknown = Promise.resolve(3);
async function f(x: unknown): Promise<unknown> { return x; }
async function g<T>(x: T): Promise<T> { return x; }
async function kept(x: unknown): Promise<unknown> { if (typeof x === "string") return x + "!"; return x ?? "none"; }
const h = async (x: unknown) => x;
class A { async m<T>(x: T): Promise<T> { return x; } static async s(x: unknown) { return x; } }
class B<T> { constructor(private v: T) {} async get(): Promise<T> { return this.v; } also = async (): Promise<T> => this.v; async map<U>(f: (x: T) => U): Promise<U> { return f(this.v); } }
console.log(await f(p), await g(p), await h(p), await new A().m(p), await A.s(p), await f(f(p)), await kept(p), await kept("a"), await kept(null));
const b = new B(p); const n = new B(4);
console.log(await b.get(), await b.also(), await b.map((): unknown => Promise.resolve("m")), await n.get(), await n.also(), await n.map(x => x + 1));
console.log(await g(5), await g("s"), await g<unknown>(null), f(p) === p);
//= 3 3 3 3 3 3 3 a! none
//= 3 3 m 4 4 5
//= 5 s null false

//# level 3 an async function returns a value or a promise of it
async function f(x: number | Promise<number>): Promise<number> { return x; }
const h = async (x: string | Promise<string> | null): Promise<string | null> => x;
async function k(x: string | Promise<number>): Promise<string | number> { return x; }
async function m<T>(x: T | Promise<T>): Promise<T> { return x; }
async function w(x: { a: number; b: string } | Promise<{ a: number; b: string }>): Promise<{ a: number }> { return x; }
async function run(call: () => void | Promise<void>): Promise<void> { return call(); }
console.log(await f(3), await f(Promise.resolve(4)), await h("a"), await h(Promise.resolve("b")), await h(null), await k("s"), await k(Promise.resolve(7)));
console.log(await m(8), await m(Promise.resolve("p")), (await w({ a: 1, b: "x" })).a, (await w(Promise.resolve({ a: 2, b: "x" }))).a);
await run(() => { console.log("now"); }); await run(async () => { await Promise.resolve(); console.log("later"); }); console.log("done");
//= 3 4 a b null s 7
//= 8 p 1 2
//= now
//= later
//= done

//# level 3 a promise that an unknown holds is adopted after the try that returns it, and a plain value takes no turn more
async function f(x: unknown): Promise<unknown> { try { return x; } catch { return "caught"; } finally { console.log("left"); } }
async function first<T>(xs: T[]): Promise<T | null> { for (const x of xs) return x; return null; }
async function g(x: unknown): Promise<unknown> { return x; }
async function h(x: number): Promise<number> { return x; }
const no = (): unknown => Promise.reject(new Error("no"));
try { console.log(await f(no())); } catch (e) { console.log((e as Error).message); }
console.log(await f(1), await first<unknown>([Promise.resolve(2)]));
const log: string[] = [];
await Promise.all([g(1).then(() => { log.push("g"); }), h(1).then(() => { log.push("h"); })]); console.log(log.join());
//= left
//= no
//= left
//= 1 2
//= g,h

//# the reactions and the combinators of generic code settle as the promise that a T holds
const p: unknown = Promise.resolve(3); const bad = (): unknown => Promise.reject(new Error("z"));
function then<T>(x: T): Promise<T> { return Promise.resolve(1).then(() => x).finally(() => x); }
async function caught<T>(x: T): Promise<T> { return Promise.reject(new Error("e")).catch(() => x); }
function made<T>(x: T): Promise<T> { return new Promise<T>(resolve => { resolve(x); }); }
function ready<T>(x: T) { return Promise.resolve(x); }
async function all<T>(x: T): Promise<T | undefined> { return (await Promise.all([x]))[0]; }
async function race<T>(x: T): Promise<T> { return await Promise.race([x]); }
async function any<T>(x: T): Promise<T> { return await Promise.any([x]); }
async function status<T>(x: T): Promise<string> { return (await Promise.allSettled([x]))[0]!.status; }
console.log(await then(p), await caught(p), await made(p), await ready(p), await all(p), await race(p), await any(p), await status(p), await status(bad()));
console.log(await then("a"), await caught(4), await made(4), await ready([1]), await all(4), await race(4), await any("b"), await status(1));
//= 3 3 3 3 3 3 3 fulfilled rejected
//= a 4 4 [1] 4 4 b fulfilled

//# level 3 an async function traps on an object whose type hides its then
async function f<T>(x: T): Promise<T> { return x; }
void f<unknown>({ then() {} });
//^ trap TypeMismatch: main.ts:1:41: A promise is given an object whose type does not show that it has a 'then' method.

//# level 3 alone A promise is one of a wider type in a member of an object type, however it gets there
interface R { readonly n: number | null }
interface H { p: Promise<R> | null; q?: Promise<R>; list: Promise<R>[] }
const p: Promise<{ n: number }> = Promise.resolve({ n: 1 });
const h: H = { p: null, list: [p] };
h.p = p; console.log((await h.p).n, h.p === p);
h["p"] = Promise.resolve({ n: 2 }); console.log((await h.p!).n);
({ p: h.p } = { p }); console.log((await h.p!).n);
[h.p] = [p]; console.log((await h.p!).n);
h.q ??= p; h.list[0] = p; console.log((await h.q).n, (await h.list[0]!).n);
for (h.p of [Promise.resolve({ n: 3 })]) console.log((await h.p!).n);
const put = <T extends { p: Promise<R> | null }>(o: T, v: Promise<{ n: number }>): void => { o.p = v; };
put(h, Promise.resolve({ n: 4 })); console.log((await h.p!).n);
type U = { k: "a"; p: Promise<R> | null } | { k: "b"; p: Promise<R> | null };
const pick = (b: boolean): U => b ? { k: "a", p: null } : { k: "b", p: null };
const u = pick(true); u.p = p; console.log((await u.p).n);
const t: [Promise<R> | null, number] = [null, 1]; t[0] = p; console.log((await t[0]!).n);
type M = Record<"a" | "b", Promise<R> | null>;
const m: M = { a: null, b: null }; const set = <K extends keyof M>(k: K, v: M[K]): void => { m[k] = v; };
set("b", p); console.log((await m.b!).n, m.a);
//= 1 true
//= 2
//= 1
//= 1
//= 1 1
//= 3
//= 4
//= 1
//= 1
//= 1 null

//# alone then without a handler, catch and finally give the result as the wanted promise holds it
interface R { readonly n: number | null }
class Box<T> { constructor(readonly v: T) {} }
const p: Promise<{ n: number }> = Promise.resolve({ n: 1 });
const w: Promise<R> = p.then(null); console.log((await w).n);
const none = (): ((x: { n: number }) => R) | null => null;
const y: Promise<R> = p.then(none()); console.log((await y).n);
const z: Promise<R> = p.finally(() => { console.log("z"); }); console.log((await z).n);
const lost: Promise<{ n: number }> = Promise.reject(new Error("no"));
const r: Promise<R> = lost.then(undefined, () => ({ n: 7 })); console.log((await r).n);
const b: Promise<{ readonly v: number | string }> = Promise.resolve(new Box(5)).then(null); console.log((await b).v);
//= 1
//= 1
//= z
//= 1
//= 7
//= 5

//# Promise.all takes promises of void that may be absent
async function save(): Promise<void> {}
const xs: (Promise<void> | null)[] = [save(), null];
console.log(await Promise.all(xs), (await Promise.all([1, 2].map(x => x > 1 ? save() : null))).length);
const gate: { p: Promise<void> | null } = { p: null };
const [x] = await Promise.all([gate.p]); console.log(x === null);
//= [undefined, null] 2
//= true

//# level 3 An executor's resolve settles the promise with a narrower object, or a promise of one
interface R { readonly n: number | null }
const one = (resolve: (x: { n: number }) => void): void => { resolve({ n: 1 }); };
const both = (resolve: (x: { n: number } | Promise<{ n: number }>) => void): void => { resolve(Promise.resolve({ n: 2 })); };
const text = (resolve: (x: { n: number } | string) => void): void => { resolve({ n: 3 }); };
console.log((await new Promise<R>(one)).n, (await new Promise<R>(both)).n);
const v = await new Promise<R | string>(text); console.log(typeof v === "string" ? v : v.n);
class Later { settle: (x: { n: number }) => void = () => {}; readonly done = new Promise<R>(r => { this.settle = r; }); }
const l = new Later(); l.settle({ n: 4 }); console.log((await l.done).n);
//= 1 2
//= 3
//= 4

//# `await` of an unknown waits for a promise and takes another value as itself
const f = async (x: unknown): Promise<unknown> => await x;
console.log(await f(1), await f(Promise.resolve(2)));
//= 1 2

//# `await` of a value that may be a promise of it
const f = async <T,>(x: T | Promise<T>): Promise<T> => await x;
console.log(await f(1), await f(Promise.resolve("a")));
//= 1 a

//# An async function returns a value that may be a promise
type Later<T> = T | Promise<T>;
const text = async (n: number): Promise<string> => { const v: Later<string> = n > 0 ? "now" : Promise.resolve("later"); return v; };
async function pass<T>(f: () => Later<T>): Promise<T> { return f(); }
const guarded = async <T>(f: () => Later<T>, other: T): Promise<T> => { try { return await f(); } catch { return other; } finally { console.log("done"); } };
console.log(await text(1), await text(0), await pass(() => 3), await pass(async () => "s"));
console.log(await guarded(() => { throw new Error("x"); }, 5), await guarded(() => Promise.reject(new Error("y")), 6), await guarded(async () => 7, 8));
const order: string[] = [];
const a = pass(() => "plain").then(() => { order.push("plain"); });
const b = pass(() => Promise.resolve("promise")).then(() => { order.push("promise"); });
await Promise.all([a, b]);
console.log(order.join());
//= now later 3 s
//= done
//= done
//= done
//= 5 6 7
//= plain,promise

//# An async arrow makes its literals as what the place gives, where that may be a promise
type Found = { kind: "found"; tags: string[] } | { kind: "problem"; status: number };
type Look = (k: string) => Found | Promise<Found>;
const look: Look = async k => k === "" ? { kind: "problem", status: 404 } : { kind: "found", tags: [] };
const looks: Look[] = [look, async () => ({ kind: "found", tags: ["t"] }), () => ({ kind: "problem", status: 500 })];
for (const f of looks) { const r = await f("k"); console.log(r.kind === "found" ? r.tags.length : r.status); }
const none = await look(""); console.log(none.kind === "problem" ? none.status : "-");
//= 0
//= 1
//= 500
//= 404
