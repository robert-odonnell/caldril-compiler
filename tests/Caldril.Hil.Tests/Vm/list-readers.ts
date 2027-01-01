// spec: TS-PATTERN-006(36), TS-ASYNC-008(11), TSD-045
interface Report { read(...row: [number[], string]): string }
const report: Report = {
  read(row: readonly (number | string)[], sep: string) { return row.join(sep); }
};
const row = [2, 3];
const result = await Promise.all<readonly (number | string)[]>([Promise.resolve(row)]);
row.push(4);
console.log(report.read(row, "+"), result[0]!.join());
function ordered(xs: string[], compare?: (a: string, b: string) => number) {
  return xs.sort(compare).join();
}
console.log(ordered(["b", "aa"]), ordered(["aa", "b"], (a, b) => a.length - b.length));
// > 2+3+4 2,3,4
// > aa,b b,aa
