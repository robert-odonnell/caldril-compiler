class A {
    static count = 0;
    #n = 2;
    constructor(n: number) { this.#n = n; A.count++ }
    get n() { return this.#n }
    set n(v: number) { this.#n = v }
    f() { return this.n }
}
class B extends A {
    extra = this.n + 1;
    constructor() { super(3) }
    f() { return super.f() + this.extra }
}
const b = new B();
b.n++;
console.log(b.f(), A.count, b instanceof B, b instanceof A, b.constructor === B, B.name, A.length);
// > 8 1 true true true B 1
