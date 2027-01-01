function* sub() { const n = yield "a"; return n }
function* gen() {
    try { const n = yield* sub(); yield n; yield 9 }
    finally { console.log("closed") }
}
const g = gen();
console.log(g.next().value, g.next(4).value);
console.log(g.return(2).done, g.next().done);
for (const x of gen()) { console.log(x); break }
// > a 4
// > closed
// > true true
// > a
// > closed
