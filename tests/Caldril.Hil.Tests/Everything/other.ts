export default class Whole {}
export type Kind = "a" | "b";
export const one = 1, two = 2;
const odd = 3;
export { odd as "odd name" };
export namespace inner { export const x = 1; export type T = number; }
export type G<T> = T;
export const run = () => {};
