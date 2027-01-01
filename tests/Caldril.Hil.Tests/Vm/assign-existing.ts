// spec: CMP-HIL-015(7)
interface Pair { a: number; b?: number }
const dst: Pair = { a: 1 };
const src = { b: 5 };
console.log(Object.assign(dst, src, { b: 8 }) === dst, dst.b, Object.keys(dst).join());
// > true 8 a,b
