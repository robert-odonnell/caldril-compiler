// spec: TS-ASSIGN-006(2), TS-ASSIGN-016(5), TS-PATTERN-001(7)
class Holder<T> { constructor(public value?: T) {} }
function requireValue<T>(x: Holder<T>): asserts x is Holder<T> & { value: T } {
    if (x.value === undefined) throw new Error("absent");
}
function run(): void {
    let last;
    last = 4;
    console.log(last++);
    last = new Holder(8);
    requireValue(last);
    const item = { row: { leaf: last } };
    const reader: { readonly row: { readonly leaf: { readonly value: number | string } } } = item;
    last.value++;
    console.log(item.row === reader.row, reader.row.leaf === last, reader.row.leaf.value);
}
run();
// > 4
// > true true 9
