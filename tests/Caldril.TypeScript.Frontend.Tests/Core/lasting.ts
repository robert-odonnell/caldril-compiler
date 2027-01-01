//# level 4 An assertion cannot turn a mutable number into a distinguishing tag
function first(o: { tag: number }): number { const seen = o as { readonly tag: 1 }; return seen.tag; }
//! Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.

//# level 4 A readonly view alone does not make a number a distinguishing tag
function first(o: { readonly tag: number }): number { const seen = o as { readonly tag: 1 }; return seen.tag; }
//! Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.

//# level 2 Refused for asserting an object type without a distinguishing tag — a new object may be tested, because nobody else holds it
const p = Object.fromEntries([["x", 1], ["y", 2]]) as { x: number; y: number };
p.x += 1;
console.log(p.x + p.y);
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 3 a view that lasts for one read is tested for that read
function told(e: unknown): string { return typeof e === "object" && e !== null ? `${(e as { message?: unknown }).message}` : "?"; }
try { throw new Error("late"); } catch (e) { console.log(told(e), (e as Error).message); }
//= late late

//# an object of a union is told by its tag for good
interface Circle { readonly kind: "circle"; r: number }
interface Square { readonly kind: "square"; side: number }
function isCircle(s: Circle | Square): s is Circle { return s.kind === "circle"; }
function area(s: Circle | Square): number {
    if (isCircle(s)) return s.r * 3;
    const q = s as Square;
    q.side += 1;
    return q.side;
}
console.log(area({ kind: "circle", r: 2 }), area({ kind: "square", side: 2 }));
//= 6 3

//# level 4 A predicate cannot narrow a mutable field for later reads
interface Order { readonly id: number; paid: boolean }
function isPaid(o: Order): o is Order & { paid: true } { return o.paid; }
function take(o: Order): string { return isPaid(o) ? "paid" : "open"; }
//! Relying on a user-defined type predicate is not in Caldril at level 4. Use an inline typeof or discriminant check.

//# the same question answered with a boolean
interface Order { readonly id: number; paid: boolean }
function isPaid(o: Order): boolean { return o.paid; }
const order: Order = { id: 1, paid: true };
console.log(isPaid(order) ? "paid" : "open");
//= paid

//# level 4 Testing for a property alone cannot establish the type of its value
interface Named { readonly name: string }
function isNamed(v: unknown): v is Named { return typeof v === "object" && v !== null && "name" in v; }
function greet(v: unknown): string { return isNamed(v) ? v.name : "nobody"; }
//! Relying on a user-defined type predicate is not in Caldril at level 4. Use an inline typeof or discriminant check.

//# a primitive in an unknown is settled
function isText(v: unknown): v is string { return typeof v === "string"; }
const mixed: unknown[] = ["a", 1, "b"];
console.log(mixed.filter(isText).join(), isText(mixed[0]) ? mixed[0].length : 0);
//= a,b 1

//# level 4 A filter predicate can test a readonly boolean field
interface Order { readonly id: number; readonly paid: boolean }
interface Paid { readonly id: number; readonly paid: true }
function isPaid(o: Order): o is Order & Paid { return o.paid; }
function paid(orders: Order[]): number { return orders.filter(isPaid).length; }
console.log(paid([{ id: 1, paid: true }, { id: 2, paid: false }]));
//= 1

//# level 4 A type assertion on unknown cannot authorize a field write
interface Point { x: number }
function move(v: unknown): void { const p = v as Point; p.x = 1; }
//! Accessing an object through `any` or `unknown` is not in Caldril at level 4. Check the fields and construct a typed object.

//# level 4 An instanceof check selects the class before a field write
class Counter { count = 0; }
function reset(v: unknown): void { if (v instanceof Counter) v.count = 0; }
const counter = new Counter(), other = { count: 7 };
counter.count = 4;
reset(other); reset(counter);
console.log(counter.count, other.count);
//= 0 7

//# level 4 A narrowed class alias keeps its nested array and element identities
class Counter { count = 0; }
class Panel { counters: Counter[] = []; }
function clear(v: unknown): void {
    if (!(v instanceof Panel)) return;
    const panel = v;
    for (const counter of panel.counters) counter.count = 0;
    panel.counters.push(new Counter());
}
const panel = new Panel(), counter = new Counter();
counter.count = 4;
panel.counters.push(counter);
clear(panel);
console.log(counter.count, panel.counters.length, panel.counters.at(0) === counter);
//= 0 2 true

//# level 4 A helper writes through a class reference narrowed from unknown
class Counter { count = 0; }
function zero(c: Counter): void { c.count = 0; }
function reset(v: unknown): void { if (v instanceof Counter) zero(v); }
const counter = new Counter();
counter.count = 4;
reset(counter);
console.log(counter.count);
//= 0

//# a class found in an unknown is read, and does what its methods do
class Counter { count = 0; add(): void { this.count += 1; } }
interface Counted { readonly count: number }
function show(c: Counted): number { return c.count; }
function use(v: unknown): number { if (!(v instanceof Counter)) return -1; v.add(); return show(v) + v.count; }
console.log(use(new Counter()), use(1));
//= 2 -1

//# an arm of a declared union keeps the right to write that the union has
class Counter { count = 0; }
function bump(c: Counter | null | string): void { if (c instanceof Counter) c.count += 1; }
const c = new Counter();
bump(c); bump(null); bump("x");
console.log(c.count);
//= 1

//# nominal-class: an object with the fields of a class is not an instance
class Square { constructor(readonly side: number) {} area(): number { return this.side * this.side; } }
const s: Square = { side: 2, area: () => 4 };
//! Using a plain object as a class instance is not in Caldril at level 4. The source type is '{ side: number; area: () => number; }' and the destination is 'Square'. Construct an instance with new.

//# level 2 Refused for exposing a class accessor as a data property — an interface is met by a class's methods and accessors
interface Sized { readonly size: number; area(): number }
class Box { constructor(private readonly side: number) {} get size(): number { return this.side; } area(): number { return this.side * this.side; } }
function describe(s: Sized): string { return `${s.size}:${s.area()}`; }
console.log(describe(new Box(3)));
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'Box' and the destination is 'Sized' at 'size'. Declare the accessor in the exposed type.
