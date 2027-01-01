// spec: TS-LIBRARY-011(35), TS-REGEXP-011(2)
class Base { x = 1; constructor() { console.log(this); } }
class Child extends Base { late!: string; }
const child = new Child();
console.log(child, Object.keys(child).join(), Object.hasOwn(child, "late"), "late" in child);
child.late = "ready";
console.log(child);
const matches = "abc".matchAll(/./g);
for (const item of matches) { console.log(item[0]); break; }
console.log(matches.next().value?.[0]);
// > Child { x: 1 }
// > Child { x: 1, late: undefined } x,late true true
// > Child { x: 1, late: "ready" }
// > a
// > b
export {};
