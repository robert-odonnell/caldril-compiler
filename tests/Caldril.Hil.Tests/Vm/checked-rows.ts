// spec: TS-ARRAY-015(7), TS-PATTERN-005(2)
interface Rows<T> { data: [T, T][] }
function make<T>(a: T, b: T): Rows<T> { return { data: [[a, b]] }; }
function show(rows: Rows<string>) {
    console.log(rows.data.map(([a, b]) => a + b).join());
}
show(make("x", "y"));
const original: unknown = [1, 2, 3];
if (Array.isArray(original)) console.log(original.map((v: unknown) => typeof v).join());
// > xy
// > number,number,number
