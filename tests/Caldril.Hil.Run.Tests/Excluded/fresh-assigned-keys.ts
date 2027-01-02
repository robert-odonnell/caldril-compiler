// excludes: `for in`
// spec: CMP-HIL-006(43)
export {};
const base = { a: 1 };
const alias = Object.assign({ b: 2 }, base);
for (const k in alias) console.log(k);
// > b
// > a
