// spec: VM-LAYOUT-011(5), TS-ASSIGN-027(4)
interface Row { value: number }
class List {
    readonly items: Row[] = [];
    entries(): readonly Row[] { return this.items; }
}
function first(items: readonly Row[]): Row { return items[0]; }
const list = new List();
const saved = list.entries();
list.items.push({ value: 4 });
console.log(saved === list.items, first(saved).value);
// > true 4

interface Step<T> { step(): T }
class Count {
    constructor(readonly n: number) {}
    step(): Count { return new Count(this.n + 1); }
}
function use<T extends Step<T>>(xs: readonly T[], fn: (x: T) => T): T {
    return fn(xs[0]).step();
}
console.log(use([new Count(5)], x => new Count(x.n * 2)).n);
// > 11
function accept(f: () => string[]): string[] { return f(); }
const parts = accept(() => []);
parts.push("left");
const nested = [[], ["mid"], parts];
nested[0].push("right");
console.log(nested[0][0], parts[0]);
// > right left

// spec: VM-LOAD-016(1)
type EventRow = { kind: "ok"; id: number } | { kind: "failed"; message: string };
const events: EventRow[] = [{ kind: "ok", id: 3 }, { kind: "failed", message: "test" }];
const failures = events.filter(e => e.kind === "failed");
console.log(failures[0].message, failures[0] === events[1]);
// > test true
