// spec: TS-ARRAY-017(4), TS-PATTERN-005(2)
const xs = [1, 2];
function read<T extends (number | string)[]>(items: T) {
    return items.map((x, i, all) => {
        if (!i) xs[1] = 7;
        return String(x) + String(all[i]);
    }).join();
}
console.log(read(xs));
const wider: readonly (number | string)[] = xs;
const [a, ...tail] = wider;
tail.push("done");
console.log(a, tail.join(), xs.length);
// > 11,77
// > 1 7,done 2

// spec: VM-LAYOUT-011(5)
function count(values: string[]) { return values.length; }
const pairs: [number, string[]][] = [[1, ["x", "y"]]];
for (const [, values] of pairs) console.log(count(values));
function parts(x: { values: string[] }) {
    const items: string[] = [];
    items.push(...x.values.slice(1));
    return items;
}
console.log(parts({ values: ["a", "b"] }).join());
// > 2
// > b
