// spec: TS-CLASS-028(5), TS-FUNCTION-009(13)
class Parent {
    missing?(): number;
    optional?(): void;
    method() { return 3; }
}
class Child extends Parent {
    override missing() { return 7; }
    override method() { return 9; }
    test() {
        super.optional?.();
        const read = () => super.missing?.();
        const base = super.method;
        console.log(read(), this.method === base, base === super.method, this.method(), base());
    }
}
new Child().test();
// > undefined false true 9 3
// spec: TS-FUNCTION-010(1)
const visit = (value: number | string, key: number | string) => { console.log(key, value); };
new Map([[2, "two"]]).forEach(visit);
new Set([5]).forEach(visit);
// > 2 two
// > 5 5
// spec: TS-CLASS-012(10)
class Base {
    name = "";
    use(text: string): this { this.name = text; return this; }
}
class Fluent<T> extends Base {
    item: T | null = null;
    override use(text: string): this { return super.use(text + "!"); }
}
console.log(new Fluent<number>().use("ok").name);
// > ok!
