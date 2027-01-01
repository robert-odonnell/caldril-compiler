// spec: TS-COLLECTION-002(3)
class Writer<T> {
    constructor(readonly show: (input: T) => string) {}
}
function writer<T>() {
    return new Writer<Map<string, T>>((entries: Map<string, T>) => [...entries.keys()].join());
}
const table = new Map<string, number[]>();
table.set("shelf", [4, 5]);
console.log(writer<number[]>().show(table), table.get("shelf")?.length);
// > shelf 2

// spec: TS-ASSIGN-007(19)
interface Item { name: string }
function nameOf(items: Item[]) { return items[0].name; }
const items = ["a"].map(name => ({name}));
console.log(nameOf(items));
// > a
