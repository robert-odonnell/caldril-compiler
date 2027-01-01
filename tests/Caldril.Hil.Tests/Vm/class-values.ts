// spec: TS-CLASSVALUE-001(1), TS-CLASSVALUE-001(2), TS-CLASSVALUE-002(1)
class Base {
    static label = "base";
    readonly n: number;
    constructor(n: number) { this.n = n; }
}
const Alias = Base;
class Child extends Alias { static override label = "child"; }
class Box { type: new (n: number) => Base = Child; }
function make(type: new (n: number) => Base) { return new type(3); }
function test(type: typeof Base) {
    const item = make(type);
    console.log(type.label, item.n, item instanceof type, item instanceof Child);
}
test(Base);
test(Child);
const box = new Box();
console.log(typeof Alias, Alias === Base, Child === box.type);
console.log(new box.type(5).n, new Alias(6).n);
// > base 3 true false
// > child 3 true true
// > function true true
// > 5 6
// spec: TS-CLASSVALUE-006(2), TS-CLASSVALUE-006(4)
class Meter {
    static n = 1;
    static get current() { return this.n; }
    static read() { return this.current; }
}
class A extends Meter {}
class B extends A {}
function update(k: typeof Meter, n: number) {
    console.log(k.read());
    k.n = n;
    console.log(k.current, k.n);
}
update(Meter, 2);
update(A, 5);
update(Meter, 3);
console.log(Meter.n, A.n, B.n);
// > 1
// > 2 2
// > 2
// > 5 5
// > 2
// > 3 3
// > 3 5 5
console.log(A, Meter.name, Meter.length);
// > [class A] Meter 0
