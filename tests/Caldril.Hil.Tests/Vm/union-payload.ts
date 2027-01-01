// spec: VM-VAL-008(3)
function numberArm(x: number | string) { return typeof x === "number" ? x : 0; }
function booleanArm(x: boolean | number) { return typeof x === "boolean" ? x : false; }
function effect(x: number | string) { console.log("called"); return typeof x === "number" ? x : 0; }
let count = 0;
function next() { ++count; return -0; }
console.log(1 / numberArm(next()), count);
console.log(numberArm(NaN) === numberArm(NaN), numberArm("12"));
console.log(booleanArm(false), booleanArm(true), booleanArm(9));
console.log(effect(91), effect("skip"));
function same(x: number | string, y: number | string) { return x === y; }
console.log(same(0, -0), same(NaN, NaN), same(1, "1"));
function absent(x: string | null | undefined) { console.log(x === null, x === undefined, x == null); }
absent(null);
absent(undefined);
absent("x");
// > -Infinity 1
// > false 0
// > false true false
// > called
// > called
// > 91 0
// > true false false
// > true false true
// > false true true
// > false false false

const keys = new Map<number, string>();
keys.set(numberArm(-0), "old");
keys.set(numberArm(0), "zero");
keys.set(numberArm(NaN), "first");
keys.set(numberArm(NaN), "nan");
console.log(keys.size, keys.get(-0), keys.get(NaN));
// > 2 zero nan
