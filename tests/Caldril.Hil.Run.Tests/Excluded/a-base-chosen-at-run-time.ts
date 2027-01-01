// excludes: a base chosen at run time
export {};
// spec: CMP-HIL-006(7)
class A { n = 3; }
class B { n = 5; }
const base = true ? A : B;
class C extends base {}
console.log(new C().n);
// > 3
