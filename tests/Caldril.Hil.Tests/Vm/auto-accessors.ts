// spec: TS-CLASS-027(1), TS-CLASS-027(2)
class Counter {
    accessor value = 1;
    read() { return this.value; }
}
class Twice extends Counter {
    override accessor value = 2;
}
class Fixed extends Counter {
    override get value() { return 10; }
    override set value(n: number) { console.log("write", n); }
}
const first: Counter = new Twice();
const other: Counter = new Fixed();
first.value++;
other.value = 4;
// > write 4
console.log(first.read(), other.read(), Object.keys(first).length, "value" in first);
// > 3 10 0 true
