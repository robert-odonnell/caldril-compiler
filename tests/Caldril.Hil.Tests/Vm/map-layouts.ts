// spec: TS-GENERIC-004(10), TS-LINK-015(1)
class Lookup<K, V> {
    items = new Map<K, V[]>();
    size(key: K) { return (this.items.get(key) ?? []).length; }
}
const index = new Lookup<number, string>();
const values = ["a"];
index.items.set(1, values);
values.push("b");
console.log(index.size(1), index.size(2));
// > 2 0

// spec: TS-COLLECTION-002(3)
function view<K extends string, V>(m: Map<K, V>): ReadonlyMap<K, V> { return m; }
const m = new Map<string, number>();
const n = view(m);
m.set("a", 3);
console.log(n === m, n.get("a"));
// > true 3

// spec: TS-CLASS-015(6)
class Base<T> { constructor(readonly value: T) {} }
class Derived<T> extends Base<T[]> { constructor(item: T) { super([item, item]); } }
console.log(new Derived("a").value.length);
// > 2
export {};
