// spec: VM-VER-017(3), VM-LAYOUT-011(5)
interface Key { key: string }
interface Row extends Key { amount: number }
class Stage<T extends Key> {
    constructor(private readonly key: (row: T) => number) {}
    run(rows: readonly T[]): number {
        let sum = 0;
        for (const row of rows) sum += this.key(row);
        return sum;
    }
}
const rows: Row[] = [{ key: "a", amount: 42 }];
console.log(new Stage<Row>(row => row.amount).run(rows));
// > 42
// spec: VM-VER-017(3)
function use<T>(row: T, save: (item: T) => () => number): () => number {
    return save(row);
}
const held: Row = { key: "b", amount: 7 };
const read = use(held, item => () => item.amount);
held.amount++;
console.log(read());
// > 8
