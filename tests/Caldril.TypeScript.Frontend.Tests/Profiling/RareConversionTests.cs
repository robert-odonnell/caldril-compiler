namespace Caldril.TypeScript.Frontend.Tests.Profiling;

// The conversions few programs make, each in a program of its own that prints what JavaScript
// prints. The guard verifies the plan of each (PlanGuard).
public sealed class RareConversionTests
{
    [Theory]
    [InlineData("interface Named { name: string; } class Person { name: string = \"p\"; age: number = 3; } function age(value: Named): number { return value instanceof Person ? value.age : 0; } console.log(age(new Person()));", "3\n")]
    [InlineData("const nothing = (): void => {}; const all: void[] = [nothing()]; console.log(all.length);", "1\n")]
    [InlineData("function pick(k: \"a\" | \"b\"): number { switch (k) { case \"a\": return 1; case \"b\": return 2; default: const no: never = k; return no; } } console.log(pick(\"a\"));", "1\n")]
    [InlineData("function twice<T extends number>(value: T): number { const plain: number = value; return plain * 2; } console.log(twice(4));", "8\n")]
    [InlineData("function size<T extends string>(value: T): number { const plain: string = value; return plain.length; } console.log(size(\"four\"));", "4\n")]
    [InlineData("const none = (): number => 1; const some: (value: string) => void = none; some(\"a\"); console.log(1);", "1\n")]
    [InlineData("interface A { x: number; y: number; } interface B { x: number; } const a: A = { x: 1, y: 2 }; const b: B | undefined = a; console.log(b.x);", "1\n")]
    [InlineData("function count<T>(values: NonNullable<T>[]): number { return values.length; } console.log(count<string | number | undefined>([1, \"a\"]));", "2\n")]
    [InlineData("function count<T>(values: NonNullable<T>[]): number { return values.length; } const more = [2, \"b\"]; console.log(count<string | number | undefined>([1, ...more]));", "3\n")]
    [InlineData("function count<T>(values: NonNullable<T>[]): number { return values.length; } const held = count; console.log(count<string | number | undefined>([1, \"a\"]), typeof held);", "2 function\n")]
    [InlineData("function count<T>(values: NonNullable<T>[]): number { return values.length; } const held = count; const more = [2, \"b\"]; console.log(count<string | number | undefined>([1, ...more]), typeof held);", "3 function\n")]
    [InlineData("interface Named { name: string; } function show<T extends Named>(value: T): string { const named: Named = value; return named.name; } console.log(show({ name: \"a\", age: 1 }));", "a\n")]
    [InlineData("interface Named { name: string; } interface Aged extends Named { age: number; } function show<T extends Aged>(value: T): string { const named: Named | undefined = value; return named.name; } console.log(show({ name: \"a\", age: 1 }));", "a\n")]
    [InlineData("function call<T extends (n: number) => number>(f: T): number { const same: (n: number) => number = f; return same(1); } console.log(call((n) => n + 1));", "2\n")]
    [InlineData("function size<U extends string>(value: U): number { return value.length; } function outer<K extends string, T extends K>(value: T): number { const key: K = value; return size(key); } console.log(outer(\"abc\"));", "3\n")]
    public Task ItIsMade(string source, string expected) => PrintsAsync(source, expected);

