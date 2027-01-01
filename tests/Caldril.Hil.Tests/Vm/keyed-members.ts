// spec: TS-ASSIGN-024(10), TS-CLASS-031(5)
function read<T, K extends keyof T>(o: T, k: K): T[K] { return o[k]; }
function set<T, K extends keyof T>(o: T, k: K, value: T[K]) { o[k] = value; }
type Row = { id: number; note?: string | undefined };
function present(o: Row) { return "note" in o; }
const row: Row = { id: 1 };
console.log(present(row), read(row, "id"));
set(row, "note", undefined);
set(row, "id", 4);
console.log(present(row), read(row, "id"), row.note);
// > false 1
// > true 4 undefined
class Base {
    #secret = 0;
    static owns(o: object) { return #secret in o; }
    get n() { console.log("get"); return ++this.#secret; }
}
class Child extends Base {}
const child = new Child();
console.log(Base.owns(child), Base.owns(row), "n" in child);
console.log(read(child, "n"));
// > true false true
// > get
// > 1
