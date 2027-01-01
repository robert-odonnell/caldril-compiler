// spec: TS-ARRAY-015(1), VM-LAYOUT-011(5)
const values = [0, NaN, -0, 10];
function compare(i: number) {
    console.log(values[i] === 0, values[i] !== 10);
}
for (const i of [-1, 0, 0.5, 1, 2, 3, 4]) compare(i);
interface Group<T> { entries: T[] }
function group<T>(first: T): Group<T> { return { entries: [first] }; }
function names(rows: readonly string[]) { return rows.length ? rows.join() : ""; }
function read(g: Group<string>) { return names(g.entries); }
console.log(read(group("one")));
// > false true
// > true true
// > false true
// > false true
// > true true
// > false false
// > false true
// > one
