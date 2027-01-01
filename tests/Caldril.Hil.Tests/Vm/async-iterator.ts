// spec: TS-ITERATION-007(14)
async function* pages() {
    try { yield 1; yield 2; }
    finally { console.log("closed"); }
}
class Pages {
    [Symbol.asyncIterator](): AsyncIterator<number> { return pages(); }
}
async function read(it: AsyncIterator<number>) {
    const a = it.next(), b = it.next();
    console.log((await a).value, (await b).value);
    await it.return?.();
    console.log((await it.next()).done);
}
await read(new Pages()[Symbol.asyncIterator]());
for await (const page of new Pages()) { console.log(page); break; }
// > 1 2
// > closed
// > true
// > 1
// > closed
export {};
