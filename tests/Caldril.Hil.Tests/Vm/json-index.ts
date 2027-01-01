// spec: TS-JSON-001(46)
const a: unknown = JSON.parse("[1,2,3]", (key: string, value: unknown) => key === "1" ? undefined : value);
if (Array.isArray(a)) {
    console.log(1 in a, Object.keys(a));
    a[0] = undefined;
    a[1] = undefined;
    console.log(1 in a, Object.keys(a), a);
}
// > false ["0", "2"]
// > true ["0", "1", "2"] [undefined, undefined, 3]
