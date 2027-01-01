// One program that means nothing, with the least that shows each thing: every line of the grammar that the shipped code of 50
// public repositories uses, 894 of them, and everything a step of the HIL does there, 97. types.ts has the types, names.ts the
// imports and exports, doubts.ts what the HIL doubts, and d1 to d8 a default export each.
function deco(...a: any[]): any { return () => {}; }
const o: { a: number; b?: { c: number }; f(): number; [k: string]: any } = { a: 1, f() { return 1; } };
let n = 1, s = "a", big = 1n; const list = [1, 2], sym = Symbol();
var definite!: number, { a: v1 = 2, ...rest1 } = o, [i0, , i1 = 3, ...rest2] = list, { b: { c: v2 } = { c: 1 }, [s]: v3, "a": v4, } = o;
n = +s; n = -n; n = ~n; ++n; --n; n++; n--; !n; typeof n; void 0; delete o.b;
n = n + n - n * n / n % n ** 2; n = n << 1 >> 1 >>> 1 & 1 | 1 ^ 1; big = big * 2n ** 3n + 0x1n + 0b1n + 0o1n; s = s + n; anyway + anyway;
n += 1; n -= 1; n *= 1; n /= 1; n %= 1; n **= 1; n <<= 1; n >>= 1; n >>>= 1; n &= 1; n |= 1; n ^= 1; o.a &&= 1; o.a ||= 1; o.b ??= { c: 1 };
(s as string | number) < n; un! as string; n < 1; n > 1; n <= 1; n >= 1; n == 1; n != 1; n === 1; n !== 1; "a" in o; o instanceof Date; n && s; n || s; o.b ?? s; n ? s : o; n, s;
0x1; 0o1; 0b1; 1.5e3; 1_0; .5; 1n; "a"; 'b'; true; false; null; undefined; /a/g; `a`; `a${n}b\n${s}`; String.raw`a${n}`; `\u{61}`;
[]; [1, , 2]; [...list]; ({}); ({ a: 1, n, "b": 2, 3: 4, [s]: 5, ...o, f() { }, async g() { }, *h() { }, async *i() { }, get j() { return 1 }, set j(a) { }, break: 6, __proto__: o, [Symbol.iterator]: 7, });
var anyway: any = o; let un: unknown = o;
o.a; o["a"]; o[s]; list[0]; list[n]; o.b?.c; o.b?.["c"]; anyway?.a.b?.(1); anyway?.<number>(1); anyway!.a; anyway.a!; o.f(); o.f?.(); anyway(1, ...list, 2,); anyway`a`; anyway<number>(1); anyway<number>`a`; anyway<number>;
new Date; new Date(1); new (class { }); new anyway.a.b(1); new anyway[s]; new Array<number>(1); new Array<number>; new class { }(); new (anyway())(); new new anyway(); new anyway<<T>(a: T) => T>(1);
<number>un; <number>anyway(1); <const>["a"]; un as number; ["a"] as const; un satisfies unknown; un as any as string;
function f0(this: any, a: number, b?: string, c = 1, { d } = { d: 1 }, [e] = [1], ...g: number[]): void { arguments; return; }
function* f1(): Generator<number, void> { yield; yield 1; yield* list; } async function f2() { await 1; for await (const a of f3()) { } } async function* f3() { yield 1 }
function f4<T, const U extends T = T,>(a: T): U; function f4(a: any) { return a }
(function () { }); (function named() { }); (function* () { }); (async function () { }); (async function* () { }); () => { }; a => a; async a => a; async () => 1; (a, b = 1, ...c) => a; <T>(a: T): T => a; async <T>(a: T) => a; (a?: number): a is 1 => true;
abstract class C0<T> { abstract a: T; abstract b(): void; protected constructor(public a1: T, private readonly a2 = 1, protected a3?: 1) { } }
@deco @deco() @deco.call(1) @(deco) @anyway<1>(1) class C1 extends C0<number> implements Iterable<number>, Object {
  a = 1; "b1" = 1; 2 = 3; [s] = 4; #p = 5; b2?: 1; b3!: 1; static s = 1; readonly r = 1; declare d: 1; accessor acc = 1; static accessor acc1 = 2; private static readonly many = 1; public pub = 1; protected pro = 1; override toString() { return super.toString() };
  constructor(); constructor(@deco a?: number, public override readonly a1 = 1, protected override a3?: 1,) { super(1); this.#p; #p in this; this.#p = 1; new.target; }
  b() { } async c() { } *d1() { } async *d2() { } get e() { return this.#g() } set e(a) { } static { this.s } #g() { return 1 } static #h = 1; get [sym]() { return 1 } f?(): void; f3(a: string): void; f3(a: any) { } [k: string]: any;
  *[Symbol.iterator]() { yield 1 } @deco e1 = 1; @deco() e2() { } @deco get e3() { return 1 } @deco accessor e4 = 1;
}
class C2 extends C1 { } class C3 extends anyway.b<number> { } class C4 extends (deco()) { } class C5 extends deco().a.b() { } class C8 extends anyway.class(1)<1> implements Iterable<1>, Object { [Symbol.iterator]: any; static make() { new this(); new this.#p!(); new this.a!.b; } static #p: any; static a: any } class C9 extends anyway<1>(1) { } const { a: v5, n: v6 = 1, v7 = 1 } = o; const c6 = class Named<T> { }; class C7 extends C1 { b() { super.b(); super.acc; } }
enum E0 { a, b = 2, c = "c", "d" = 3, e = a | b } E0.a; E0[0]; const enum E1 { a = 1 }
namespace N0 { export const a = 1; export namespace N1 { } } N0.a;
if (n) ; if (n) { } else { } if (n) n; else if (s) s;
for (; ;) { break } for (let i = 0, j = 1; i < 1; i++) continue; for (n = 0; n < 1; n++) { } for (var k in o) { } for (k in o) { } for (const a of list) { } for (n of list) { } for (const [a, { b }] of anyway) { } for (o.a of list) ;
while (n) { break } do { break } while (n); do n; while (n) ; out: for (; ;) { break out } out1: while (n) { continue out1 } block: { break block }
switch (n) { case 1: case 2: { break } case n + 1: break; default: n } switch (n) { }
try { throw 1 } catch { } try { } catch (e) { } finally { } try { } catch ({ message }: any) { } try { } finally { } try { } catch (e: unknown) { }
debugger; ; { } { const inner = 1 }
[n, n = 1, , ...list] = list; ({ a: n, n, s = "b", ["a"]: o.a, ...anyway } = o as any); [o.a, [n]] = anyway; ({ a: { b: n } } = anyway);
async function f5() { using a = anyway; await using b = anyway; { using c = null; } } { using d = anyway }
import.meta; import("./side"); import("./side", { with: {} }); async () => (await import("./other")).run();
eval("1"); new Function("1"); anyway.b.c = 1; anyway[s] = 1; anyway.b += 1; delete anyway.b; delete anyway[s]; for (const a in anyway) { }
export { };
