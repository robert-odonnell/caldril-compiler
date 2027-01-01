// spec: VM-LAYOUT-011(5), TS-ARRAY-018(1)
function read(xs: readonly (string | number)[]) { return xs[0]; }
function caller<T extends readonly (string | number)[]>(arg: { values?: T }) {
    return arg.values ? read(arg.values) : "absent";
}
console.log(caller({ values: ["ok"] }), caller({}));
// > ok absent
function slice<T extends readonly (string | number)[]>(values: T | undefined) {
    return values?.slice(1).join() ?? "absent";
}
console.log(slice([2, 3]), slice(["a", "b"]), slice(undefined));
// > 3 b absent
const size = <T extends readonly unknown[]>(x: T) => x.length;
console.log(size(["a"]), size([1, 2]));
// > 1 2
// spec: TS-ASSIGN-024(1)
function wrap<T>(item: T): T[] { return [item]; }
const values: (number | string)[] = wrap(1);
values.push("kept");
console.log(values.join());
// > 1,kept
// spec: TS-FUNCTION-009(13)
const defaults: (n: number) => number = (n, by = n + 1, times = by * 2) => times;
console.log(defaults(2), defaults(5));
// > 6 12
