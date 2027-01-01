// spec: TS-ARRAY-015(7)
class Held<T> { constructor(readonly value: T) {} }
const ns = [2, 3];
const view = new Held<readonly unknown[]>(ns);
const [first] = view.value;
console.log(first, view.value === ns, view.value.map(x => typeof x).join());
function size(x: unknown) {
    if (!Array.isArray(x)) return -1;
    return new Held(x).value.length;
}
console.log(size(ns), size("no"));
// > 2 true number,number
// > 2 -1

// spec: TS-ASSIGN-007(19), TS-RECORD-004(2)
function emit(value: JsonValue) { console.log(JSON.stringify(value)); }
const values: JsonValue[] = ns.map(n => n * 2);
values.push("end");
emit(values);
const record: Record<string, JsonValue> = Object.fromEntries(["a"].map(k => [k, 2]));
emit(record);
// > [4,6,"end"]
// > {"a":2}
export {};
