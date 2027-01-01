// spec: TS-COLLECTION-002(3), VM-VER-017(3)
function add<T>(items: Set<T>, item: T): Set<T> {
    items.add(item);
    return items;
}
const names = new Set<string>();
const same = add(names, "spring");
console.log(same === names, names.has("spring"));
// > true true
interface Row { key: number }
function match<T>(item: T, test?: (x: T) => boolean): boolean {
    return test !== undefined && test(item);
}
const row: Row = { key: 7 };
const selected = (item: Row) => item.key === 7;
console.log(match(row, selected), match(row));
// > true false
