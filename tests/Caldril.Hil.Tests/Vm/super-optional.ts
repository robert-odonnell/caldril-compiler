// spec: TS-CLASS-028(5)
class Parent {
    missing?(): number;
    found?(): number { return 3; }
}
class Child extends Parent {
    override missing() { return 7; }
    override found() { return 9; }
    inspect() {
        const read = () => [super.missing?.(), super.found?.()];
        console.log(read().join(), this.missing(), this.found());
    }
}
new Child().inspect();
// > ,3 7 9
export {};
