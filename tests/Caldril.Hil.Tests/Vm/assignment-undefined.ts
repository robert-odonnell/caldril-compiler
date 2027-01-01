// spec: TS-PATTERN-002(18)
let a: number | undefined;
[a = 7] = [undefined as number | undefined];
console.log(a);
// > 7
