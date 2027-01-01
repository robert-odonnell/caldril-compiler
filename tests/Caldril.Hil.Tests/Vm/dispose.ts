// spec: VM-TRAP-008, TS-SYNTAX-018(80)
class Resource {
    constructor(public name: string) {}
    [Symbol.dispose]() { console.log("dispose", this.name); }
}
function* run() {
    using first = new Resource("first"), second = new Resource("second");
    yield 1;
}
const it = run();
console.log(it.next().value);
// > 1
it.return(undefined);
// > dispose second
// > dispose first
class AsyncResource {
    async [Symbol.asyncDispose]() { await 0; throw "cleanup"; }
}
try {
    await using r = new AsyncResource();
    throw "body";
} catch (e) {
    if (e instanceof SuppressedError) console.log(e.error, e.suppressed);
}
// > cleanup body
export {};
