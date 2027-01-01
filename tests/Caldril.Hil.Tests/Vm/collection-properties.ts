// spec: TS-PATTERN-004(4), TS-PATTERN-025(8)
const m = new Map<string, number>([["x", 2]]);
console.log(Object.keys(m), Object.values(m), Object.entries(m));
const s = new Set([1]);
console.log(Object.keys(s));
console.log({ ...m });
const e = new Error("missing");
console.log(Object.keys(e), Object.values(e));
class Details extends Error { code = 1; }
console.log(Object.keys(new Details("more")));
// > [] [] []
// > []
// > {}
// > [] []
// > ["code"]
