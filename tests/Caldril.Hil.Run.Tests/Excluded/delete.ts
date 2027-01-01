// excludes: `delete`
export {};
const o: { a?: number; b: number } = { a: 1, b: 2 }; delete o.a; console.log("a" in o, Object.keys(o).join()); o.a = 3; console.log(Object.keys(o).join());
// > false b
// > b,a
