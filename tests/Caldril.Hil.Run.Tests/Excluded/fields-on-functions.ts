// excludes: fields on functions
export {};
// spec: CMP-HIL-006(7)
const f = () => 2;
const x = Object.assign(f, { n: 1 });
console.log(x.n, x());
// > 1 2
