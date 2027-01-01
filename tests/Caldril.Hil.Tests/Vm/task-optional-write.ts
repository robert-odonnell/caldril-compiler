// spec: TS-ASYNC-009(5)
interface P { a: number; b?: string }
const p: Promise<P> = Promise.resolve({ a: 1 });
const r = await p;
r.b = "x";
console.log((await p).b);
export {};
// > x
