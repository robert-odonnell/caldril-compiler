// spec: TS-ASSIGN-007(33), VM-LAYOUT-011(5)
interface NameOnly { readonly name: string }
const names = [{ name: "one", id: 1 }];
const grid = [names];
const labels: readonly (readonly NameOnly[])[] = grid;
names.push({ name: "two", id: 2 });
console.log(labels[0]!.map(item => item.name).join(), names[1]!.id);
grid[0] = [{ name: "new", id: 3 }];
console.log(labels[0]![0]!.name, names.length);
// > one,two 2
// > new 2
