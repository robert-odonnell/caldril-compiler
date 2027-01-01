// spec: TS-ITERATION-007(16)
class Count implements Iterable<number> {
    index = 0;
    readonly step: IteratorResult<number> = { value: 1, done: false };
    next(): IteratorResult<number> {
        if (this.index++ < 2) return this.step;
        return { done: true, value: undefined };
    }
    [Symbol.iterator](): Iterator<number> { return this; }
}
function take(it: Iterator<number>): IteratorResult<number> { return it.next(); }
const count = new Count();
const a = take(count);
const b = take(count);
console.log(a === b, a.value, take(count).done);
console.log([...new Count()].join());
function* through(it: Iterable<number>) { yield* it; }
console.log([...through(new Count())].join());
// > true 1 true
// > 1,1
// > 1,1
export {};
