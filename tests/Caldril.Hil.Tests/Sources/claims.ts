class Shape { area = 1 }
class Circle extends Shape { r = 2 }
interface A { kind: "a"; x: number }
interface B { kind: "b"; y: number }
interface Base { kind: "a" | "b" | "c" }
interface Free { x: number; z?: string }
export function a(s: Shape) { return (s as Circle).r; }
export function b(s: A | B) { return (s as A).x; }
export function c(s: Base) { return (s as A).x; }
export function d(s: A | string) { return (s as A).x; }
export function e(s: { x: number }) { return (s as Free).z; }
export function f(s: unknown) { return (s as Circle).r; }
export function g(s: Element | null) { return (s as HTMLCanvasElement).width; }
export function h(s: unknown) { return (s as A).x; }
export function i(s: string) { return s as "a" | "b"; }
export function j(s: unknown) { return s as Map<string, string>; }
export function k(s: { x: number }) { return s as unknown as A; }
async function save(): Promise<void> {}
export function l() { save(); void save(); save().catch(() => {}); save().then(() => {}); }
