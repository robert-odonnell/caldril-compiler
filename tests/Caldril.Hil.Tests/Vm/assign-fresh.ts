// spec: CMP-HIL-015(6)
const b = { z: 2, a: 3 };
const o = Object.assign({}, b, { z: 7, x: 1 });
console.log(Object.keys(o).join(), o.z, o.a, o.x, b.z);
// > z,a,x 7 3 1 2
