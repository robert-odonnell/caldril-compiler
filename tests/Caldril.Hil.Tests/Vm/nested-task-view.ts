// spec: TS-ASYNC-009(5)
async function get<T>(v: T) { return { a: { v } }; }
const p = get(5);
const result = await p;
console.log(result.a.v);
result.a = { v: 8 };
console.log((await p).a.v);
export {};
// > 5
// > 8
