// spec: TS-ASSIGN-024(68), TS-PATTERN-010(6), TS-ENUM-005(8)
function raise<T extends Record<string, number>, K extends keyof T>(row: T, key: K) {
  row[key]++;
}
const row = { price: 4 };
raise(row, "price");
const books: Record<string, Record<string, number>> = { first: { price: 8 } };
let price = 0, tax = 0;
({ first: { price, tax = 2 } } = books);
console.log(row.price, price, tax);
enum Mode { Quiet = 7, Loud = 4 }
const labels: { readonly Loud: number, readonly Quiet: number } = Mode;
console.log(Object.keys(labels).join(), Object.keys({ ...labels }).join(), labels.Loud);
// > 5 8 2
// > Quiet,Loud Quiet,Loud 4
