// excludes: `delete`
// spec: CMP-HIL-006(22)
export {};
function clean(remove: boolean) {
    const obj: { id: number; extra?: string } = { id: 7, extra: "keep" };
    const alias = obj;
    if (remove) console.log(delete alias.extra, delete obj.extra);
    return obj;
}
const a = clean(true);
const b = clean(false);
console.log(a.id, a.extra, Object.hasOwn(a, "extra"), Object.keys(a).join());
console.log(b.extra, Object.keys(b).join(), a !== b);
// > true true
// > 7 undefined false id
// > keep id,extra true
