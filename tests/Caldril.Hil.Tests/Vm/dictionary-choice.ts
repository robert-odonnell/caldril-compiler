// spec: TS-RECORD-001(1), TS-VALUE-009(11)
type Data = string | string[] | Record<string, string>;
function show(d: Data) {
    if (typeof d === "string") return d;
    if (Array.isArray(d)) return d.join();
    return Object.keys(d).join();
}
console.log(show({ k: "v" }), show(["a", "b"]));
// > k a,b

// spec: TS-ITERATION-006(22)
class Item { x = 3; }
function* values() { yield new Item(); }
const items: (Item | undefined)[] = Array.from(values());
items.push(undefined);
console.log(items.length, items[0]?.x);
// > 2 3
export {};
