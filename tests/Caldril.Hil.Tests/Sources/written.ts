interface Named { name: string }
interface Loose { name: string | number }
interface Loud { title: string | number }
interface Titled { title: string }
interface Opt { size?: number }
interface Sized { size: number }
interface Opt2 { width?: number }
interface Wide { width: number }
export function a(n: Named) { const w: Loose = n; w.name = 1; return n.name; }
export function b(n: Titled) { const w: Loud = n; return w.title; }
export function c(n: Sized) { const w: Opt = n; return w.size; }
export function d(n: Wide) { const w: Opt2 = n; delete w.width; return n.width; }
export function e(n: string[]) { const w: (string | number)[] = n; return w.length; }
export function f(n: boolean[]) { const w: (boolean | Date)[] = n; w.push(new Date()); return n[0]; }
export function g(n: Map<string, string>) { const w: Map<string, string | number> = n; w.set("a", 1); return n.get("a"); }
export function h(n: Record<string, 1>) { const w: Record<string, number> = n; w["a"] = 2; return n["b"]; }
export function i(n: Record<string, true>) { const w: Record<string, boolean> = n; return w["b"]; }
export function j(n: { readonly deep: { z: "a" } }) { const w: { deep: { z: "a" } } = n; return w; }
interface Key { code: string }
interface Click { x: number }
interface Handler { go(e: Key | Click): void }
interface Quiet { still(e: Key | Click): void }
class Clicks { go(e: Click) { return e.x; } still(e: Click) { return e.x; } }
export function k(c: Clicks) { const h: Handler = c; h.go({ code: "a" }); }
export function l(c: Clicks) { const h: Quiet = c; h.still({ x: 1 }); }
export function m(n: Set<string>) { const w: Set<string | number> = n; return w.size; }
export function n(): Handler { return { go(e: Click) { return e.x; } }; }
export function o(c: { deep: Clicks }) { const h: { readonly deep: Handler } = c; return h; }
export function p(c: Map<string, string>) { const h: ReadonlyMap<string, string | number> = c; return h; }
class Cell<T> { value: T; constructor(v: T) { this.value = v; } set(v: T) { this.value = v; } }
class Twin<T> { twin!: T; put(v: T) { this.twin = v; } }
export function q(c: Cell<string>) { const w: Cell<string | number> = c; w.set(1); return c.value.length; }
export function r(c: Twin<string>) { const w: Twin<string | number> = c; return w.twin; }
class Knot { own: Twin<this> | null = null; tie() { this.own?.put(this); } }
class Bow extends Knot { loops = 2; }
export function s(b: Bow): Knot { return b; }
export function t(d: HTMLDivElement): Node { d.textContent = null; return d; }
export function u(d: Request): string | Request | URL { return d; }
export function v(d: URL) { d.hash = "a"; }
export function w(a: any[]): string[] { return a; }
export function x(a: Record<string, any>): Record<string, number> { return a; }
export function y(a: { deep: { any: any } }): { readonly deep: { readonly any: string } } { return a; }
export function z(a: string | Function): string | { type: string } | Function { return a; }
export function aa(a: ParentNode): Node { return a; }
interface Framed extends HTMLElement { frame: number }
export function ab(a: Framed): Element { return a; }
class Table { columns: string[] = []; }
class Shelf { columns: number[] = []; }
export function ac(a: string | Table): string | Table | Shelf { return a; }
type Head = Record<"type", string> | Record<string, string | string[]>;
export function ad(a: Head): Head | undefined { return a; }
export function ae(a?: string[]): string[] { const list = a ?? []; list.push("a"); return list; }
function total(xs: (string | number)[]) { let n = 0; for (const x of xs) n += xs.length; return n + xs.map(x => 1).length; }
function fill(xs: (string | number)[]) { xs.push(1); }
function pass(xs: (string | number)[]) { return total(xs); }
function keep(xs: (string | number)[]) { return xs; }
export function af(a: string[]) { return total(a) + pass(a); }
export function ag(a: string[]) { fill(a); return keep(a); }
export function ah(a: Named) { const w: Loose = a; return w.name; }
function ping(xs: (string | number)[], n: number) { if (n > 0) pong(xs, n - 1); xs.push(1); }
function pong(xs: (string | number)[], n: number) { if (n > 0) ping(xs, n - 1); return xs.length; }
export function ai(a: string[]) { ping(a, 1); }
export function aj(a: string[]) { pong(a, 1); }
export function ak(a: { readonly list: "a"[] }): { readonly list: string[] } { return a; }
