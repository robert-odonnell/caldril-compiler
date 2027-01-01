// spec: TS-CLASS-003(1), TS-ARRAY-012(5)
class Made { x = 1; }
const pair = [new Made(), { x: 2 }];
console.log(pair[1].x, pair[0] instanceof Made, pair[1] instanceof Made);
for (const b of [true, false])
    console.log(new Set(b ? new Set([1, 3]) : [2]).size);
// > 2 true false
// > 2
// > 1

// spec: TS-PATTERN-008(2)
function count<T extends { length: number }>(x: T) { return x.length; }
const size: (s: string) => number = count;
console.log(size("abc"), size === count);
// > 3 true

// spec: TS-GENERIC-002(21)
interface Item<T> { map<U>(f: (x: T) => U): Item<U>; get(): T }
class Cell<T> implements Item<T> {
    constructor(readonly value: T) {}
    map<U>(f: (x: T) => U): Item<U> { return new Cell(f(this.value)); }
    get() { return this.value; }
}
function cell(): Item<number> { return new Cell(2); }
console.log(cell().map(x => x + 1).get());
// > 3
export {};
