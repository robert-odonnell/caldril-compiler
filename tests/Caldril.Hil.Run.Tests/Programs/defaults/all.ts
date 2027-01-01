export { default as again } from "./size.ts";
export { Cat } from "./cat.ts";
export type Cat = { readonly id: string };
export const tag: unique symbol = Symbol("tag");
export namespace N {
  export class K { [tag] = 4; }
  export enum E { A }
  export function first(n: number): number { return n + 1; }
}
