// spec: TS-PATTERN-012(29)
type Listen<T extends unknown[]> = (...args: T) => void;
class Signal<T extends unknown[]> {
    readonly handlers: Listen<T>[] = [];
    on(callback: Listen<T>) { this.handlers.push(callback); }
    off(callback: Listen<T>) {
        const index = this.handlers.findIndex(x => x === callback);
        if (index >= 0) this.handlers.splice(index, 1);
    }
    emit(...values: T) {
        for (const handler of this.handlers) handler(...values);
    }
}
const clock = new Signal<[number, boolean?]>();
const log = (n: number, exact = false) => console.log(n, exact);
clock.on(log);
clock.emit(3);
clock.emit(4, true);
clock.off(log);
clock.emit(5);
console.log(clock.handlers.length);
// > 3 false
// > 4 true
// > 0

// spec: TS-ASSIGN-006(4)
function last<T>(items: T[]): T | undefined {
    let value: T | undefined = undefined;
    items.forEach(item => { value = item; });
    return value;
}
console.log(last([3, 4]), last([]));
// > 4 undefined
