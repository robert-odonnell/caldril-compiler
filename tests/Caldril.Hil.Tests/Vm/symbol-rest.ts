// spec: TS-PATTERN-004(4), TS-TOKEN-006(11)
const first = Symbol("id");
const second = Symbol("id");
const source = { [first]: 2, [second]: 3, x: 1 };
const { x, ...rest } = source;
console.log(x, rest[first], rest[second]);
rest[first] = 7;
console.log(rest[first], source[first], Object.keys(rest).length);
const { [first]: removed, ...other } = rest;
console.log(removed, other[second], Object.hasOwn(other, first), Object.hasOwn(other, second));
// > 1 2 3
// > 7 2 0
// > 7 3 false true
