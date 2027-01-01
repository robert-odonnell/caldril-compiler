// spec: TS-ITERATION-004(14)
async function run() {
    const trace: string[] = [];
    Promise.resolve(1).then(n => trace.push("a")).then(n => trace.push("b")).then(n => trace.push("c"));
    for await (const n of [1]) trace.push("item");
    trace.push("done");
    console.log(trace.join());
}
await run();
// > a,b,item,c,done
export {};
