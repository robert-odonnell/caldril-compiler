// spec: TS-ITERATION-006(22)
const items: Set<number> | undefined = new Set([2, 3]);
for (const n of items ?? []) console.log(n);
const lookup = new Map<string, Set<number>>();
lookup.set("some", items);
for (const key of ["none", "some"]) console.log(Array.from(lookup.get(key) ?? []).length);
console.log([...(items ?? [])].length);
// > 2
// > 3
// > 0
// > 2
// > 2
