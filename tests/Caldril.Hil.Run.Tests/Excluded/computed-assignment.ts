// excludes: adding an undeclared field
export {};
// spec: CMP-HIL-006(22)
function add(key: string) {
    const target = { x: 1 };
    const alias = Object.assign(target, { y: 2, [key]: 3 });
    const value = Object.hasOwn(alias, key) ? alias[key] : -1;
    console.log(target.x, alias.y, value);
}
add("z");
add("x");
add("y");
add("__proto__");
// > 1 2 3
// > 3 2 3
// > 1 3 3
// > 1 2 -1
