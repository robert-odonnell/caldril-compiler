// spec: TS-REGEXP-010(2)
const parts: (string | undefined)[] = "a-b".split(/(-)|(\+)/);
const short: (string | undefined)[] = "a+b".split(/(-)|(\+)/, 2);
console.log(parts.length, parts[1], parts[2] === undefined, parts[3]);
console.log(short.length, short[1] === undefined);
// > 4 - true b
// > 2 true
