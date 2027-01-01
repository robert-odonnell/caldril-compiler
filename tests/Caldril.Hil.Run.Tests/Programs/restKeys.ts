const s = Symbol();
const { ["a, b"]: x, "": y, [s]: z, ...rest } = { "a, b": 1, "": 2, [s]: 3, a: 4, b: 5 };
console.log(x, y, z, rest, Reflect.ownKeys(rest).length);
// > 1 2 3 { a: 4, b: 5 } 2
