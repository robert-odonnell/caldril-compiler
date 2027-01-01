// spec: TS-ITERATION-001(43), TS-ITERATION-002(2)
function* first() { yield 1; }
async function* second() { yield 2; }
const a = first(), b = second();
console.log(a[Symbol.iterator]() === a, b[Symbol.asyncIterator]() === b);
const c = [3][Symbol.iterator](), d = new Set([4])[Symbol.iterator]();
console.log(c[Symbol.iterator]() === c, d[Symbol.iterator]() === d);
const e = new Map([["k", 5]])[Symbol.iterator]();
console.log(e[Symbol.iterator]() === e, e.next().value);
console.log([..."a😀"[Symbol.iterator]()].length);
// > true true
// > true true
// > true ["k", 5]
// > 2
export {};
