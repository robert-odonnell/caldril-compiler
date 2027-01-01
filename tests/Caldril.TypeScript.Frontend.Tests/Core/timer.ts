//# timer, clearing a pending timer stops its callback
function example(): void {
    function setTimeout(): number { return 42; }
    console.log(setTimeout());
    const pending = globalThis.setTimeout(() => console.log("late"), 1);
    clearInterval(pending);
    clearTimeout(undefined);
}
example();
//= 42

//# alone timer, handles and delays of a constrained parameter
function stop<T extends number | undefined>(handle: T): void { clearTimeout(handle); }
function halt<T extends number>(handle: T): void { clearInterval(handle); }
class Held<T extends number | undefined> { constructor(public handle: T) {} stop() { clearTimeout(this.handle); } }
function wait<T extends number | undefined>(ms: T, text: string): void { setTimeout(() => console.log(text), ms); }
const late = () => console.log("late");
stop(setTimeout(late, 1));
stop(undefined);
halt(setInterval(late, 1));
new Held(setTimeout(late, 1)).stop();
new Held(undefined).stop();
wait(undefined, "first");
wait(5, "second");
//= first
//= second

//# alone timer, inline callback runs with its checked parameters
setTimeout((n: number, s: string) => console.log(n, s), 0, 3, "x");
//= 3 x

//# level 3 alone timer, rest arguments are captured at registration and copied at each tick
let ticks = 0;
const values: [number, number] = [1, 2];
const expired = globalThis.setTimeout(() => console.log("first"));
function tick(...items: number[]): void {
    console.log(items[0], items[1]);
    items[0] = 8;
    if (++ticks === 2) clearInterval(interval);
    clearInterval(expired);
}
const interval = globalThis.setInterval(tick, undefined, ...values);
values[0] = 9;
//= first
//= 1 2
//= 1 2

//# A timer registration without one resolved callback signature and a concrete runtime representation for the callback and captured arguments
const xs: string[] = ['no']; setInterval((...ns: number[]) => ns[0], 0, ...xs);
//! timer-registration

//# A timer registration without one resolved callback signature and a concrete runtime representation for the callback and captured arguments
setTimeout((n: number) => n, 0)
//! Omitting a required callback argument in setTimeout is not in Caldril at level 4. Pass every required argument after the delay or make it optional.

//# level 3 alone timer, in generic code a callback whose parameters and arguments have a type parameter as their type
function later<T>(x: T, text: (x: T) => string): void { setTimeout((y: T) => { console.log("ran", text(y)); }, 0, x); }
later(1, String);
later("a", x => x + "!");
later<number | undefined>(undefined, x => x === undefined ? "none" : "one");
function call<A, B>(f: (a: A, b: B) => void, a: A, b: B): void { setTimeout(f, 0, a, b); }
call((a: number, b: string) => console.log(a + 1, b), 1, "b");
call((a: bigint, b: { n: number }) => console.log(a, b.n), 2n, { n: 3 });
class Later<T> {
    constructor(private readonly items: T[]) {}
    each(f: (item: T, index: number) => void): void { for (let i = 0; i < this.items.length; i++) setTimeout(f, i, this.items[i]!, i); }
    all(f: (...items: T[]) => void): void { setTimeout(f, 5, ...this.items); }
    list(f: (items: T[]) => void): void { setTimeout(f, 6, this.items); }
    pair<U>(u: U, f: (item: T, u: U) => void): void { setTimeout((x: T, y: U) => f(x, y), 7, this.items[0]!, u); }
}
const later2 = new Later(["x", "y"]);
later2.each((item, index) => console.log(item, index));
later2.all((...items) => console.log(items.join("+")));
later2.list(items => console.log(items.length));
later2.pair(true, (item, u) => console.log(item, u));
//= ran 1
//= ran a!
//= ran none
//= 2 b
//= 2n 3
//= x 0
//= y 1
//= x+y
//= 2
//= x true

