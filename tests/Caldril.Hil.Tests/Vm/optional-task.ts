// spec: TS-ASYNC-001(8), TS-ASYNC-005(24)
type Handler = () => void | Promise<number>;
const handlers: Handler[] = [() => {}, async () => 4];
for (const run of handlers) console.log(await run());
// > undefined
// > 4
async function forward(value: unknown) {
    try { return value; }
    catch { return "caught"; }
    finally { console.log("left"); }
}
try { await forward(Promise.reject("outside")); }
catch (e) { console.log(e); }
console.log(await forward(2));
// > left
// > outside
// > left
// > 2
