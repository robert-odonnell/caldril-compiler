// Map iterators stay live across deletion and insertion.
const m = new Map<any,any>([[NaN,1],[-0,"z"]]);
const keys = m.keys();
console.log(keys.next().value, m.get(NaN), m.size);
m.delete(0);
m.set("x",3);
console.log([...keys], [...m.values()]);
const s = new Set([1,1,2]);
console.log(s.add(2) === s, s.size, [...s]);
const key = {};
console.log(new WeakMap().set(key, 3).get(key), new WeakSet([key]).has(key));
// > NaN 1 2
// > ["x"] [1, 3]
// > true 2 [1, 2]
// > 3 true
