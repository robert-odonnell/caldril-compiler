// excludes: a literal that a condition did not establish
export {};
function pick(a: boolean | undefined, b: 0 | 1): 1 { if (a ?? (b !== 1)) return 1; return b; }
console.log(pick(undefined, 1), pick(false, 0));
// > 1 0
