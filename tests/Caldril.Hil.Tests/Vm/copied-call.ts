// spec: TS-PATTERN-025(8)
class Left { static f = (n: number) => n + 1; static extra?: number; }
class Right { static f = (n: number) => n * 3; static extra = 1; }
function select(b: boolean) { return { first: 1, ...(b ? Left : Right) }; }
const a = select(true), b = select(false);
console.log(a.f(4), b.f(4), a.extra, b.extra);
// > 5 12 undefined 1
