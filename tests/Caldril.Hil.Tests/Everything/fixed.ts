import { one, inner } from "./other"; import * as all from "./other"; import whole from "./other";
// Names that nothing can change, whatever the program tries.
const constant = 1; constant = 2; constant++; one = 1 as any; all.one = 1 as any; inner.x = 1; whole = 1 as any; [constant] = [1]; for (const each = 0; each < 1; each++) { }
export const own = function self(n: number): any { self = 1 as any; return n > 0 ? self(n - 1) : self; };
// A function is there from the start of its block, and a new one each time the block runs.
export function blocks(n: number) { early(); { late(); function late() { return n; } } for (const i of [1]) { made(); function made() { return i; } } switch (n) { case 1: shared(); break; default: function shared() { } } function early() { } }
{ inTop(); function inTop() { } }
// A key is what the program gives, and not what a type says of it.
const said = "a" as string as "b", known = "k", told = 1 as const; enum Keys { k = "e", n = 1 }
export const keyed = { [said]: 1, [known]: 2, [told]: 3, [Keys.k]: 4, [Keys["n"]]: 5, [Symbol.iterator]: 6, [`t`]: 7 }, { [said]: taken, [known]: taken2 } = keyed; export class Keyed { [said] = 1; [known]() { } [said]() { } }
