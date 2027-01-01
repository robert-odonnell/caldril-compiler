// Where the order of things, or how often each happens, is easy to get wrong.
declare function f(n: number): number;
declare function obj(): { a: { b(x: number): number; n: number }; list: number[]; k?: () => number };

export function order(i: number) {
  obj().list[f(1)] = f(2);                    // object, key, value
  obj().list[i++] += f(3);
  const { a = f(4), [`k${f(5)}`]: z, ...rest } = { a: undefined as number | undefined, k5: 1 } as Record<string, number | undefined>;
  return [a, z, rest];
}
export function chain(o: ReturnType<typeof obj> | null) {
  o?.a.b(f(1));                               // f runs only if o is there, and b has o.a as this
  o?.k?.();
  delete o?.k;
  return (o?.a)!.n;                           // the chain ends at the bracket
}
export function loops() {
  const all: (() => number)[] = [];
  for (let i = 0; i < 3; i++) all.push(() => i);    // a new i each turn
  for (var j = 0; j < 3; j++) all.push(() => j);    // one j
  block: { if (all.length > 5) break block; all.pop(); }
  do { if (all.length === 2) continue; all.pop(); } while (all.length > 2);
  return all;
}
export function middle(n: number) {
  switch (n) { case f(1): return "a"; default: n++; case f(2): return "b" + n; }
}
export function leaves(): number {
  try { return f(1); } finally { f(2); }
}
class Base { static count = 0; value = 1; get twice() { return this.value * 2; } hi() { return "base"; } }
class Sub extends Base {
  static { Sub.count += 1; }
  late = () => super.hi() + this.value;
  #secret = 2;
  has(o: object) { return #secret in o; }
  override get twice() { return super.twice + this.#secret; }
}
export function* both() { yield* [1, 2]; yield 3; }
export const late = async (s: Sub) => { for await (const x of [Promise.resolve(1)]) f(x); return s?.late(); };
enum Color { Red = 1, Blue = Red << 2 }
namespace Deep { export const inner = Color.Blue; export function go() { return inner; } }
export const shades = [Color.Red, Color["Blue"], Deep.go(), Deep.inner, typeof Color], whole = Deep;
export function comma(a: number) { let b = (a++, a * 2); [a, b] = [b, a]; return a > b ? (b = 3) : void f(9); }
let x1: number | undefined;
export const either = () => (x1 ??= f(1)) || (x1 &&= f(2));
export function args(...rest: number[]) { return Math.max(0, ...rest, ...new Set(rest)); }
export const tag = String.raw`a${f(1)}b`;
class Gauge { #n = 1; get size() { return this.#n; } set size(v: number) { this.#n = v; } get twice(): number { return 2; } valueOf() { return this.#n; } toString() { return "g"; } }
class Wide extends Gauge { override get twice(): number { super.size = 4; return super.twice; } }
export function spreads(g: Gauge, o: { a: number; go: (n: number) => number }, xs: number[]) {
  const { size, ...others } = g;
  const early = { ...o, b: f(o.a) }, plain = { ...o, b: xs.map(x => x + 1) };
  const list = [...xs, xs.pop()];
  o.go(o.a = 2);
  return [size, others, early, plain, list, g < g, `${g}`];
}
// The class is met by one of its methods first, and each of them is still there once.
export const early = (list: Listed) => list.size();
class Listed { #all = [1]; size() { return this.#all.length; } #hidden = () => this.size(); show() { return this.#hidden(); } *[Symbol.iterator]() { yield* this.#all; } }
export const walked = (list: Listed) => list[Symbol.iterator]();
// A helper made around a function brings along what it uses itself.
export function nested(start: number) {
  let total = start;
  const add = (n: number) => { total += n; };
  function twice(n: number) { add(n); add(n); }
  return { twice, both: () => twice(1) };
}
