class A {
    static x = 2;
    static get n() { return this.x }
    static make() { return new this() }
    static ["f" + 1]() { return this.n }
    f1() { return 3 }
}
class B extends A { static x = 4 }
console.log(B.f1(), B.make().f1(), B.make() instanceof B, A.f1.name);
// > 4 3 true f1
