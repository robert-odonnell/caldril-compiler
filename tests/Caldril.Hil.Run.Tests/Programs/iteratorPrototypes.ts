// The iterator prototypes carry next and inherit the shared iterator methods.
const proto = Object.getPrototypeOf;
const iterators = [
    [1].values(), "a"[Symbol.iterator](), new Set().keys(), new Map().entries(),
    "a".matchAll(/a/g), [1].values().take(1), Iterator.from({ next() { return { done: true } } })
];
console.log(iterators.every(i => proto(proto(i)) === Iterator.prototype && !Object.hasOwn(i, "next")));
console.log([1].values().next.call([2].values()).value);
function* items() { try { yield 1 } finally { console.log("closed") } }
async function* later() { try { yield 2 } finally { console.log("async closed") } }
async function run() {
    { using it = items(); console.log(it.next().value) }
    await using it = later();
    console.log((await it.next()).value);
}
run().then(() => console.log("done"));
// > true
// > 2
// > 1
// > closed
// > 2
// > async closed
// > done
