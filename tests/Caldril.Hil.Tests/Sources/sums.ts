interface Named { name: string }
interface Wide { name: string | number }
export function widen(n: Named): Wide { return n; }
export function fresh(): Wide { return { name: "a" }; }
export const reading = (n: Named): Readonly<Wide> => n;

export function sum(xs: readonly number[]) { return xs.map(x => x * 2).reduce((a, b) => a + b, 0); }
export function join(a: string, b: number, c: bigint) { return a + b + `${c}`; }
export function first(xs: string[], pair: [string, number]) { return xs[0] + pair[0]; }
export const parse = (text: string) => JSON.parse(text) as Named;
