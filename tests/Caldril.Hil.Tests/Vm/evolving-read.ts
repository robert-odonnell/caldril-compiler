// spec: TS-ASSIGN-016(5)
function choose(left: boolean): number | string {
    let value;
    if (left) value = { a: 7 }; else value = { b: "right" };
    return "a" in value ? value.a : value.b;
}
console.log(choose(true), choose(false));
// > 7 right

// spec: CMP-HIL-011(2), CMP-HIL-015(4)
interface Input { x?: number; }
function field(source: Input): { n: number } { return { n: 3, ...source }; }
function method(source: Input): { n(): number } { return { n() { return 4; }, ...source }; }
console.log(field({}).n, method({ x: 1 }).n());
// > 3 4
