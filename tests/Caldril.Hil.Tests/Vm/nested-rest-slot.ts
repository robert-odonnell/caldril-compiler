// spec: TS-PATTERN-005(2)
const [first, ...[[value], other = 6]] = [1, [5]];
console.log(first, value, other);
// > 1 5 6
