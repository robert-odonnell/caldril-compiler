// spec: CMP-HIL-020(8), CMP-HIL-020(9), CMP-HIL-021(8)
class Later implements PromiseLike<number> {
    then<U = number, V = never>(ok?: ((value: number) => U | PromiseLike<U>) | null,
        no?: ((reason: any) => V | PromiseLike<V>) | null): PromiseLike<U | V> {
        console.log("then");
        if (ok) ok(42);
        if (no) no("ignored");
        throw "late";
    }
}
const p = Promise.resolve(new Later());
console.log("before");
console.log(await p);
console.log(await new Later());
export {};
// > before
// > then
// > 42
// > then
// > 42
