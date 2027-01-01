// spec: TS-OBJECT-010(5), TS-SYNTAX-005(11)
function first(a: number, b = 1) { return a + b; }
function print(fn: (x: number) => number) { console.log(fn.name, fn.length, fn(2)); }
class Example { double(x: number) { return x * 2; } }
const held = new Example().double;
print(first);
print(held);
// > first 1 3
// > double 1 4
export {};
