// spec: OPCODE-010(3), VM-EXEC-015
function test(list: number[], i: number): string {
    if (list[i] === 0) return "zero";
    return "other";
}
const data = [0, NaN, -0];
console.log(test(data, 0), test(data, 1), test(data, 2), test(data, 0.5), test(data, 3));
class Base { n = 2; get value() { return this.n; } }
class Child extends Base { get value() { return this.n + 1; } }
function read(b: Base) { return b.value; }
console.log(read(new Base()), read(new Child()));
// > zero other zero other other
// > 2 3
