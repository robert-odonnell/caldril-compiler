// spec: TS-JSON-001(46)
const parsed: unknown = JSON.parse('{"x":1,"a":4,"x":3}');
console.log(JSON.stringify(parsed));
class RecordValue {
    a = 1;
    get hidden() { throw new Error("read"); }
}
const record = new RecordValue();
console.log(JSON.stringify(record));
try {
    console.log(JSON.stringify(record, ["hidden"]));
} catch (e) {
    if (e instanceof Error) console.log(e.message);
}
// > {"x":3,"a":4}
// > {"a":1}
// > read
