// spec: TS-VALUE-005(18), TS-TOKEN-005(11), TS-PATTERN-012(14)
function describe<T extends Iterable<number>>(list: T) {
    const hook = list[Symbol.iterator];
    const item: unknown = list;
    console.log(typeof hook, `${item}`);
}
describe([1, 2]);
const nested: unknown = [null, [2, 3], undefined];
console.log(`${nested}`);
const entry: [number, string] = [3, "three"];
const names = new Map<number, string>();
names.set(...entry);
console.log(Math.pow(...[2, 3]), names.get(3));
// > function 1,2
// > ,2,3,
// > 8 three
export {};
