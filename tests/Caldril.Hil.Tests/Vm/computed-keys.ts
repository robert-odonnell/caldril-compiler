// spec: TS-TOKEN-006(11), TS-CLASS-030(1)
const key = Symbol('x');
const fn = Symbol();
class C { [key] = 2; [fn](n: number) {return this[key] + n;} [Symbol.iterator]() {return [2].values();} }
const c = new C();
c[key]++;
console.log(c[key], c[fn](4), key in c, c[Symbol.iterator]().next().value);
// > 3 7 true 2
const l = { [key]: 2, [fn](n: number) {return n;} };
console.log(l[key], l[fn](4));
// > 2 4
