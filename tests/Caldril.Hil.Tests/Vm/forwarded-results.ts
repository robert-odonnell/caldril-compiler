// spec: TS-PATTERN-005(2)
function inspect<T>(input: T, visit: (value: T) => string): string {
    return visit(input);
}
function triple<T>(value: T): [T, T, T] { return [value, value, value]; }
console.log(inspect<[number, number, number]>(triple(7), ([a, b, c]) => String(a + b + c)));
// > 21

// spec: TS-VALUE-011(21)
class Context {
    within<T>(action: () => T): T {
        const result = action();
        console.log("done");
        return result;
    }
}
function visit(run: () => void) {
    new Context().within(() => run());
}
visit(() => { console.log("called"); return 4; });
// > called
// > done
