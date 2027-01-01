// spec: TS-ITERATION-001(11)
function* guarded(): Generator<number, number, unknown> {
    try {
        yield 1;
        return 2;
    } catch (e) {
        console.log("caught", e);
        yield 3;
        return 4;
    } finally {
        yield 5;
        console.log("cleanup");
    }
}
const a = guarded();
console.log(a.next().value, a.return(9).value);
// > 1 5
console.log(a.next().value, a.next().done);
// > cleanup
// > 9 true
const b = guarded();
b.next();
console.log(b.throw("x").value, b.next().value, b.next().value);
// > caught x
// > cleanup
// > 3 5 4
