// spec: TS-ITERATION-004(28), TS-ITERATION-006(15)
async function* values() {
    try { yield 4; yield 5; }
    finally { console.log("closed"); }
}
async function* join(...sources: (Iterable<number> | AsyncIterable<number>)[]) {
    for (const source of sources) yield* source;
}
async function run(source: Iterable<number> | AsyncIterable<number>) {
    for await (const x of source) {
        console.log(x);
        if (x === 4) break;
    }
}
await run(join([1], new Set([2]), new Uint8Array([3]), values()));
// > 1
// > 2
// > 3
// > 4
// > closed
export {};
