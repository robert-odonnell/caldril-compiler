// An import that nobody uses is asked for all the same.
import unused from "./part.js"; import { given } from "./given.mjs"; export const more = given < 2 ? await given : <b title="x">{given}</b>;
// Nothing is known of what a mixin extends.
export const mixin = Base => class extends Base { get g() { return super.g; } m(k) { super.m(1); super[k](2); super.n = super.o; super[k] = super[k]; } static s() { return super.s?.(); } };
