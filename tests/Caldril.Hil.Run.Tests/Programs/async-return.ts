// AsyncGeneratorUnwrapYieldResumption awaits the request. The delegate's
// iterator result is awaited separately, including for a synchronous source.
const events: string[] = [];
async function* entries() {
    try { yield* new Set([4, 9]); }
    catch { events.push("caught"); return -1; }
    finally { events.push("exit"); }
}
async function ticks() {
    for (let n = 0; n < 3; n++) { await 0; events.push(String(n)); }
}
const cursor = entries();
console.log((await cursor.next()).value);
const counting = ticks();
const finish = cursor.return(Promise.resolve(12));
const queued = cursor.next();
console.log((await finish).value, (await queued).done);
await counting;
console.log(events.join());
events.length = 0;
const failed = entries();
await failed.next();
console.log((await failed.return(Promise.reject("no"))).value, events.join());
// > 4
// > 12 true
// > 0,1,exit,2
// > -1 caught,exit
