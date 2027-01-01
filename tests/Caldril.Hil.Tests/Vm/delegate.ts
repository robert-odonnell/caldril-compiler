// spec: TS-ITERATION-001(11)
function* inner(): Generator<number, number, number> {
    try {
        const n = yield 1;
        yield n * 2;
    } finally {
        yield 8;
    }
    return 3;
}
function* outer(): Generator<number, number, number> {
    yield* [10, 20];
    const x = yield* inner();
    return x + 1;
}
const it = outer();
console.log(it.next().value, it.next().value, it.next().value, it.next(6).value);
// > 10 20 1 12
console.log(it.next().value, it.next().value, it.next().done);
// > 8 4 true
