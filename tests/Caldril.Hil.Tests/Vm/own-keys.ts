// spec: TS-PATTERN-004(4)
interface Options { count: number; note?: string }
function copy(source: Options) {
    const result = { note: "default", ...source };
    const { count, ...rest } = result;
    console.log(count, rest.note, Object.keys(source).join(), Object.keys(rest).join());
}
copy({ count: 4 });
copy({ count: 9, note: "new" });
// > 4 default count note
// > 9 new count,note note
class Base { n = 3; get size() { return this.n; } }
class Child extends Base { x = 5; }
const child = new Child();
console.log(Object.keys(child).join(), "size" in child);
// > n,x true
