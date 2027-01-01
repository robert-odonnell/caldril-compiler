// spec: TS-ITERATION-004(9), TS-ITERATION-004(10)
const reason = new Error("value");
async function fail(): Promise<number> { throw reason; }
function* source(): Generator<Promise<number>, void, unknown> {
    try { yield fail(); }
    finally { console.log("closed"); throw new Error("cleanup"); }
}
async function* through(source: Iterable<Promise<number>>) {
    yield* source;
}
async function* direct() {
    yield* source();
}
try { for await (const x of through(source())) console.log(x); }
catch (e) { console.log(e === reason); }
try { await direct().next(); }
catch (e) { console.log(e === reason); }
async function read(input: Iterable<Promise<number>>) {
    try { for await (const n of input) console.log(n); }
    catch (e) { console.log(e === reason); }
}
await read(source());
// > closed
// > true
// > closed
// > true
// > closed
// > true
export {};
