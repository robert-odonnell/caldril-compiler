function size(xs: readonly (number | string)[]): number { return xs.length; }
function head(xs: readonly (number | string)[]): number | string { return xs[0]; }
const ns: number[] = [1, 2];
console.log(size(ns), head(ns));
// > 2 1
function read(x: unknown): string {
    if (Array.isArray(x)) return x.length + ":" + typeof x[0];
    return "-";
}
console.log(read(ns), read("abc"));
// > 2:number -
