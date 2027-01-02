// excludes: `any` or `unknown` as an object
export {};
const value: unknown = { count: 5, other: true };
const item = value as { count: number; label?: string };
console.log(item.count + 1, item.label);
// > 6 undefined
