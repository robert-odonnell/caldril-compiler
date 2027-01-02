// excludes: `delete`
export {};
// spec: CMP-HIL-006(22,46)
const original = { count: 5, kept: 7 };
const alias: { count?: number, kept: number } = original;
delete alias.count;
console.log(original.count, original.kept + 1, Object.keys(original).join());
alias.count = 9;
console.log(original.count, Object.keys(alias).join());
// > undefined 8 kept
// > 9 kept,count
