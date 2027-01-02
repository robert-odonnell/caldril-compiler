// excludes: copying what the type does not show
// spec: CMP-HIL-006(46,47)
export {};
interface Shown { a: number; b: number; c: number }
function rest(x: Shown) {
    const { a: first, c, ...other } = x;
    console.log(first, c);
    return other;
}
const original = { a: 1, hidden: "s", b: 2, c: 3 };
const other = rest(original);
other.b = 9;
console.log(other.b, original.b, Object.keys(other).join());
// > 1 3
// > 9 2 hidden,b
