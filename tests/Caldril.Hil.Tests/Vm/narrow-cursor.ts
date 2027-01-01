// spec: TS-ITERATION-005(8), TS-PATTERN-017(6)
class Cursor {
    next() { return { done: false, value: 3 }; }
    return() { console.log("closed"); return { done: true, value: 0 }; }
}
class Values {
    [Symbol.iterator](): { next(): { done: boolean; value: number } } { return new Cursor(); }
}
for (const item of new Values()) { console.log(item); break; }
function* numbers() { try { yield 6; } finally { console.log("finally"); } }
let n = 0;
for ([n] of [numbers()]) console.log(n);
// > 3
// > closed
// > finally
// > 6
export {};
