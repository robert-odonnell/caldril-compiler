// spec: TS-JSON-001(46), TS-ARRAY-001(8)
const items: unknown = JSON.parse("[1,2,3,4]", (key: string, value: unknown) =>
    key === "0" || key === "2" ? undefined : value);
if (Array.isArray(items)) {
    console.log(items.some((x: unknown) => x === undefined), items.every((x: unknown) => typeof x === "number"));
    console.log(items.filter((x: unknown) => true));
    console.log(items.indexOf(undefined), items.lastIndexOf(undefined), items.includes(undefined));
    console.log(items.indexOf(2, -3), items.lastIndexOf(4, 0));
    console.log(items.slice(-3), items.slice(1, 3));
}
// > false true
// > [2, 4]
// > -1 -1 true
// > 1 -1
// > [2, <hole>, 4] [2, <hole>]
