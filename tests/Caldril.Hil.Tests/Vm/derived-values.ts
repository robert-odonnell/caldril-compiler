// spec: TS-CLASS-009(1), TS-CLASSVALUE-011(50), TS-ASYNC-005(24)
class Group extends AggregateError {}
class Both extends SuppressedError {}
const first = new Group([1, 2], "failed");
const next = new Both(3, first, "again");
console.log(first.errors.length, next.suppressed === first, next.message);
class Start {
    static {
        let n = 3;
        class Reader { read() { return n; } }
        const reader = new Reader();
        n++;
        console.log(reader.read());
    }
}
function show(p: Promise<number> | null | undefined) { console.log(p); }
show(null);
show(undefined);
// > 2 true again
// > 4
// > null
// > undefined
export {};
