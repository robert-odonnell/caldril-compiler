// spec: TS-ITERATION-006(18)
function read(values: Iterable<number>) {
    let sum = 0;
    for (const value of values) sum += value;
    return sum;
}
function* seq() { yield 1; yield 2; }
const source = {
    [Symbol.iterator]() {
        let i = 0;
        return { next() { return { done: i >= 2, value: ++i }; } };
    }
};
console.log(read([1, 2]), read(new Set([1, 2])), read(seq()));
// > 3 3 3
console.log(read(source), [...source].join());
// > 3 1,2
