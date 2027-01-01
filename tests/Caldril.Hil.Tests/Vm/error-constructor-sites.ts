// spec: TS-VALUE-014(1), TS-CLASSVALUE-005(3)
class Trouble extends Error { code = 3; }
function make(E: new (message: string) => Error) {
    return new E("text");
}
const first = make(Error);
const other = make(Trouble);
console.log(first.stack?.includes(":4:"), other.stack === first.stack);
console.log(JSON.stringify(other, ["code", "message", "stack"]).includes('"stack":"Error: text'));
const E = Error;
const args = ["note"];
console.log(new E(...args).stack?.includes(":12:"));
// > true true
// > true
// > true
