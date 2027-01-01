import { Service, Shape } from "./service";
import type { Only } from "./service";
import { Lost } from "nowhere";
declare function d(...a: any[]): any;
declare function named(name: string): (...a: any[]) => any;
const key = () => "k";

// By TypeScript's own rules: the class first, with what is static in it, then the members, then those that are static, then
// the class again. Of each the decorators, those of the parameters, and what the types are.
@named("first") @named("second") export class All {
  static made = 1;
  constructor(@d service: Service, plain: string, @d @named("two") only?: Only) { }
  @d static still(): void { }
  @d @named("field") field!: Service | null;
  @d method(@d a: number, ...rest: Shape[]): Promise<string> { return null!; }
  @d async later(this: All, a: "a" | "b", b: 1 | "b") { }
  get size() { return 1; }
  @d set size(@d to: number) { }
  @d [key()]: Lost;
  @d accessor auto = 1;
  @d declare told: Date;
  @d is(a: unknown): a is string { return true; }
  @d #hidden = 1;
  @d over(a: string): void; @d over(a: any): asserts a { }
}

// Nothing of it has one, or only the parameter of its constructor.
export class Bare { a: Service; }
class OnParameter { constructor(@d a: Function) { } }

// A class that is made anew each time.
export function make() { @d class Inner { @d a: Inner; static self = Inner; } return Inner; }

// TypeScript has none for these, and leaves them out.
export const expression = @d class { @d a = 1; };

type Of<T> = T extends string ? number : 1; enum E { a } type Pair = [1, 2]; interface Callable { (): void }
class Types<T> { @d a: Of<1>; @d b: T; @d c: E; @d d: Pair; @d e: Callable; @d f: readonly string[]; @d g: keyof Shape; @d h: bigint | -1n; @d i: undefined | never; @d j: Map<1, 2>; @d k: (string); @d l: `a${string}`; @d m: symbol; @d n: boolean | true; @d o: Service & unknown; @d p: any | string; @d q: T extends 1 ? string : "a"; @d r; @d s: () => void; @d t: Later; }
class Later { }
