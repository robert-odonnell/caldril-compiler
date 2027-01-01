// spec: TS-ASYNC-001(69)
class Value {
    get then() { console.log("read"); return 2; }
}
class Failure {
    get then() { console.log("throw"); throw "oops"; }
}
const value: object = new Value();
const bad: object = new Failure();
console.log(await Promise.resolve(value) === value);
console.log(await value === value);
try {
    const pending = Promise.resolve(bad);
    console.log("next");
    await pending;
} catch (e) { console.log(e); }
const pair = await Promise.allSettled([value, bad]);
console.log(pair[0].status, pair[1].status);
export {};
// > read
// > true
// > read
// > true
// > throw
// > next
// > oops
// > read
// > throw
// > fulfilled rejected

async function send() {
    try { return bad; }
    catch { console.log("caught"); return {}; }
    finally { console.log("done"); }
}
try { await send(); } catch { console.log("reject"); }
// > done
// > throw
// > reject
