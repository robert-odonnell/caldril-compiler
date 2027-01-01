// spec: CMP-HIL-015(6)
const o = Object.assign({ m: 5 }, { b: 1 }, { m: 8, a: 2 });
console.log(Object.keys(o).join(), o.b + o.m + o.a);
// > m,b,a 11
