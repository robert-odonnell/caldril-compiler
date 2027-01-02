// excludes: `for in`
// spec: CMP-HIL-006(43,47)
export {};
function show(input: { a: number }) {
    const alias = Object.assign({ b: 2 }, input);
    for (const key in alias) console.log(key);
}
const first = { a: 1, hidden: "s" };
const next = { "3": 4, b: 5, a: 6 };
show(first);
show(next);
// > b
// > a
// > hidden
// > 3
// > b
// > a
