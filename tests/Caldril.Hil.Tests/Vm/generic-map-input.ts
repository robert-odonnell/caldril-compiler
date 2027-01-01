// spec: TS-ITERATION-001(1), TS-ASSIGN-024(1)
function* pairs<K, V>(m: Map<K, V>): Iterable<[K, V]> {
    for (const [k, v] of m) yield [k, v];
}
for (const [key, value] of pairs(new Map([["a", 1]]))) console.log(key, value);
console.log(new Map(pairs(new Map([[2, "ok"]]))).get(2));
// > a 1
// > ok
