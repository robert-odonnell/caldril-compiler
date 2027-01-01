//# A typed array reads missing numeric properties as undefined
const a = new Uint8Array({ length: 1 });
const b = Uint8Array.from({ length: 2, 1: 3 });
console.log(a.join(), b.join());
//= 0 0,3

//# level 3 A typed array is made from, and set with, an object that has a `length` and its elements under their numbers
type Pair = { readonly length: number; readonly 0: number; readonly 1: number };
const pair: Pair = { length: 2, 0: 7, 1: 300 };
const made = new Uint8Array(pair), mapped = Int16Array.from(pair, (x, i) => x * 2 + i);
const big = BigInt64Array.from({ length: 1, 0: 5n });
const held = new Float64Array(4);
held.set(pair, 1);
const source = (): Pair => { console.log("once"); return { length: 1.9, 0: 4, 1: 5 }; };
console.log(made.join(), Uint8Array.from(pair).join(), mapped.join(), big[0], held.join(), new Uint8Array(source()).join());
console.log(new Uint8Array({ length: -1, 0: 1 }).length, new Uint8Array({ length: NaN, 0: 1 }).length);
//= once
//= 7,44 7,44 14,601 5n 0,7,300,0 4
//= 0 0

//# alone A `length` past the last element that the object declares traps
new Uint8Array({ length: 3, 0: 3 });
//^ trap InvalidArray: main.ts:1:1: The length of this object reaches element '1', which its type does not declare

//# level 3 `ArrayBuffer` is a fixed number of bytes, zero at first, with `byteLength` and `slice`.
const b = new ArrayBuffer(4);
const v = new Uint8Array(b);
const text = v.join(" ");
v[1] = 7;
const c = b.slice(1, 3);
console.log(b.byteLength, text, c.byteLength, new Uint8Array(c)[0]);
//= 4 0 0 0 0 2 7

//# level 3 `Int8Array`
const xs = new Int8Array(2);
xs[0] = 5;
console.log(Int8Array.BYTES_PER_ELEMENT, xs.length, xs.byteLength, `${xs[0]}`, `${xs[1]}`);
//= 1 2 2 5 0

//# A typed array is made from a length
console.log(new Int16Array(2).join());
//= 0,0

//# from an array, a `Set` or another iterable of its elements
function* g(): Generator<number> { yield 1; yield 2; }
const m = new Map([[3, 4]]);
console.log(new Uint8Array([1, 2]).join(), new Uint8Array(new Set([1, 2])).join(), new Uint8Array(g()).join(), new Uint8Array(m.keys()).join());
//= 1,2 1,2 1,2 3

//# `INTRINSIC-013` gives the byte order
const xs = new Uint32Array([1]);
const v = new DataView(xs.buffer);
console.log(new Uint8Array(xs.buffer).join(), v.getUint32(0, true), v.getUint32(0));
//= 1,0,0,0 1 16777216

//# level 3 the conversion of a stored number
const u8 = new Uint8Array([257, 1.9]), i8 = new Int8Array([255]), c = new Uint8ClampedArray([300, -5, 1.5, 2.5, NaN]);
console.log(u8[0], i8[0], u8[1], c[0], c[1], c[2], c[3], c[4], new Float32Array([3.4028234663852886e38])[0]);
//= 1 -1 1 255 0 2 2 0 3.4028234663852886e+38

//# level 3 An index outside a typed array traps, on a read
const xs = new Uint8Array(2);
const i: number = 2;
console.log(xs[i]);
//^ trap InvalidArray: typed array subscript is outside the view

//# as it does for an array (Q2).
const xs = new Uint8Array(2);
const i: number = 2;
console.log(xs[i] ?? 7, xs[i] === undefined);
//= 7 true

//# `at`
const xs = new Uint8Array([3, 1, 2]);
console.log(xs.at(-1));
//= 2

//# `copyWithin`
const xs = new Uint8Array([3, 1, 2]);
console.log(xs.copyWithin(0, 1).join());
//= 1,2,2

//# Typed array iterators can be read through a union of view types
function f(v: Uint8Array | Uint16Array): void {
  console.log([...v.keys()].join(), [...v.values()].join(), [...v.entries()].map(pair => pair.join()).join(";"));
}
f(new Uint8Array([3, 4]));
f(new Uint16Array([5, 6]));
//= 0,1 3,4 0,3;1,4
//= 0,1 5,6 0,5;1,6

