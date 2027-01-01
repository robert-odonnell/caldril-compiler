//# An own recursive JSON type with readonly arrays
type Nested = number | readonly Nested[];
function sum(value: Nested): number {
  if (typeof value === "number") return value;
  let total = 0;
  for (const item of value) total += sum(item);
  return total;
}
console.log(sum([1, [2, [3, 4]], 5]));
//= 15

//# JSON as the default codec of a store
interface Codec { stringify(value: number[]): string }
class Store {
  constructor(private codec: Codec = JSON) {}
  save(values: number[]): string { return this.codec.stringify(values); }
}
console.log(new Store().save([1, 2]), new Store({ stringify: (values) => values.join(";") }).save([1, 2]));
//= [1,2] 1;2
