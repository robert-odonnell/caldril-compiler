declare function gives(a?: any): any; class Above { constructor(a?: any) { } }
export class Members extends Above {
  a = 1; un?: number; declare only: 1; #p = 2; #q?: 1; static s = 1; static t?: 1; [gives()] = 3; [gives()]() { } static [gives()]() { } static accessor behind = 1; accessor open?: 1;
  static of() { return Members.#own + Members.behind; } get size() { return this.#p; } static get size() { return 1; } static #own = 1; #run() { this.#p++; return #q in this; }
  constructor(public one = gives(), private readonly two = gives(2)) { gives(3); super(one); this.#run(); }
  inner() { return class { #p = 1; same(o: any, m: Members) { return o.#p + m.#q!; } }; }
}
export class Plain { x = this.one; y?: number; constructor(public one: number) { gives(); } } export class Bare { x?: number } abstract class Only { abstract x: number; declare y: 1 }
export class Tried extends Above { constructor(public one: any) { try { super(); } finally { } } }
const k1 = "x" as "b"; export class Ordered { first() {} accessor x = 1; last() {} [k1]() {} } export const held = { [k1]: () => {} };
export class Replaced { static x = gives(); } (Replaced as any) = class { }; let cast = 1; (cast as any) = 2; export const seen = () => cast; function swapped() { } (<any>swapped) = gives(); swapped();
export function drop(o: any, k: "a" | "b") { delete (o.x as any); delete o.y!; delete (<any>o[k]); delete o?.z!; return typeof (o.x as any); }
