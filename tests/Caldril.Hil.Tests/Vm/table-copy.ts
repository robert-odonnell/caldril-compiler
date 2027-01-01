// spec: TS-ITERATION-001(40), TS-ARRAY-012(6)
const original = new Map<string, number>();
original.set("x", 1);
original.set("y", 2);
original.delete("x");
original.set("x", 3);
const copy = new Map(original);
const keys = Array.from(original.keys());
const values = Array.from(original.values());
original.clear();
copy.set("z", 4);
console.log(keys.join(","), values.join(","), copy.get("x"), copy.size, original.size);
// > y,x 2,3 3 3 0
const set = new Set(keys);
const other = new Set(set);
set.clear();
console.log(Array.from(other.values()).join(":"));
// > y:x

// A callback can change the entries still to come.
const live = Array.from(copy.keys(), key => {
    if (key === "y") copy.delete("x");
    return key;
});
console.log(live.join(","));
// > y,z
