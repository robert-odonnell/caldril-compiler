// spec: TS-ASSIGN-024(1), VM-LAYOUT-011(5)
type Values = Map<string, number | "missing">;
function copy(from: Values | undefined): Values {
    const result: Values = from === undefined ? new Map() : new Map(from);
    result.set("b", "missing");
    return result;
}
const original: Values = new Map();
original.set("a", 2);
console.log(copy(undefined).size, copy(original).get("a"), original.size);
// > 1 2 1
interface Item<T> { value: T }
class Box<T> {
    constructor(readonly item: Item<T>) {}
    a(): Item<T>[] { return [this.item]; }
    b(): Item<T>[] { return [this.item, this.item]; }
}
function read<T>(rows: readonly Item<T>[]): number { return rows.length; }
function run(box: Box<number>, first: boolean): number {
    const rows = first ? box.a() : box.b();
    return read(rows);
}
const box = new Box<number>({ value: 2 });
console.log(run(box, true), run(box, false));
// > 1 2

class Scope {
    readonly table: Values;
    constructor(parent?: Scope) {
        this.table = parent === undefined ? new Map() : parent.table;
    }
}
function size(items: ReadonlyMap<string, number> = new Map()): number { return items.size; }
const root = new Scope();
new Scope(root).table.set("x", 3);
console.log(root.table.get("x"), size(), size(new Map([["a", 1]])));
// > 3 0 1
function total<T>(a: readonly Item<T>[], b: readonly Item<T>[]): number {
    return a.length + b.length;
}
console.log(total(box.a(), box.b()));
// > 3
