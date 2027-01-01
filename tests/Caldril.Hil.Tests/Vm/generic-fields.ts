// spec: TS-CLASSVALUE-011(10)
function make<T>(item: T) {
    class Log { static items: T[] = [item]; }
    return Log;
}
const A = make(1), B = make("b");
A.items.push(2);
console.log(A.items[1], B.items[0]);
// > 2 b

// spec: TS-ASSIGN-024(14)
class Keys<E extends Record<string, unknown>> {
    names = new Set<keyof E>();
    add(k: keyof E) { this.names.add(k); }
}
const keys = new Keys<{ open: number, close: number }>();
keys.add("open");
console.log(keys.names.has("open"), [...keys.names].join());
// > true open

// spec: TS-SYNTAX-003(23)
class Round { radius = 2; }
function select<T extends object>(items: readonly object[], kind: new () => T): T[] {
    const result: T[] = [];
    for (const item of items) if (item instanceof kind) result.push(item);
    return result;
}
console.log(select([new Round()], Round).length);
// > 1
