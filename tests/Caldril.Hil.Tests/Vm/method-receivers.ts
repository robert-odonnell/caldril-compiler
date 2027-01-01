// spec: TS-CLASS-028(6), TS-PROFILE-004(1)
class Row {
    n = 1;
    write(n: number): this { return Object.assign(this, { n }); }
    matches(values: number[]) { return values.some(v => v === this.n); }
    absent() { return () => this === undefined; }
}
const row = new Row();
const read = row.absent;
console.log(row.absent()(), read()());
console.log(row.write(4) === row, row.n, row.matches([2, 4]));
// > false true
// > true 4 true
export {};
