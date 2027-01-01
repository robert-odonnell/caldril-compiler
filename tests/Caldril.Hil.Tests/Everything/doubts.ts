class P { x = 1; go(a: number) { } get size() { return 1; } } class Q extends P { y = 2 }
interface Named { name: string } interface Loose { name: string | number } interface Opt { name?: string } interface Go { go(a: number | string): void } interface Size { size: number } interface Wide { a: number; b?: string }
declare const named: Named, frozen: Readonly<Named>, p: P, un: unknown, any1: any, list: string[], map: Record<string, number>, plain: { a: number }, either: { kind: "a"; x: 1 } | { kind: "b"; y: 1 }, flag: { ok: boolean }, base: { kind: string };
const w1: Loose = named; w1.name = 1; interface L2 { title: string | number } declare const titled: { title: string }; export const w2: L2 = titled;
const w3: Opt = named; delete w3.name; interface O2 { size?: number } declare const sized: { size: number }; export const w4: O2 = sized;
export const w5: Named = frozen; const w6: Go = p; w6.go("a"); interface G2 { stop(a: number | string): void } declare const g2: { stop(a: number): void }; export const w7: G2 = g2; export const w8: Readonly<Size> = p;
export const w9: P = { x: 1, go() { }, size: 1 }; export const w10: Wide = plain as { a: number }; export const w11: string[] = any1 as any[]; export const w12: { readonly ok: true } | { readonly ok: false } = flag;
export function w13(e: unknown) { if (e instanceof Error) { const x: { name: string } = e; } if (typeof e === "object" && e && "name" in e) { const x: { name: unknown } = e; return x } }
export const c1 = un as P, c2 = un as Named, c3 = any1 as string, c4 = any1 as () => void, c5 = p as Q, c6 = either as { kind: "a"; x: 1 }, c7 = base as { kind: "a" }, c8 = named as Named & { b: 1 }, c9 = un as string | P; const c10: string = any1, c11: Named = any1, c12: () => void = any1;
export const r1 = list[0]!, r2 = list[1], r3 = map["a"], r4 = map["a"] ?? 1, r5 = list[0] ?? "b", r6 = list[0] || "b";
let kept: string | undefined = "a"; const lose = () => { kept = undefined }; export function stale() { if (kept) { lose(); return kept.length } return 0 } let mixed: string | number = "a"; const mix = () => { mixed = 1 }; export function stale1() { if (typeof mixed === "string") { mix(); return mixed.length } return 0 }
async function save() { } save(); void save(); save().catch(() => { }); save().then(() => { }, () => { }); setTimeout(() => { }, 1);
P.prototype.go = () => { }; p.go = () => { }; Math.max = () => 1; Object.defineProperty(p, "x", { value: 1 }); `${p}`; p + ""; `${named}`; list == null; any1 == un; [..."a"]; "a" < any1;
export const copy = { ...named }, { name, ...others } = named; export const made = () => class { }; new Proxy(p, {}); Reflect.get(p, "x"); JSON.parse("1").a; fetch("a"); Date.now(); Math.random(); console.log(1); process.exit; new Map([[1, 2]]).get(1); document.title; localStorage.a;
p.size; class R { get r() { return 1 } set r(a) { } toString() { return "" } } declare const r: R; r.r; r.r = 1; `${r}`; any1[r as any] += 1; declare const maybe: Named | string; (maybe as Named).name; named!.name; (un as string | undefined)!;
export const d1 = map.a ?? 1, d2: Error = any1 as unknown as Error; try { } catch (e) { const x: { message: string } = e as unknown as { message: string }; } export function d3<T extends object>(a: T) { const x: Record<PropertyKey, any> = a; const y: Partial<T> = a; return [x, y] }
export function d4(this: P): Map<number, number> { return new (class extends Map<number, number> { me(): Map<number, number> { return this } })().me() } declare const an: IArguments; export const d5: ArrayLike<any> = an; declare const text: string; export const d6: String = text; declare const ob: object; export const d8: { a?: number } = ob; type Grow<T> = { readonly a?: T; readonly next?: Grow<{ b: T }> }; declare const gr: Grow<1>; export const d9: Grow<number> = gr; const kids = plain as { a: number; b?: string }; export const d7: { a: number; b?: string } = plain;
runIsolated(() => 1); any1 && 1; un && 1;
export const takenFrom = (maker: { make(): number }) => maker.make;
class Early { level: number; constructor() { this.show(); this.level = 1; } show() { return this.level; } } const wordOf = (x: unknown): x is string => true; function wider(a: string): string; function wider(a: unknown): unknown { return a; }
export const words = (x: unknown, pair: [number], list: number[], at: number, tag: Tags) => { wordOf(x); wider("a"); pair.push(1); list[at] = 1; tag = at; return JSON.stringify(x); }; enum Tags { One = 1 }
const thenable = { id: 1, then() { } }; export const hidden: { readonly id: number } = thenable; export const needy: (...a: string[]) => void = (a: string) => { };
// spec: CMP-HIL-005(3)
export function skipped(a: boolean | undefined, b: 0 | 1): 1 { if (a ?? (b !== 1)) return 1; return b; }
class Lacking { readonly a = 1; } export const lacks: { readonly a: number; readonly b?: number } = new Lacking();
