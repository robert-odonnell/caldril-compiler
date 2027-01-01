interface Bag { rows: number[] }
const b: Bag = { rows: [] };
b.rows.push(3);
const groups = new Map<string, number[]>();
for (const key of ["a", "b", "a"]) {
    const xs = groups.get(key) ?? [];
    xs.push(b.rows[0]);
    groups.set(key, xs);
}
console.log(groups.get("a")?.join(), groups.get("b")?.join());
// > 3,3 3

function deltas(values: number[]): void {
    let last: number | undefined;
    for (const value of values) {
        if (last !== undefined) console.log(value - last);
        last = value;
    }
}
deltas([3, 5, 9]);
// > 2
// > 4
