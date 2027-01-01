// spec: TS-ARRAY-015(7)
function open(x: unknown): readonly unknown[] | null {
    return Array.isArray(x) ? x : null;
}
const items = [3];
const read = open(items);
items.push(5);
console.log(read?.length, read === items, open(1));
// > 2 true null

// spec: TS-ASSIGN-027(4)
class Groups<T> {
    constructor(readonly first: T) {}
    show(f: (x: T) => string) { return f(this.first); }
}
console.log(new Groups(["a", "b"]).show(row => row.join("+")));
// > a+b
export {};
