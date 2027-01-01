console.log(make(2)(3));
function make(n: number) { return (a = 1) => n += a }
const f = make(4);
console.log(f(), f(2), f.length, make.name, make.length);
const o = { x: 2, m(y: number) { return this.x + y } };
console.log(o.m(3), o.m.call({x: 10}, 1));
// > 5
// > 5 7 0 make 1
// > 5 11
