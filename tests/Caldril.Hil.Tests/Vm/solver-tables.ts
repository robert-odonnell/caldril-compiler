// spec: TS-COLLECTION-002(3)
interface Outcome<K, V> { results: Map<K, V>[] }
function run<K, V>(k: K, v: V): Outcome<K, V> {
    const row = new Map<K, V>();
    row.set(k, v);
    return { results: [row] };
}
for (const table of run("answer", 42).results) console.log(table.get("answer"));
// > 42

// spec: TS-VALUE-011(21)
type Decode<T> = (x: unknown) => T;
const nothing: Decode<undefined> = () => undefined;
function through<T>(decode: Decode<T>): T { return decode(4); }
console.log(through(nothing));
// > undefined
