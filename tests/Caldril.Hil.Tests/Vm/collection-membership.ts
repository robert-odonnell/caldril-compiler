function has(value: object, key: string) { return key in value; }
const items = new Map<string, number>([["x", 1]]);
const dictionary: Record<string, number> = { x: 1 };
console.log("clear" in items, "x" in items, has(items, "set"), has(items, "x"));
console.log("clear" in dictionary, has(dictionary, "x"), has(new Set([1]), "add"));
// > true false true false
// > false true true
