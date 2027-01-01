// spec: TS-MODULE-014(3), TS-MODULE-014(10), TS-MODULE-014(19)
namespace Outer.Inner {
    export let count = 1;
    export function next() { return ++count; }
}
namespace Outer.Inner {
    export const start = next();
    export class Counter { read(): number { return count; } }
}
const c = new Outer.Inner.Counter();
console.log(Outer.Inner.start, c.read());
Outer.Inner.count += 2;
console.log(Outer.Inner.next(), c.read());
// > 2 2
// > 5 5
