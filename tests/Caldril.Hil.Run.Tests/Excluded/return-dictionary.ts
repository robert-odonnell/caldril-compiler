// excludes: `delete`
// spec: CMP-HIL-006(22,47)
export {};
function pick(key: string) {
    const entries: Record<string, number> = { a: 1, b: 2, "3": 3 };
    delete entries[key];
    return entries;
}
const left = pick("a");
const right = pick("other");
left.a = 4;
console.log(Object.keys(left).join(), Object.values(left).join());
console.log(Object.keys(right).join(), right.a ?? -1, Object.hasOwn(right, "b"));
// > 3,b,a 3,2,4
// > 3,a,b 1 true
