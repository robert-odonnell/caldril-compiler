// spec: INTRINSIC-015, TS-RECORD-004(15), TS-TOKEN-006(11)
function test<T extends object>(x: T, k: string) {
    console.log(k in x, Object.hasOwn(x, k), x[k as keyof T]);
}
enum Code { Active = 7 }
const child = { text: "child" };
const row = { amount: -12.25, ok: false, code: Code.Active, child, empty: null, absent: undefined, "2": "two" };
test(row, "amount");
test(row, "ok");
test(row, "code");
test(row, "empty");
test(row, "absent");
test(row, "missing");
test(row, "2");
function item<T extends object>(x: T, k: string): unknown { return x[k as keyof T]; }
console.log(item(row, "child") === child);
console.log("toString" in row, Object.hasOwn(row, "toString"));
// > true true -12.25
// > true true false
// > true true 7
// > true true null
// > true true undefined
// > false false undefined
// > true true two
// > true
// > true false
