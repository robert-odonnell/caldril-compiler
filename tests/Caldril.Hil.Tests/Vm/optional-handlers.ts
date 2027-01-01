// spec: CMP-HIL-021(4)
async function run(next?: (v: number) => number, fail?: (e: unknown) => number, finish?: () => void) {
    console.log(await Promise.resolve(3).then(next).finally(finish));
    try { console.log(await Promise.reject<number>("bad").catch(fail)); }
    catch (e) { console.log(e); }
}
await run();
await run(v => v + 1, () => 5, () => console.log("finish"));
export {};
// > 3
// > bad
// > finish
// > 4
// > 5
