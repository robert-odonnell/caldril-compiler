// Only the literal prototype setter changes [[Prototype]].
const __proto__ = { a: 1 };
console.log(({ __proto__: __proto__ } as any).a, Object.keys({ __proto__ }), Object.keys({ ["__proto__"]: 2 }));
// > 1 ["__proto__"] ["__proto__"]

const record: any = {};
let last = 0;
function readLast() { return last; }
function saveLast(value: number) { last = value; }
record.__defineGetter__("item", readLast);
record.__defineSetter__("item", saveLast);
const derived = Object.create(record);
derived.item = 14;
console.log(derived.item, derived.__lookupGetter__("item") === readLast, derived.__lookupSetter__("item") === saveLast);
// > 14 true true
