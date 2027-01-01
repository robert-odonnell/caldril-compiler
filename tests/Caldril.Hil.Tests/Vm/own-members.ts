// spec: TS-RECORD-004(15)
class Table {
    slot: number | undefined = undefined;
    get value() { console.log("unexpected read"); return 1; }
}
const table = new Table();
console.log(Object.hasOwn(table, "slot"), Object.hasOwn(table, "value"), Object.hasOwn({}, "toString"));
// > true false false
console.log(Object.hasOwn([], "length"), Object.hasOwn(["a"], 0));
// > true true

// spec: TS-COLLECTION-005(2)
const map = new Map<string, number>();
map.set("one", 1);
console.log(map.getOrInsert("one", 9), map.getOrInsertComputed("two", key => key.length), map.size);
// > 1 3 2
