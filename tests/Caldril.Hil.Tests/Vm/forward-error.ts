// spec: TS-ITERATION-001(46), TS-ITERATION-004(14)
function* failedClose() {
    try { yield 1; }
    finally { throw "close"; }
}
try { for (const x of failedClose()) throw "body"; }
catch (e) { console.log(e); }
// > body
async function* forward() {
    try { yield* failedClose(); }
    finally { console.log("outer"); }
}
const it = forward();
const a = it.next();
const b = it.throw("sent");
const c = it.next();
const first = await a;
try { await b; } catch (e) { console.log(e); }
// > outer
// > close
console.log(first.value, (await c).done);
// > 1 true
export {};
