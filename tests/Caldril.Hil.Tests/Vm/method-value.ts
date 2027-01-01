// spec: VM-EXEC-017(6)
class Base { size() { return 3; } }
class Child extends Base { size() { return 4; } }
const first = new Base();
const second = new Base();
const child: Base = new Child();
const a = first.size;
const b = second.size;
const c = child.size;
console.log(a === b, a === c, a(), c());
// > true false 3 4
