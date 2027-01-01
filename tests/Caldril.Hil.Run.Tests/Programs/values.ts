// Abstract Equality Comparison and ToPrimitive
const a: any = { valueOf() { return "2" } };
console.log(a + 1, a == 2, a === 2, false == "0", null == undefined);
console.log(0xffn + 1n, 3n < 3.5, 1n == "1", 1 / -0, -1 >>> 0);
console.log("x" as any as number + 1, typeof NaN, NaN === NaN, 1e-7, 1e20);
// > 21 true false true true
// > 256n true true -Infinity 4294967295
// > x1 number false 1e-7 100000000000000000000
