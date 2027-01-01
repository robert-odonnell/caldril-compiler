// spec: TS-FUNCTION-012(4), TS-FUNCTION-012(26)
type Pair = (...items: [number, string]) => string;
const pair: Pair = (...items) => items.length + ":" + items[0] + items[1];
const plain = (n: number, s: string) => s + n;
const other: Pair = plain;
const alias: (n: number, s: string) => string = pair;
const first: Pair = n => String(n);
console.log(alias(2, "b"), other(3, "c"), first(4, "d"), other === plain, alias === pair);
// > 2:2b c3 4 true true
const holder: { call?: Pair } = {};
holder.call = (n, s) => s.repeat(n);
console.log(holder.call(2, "x"));
// > xx
const optional: { run: Pair; next?: Pair } = { run: plain };
optional.next = (n, s) => s + n;
console.log(optional.run(5, "e"), optional.next(6, "f"));
// > e5 f6
