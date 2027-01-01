// excludes: `for in`
export {};
class Base { a = 1; } const o = Object.assign(Object.create({ far: 1 }), new Base(), { 2: 1, 1: 1 }); const keys: string[] = []; for (const k in o) keys.push(k); console.log(keys.join());
// > 1,2,a,far
