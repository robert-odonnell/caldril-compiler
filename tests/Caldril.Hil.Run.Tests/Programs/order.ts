// ToPropertyKey happens once before the read for compound assignment.
const k = { [Symbol.toPrimitive]() { console.log("key"); return "x" } };
const a:any = { get x(){ console.log("get"); return 1 }, set x(v){ console.log("set",v) } };
function rhs(){console.log("rhs"); return 2}
a[k as any] += rhs();
// > key
// > get
// > rhs
// > set 3
