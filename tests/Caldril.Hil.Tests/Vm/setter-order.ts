// spec: TS-RECORD-004(15), TS-RECORD-004(27)
interface Row { id: string; a?: string; b?: string; last?: string }
function run(row: Row) {
    row.last = "L";
    row.b = undefined;
    row.a = "A";
    row.last = "Z";
    console.log(Object.keys(row).join(), JSON.stringify(row));
    console.log(row);
    row.b = "B";
    row.a = undefined;
    console.log(Object.keys(row).join(), JSON.stringify(row));
    console.log(row);
}
run({ id: "x" });
run({ b: "seed", id: "y" });
class Data {
    private hidden = 1;
    protected secret = 2;
    #opaque = 3;
    readonly id = "data";
    set score(n: number) { this.hidden = n + this.secret; }
    get score() { return this.hidden + this.#opaque; }
}
const data = new Data();
data.score = 5;
console.log(data.id, data.score);
// > id,last,b,a {"id":"x","last":"Z","a":"A"}
// > { id: "x", last: "Z", b: undefined, a: "A" }
// > id,last,b,a {"id":"x","last":"Z","b":"B"}
// > { id: "x", last: "Z", b: "B", a: undefined }
// > b,id,last,a {"id":"y","last":"Z","a":"A"}
// > { b: undefined, id: "y", last: "Z", a: "A" }
// > b,id,last,a {"b":"B","id":"y","last":"Z"}
// > { b: "B", id: "y", last: "Z", a: undefined }
// > data 10