    // A value is held as the place it goes to holds it: a parameter's in the one body of generic code,
    // an array literal's element, a closure's result, a join.
    [Theory]
    [InlineData("interface Keys<K> { size: number; of(n: number): K; } function count<K>(keys: Keys<K>): number { return keys.size; } const words: Keys<string> = { size: 2, of: (n) => \"w\" + n }; console.log(count(words));", "2\n")]
    [InlineData("interface Row<T> { title: string; read: (value: T) => string; } class Table<T> { constructor(private rows: Row<T>[]) {} first(value: T): string { return this.rows[0].read(value); } } console.log(new Table<number>([{ title: \"n\", read: (n) => String(n) }]).first(4));", "4\n")]
    [InlineData("function present<T>(value: T | undefined): boolean { return value !== undefined; } console.log(present<string>(\"a\"));", "true\n")]
    [InlineData("function pick<T, U>(values: T[], f: (value: T) => U | undefined): number { return values.filter((v) => f(v) !== undefined).length; } console.log(pick([1, 2], (n) => (n > 1 ? \"two\" : undefined)));", "1\n")]
    [InlineData("function pad(text: string, width: number = 4, fill: string = \".\"): string { return text.padStart(width, fill); } console.log(pad(\"a\", 3), pad(\"b\", 2, \"-\"));", "..a -b\n")]
    [InlineData("function names<T>(pairs: [string, T][]): string { return pairs.map((pair) => pair[0]).join(); } console.log(names([[\"a\", 1]]));", "a\n")]
    [InlineData("const at = [1, 2]; let [a, b] = at; [a, b] = [b, a]; [at[0], at[1]] = [at[1], at[0]]; let s = 0; for (s of at) { s += a; } let t: { n?: number } = {}; t.n = b; ({ n: t.n = 3 } = t); console.log(s, t.n);", "3 1\n")]
    [InlineData("const mixed = [\"a\", 1, [true]]; const undo = () => 1; const pair: [string, () => number] = [\"undo\", undo]; console.log(mixed.length, pair[1]());", "3 1\n")]
    [InlineData("interface Named { name: string; } const rows: [string, Named][] = [[\"a\", { name: \"x\" }]]; const all: unknown[] = [[], [1]]; console.log(rows[0][1].name, all.length);", "x 2\n")]
    [InlineData("const sizes = new Map<string, number | string>([[\"a\", 1], [\"b\", \"two\"]]); const more = Object.fromEntries([[\"c\", 3]]); console.log(sizes.get(\"b\"), more[\"c\"]);", "two 3\n")]
    [InlineData("interface Logger { log(): string; } class Memory implements Logger { log(): string { return \"m\"; } } const make: () => Logger = () => new Memory(); console.log(make().log());", "m\n")]
    [InlineData("type Paid = { kind: \"cash\"; given: number } | { kind: \"card\" }; const pay: (given: number) => Paid = (given) => ({ kind: \"cash\", given }); console.log(pay(2).kind);", "cash\n")]
    [InlineData("async function get(n: number): Promise<number | string> { if (n > 1) return \"many\"; return n; } console.log(await get(1), await get(2)); export {};", "1 many\n")]
    [InlineData("function name(id: number | undefined, other: string[] | null): string { const at = id ?? other; const both = other || id; const and = other && id; return `${typeof at} ${typeof both} ${and === null} ${id === undefined ? \"none\" : id}`; } console.log(name(undefined, [\"x\"]), name(1, null));", "object object false none number number true 1\n")]
    [InlineData("let made: number[] | undefined; function get(): number[] { made ??= [1]; return made; } let n: number | undefined; const seen = (n ??= 2) + 1; let s: string[] | null = [\"a\"]; const kept = (s &&= [\"b\"]); console.log(get().length, seen, kept?.length);", "1 3 1\n")]
    [InlineData("class Failure extends Error { override readonly cause: Error | undefined; constructor(message: string, cause?: Error) { super(message); this.cause = cause; } } console.log(new Failure(\"a\", new Error(\"b\")).cause?.message);", "b\n")]
    [InlineData("function total<T extends Iterable<number>>(values: T): number { let sum = 0; for (const value of values) sum += value; return sum; } console.log(total([1, 2]));", "3\n")]
    [InlineData("class Items { *[Symbol.iterator]() { yield 1; } } function* two() { yield 1; yield 2; } const sizes = new Map([[\"a\", 1]]); console.log([...new Items()].length, [...two()].length, [\"a\"].map(sizes.get, sizes).length);", "1 2 1\n")]
    public Task TheValueIsHeldAsItsPlaceHoldsIt(string source, string expected) => PrintsAsync(source, expected);

    // Lowering plans an edge when it comes to the use, before its own tables are complete. The guard
    // fails one that differs from the finished plan's.
    [Theory]
    [InlineData("type Mode = \"on\" | \"off\"; const text: string = \"on\"; const mode = text as Mode; console.log(mode);", "on\n")]
    [InlineData("interface Node { readonly next?: Node; label: string; } class Leaf { readonly next?: Node; label = \"l\"; size = 1; } const root: Node = new Leaf(); const all: Node[] = [root, { label: \"b\", next: root }]; console.log(all.length);", "2\n")]
    [InlineData("function each<T>(xs: T[], f: (x: T, at: number) => string | number): string { return xs.map(f).join(); } class Box<T> { constructor(readonly value: T) {} with(f: (value: T) => T): Box<T> { return new Box(f(this.value)); } } console.log(each([1, 2], (n) => n), new Box(1).with((n) => n + 1).value);", "1,2 2\n")]
    [InlineData("function pad(text: string): string; function pad(text: string, width: number): string; function pad(text: string, width?: number): string { const to: number = width ?? 4; return text.padStart(to); } console.log(pad(\"a\"), pad(\"b\", 2));", "   a  b\n")]
    public Task AnEdgeAskedForWhileLoweringIsTheFinishedOne(string source, string expected) => PrintsAsync(source, expected);

    private static async Task PrintsAsync(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected, run.StandardOutput);
    }
}
