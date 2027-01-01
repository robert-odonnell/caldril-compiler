// spec: TS-ASYNC-001(38), TS-ASYNC-001(41)
const source = Promise.resolve(6);
const adopted = new Promise<number>((resolve, reject) => {
    console.log("executor");
    resolve(source);
    reject(new Error("too late"));
    throw new Error("later");
});
console.log("caller");
console.log(await adopted);
// > executor
// > caller
// > 6
const reason = new Error("before settlement");
try { await new Promise<void>(() => { throw reason; }); }
catch (e) { console.log(e === reason); }
// > true
