function echo<T>(x: T): T { return x; }
function describe(value: unknown) {
    if (typeof value === "number") return "n" + (value + 1);
    return value === null ? "null" : typeof value;
}
function maybe(t: string | undefined) { return t ?? "absent"; }
console.log(describe(echo(3)), describe(true), describe(null), describe(undefined), maybe(undefined), maybe("ok"));
// > n4 boolean null undefined absent ok
