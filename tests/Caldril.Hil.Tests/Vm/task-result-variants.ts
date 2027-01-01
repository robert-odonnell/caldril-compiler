// spec: TS-ASYNC-009(5)
function wrap<T>(value: T) { return Promise.resolve({ value }); }
async function maybe<T>(value: T) { if (value === undefined) return undefined; return { value }; }
console.log((await wrap(3)).value, (await maybe("a"))?.value);
export {};
// > 3 a
