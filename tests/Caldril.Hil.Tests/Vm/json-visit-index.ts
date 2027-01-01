// spec: TS-JSON-001(46), TS-ARRAY-001(8)
const items: unknown = JSON.parse("[2,4,6]", (k: string, v: unknown) => k === "1" ? undefined : v);
if (Array.isArray(items)) {
    const mapped = items.map((v: unknown, i: number) => {
        console.log("map", i);
        return typeof v;
    });
    console.log(mapped, mapped.length, 1 in mapped, Object.keys(mapped));
    items.forEach((v: unknown, i: number) => console.log("visit", i, v));
}
// > map 0
// > map 2
// > ["number", <hole>, "number"] 3 false ["0", "2"]
// > visit 0 2
// > visit 2 6
