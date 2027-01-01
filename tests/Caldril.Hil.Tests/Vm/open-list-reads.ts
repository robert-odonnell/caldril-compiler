// spec: TS-ARRAY-015(4), TS-ASSIGN-027(3)
function tested(value: unknown): unknown {
  if (!Array.isArray(value)) return undefined;
  const box: { data: unknown } = { data: value };
  return box.data;
}
const input = [4];
const output = tested(input);
input.push(5);
console.log(output === input, Array.isArray(output) && output.length);
interface Pairs<T> { add<U>(u: U): [T, U][] }
class Count implements Pairs<number> {
  add<U>(u: U): [number, U][] { return [[2, u]]; }
}
const source: Pairs<number> = new Count();
const rows = source.add(3);
rows.push([4, 5]);
console.log(rows.map(([a, b]) => a + b).join(), source.add("x")[0]![1]);
// > true 2
// > 5,9 x
