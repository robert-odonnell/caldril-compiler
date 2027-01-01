// spec: TS-PATTERN-002(16)
interface R { f(a: number): string[] }
const r: R = { f(a) { return []; } };
const list = r.f(1);
list.push("a");
console.log(list.join());
// > a
