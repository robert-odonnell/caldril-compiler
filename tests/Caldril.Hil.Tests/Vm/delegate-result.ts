// spec: TS-ITERATION-001(11), TS-ITERATION-007(16)
let reads = 0;
const step = { done: false as const, get value() { return ++reads; } };
class Source {
    [Symbol.iterator](): Iterator<number> {
        return { next: () => step };
    }
}
function* relay(source: Iterable<number>): Generator<number> {
    yield* source;
}
const stream = relay(new Source());
const a = stream.next(), b = stream.next();
console.log(a === b, reads, a.value, b.value);
// > true 0 1 2
export {};
