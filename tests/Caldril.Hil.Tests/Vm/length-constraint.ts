// spec: TS-GENERIC-006(18), TS-GENERIC-002(31)
function larger<T extends { readonly length: number }>(a: T, b: T): T {
    return a.length >= b.length ? a : b;
}
const choose = larger;
const left = [4, 5];
console.log(larger("ab", "x"), choose(left, [6]) === left);
// > ab true

// spec: TS-PATTERN-012(29)
console.log(["k"].map((...[name]: [string]) => name + name).join());
// > kk
