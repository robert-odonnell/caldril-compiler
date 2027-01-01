// spec: TS-OBJECT-011(3)
function f(o: object | undefined) { const k = {}; return o ?? k; }
const m = new Map<number, object>();
const x = { x: 1 };
m.set(0, x);
const k = {};
console.log(f(x), f(undefined), f(x) === x, (m.get(0) ?? k) === x, (m.get(1) ?? k) === k);
// > { x: 1 } {} true true true
