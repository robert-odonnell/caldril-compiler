// spec: TS-LIBRARY-010(5), TS-LIBRARY-010(8), TS-LIBRARY-010(9)
const json = globalThis.JSON;
const big = globalThis.BigInt;
const problem = new globalThis.RangeError("limit");
console.log(problem.message, problem instanceof globalThis.RangeError, problem instanceof Error);
console.log(json.stringify([1, 2]), big(5), big === BigInt);
// > limit true true
// > [1,2] 5n true
