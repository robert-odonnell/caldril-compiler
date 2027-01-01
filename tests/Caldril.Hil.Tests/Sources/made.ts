// Classes made while the program runs: a new one each time the function around them runs.
type Made<T = object> = new (...args: any[]) => T;
export function Timed<B extends Made>(Base: B, step: number) {
  return class Timed extends Base { at = step; tick() { return this.at += step; } };
}
class Point { constructor(public x: number) {} static zero() { return new this(0); } }
class Both extends Timed(Point, 2) { constructor() { super(1); } tick() { return super.tick() + this.x; } }
export const both = new Both().tick();
export function counter(from: number) {
  class Counter { static made = 0; n = from; constructor() { Counter.made++; } next() { return this.n++; } }
  return Counter;
}
export const A = counter(1), B = counter(5), a = new A(), differ = A !== B && !(a instanceof B);
export function make<T>(kind: new (x: number) => T, x: number): T { return new kind(x); }
export const pick = (flag: boolean) => new (flag ? Point : Both)(1);
export const built = Reflect.construct(Point, [1]) as Point;
export const walk = (list: Iterable<number>) => list[Symbol.iterator]().next();

// Decorators are worked out in order before the class is made, and called after.
function named(name: string) { return (value: unknown, context: { name: string | symbol | undefined }) => { console.log(name, context.name); }; }
@named("class") export class Marked { @named("method") go() {} @named("first") @named("second") field = 1; }
