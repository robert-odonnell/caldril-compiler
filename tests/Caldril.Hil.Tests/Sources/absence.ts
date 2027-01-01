export function a(xs: string[]) { return xs[0] ?? "none"; }
export function b(xs: string[]) { const x = xs[0]; if (x === undefined) return 0; return x.length; }
export function c(xs: string[]) { let n = 0; for (let i = 0; i < xs.length; i++) n += xs[i].length; return n; }
export function d(xs: string[]) { return xs.length > 0 ? xs[0].length : 0; }
export function e(m: Record<string, number>, k: string) { return m[k] ?? 0; }
export function f(m: Record<string, number>) { if (m["a"] !== undefined) return m["a"]; return 0; }
export function g(xs: string[]) { if (xs.length > 0) { xs.pop(); return xs[0].length; } return 0; }
export function h(xs: string[]) { let n = 0; for (let i = 0; i < xs.length; i += 0.5) n += xs[i].length; return n; }
export function i(xs: string[]) { if (xs.length > 0) { xs.pop(); if (xs.length > 5) return 1; return xs[0].length; } return 0; }
export function j(xs: string[]) { let n = 0; for (let i = xs.length - 1; i >= 0; i--) n += xs[i].length; return n; }
export function k(m: Record<string, number>) { let n = 0; for (const k of Object.keys(m)) n += m[k]; return n; }
export function l(m: Record<string, number>) { let n = 0; for (const k in m) { delete m[k + "a"]; n += m[k]; } return n; }
export function m(xs: string[]) { const [first, second = "x"] = xs; return first.length + second.length; }
export function n(xs: [string, string]) { const [first] = xs; return first.length; }
export function o(xs: string[]) { return xs[0].length; }
export function p(xs: string[]): string | undefined { return xs[0]; }
export function q(xs: string[]) { let i = 0; let n = 0; while (i < xs.length) { n += xs[i].length; i++; n += xs[i].length; } return n; }
export function r(xs: string[]) { const x = xs[0]; return x ? x.length : 0; }
export function s(xs: string[]) { const x = xs[0]; return x.length; }
export function t(xs: string[]) { if (!xs.length) return 0; const cb = () => xs[0].length; return cb(); }
export function u(xs: string[], y: string[]) { if (xs.length === 0) throw 1; y.pop(); return xs[0].length; }
export function v(xs: string[]) { let n = 0; for (let i = 0, l = xs.length; i < l; i++) n += xs[i].length; return n; }
export function w(xs: string[]) { let n = 0; const l = xs.length; xs.pop(); for (let i = 0; i < l; i++) n += xs[i].length; return n; }
export function x(xs: string[]) { let n = 0; for (let i = xs.length - 1; i >= 0; i--) { n += xs[i].length; xs.length = 0; } return n; }
export function y(xs: string[]) { return xs[xs.length - 1].length; }
export function z(xs: string[]) { if (xs.length === 0) return 0; return xs[xs.length - 1].length; }
type Spot = [x: number, y: number] & { _brand: "spot" };
export function aa(p: Spot) { const [x] = p; return x + p[1]; }
export function ab(s: string) { const [first, second] = s.split(","); return first.length + second.length; }
export function ac(s: string) { const parts = s.split(","); return parts[0].length + s.split("-")[0].length + parts[1].length; }
export function ad(s: string) { const m = /a(b)?/.exec(s); return m ? m[0].length + m[1].length : 0; }
export function ae() { const xs = ["a", "b"]; const n = xs[1].length; xs.pop(); return n + xs[1].length; }
export function af(a: number, b: number) { [a, b] = [b, a]; return a - b; }
export function ag(xs: number[]) { let a = 0; [a] = xs; return a; }
