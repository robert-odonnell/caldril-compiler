// spec: TS-ITERATION-004(14)
async function* numbers(): AsyncGenerator<number, number, number> {
    try {
        const n = yield 2;
        yield await Promise.resolve(n + 1);
    } finally {
        yield 5;
    }
    return 6;
}
const it = numbers();
const one = it.next();
const two = it.next(8);
const three = it.return(7);
const four = it.next();
console.log((await one).value, (await two).value, (await three).value);
// > 2 9 5
console.log((await four).value, (await it.next()).done);
// > 7 true
export {};