//# array is array, an unknown value is read as the array it is
class P { constructor(public n: number) {} }
function text(e: unknown): string {
  if (typeof e === "number") return "n" + e;
  if (typeof e === "string") return "s" + e;
  if (typeof e === "boolean") return "b" + e;
  if (e === undefined) return "undefined";
  if (e === null) return "null";
  if (e instanceof P) return "P" + e.n;
  if (Array.isArray(e)) { let t = "["; for (let i = 0; i < e.length; i++) t += (i > 0 ? "," : "") + text(e[i]); return t + "]"; }
  return typeof e;
}
const ro: readonly number[] = [7, 8];
const tuple: [string, number] = ["q", 1];
const maybe: (number | undefined)[] = [1, undefined];
const nulls: (string | null)[] = ["a", null];
console.log(text([1, 2.5]), text(["a"]), text([true]), text([new P(3)]), text([[1], [2, 3]]), text(ro), text(tuple), text(maybe), text(nulls), text([]));
console.log(text(new Map<string, number>()), text(new Set<number>()), text(new Uint8Array(2)), text(new ArrayBuffer(2)), text("abc"), text({ length: 1 }), text(() => 1), text(1n));
function match(m: unknown): string { return Array.isArray(m) ? m.length + text(m[0]) : "none"; }
console.log(match("abc".match(/b/)), match("abc".match(/z/)));
//= [n1,n2.5] [sa] [btrue] [P3] [[n1],[n2,n3]] [n7,n8] [sq,n1] [n1,undefined] [sa,null] []
//= object object object object sabc object function bigint
//= 1sb none

//# level 3 typed array, a union of typed arrays is read and written without narrowing
function pick(n: number): Uint8Array | Uint16Array {
    return n > 0 ? new Uint8Array([5, 6]) : new Uint16Array([700, 800]);
}
for (const n of [0, 1]) {
    const view = pick(n);
    view[0] = 65537;
    view[1] += 1;
    console.log(view.length, view[0], view[1], view.byteLength, view.byteOffset, view.buffer.byteLength);
}
const first = (view?: Float32Array | Float64Array): string => `${view?.length} ${view?.[0]}`;
console.log(first(), first(new Float32Array([1.5])));
const size = (view: ArrayBufferView): number => view instanceof Uint8Array ? view[0] : view.byteLength + view.byteOffset;
const buffer: ArrayBufferLike = new ArrayBuffer(4);
console.log(size(new DataView(buffer, 1)), size(Uint8Array.of(9)));
//= 2 1 801 4 0 4
//= 2 1 7 2 0 2
//= undefined undefined 1 1.5
//= 4 9

//# level 3 is indexed and written without narrowing
function f(xs: Uint8Array | Uint16Array, v: number): number { const old = xs[0]; xs[1] = v; return old; }
const a = new Uint8Array([1, 2]), b = new Uint16Array([9, 2]);
console.log(f(a, 3), f(b, 300), b[1]);
//= 1 9 300

//# level 3 so is a union of the two bigint kinds.
function f(xs: BigInt64Array | BigUint64Array, v: bigint): bigint { const old = xs[0]; xs[0] = v; return old; }
const a = new BigInt64Array([1n]);
console.log(f(a, 5n), a[0]);
//= 1n 5n

//# level 3 An element read from a union of number and bigint arrays is a number or a bigint, and is absent past the end where the read is tested
type Any = Uint8Array | Float32Array | BigInt64Array;
function first(xs: Any): string { const x = xs[0]; return typeof x === "bigint" ? `${x + 1n}n` : `${x + 1}`; }
function late(xs: Any | undefined, i: number): string { const x = xs?.[i] ?? "none"; return `${x}`; }
function same<T extends Any>(xs: T): boolean { return xs[1] === xs[0]; }
console.log(first(new Uint8Array([4])), first(new Float32Array([1.5])), first(new BigInt64Array([9n])));
console.log(late(new BigInt64Array([9n]), 0), late(new BigInt64Array(1), 1), late(new Uint8Array([3]), 0), late(undefined, 0));
console.log(same(new BigInt64Array(2)), same(new Uint8Array([1, 2])));
//= 5 2.5 10n
//= 9 none 3 none
//= true false

//# A tested read of a union of number arrays reads the element it is given
const read = (v: Uint8Array | Int16Array, i: number): number => v[i] ?? 9;
console.log(read(new Int16Array([5, -6]), 1), read(new Uint8Array(1), 1));
//= -6 9

//# level 3 A read past the end of a union of number and bigint arrays traps as it does on one array
function at(xs: Uint8Array | BigInt64Array, i: number): number | bigint { return xs[i]; }
at(new Uint8Array(1), 1);
//^ trap InvalidArray: typed array subscript is outside the view

