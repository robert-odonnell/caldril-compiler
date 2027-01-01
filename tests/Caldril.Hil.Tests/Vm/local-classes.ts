// spec: TS-CLASSVALUE-011(7)
function make(count: number) {
    class Counter {
        initial = count;
        constructor(n: number) { count += n; }
        next() { return ++count; }
        owns(other: unknown) { return other instanceof Counter; }
    }
    return Counter;
}
const A = make(10);
const B = make(30);
const a = new A(2);
const b = new A(5);
const c = new B(1);
console.log(A === B, a.initial, b.initial, a.next(), b.next(), c.next());
// > false 10 12 18 19 32
console.log(a instanceof A, a instanceof B, a.owns(b), a.owns(c));
// > true false true false
