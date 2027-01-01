//# level 4 typeof observes JSON as an object
console.log(typeof JSON);
//= object

//# at most 1,048,576 bits.
try { const x = 2n ** 1048576n; console.log(x > 0n); } catch (e) { if (e instanceof RangeError) console.log("RangeError"); }
//= RangeError

//# The operators are `+`, `-`, `*`, `/`, `%`, `**`, unary `-`
const a = 7n, b = 2n;
console.log(a + b, a - b, a * b, a / b, a % b, a ** b, -a);
//= 9n 5n 14n 3n 1n 49n -7n

//# `++`, `--`
let a = 1n;
const b = ++a;
const c = --a;
const d = a--;
console.log(b, c, d, a);
//= 2n 1n 1n 0n

//# library and values, object is compares numbers exactly
const zero = 0, minus = -0;
console.log(Object.is(minus, -0), Object.is(zero, minus), Object.is(minus, zero), Object.is(zero, 0));
console.log(Object.is(NaN, 0 / 0), Object.is(NaN, 1), Object.is(1, NaN), Object.is(1.5, 1.5), Object.is(1, 2));
console.log(Object.is(Infinity, Infinity), Object.is(Infinity, -Infinity), Object.is(5e-324, 5e-324), Object.is(5e-324, 1e-323));
let order = "";
function next(name: string, n: number): number { order += name; return n; }
console.log(globalThis.Object.is(next("a", 1), next("b", 1)), order);
//= true false false true
//= true false false true false
//= true false true false
//= true ab

//# Object.is of other values, and of a type parameter's
class Store<S> {
    constructor(private state: S) {}
    set(next: S): boolean { if (Object.is(this.state, next)) return false; this.state = next; return true; }
}
const count = new Store(1), at = { x: 1 }, place = new Store(at), name = new Store<string | undefined>("a");
console.log(count.set(1), count.set(NaN), count.set(NaN), count.set(0), count.set(-0));
console.log(place.set(at), place.set({ x: 1 }), name.set("a"), name.set(undefined), name.set(undefined));
const f = () => 1, some: unknown = "a";
console.log(Object.is(f, f), Object.is(some, "a"), Object.is(null, undefined), Object.is("1", 1), Object.is(1n, 1n));
//= false true false true true
//= false true false true false
//= true true false false true

//# `===` compares by value, also through `unknown`, unions and type parameters
function same<T>(a: T, b: T): boolean { return a === b; }
const a = 2n ** 70n, b = 2n ** 69n * 2n;
const x: unknown = a, y: unknown = b, p: bigint | string = a, q: bigint | string = b;
console.log(a === b, x === y, p === q, same(a, b), same<unknown>(1n, 1));
//= true true true true false

//# `Map`, `Set`, `includes` and `indexOf` agree with it.
const a = 2n ** 70n, b = 2n ** 69n * 2n;
console.log(new Map([[a, 1]]).get(b), new Set([a, b]).size, [a].includes(b), [a].indexOf(b));
//= 1 1 true 0

//# `<`, `<=`, `>` and `>=` compare two bigints
const a = 1n, b = 2n, c = 3n, d = 3n;
console.log(a < b, c >= d);
//= true true

//# level 4 A number cannot provide an Object instance for the declared slot
const o: Object = 1;
console.log(o === o);
//! = Caldril cannot yet compile constructing this library class. Name the class and its base at module scope and declare its fields and methods directly.

//# narrow it with `typeof`, which gives `"bigint"`.
function f(a: number | bigint): boolean { return typeof a === "bigint" ? a < 2n : a < 1; }
console.log(typeof 1n, f(1n), f(1));
//= bigint true false

//# `BigInt(x)` takes a bigint, a boolean, a number or a string.
console.log(BigInt(5n), BigInt(true), BigInt(false), BigInt(7), BigInt("12"));
//= 5n 1n 0n 7n 12n

//# A number that is not a finite integer throws `RangeError`.
function f(n: number): string { try { return `${BigInt(n)}n`; } catch (e) { return e instanceof RangeError ? "RangeError" : "other"; } }
console.log(f(1.5), f(NaN), f(Infinity), f(1e20));
//= RangeError RangeError RangeError 100000000000000000000n

//# `toString(radix)` takes a radix from 2 through 36, 10 when absent
console.log(255n.toString(), 255n.toString(10), 255n.toString(16), (-255n).toString(2), 255n.toString(36));
//= 255 255 ff -11111111 73

//# A fractional radix is truncated before checking its range.
function f(r: number): string { try { return 1n.toString(r); } catch (e) { return e instanceof RangeError ? "RangeError" : "other"; } }
console.log(f(1), f(37), f(NaN), f(2.5), f(Infinity), f(-2));
//= RangeError RangeError RangeError 1 RangeError RangeError

//# `BigInt.asIntN(width, b)` and `BigInt.asUintN(width, b)` keep the low `width` bits, read as signed and unsigned.
console.log(BigInt.asIntN(8, 255n), BigInt.asUintN(8, -1n), BigInt.asIntN(8, 128n), BigInt.asUintN(8, 128n), BigInt.asIntN(0, 5n), BigInt.asUintN(8, 256n));
//= -1n 255n -128n 128n 0n 0n

//# level 3 its slots are written before they are read.
const xs = new Array<bigint>(2).fill(0n);
console.log(xs[0], xs[1]);
//= 0n 0n

//# level 3 traps for one in an `unknown`.
const x: unknown = 1n;
console.log(JSON.stringify(x));
//^ trap Caldril.TypeScript.Runtime.Error: Cannot serialize BigInt

//# a negative shift count
console.log(8n >> -1n, 1n << -1n);
//= 16n 0n
