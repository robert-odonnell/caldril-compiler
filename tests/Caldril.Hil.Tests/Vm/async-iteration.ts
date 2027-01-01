async function* count(n: number): AsyncGenerator<number, void, unknown> {
    yield await Promise.resolve(n);
    yield n + 1;
    console.log("end");
}
for await (const x of count(4)) {
    console.log(x);
    if (x === 5) break;
}
const values: (Promise<number> | number)[] = [6, Promise.resolve(7)];
for await (const x of values) console.log(x);
// > 4
// > 5
// > 6
// > 7
