// spec: TS-COLLECTION-002(3), TS-ASSIGN-025(14)
function put<T>(d: Record<string, T>, name: string, value: T): Record<string, T> {
  d[name] = value;
  return d;
}
const d: Record<string, number> = { a: 2 };
const alias = put(d, "b", 3);
d.a = 4;
console.log(d.b, alias.a, d === alias);
type Pair<K, V> = { readonly index: Map<K, V> };
function pair<K, V>(k: K, v: V): Pair<K, V> {
  return { index: new Map<K, V>().set(k, v) };
}
function read<T, R>(t: T, f: (x: T) => R): R { return f(t); }
const p = pair(7, "seven");
console.log(read(p.index, m => m.get(7)));
p.index.set(8, "eight");
console.log(p.index.get(8));
// > 3 4 true
// > seven
// > eight
