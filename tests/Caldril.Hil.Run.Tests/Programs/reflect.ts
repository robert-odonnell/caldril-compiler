const p = { get a() { return this.x }, set a(v) { this.x = v }, x: 1 };
const o = Object.create(p);
Reflect.set(p, "a", 4, o);
console.log(Reflect.get(p, "a", o), p.x, Object.keys(o), Object.getPrototypeOf(o) === p);
function f(this: any, a: number, b: number) { return this.x + a + b }
const g = f.bind(o, 3);
console.log(g.name, g.length, g(2), f.apply(p, [1,1]));
// > 4 1 ["x"] true
// > bound f 1 9 3
