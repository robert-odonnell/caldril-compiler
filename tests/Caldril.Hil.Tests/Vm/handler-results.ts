// spec: TS-VALUE-011(21), TS-ASYNC-005(24)
async function delivered(handler: () => void) {
    console.log(await Promise.resolve(1).then(handler));
}
await delivered(() => 42);
await delivered(() => Promise.resolve("ok"));
await delivered(() => {});
// > 42
// > ok
// > undefined

// spec: TS-ARRAY-001(8)
interface Row { value: number }
type Read = (key: number) => Promise<Row>;
function chain(routes: Read[]) {
    return routes.reduceRight<Read>((next, current) => key => key ? current(key) : next(key),
        key => Promise.resolve({value: key}));
}
const read = chain([async key => ({value: key + 2})]);
console.log((await read(0)).value, (await read(1)).value);
// > 0 3
export {};
