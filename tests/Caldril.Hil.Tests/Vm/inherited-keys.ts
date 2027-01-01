function inherited(value: object, key: string) { return key in value; }
const record: Record<string, number[]> = { a: [1] };
const groups = Object.groupBy([1], (): string => "a");
console.log("constructor" in record, Object.hasOwn(record, "constructor"));
console.log(inherited(record, "toString"), inherited(groups, "toString"), "a" in groups);
// > true false
// > true false true
