// excludes: adding an undeclared field
export {};
// spec: CMP-HIL-006(7)
const t = { x: 1 };
const a = Object.assign(t, { y: 4 });
console.log(a.y);
// > 4
