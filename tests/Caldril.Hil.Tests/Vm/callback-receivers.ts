// spec: TSD-039, TS-CLASS-028(6)
class Offset {
    constructor(public n: number) {}
    add(x: number) { return this.n + x; }
}
function use(o: { add?: (n: number) => number }) { console.log(o.add?.(2)); }
const offset = new Offset(5);
use(offset);
use({});
const values = [1, 2];
console.log(values.map(offset.add, offset).join());
function add(this: { n: number }, x: number) { return this.n + x; }
console.log(values.map(add, { n: 7 }).join());
console.log(values.filter(function(this: { n: number }, x) { return x > this.n; }, { n: 1 }).join());
console.log(values.map(x => x * 2, offset).join());
console.log(values.reduce((x, y) => x + y, 10));
console.log(new Uint8Array(values).map(add, offset).join());
new Set(values).forEach(function(this: { n: number }, x) { console.log(this.n + x); }, offset);
// > 7
// > undefined
// > 6,7
// > 8,9
// > 2
// > 2,4
// > 13
// > 6,7
// > 6
// > 7
