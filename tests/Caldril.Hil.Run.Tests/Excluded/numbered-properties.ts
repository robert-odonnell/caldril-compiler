// excludes: adding an undeclared field
export {};
// spec: CMP-HIL-006(22,43)
function add(key: string) {
    const obj = { x: 1 };
    const before = Object.keys(obj);
    const alias = Object.assign(obj, { "10": 10, "2": 2, "01": 1, [key]: 3 });
    console.log(before.join(), Object.keys(obj).join());
    for (const k in alias) console.log(k);
}
add("3");
// > x 2,3,10,x,01
// > 2
// > 3
// > 10
// > x
// > 01
