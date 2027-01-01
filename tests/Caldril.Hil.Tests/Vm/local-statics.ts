// spec: TS-CLASSVALUE-011(32)
function make(start: number) {
    class Counter {
        static value = start;
        static { Counter.value++; }
        static advance() { return ++this.value; }
        read() { return Counter.value; }
    }
    return Counter;
}
const A = make(1);
const B = make(7);
console.log(A.value, B.value, A.advance(), B.advance());
// > 2 8 3 9
console.log(new A().read(), new B().read());
// > 3 9