//# alone timer, a generic interval and a parameter that the call leaves out
function every<T>(x: T, times: number): void {
    let n = 0;
    const id = setInterval((y: T, z: T | undefined) => { console.log(y === x, z === undefined); if (++n === times) clearInterval(id); }, 1, x, undefined);
}
every("a", 2);
//= true true
//= true true

//# alone timer, a timer without the clock traps at the call
setTimeout(() => console.log(1), 0); console.log("after");
//= after
//= 1

//# alone timer, clear before start while parked and from callback
const first = setInterval(() => console.log("cancelled"), 0);
clearTimeout(first);
clearInterval(first);
const parked = setTimeout(() => console.log("late"), 2147483647);
let ticks = 0;
const self = setInterval(() => {
    console.log(++ticks);
    if (ticks === 2) clearTimeout(self);
}, -0.5);
const other = setInterval(() => console.log("other"), -1);
setTimeout(() => {
    clearInterval(parked);
    clearTimeout(other);
    clearInterval(0.5);
    clearTimeout(NaN);
});
//= 1
//= other
//= 2

//# level 3 alone timer, rest arguments are captured at registration and copied at each tick
let ticks = 0;
const values: number[] = [1, 2];
const expired = globalThis.setTimeout(() => console.log("first"));
function tick(...items: number[]): void {
    console.log(items[0], items[1]);
    items[0] = 8;
    if (++ticks === 2) clearInterval(interval);
    clearInterval(expired);
}
const interval = globalThis.setInterval(tick, undefined, ...values);
values[0] = 9;
//= first
//= 1 2
//= 1 2

//# alone timer, timers capture arguments and run after entry returns
let n = 0;
function next(): number { return ++n; }
function show(a: number, b: number): void { console.log(a, b, n); }
setTimeout(show, next(), next(), next(), next());
console.log(n);
n = 9;
console.log("entry");
//= 4
//= entry
//= 2 3 9

//# alone `setTimeout(callback, ms, ...args)` and `setInterval(callback, ms, ...args)` evaluate their arguments once, from left to right, and return a …
const seen: string[] = [];
function step<T>(name: string, value: T): T { seen.push(name); return value; }
const one: number = setTimeout(step("callback", (a: number, b: number) => { console.log(a + b, a + b); }), step("delay", 1), step("a", 1), step("b", 2));
console.log(seen.splice(0).join(" "), typeof one);
const two: number = setInterval(step("callback", (a: number, b: number) => {}), step("delay", 1), step("a", 1), step("b", 2));
console.log(seen.join(" "), typeof two);
clearInterval(two);
//= callback delay a b number
//= callback delay a b number
//= 3 3

//# alone The delay counts from the call.
setTimeout(() => {
    setTimeout(() => { console.log("due at 90"); }, 60);
}, 30);
setTimeout(() => { console.log("due at 60"); }, 60);
//= due at 60
//= due at 90

//# alone without it `setTimeout` and `setInterval` trap `GrantMissing` at the call
setTimeout(() => {}, 0);
//^ trap GrantMissing

//# a delay that a timer cannot wait for throws, it does not fire early
for (const ms of [2147483648, Infinity]) {
  try { setTimeout(() => { console.log("early"); }, ms); } catch (error) { console.log(error instanceof RangeError); }
  try { setInterval(() => { console.log("early"); }, ms); } catch (error) { console.log(error instanceof RangeError); }
}
clearTimeout(setTimeout(() => { console.log("no"); }, 2147483647));
//= true
//= true
//= true
//= true

//# a delay that is NaN throws, and a negative or an absent one is zero
const seconds = Number.parseFloat("soon");
try { setTimeout(() => { console.log("fired"); }, seconds * 1000); } catch (error) { console.log(error instanceof RangeError); }
setTimeout(() => { console.log("past"); }, -5);
setTimeout(() => { console.log("absent"); }, undefined);
//= true
//= past
//= absent
