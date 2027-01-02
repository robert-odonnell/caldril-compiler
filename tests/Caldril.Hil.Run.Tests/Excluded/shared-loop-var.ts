// excludes: `var`, labels and `debugger`
export {};
const readers: (() => number)[] = [];
for (var i = 0; i < 3; i++) readers.push(() => i);
console.log(readers.map(read => read()).join());
// > 3,3,3
