// spec: TS-ITERATION-001(11)
let starts = 0;
function create(delta: number) {
    return function* run(value = ++starts, ...items: number[]) {
        yield value + delta;
        for (const x of items) yield x + delta;
    };
}
const generate = create(10);
const first = generate(undefined, 3, 4);
const second = generate();
console.log(starts, second.next().value, first.next().value, [...first].join());
// > 2 12 11 13,14
class Span {
    constructor(readonly n: number) {}
    *[Symbol.iterator]() { yield this.n; yield this.n + 1; }
}
console.log([...new Span(6)].join());
// > 6,7
