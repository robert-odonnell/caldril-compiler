// spec: TS-ITERATION-002(1), TS-ITERATION-002(2)
async function* values(): AsyncIterableIterator<number, number> { yield 1; return 2; }
const stream = values();
const input: AsyncIterable<number> = stream;
const it = input[Symbol.asyncIterator]();
console.log(it === stream, stream[Symbol.asyncIterator]() === stream);
console.log((await it.next()).value, (await stream.return(6)).value);
class Items {
    [Symbol.asyncIterator](): AsyncIterator<number> { return values(); }
}
const source: AsyncIterable<number> = new Items();
console.log(source[Symbol.asyncIterator]() === source[Symbol.asyncIterator]());
// > true true
// > 1 6
// > false
export {};
