// The same class expression made for two bases, and nothing known of either. `super` starts above the object that has the method.
const twice = (Base: any): any => class extends Base {
  m(a: any) { return "x" + super.m(a); }
  get g() { return super.g + 1; }
  k(name: string) { return super[name](2) + "!"; }
  put(name: string) { super.a = 1; super[name] = 2; return Object.keys(this).join(); }
  static s() { return super.s() + "s"; }
};
class Base { m(a: any) { return "b" + a; } get g() { return 1; } set c(value: number) { console.log("set", value, this.constructor.name); } static s() { return "S"; } }
class Middle extends twice(Base) { m(a: any) { return "m" + super.m(a); } }
class Last extends twice(Middle) { m(a: any) { return "l" + super.m(a); } }
const last = new Last();
console.log(last.m(1), last.g, Last.s(), last.k("m"));
console.log(last.put("c"));
// > lxmxb1 3 Sss mxb2!
// > set 2 Last
// > a
