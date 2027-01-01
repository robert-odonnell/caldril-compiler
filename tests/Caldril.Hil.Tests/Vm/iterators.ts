function* count(n: number): Generator<number, void, unknown> {
    console.log("start");
    yield n;
    n += 1;
    yield n;
}
const it = count(4);
console.log("created");
for (const i of it) console.log(i);
// > created
// > start
// > 4
// > 5

function* odds(end: number): Generator<number, void, unknown> {
    for (let i = 0; i < end; ++i) {
        if (i % 2 === 0) continue;
        yield i;
    }
}
for (const n of odds(5)) console.log(n);
// > 1
// > 3
