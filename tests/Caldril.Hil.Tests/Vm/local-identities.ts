// spec: TS-FUNCTION-009(26), TS-LIBRARY-006(8), TS-OBJECT-011(3)
type Pair = (x: number, y: number) => number;
const high: Pair = Math.max, again: Pair = Math.max, low: Pair = Math.min;
const print: (s: string) => void = console.log, other: (s: string) => void = console.log;
print(String(high(8, 9)));
console.log(high === again, high === low, print === other);
let value = {};
const before = value;
value = 7;
console.log(before === value, typeof value, value);
// > 9
// > true false true
// > false number 7
