// spec: TS-CLASS-028(3), TS-VALUE-011(1), TS-ARRAY-013(13)
interface View { name: string; read?(): string }
class Row { name = "row"; read() { return this.name; } }
function inspect(v: View) { console.log(v.read?.()); }
inspect(new Row());
inspect({ name: "empty" });
class A { send(x: number): void { console.log(x); } }
class B { send(x: number) { return x + 1; } }
function send(to: A | B) { console.log(to.send(3)); }
send(new A());
send(new B());
const size: [number] = [3];
console.log(new Array<number>(...size).fill(2).join());
// > row
// > undefined
// > 3
// > undefined
// > 4
// > 2,2,2
export {};
