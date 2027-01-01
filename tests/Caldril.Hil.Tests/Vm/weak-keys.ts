// spec: VM-GC-006(1), INTRINSIC-008(4)
class Key { constructor(readonly id: number) {} }
const k = new Key(1), other = new Key(1);
const map = new WeakMap<Key, number | undefined>();
map.set(k, undefined);
console.log(map.has(k), map.get(k), map.has(other), map.delete(other));
// > true undefined false false
console.log(map.getOrInsert(k, 3), map.getOrInsertComputed(other, x => x.id + 1));
// > undefined 2
const set = new WeakSet<Key>([k, other]);
console.log(set.has(k), set.delete(k), set.has(k), set.has(other));
// > true true false true
const ref = new WeakRef(other);
console.log(ref.deref() === other);
// > true
const key = Symbol("a");
const known = Symbol.for("a");
const keys = new WeakSet<symbol>([key]);
console.log(keys.has(key), keys.has(known), keys.has(Symbol("a")));
try { keys.add(known); } catch (e) { console.log(e instanceof TypeError); }
try { new WeakRef(known); } catch (e) { console.log(e instanceof TypeError); }
// > true false false
// > true
// > true
