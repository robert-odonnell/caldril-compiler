// SetFunctionName uses the actual property key.
const k = "x" as "b", s = Symbol("y");
class A { [k]() {} static [s]() {} }
const o = { [k]: function() {}, [s]: () => 1 };
console.log(new A().x.name, A[s].name, o.x.name, o[s].name);
// > x [y] x [y]
