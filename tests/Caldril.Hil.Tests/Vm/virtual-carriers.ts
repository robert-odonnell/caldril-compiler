// spec: VM-VER-017(3)
class NumberSource<T> {
    constructor(public value: T) {}
    read(): T { return this.value; }
}
class Changed extends NumberSource<number> {
    override read() { return 12; }
}
function read(source: NumberSource<number>) { return source.read(); }
const changed = new Changed(3);
console.log(changed.read(), read(changed), read(new NumberSource(7)));
// > 12 12 7

class A { m(x: number): number { return x; } }
class B extends A { override m<T>(x: T): number { return typeof x === "number" ? 2 : 3; } }
class C extends B { override m<T>(x: T, more?: string): number { return more === undefined ? 4 : 5; } }
const base: A = new C();
console.log(base.m(1), new C().m(true, "z"), new B().m("str"));
// > 4 5 3
