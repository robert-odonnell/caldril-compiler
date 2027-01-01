// spec: TS-COLLECTION-001(47)
const names: Record<string, string> = { a: "one" };
const value: string | number = names["missing"] ?? 7;
const kind = (arg: string | number) => typeof arg;
console.log(kind(value));
// > number
