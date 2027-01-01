// spec: TS-CLASSVALUE-005(3), TS-OBJECT-009(8)
const Fault = RangeError;
class Failure extends Fault {
    override toString() { return "failure " + this.message; }
}
const f: Error = new Failure("a");
const other = new Fault("b");
console.log(f instanceof Fault, other instanceof RangeError, other.message);
console.log(f.toString());
// > true true b
// > failure a
export {};
