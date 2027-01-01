// spec: TS-CLASS-013(7)
class Chain<T> {
    next: Link<T> | undefined;
    count(): number { return this.next === undefined ? 0 : this.next.count(); }
}
class Link<T> extends Chain<T> {
    constructor(readonly value: T) { super(); }
    override count(): number { return 1 + super.count(); }
}
const first = new Chain<string>();
first.next = new Link("next");
first.next.next = new Link("last");
console.log(first.count(), first.next.value, first.next.next.value);
// > 2 next last
export {};
