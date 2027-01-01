// spec: VM-LAYOUT-011(5)
function read(xs: readonly unknown[]) {
    console.log(xs.length, typeof xs[0], xs[1] === 9);
}
const numbers = [1, 2];
read(numbers);
numbers[1] = 9;
read(numbers);
read(["abc", undefined]);
// > 2 number false
// > 2 number true
// > 2 string false
function captured(xs: unknown) {
    if (!Array.isArray(xs)) return false;
    const alias = xs;
    const count = () => alias.length;
    return alias === xs && count() === 2;
}
console.log(captured(numbers), captured("ab"));
// > true false

function describe<T>(box: { p: { v: T } }) {
    if (!Array.isArray(box.p.v)) return "none";
    const { p: { v: items } } = box;
    return items.map(item => typeof item).join();
}
console.log(describe({ p: { v: [1, 2] } }), describe({ p: { v: "abc" } }));
// > number,number none
