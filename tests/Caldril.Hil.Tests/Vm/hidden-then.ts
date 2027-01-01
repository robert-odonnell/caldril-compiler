// spec: TS-ASYNC-001(69), TS-ARRAY-004(5)
class Label { then = "next"; n = 2; }
interface Item { n: number; }
async function read(item: Item | Promise<Item>): Promise<number> {
    return (await item).n;
}
function append<T>(xs: T[], value: T | T[]): T[] {
    return xs.concat(value);
}
console.log(await read(new Label()), append<number>([1], [2, 3]).join());
// > 2 1,2,3
