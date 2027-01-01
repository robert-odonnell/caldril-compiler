// spec: TS-RECORD-004(27), TS-PATTERN-004(4)
interface Options { a?: number; b?: number; c?: number }
function setB(value: Options): void { value.b = 1; }
const a: Options = {};
setB(a);
a.a = 2;
setB(a);
console.log(Object.keys(a).join());
console.log(Object.values(a).join());
const b: Options = { c: 4 };
b.b = 3;
b.a = 5;
console.log(Object.keys(b).join());
console.log(Object.keys({ ...b }).join());
console.log(JSON.stringify(a));
// > b,a
// > 1,2
// > c,b,a
// > c,b,a
// > {"b":1,"a":2}
