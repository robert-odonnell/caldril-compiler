// spec: TS-ARRAY-018(1)
function extend<T>(values: T[], item: T): T[] {
    values.push(item);
    return values;
}
const first = [1, 2];
const again = extend(first, 3);
again[0] = 9;
console.log(first === again, first.join());
// > true 9,2,3
class Bag<T> { items: T[] = []; }
const bag = new Bag<string>();
bag.items.push("kept");
console.log(bag.items[0]);
// > kept
// spec: TS-ASYNC-005(7)
try { throw new TypeError("bad"); }
catch (e) { console.log((e as Error).message); }
// > bad