//# A method is called on a union of typed arrays, of numbers and of bigints
type Any = Uint8Array | Uint16Array | BigInt64Array;
function text(xs: Any): string { return `${xs.join("-")} ${xs.slice(1).length} ${xs.subarray(0, 1).join()} ${xs.at(-1)} ${xs.toReversed().join()}`; }
function find(xs: Uint8Array | Uint16Array): string { return `${xs.indexOf(3)} ${xs.includes(9)} ${xs.map(x => x * 200).join()} ${xs.filter(x => x > 1).length}`; }
let calls = 0;
const once = (): Any => { calls++; return new BigInt64Array([1n, 2n]); };
let sum = "";
once().forEach((x: number | bigint, i: number) => { sum += `${i}:${x};`; });
console.log(text(new Uint8Array([1, 2, 3])), "/", text(new BigInt64Array([4n, 5n])));
console.log(find(new Uint8Array([1, 3])), "/", find(new Uint16Array([1, 3])), sum, calls);
const kept: Uint8Array | Uint16Array = new Uint16Array([1, 2]) as Uint8Array | Uint16Array;
kept.fill(7, 1); kept.set([500]);
console.log(kept.join(), kept.slice() instanceof Uint16Array);
//= 1-2-3 2 1 3 3,2,1 / 4-5 1 4 5 5,4
//= 1 false 200,88 1 / 1 false 200,600 1 0:1;1:2; 1
//= 500,7 true

//# An element of a union of number and bigint arrays is not written
function f(xs: Uint8Array | BigInt64Array): void { if (xs.length > 0) xs[0] = 1; }
//! union-write

//# A buffer or view compares by identity
const a = new Uint8Array(1), b = new Uint8Array(1);
const x = a, buffer = new ArrayBuffer(1);
console.log(a === b, a === x, buffer === new ArrayBuffer(1));
//= false true false

//# can be a key of a `Map` or a `WeakMap`
const a = new Uint8Array(1), b = new ArrayBuffer(1);
console.log(new Map([[a, 1]]).get(a), new WeakMap([[b, 2]]).get(b), new WeakMap([[a, 1]]).has(new Uint8Array(1)));
//= 1 2 false

//# alone Resizable ArrayBuffer options need runtime support
// spec: CMP-HIL-006(6)
const b = new ArrayBuffer(1, { maxByteLength: 8 });
//! = Caldril cannot yet compile buffer options. Use one concrete view type, an ArrayBuffer and numeric offsets.

//# `with` changes a copy
const a = new Uint8Array([1, 2, 3]);
console.log(a.with(-1, 7).join(), a.with(0, 300).join(), a.join());
//= 1,2,7 44,2,3 1,2,3

//# An out-of-range index to with throws a catchable error.
try { new Uint8Array([1, 2, 3]).with(5, 1); } catch { console.log("caught"); }
//= caught

//# with truncates a fractional index.
console.log(new Uint8Array([1, 2, 3]).with(1.5, 1).join());
//= 1,1,3

//# a typed array writes a source that fits, or nothing
const xs = new Uint8Array(3);
xs.set([1, 2]);
xs.set(new Uint16Array([263]), 2);
console.log(xs.join());
try { xs.set([9, 9], 2); } catch (e) { console.log(e instanceof RangeError, xs.join()); }
//= 1,2,7
//= true 1,2,7

//# level 3 how a typed array stores a number that its elements cannot hold
console.log(new Int8Array([-1.9, 128, -129]).join(), new Uint8Array([NaN, Infinity, 263]).join());
console.log(new Uint8ClampedArray([-5, 0.5, 1.5, 2.5, 300, NaN, Infinity]).join());
console.log(new Float32Array([0.1])[0], new BigInt64Array([2n ** 64n - 1n])[0], new BigUint64Array([-1n])[0]);
//= -1,-128,127 0,0,7
//= 0,0,2,2,255,0,255
//= 0.10000000149011612 -1n 18446744073709551615n

//# the size of an element, and instanceof narrows a union
const xs = new Int16Array(2);
console.log(Int16Array.BYTES_PER_ELEMENT, xs.length, xs.byteLength);
function text(v: Uint8Array | Uint16Array): string { return v instanceof Uint8Array ? v.join() : v.join("-"); }
console.log(text(new Uint8Array(2)), text(new Uint16Array(2)));
//= 2 2 4
//= 0,0 0-0

//# A NaN buffer length becomes zero and a fractional length is truncated.
for (const text of ["2.5", "12a"]) {
  try { console.log(new Uint8Array(Number(text)).length, new ArrayBuffer(Number(text)).byteLength); }
  catch (error) { console.log(error instanceof RangeError); }
}
try { console.log(new ArrayBuffer(NaN).byteLength); } catch (error) { console.log(error instanceof RangeError); }
console.log(new Uint8Array().length);
//= 2 2
//= 0 0
//= 0
//= 0
//# alone A sparse typed array set needs support for a missing index zero
// spec: CMP-HIL-006(6)
new Uint8Array(1).set({ length: 1, 1: 3 });
//! = Caldril cannot yet compile typed array set from another iterable. Read the items in a loop and collect them in an explicitly typed array.

//# alone A typed array from a union of an array and an array-like record needs a common representation
// spec: CMP-HIL-006(6)
function pick(flag: boolean) { return new Uint8Array(flag ? { length: 1, 0: 1 } : [2]); }
console.log(pick(true).join(), pick(false).join());
//! = Caldril cannot yet compile a typed array from another iterable. Read the items in a loop and collect them in an explicitly typed array.
