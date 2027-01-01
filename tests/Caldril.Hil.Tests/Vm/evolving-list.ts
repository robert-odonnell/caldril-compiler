// spec: TS-ASSIGN-016(5)
let items;
items = [];
items.push((x: number) => x + 1);
const alias = items;
items.push((x: number) => x * 3);
console.log(alias[0](1), items[0](2), alias[1](3));
console.log(items.map(f => f(4)).join());
for (const f of items) console.log(f(5));
// > 2 3 9
// > 5,12
// > 6
// > 15
