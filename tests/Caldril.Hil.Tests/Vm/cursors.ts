const colors = new Map<string, number>();
colors.set("red", 1);
colors.set("blue", 2);
const keys = colors.keys();
console.log(keys.next().value);
colors.delete("blue");
colors.set("green", 3);
console.log([...keys].join(), [...colors.values()].join());
const a = [1, 2];
const numbers = a.values();
for (const x of numbers) { console.log(x); break; }
a.push(3);
console.log([...numbers].join());
// > red
// > green 1,3
// > 1
// > 2,3
