// spec: TS-BYTES-006(5)
let calls = 0;
function numbers(): Uint8Array | Uint16Array { calls++; return new Uint16Array([400, 7]); }
const doubled = numbers().map(n => 2 * n);
console.log(calls, doubled.join(), doubled.length, doubled instanceof Uint16Array);
// > 1 800,14 2 true

// spec: TS-LIBRARY-006(7)
function sum(xs: Iterable<number>): number { return Math.sumPrecise(xs); }
console.log(sum(new Set([1e30, 2, -1e30])), [[1, 4], [6]].map(Math.sumPrecise).join());
// > 2 5,6
