// spec: TS-CLASSVALUE-011(10), TS-CLASSVALUE-006(2)
function make(start: number) {
    class Base {
        static count = start;
        value = start;
        read() { return start; }
    }
    return Base;
}
const A = make(2), B = make(8);
class Left extends A {}
class Right extends B {}
class Child extends Left {}
const one = new Child(), two = new Right();
console.log(one.value, two.read(), one instanceof A, one instanceof B);
A.count++;
console.log(Child.count, Right.count);
Left.count = 5;
console.log(A.count, Child.count, B.count);
// > 2 8 true false
// > 3 8
// > 3 5 8
export {};
