// spec: TS-CLASS-008(1), TS-CLASS-010(5)
abstract class Counter {
    abstract get value(): number;
    abstract set value(n: number);
    abstract step(n: number): number;
    advance() { this.value = this.step(this.value); return this.value; }
}
class Main extends Counter {
    n = 1;
    get value() { return this.n; }
    set value(n: number) { this.n = n * 2; }
    step(n: number) { return n + 1; }
}
class Child extends Main {
    override step(n: number) { return n + 2; }
}
function advance(c: Counter) { console.log(c.advance(), c.advance()); }
advance(new Main());
advance(new Child());
// > 4 10
// > 6 16
// spec: TS-CLASS-025(2)
abstract class Reader {
    abstract read(key: number): void;
    abstract read(key: string): number;
}
class Lengths extends Reader {
    read(key: number): void;
    read(key: string): number;
    read(key: number | string): number | void {
        if (typeof key === "string") return key.length;
        console.log(key);
    }
}
const reader: Reader = new Lengths();
reader.read(8);
console.log(reader.read("abcd"));
// > 8
// > 4
