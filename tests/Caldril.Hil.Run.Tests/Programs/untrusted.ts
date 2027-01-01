// The actual value can disagree with every annotation at this boundary.
const o = { valueOf() { console.log("first"); return "5" } };
const n = o as any as number;
console.log(n + 1, n == 5);
const a: any = { run(x: number) { return x+1 } };
function change() { a.run = () => 0; return 3 }
console.log(a.run(change()), a.run());
// > first
// > first
// > 51 true
// > 4 0
