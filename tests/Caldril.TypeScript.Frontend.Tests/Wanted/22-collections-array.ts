//# splice(...range)
const items = ["a", "b", "c", "d"];
const range: [number, number] = [1, 2];
const removed = items.splice(...range);
console.log(removed.join(" "), "|", items.join(" "));
//= b c | a d

//# flat() of numbers and arrays mixed
const items: (number | number[])[] = [1, [2, 3], 4];
console.log(items.flat().join(" "));
console.log([1, 2, 3].flatMap((n) => n === 2 ? [n, n] : n).join(" "));
//= 1 2 3 4
//= 1 2 2 3

//# flat() where T itself may be an array
function spreadOut<T>(items: T[]): number {
  return items.flat().length;
}
console.log(spreadOut([[1, 2], [3]]), spreadOut([1, 2]));
//= 3 2

//# flat() over rows of a constrained T
function cells<T extends readonly (number | string)[]>(rows: T[]): string {
  return rows.flat().map((cell) => `<${cell}>`).join("");
}
const rows: number[][] = [[1, 2], [3]];
console.log(cells(rows), cells([["a"], [4]]));
//= <1><2><3> <a><4>

//# Array.from over a class instance with a length
class Grid {
  constructor(readonly length: number, readonly name: string) {}
}
const grid = new Grid(3, "g");
console.log(Array.from(grid, (_, i) => `${grid.name}${i}`).join(" "));
//! TS2769

//# new Array<number>(...size)
const size: [number] = [3];
const cells = new Array<number>(...size).fill(0);
console.log(cells.length, cells.join(" "));
//= 3 0 0 0

//# map and every on a checked unknown array
function texts(value: unknown): string {
  if (!Array.isArray(value)) return "no array";
  return value.map((item) => typeof item === "string" ? item : "?").join(" ");
}
console.log(texts(["a", 1, "b"]), texts(5));
//= a ? b no array

//# Array.isArray of string[] or unknown
function count(value: number[] | object): number {
  return Array.isArray(value) ? value.length : -1;
}
const table: object = { a: 1 };
console.log(count([1, 2]), count(table));
//= 2 -1

//# An unknown array put into an untyped literal
function read(value: unknown): number {
  if (!Array.isArray(value)) return 0;
  const result = { items: value, ok: true };
  return result.ok ? result.items.length : 0;
}
console.log(read([1, "a"]), read("a"));
//= 2 0

//# Array.isArray of T extends number or number[]
function total<T extends number | number[]>(value: T): number {
  if (Array.isArray(value)) return value.reduce((sum: number, n: number) => sum + n, 0);
  return 1;
}
console.log(total([4, 5]), total(3));
//= 9 1

//# const { items } = o after Array.isArray(o.items)
interface Body { readonly items: unknown }
function count(body: Body): number {
  if (!Array.isArray(body.items)) return 0;
  const { items } = body;
  return Array.isArray(items) ? items.length : -1;
}
console.log(count({ items: [1, "a"] }), count({ items: 3 }));
//= 2 0
