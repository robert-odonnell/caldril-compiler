declare const u: unique symbol;
interface Base { a: number }
export interface Every<in T, out U, in out V, const W = 1, X extends object = {}> extends Base, Array<T>, Pick<Base, "a"> {
  (a: T): U; <Y>(): Y; new (a: T): U; new <Y>(b?: Y): Y;
  readonly b?: V, c(): void; d?<Y,>(this: this, ...e: Y[]): W
  get f(): X; set f(g: X);
  [h: string]: any; readonly [i: number]: any;
  "j": 1; 2: 3; [u]: 4; break: 5;
}
interface Empty { }
export type Words = { break: 0; case: 0; catch: 0; class: 0; const: 0; continue: 0; debugger: 0; default: 0; delete: 0; do: 0; else: 0; enum: 0; export: 0; extends: 0; false: 0; finally: 0; for: 0; function: 0; if: 0; import: 0; in: 0; instanceof: 0; new: 0; null: 0; return: 0; super: 0; switch: 0; this: 0; throw: 0; true: 0; try: 0; typeof: 0; var: 0; void: 0; while: 0; with: 0; as: 0; async: 0; await: 0; of: 0; get: 0; set: 0; type: 0; implements: 0; private: 0; public: 0; interface: 0; package: 0; protected: 0; let: 0; static: 0; yield: 0 };
export type Simple = any | unknown | never | void | undefined | null | string | number | boolean | bigint | symbol | object | intrinsicish;
type intrinsicish = Uppercase<"a">;
export type Literals = "a" | 1 | -1 | 1n | -1n | true | false | 0x1 | 0o1 | 0b1 | `a` | `a\n${string}b${1 | 2}`;
export type Shapes = | [] | [1, 2?, ...3[]] | [a: 1, b?: 2, ...c: 3[],] | readonly 1[] | Array<1>[] | { a: 1, b: 2, } | { a: 1; b: 2 } | {} | (1);
export type Both = & { a: 1 } & { b: 2 };
export type Asked = keyof Base | Base["a"] | typeof u | typeof Math.max | typeof import("./other") | typeof Array<string> | import("./other").Kind | import("./other").inner.T | import("./old", { with: { "resolution-mode": "import" } }).a | import("./other").G<1>;
export type Functions = (() => void) | ((a: 1, b?: 2, ...c: 3[]) => 1) | (<T, U extends T = T,>(a: T) => U) | (new () => Base) | (abstract new () => Base) | (new <T>(a: T) => T);
export type If<T> = T extends string ? 1 : T extends (infer U)[] ? U : T extends (infer U extends number)[] ? U : T extends { a: infer U extends string ? 1 : 2 } ? U : never;
export type Un1<T> = T extends | 1 | 2 & 3 ? 1 : T extends & 1 & 2 ? 1 : T extends infer U extends 1 ? U : T extends (a: 1) => 2 ? 1 : T extends new () => 1 ? 1 : T extends abstract new () => 1 ? 1 : T extends keyof 1 ? 1 : T extends readonly 1[] ? 1 : T extends unique symbol ? 1 : 0;
export type Mapped<T> = { [K in keyof T]: T[K] } | { readonly [K in keyof T]?: 1 } | { +readonly [K in keyof T]+?: 1; } | { -readonly [K in keyof T as `a${string & K}`]-?: 1 } | { [K in "a"] };
export type Odd = (1?);
export type Is = ((a: any) => a is string) | ((a: any) => asserts a) | ((a: any) => asserts a is 1);
export function is(a: unknown): a is string { return true }
export function sure(a: unknown): asserts a { }
export function sure1(a: unknown): asserts a is 1 { }
export class Self { is(): this is Base { return true } sure(): asserts this { } }
declare global { interface Window { nonsense: 1 } }
declare module "nothing" { export const a: 1; }
declare module "nothing/*";
module Dotted.Name { export const a = 1; }
namespace Dotted.Name { export namespace More { } }
declare namespace Said { const a: 1; function f(): void; class C { } enum E { a } interface I { } type T = 1; abstract class D { } let b: 1; var c: 1 }
function d(...a: any[]): any { }
@d let l1 = 0;
@d @d function l2() { }
@d export const enum l3 { a, }
@d export declare function l4(): void;
@d abstract class l5 { }
export declare class Said14 { a(): void
  b(): void
  get c(): 1
  get d(): 1; set d(a); get e(this: any): 1; }
declare let said: 1; declare var said1: 1; declare function said2(): void
declare class Said3 { a: 1; b(): void; static c?: 1; constructor(a: 1); get d(): 1; set d(a) }
declare abstract class Said4 { abstract a: 1 }
declare enum Said5 { a } declare const enum Said6 { a = 1, "b" } declare interface Said7 { } declare type Said8 = 1; declare namespace Said9 { }
export declare const said10: 1; export abstract class Said11 { } export enum Said12 { a = "a", b = 1 << 2, c, } export const enum Said13 { a }
