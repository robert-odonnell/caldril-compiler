// spec: TS-ITERATION-002(16)
const order: string[] = [];
class Source {
    [Symbol.asyncIterator]() {
        return { async next(): Promise<IteratorResult<number, undefined>> { return { done: false, value: 1 }; } };
    }
}
async function* outer(): AsyncGenerator<number, number> {
    try { yield* new Source(); }
    finally { order.push("close"); }
    return 0;
}
async function ticks() {
    for (let i = 1; i <= 3; i++) { await 0; order.push(String(i)); }
}
const iterator = outer();
await iterator.next();
const count = ticks();
const end = await iterator.return(5);
await count;
console.log(order.join(), end.value, end.done);
// > 1,2,close,3 5 true
export {};
