// spec: VM-LAYOUT-004(5), TS-PATTERN-025(8)
class Parent { static a = 1; }
class Child extends Parent { static b = 2; }
console.log(JSON.stringify({ ...Child }), Child.a);
// > {"b":2} 1
