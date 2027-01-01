// DisposeResources runs on return and combines failures in reverse order.
async function run() {
    using a = { [Symbol.dispose]() { console.log("outer") } };
    {
        await using b = { async [Symbol.asyncDispose]() { await 0; console.log("inner") } };
        console.log("body");
    }
    await using c = { [Symbol.dispose]() { console.log("fallback") } };
    return 7;
}
run().then(console.log);
console.log("sync");
try {
    using x = { [Symbol.dispose]() { throw "dispose" } };
    throw "body";
} catch (e: any) { console.log(e.name, e.error, e.suppressed) }
// > body
// > sync
// > SuppressedError dispose body
// > inner
// > fallback
// > outer
// > 7
