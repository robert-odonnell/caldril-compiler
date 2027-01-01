// IteratorClose runs when the pattern takes only a prefix.
function* numbers() { try { yield 1; yield 2; yield 3 } finally { console.log("end") } }
const [a,,b] = numbers();
const [x,...tail] = [1,,3];
console.log(a,b,x,tail,[..."😀"]);
const obj: any = { __proto__: { a: 0, b: 1 }, a: 1, c: 2, 3: 2 };
for (const k in obj) console.log(k);
// > end
// > 1 3 1 [undefined, 3] ["😀"]
// > 3
// > a
// > c
// > b
