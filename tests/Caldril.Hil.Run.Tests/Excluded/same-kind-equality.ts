// excludes: `==` and `!=`
export {};
function equal(a: number, b: number) { return a == b; }
function different(a: boolean, b: boolean) { return a != b; }
console.log(equal(2, 2), equal(NaN, NaN), different(true, false));
// > true false true
