// spec: TS-GENERIC-007(2), TS-GENERIC-007(14)
interface Bag<T> { items: T[] }
function bag<T>(value: T): Bag<T> { return { items: [value] }; }
function first<T>(xs: Bag<T>): T { return xs.items[0]!; }
const values = bag(1);
values.items.push(3);
values.items[0] = 2;
console.log(first(values), values.items.join());
function cells<T>(v: T) { return [{ v }]; }
const all = cells(3);
const alias: { v: number }[] = all;
alias[0]!.v++;
console.log(all[0]!.v, alias === all);
// > 2 2,3
// > 4 true
