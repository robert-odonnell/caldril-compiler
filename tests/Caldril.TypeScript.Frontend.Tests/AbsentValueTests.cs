namespace Caldril.TypeScript.Frontend.Tests;

// null and undefined as two values of the running program.
public sealed class AbsentValueTests
{
    // Observe conversions on the VM, including the successful arm of each.
    [Fact]
    public Task AConversionKeepsWhichAbsentValueItWasGiven() => PrintsAsync("""
        interface Handler { on?: (x: number, y: number) => void }
        function make(on: ((x: number) => void) | undefined): Handler { return { on }; }
        function items(xs: number[] | null): Iterable<number> | null { return xs; }
        console.log(which(make(undefined).on), which(make(x => console.log(x)).on));
        console.log(which(items(null)), which(items([1])));
        """, "undefined value\nnull value");

    // Which of the two a value is, in a program: a Set keeps null and undefined apart.
    private const string Which = """
        const nulls = new Set<unknown>([null]);
        const missing = new Set<unknown>([undefined]);
        function which(x: unknown): string { return nulls.has(x) ? "null" : missing.has(x) ? "undefined" : "value"; }

        """;

    private static async Task PrintsAsync(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, Which + source);
        Assert.Equal(expected.ReplaceLineEndings("\n") + "\n", run.StandardOutput);
    }

    // Where a value is converted on its way.
    [Theory]
    [InlineData("a union, a class and a type parameter", """
        class Point { x = 1; }
        function a(x: string | null | undefined): string | number | null | undefined { return x; }
        function b(x: Point | null | undefined): unknown { return x; }
        function c<T>(x: T): T { return x; }
        function d(x: Point | string | null | undefined): Point | null | undefined { return typeof x === "string" ? undefined : x; }
        console.log(which(a(null)), which(a(undefined)), which(b(null)), which(b(undefined)), which(c<string | null>(null)), which(c<number | undefined>(undefined)));
        console.log(which(d(null)), which(d(undefined)), which(d(new Point())), which(c<Point | null>(d(null) ?? null)));
        """, """
        null undefined null undefined null undefined
        null undefined value null
        """)]
    [InlineData("an object type", """
        interface Wide { readonly a?: number; readonly b?: string }
        function a(x: { a: number; b: string } | null | undefined): Wide | null | undefined { return x; }
        console.log(which(a(null)), which(a(undefined)), which(a({ a: 1, b: "" })));
        """, "null undefined value")]
    [InlineData("a match read as an array", """
        function a(text: string): string[] | null { return /b/.exec(text); }
        console.log(which(a("abc")), which(a("xyz")), which("xyz".match(/b/)), which(/a|(b)/.exec("a")?.at(1)));
        """, "value null null undefined")]
    [InlineData("a union that a generator awaits", """
        type Held = number | null | undefined;
        async function made(x: Held): Promise<Held> { return x; }
        async function* each(xs: (Held | Promise<Held>)[]): AsyncGenerator<Held> { for (const x of xs) yield x; }
        async function all(): Promise<void> {
            const seen: string[] = [];
            for await (const x of each([null, undefined, made(null), made(undefined), 1])) seen.push(which(x));
            console.log(seen.join(" "));
        }
        void all().then(() => { });
        """, "null undefined null undefined value")]
    [InlineData("fields, elements and captured variables", """
        class Box { value: string | null | undefined = null; }
        const box = new Box();
        const items: (number | null | undefined)[] = [null, undefined, 1];
        let held: string | null | undefined = undefined;
        const read = () => held;
        const before = which(read());
        held = null;
        console.log(which(box.value), which(items[0]), which(items[1]), which(items[2]), before, which(read()));
        const copy = { ...box, other: 1 };
        const [first, second] = items;
        console.log(which(copy.value), which(first), which(second), which([...items].at(0)), which(items.map(x => x)[1]), which(items.find(x => x == null)));
        """, """
        null null undefined value undefined null
        null null undefined null undefined null
        """)]
    public Task AValueThatIsPassedOnStaysTheAbsentValueItIs(string what, string source, string expected)
    {
        Assert.NotEmpty(what);
        return PrintsAsync(source, expected);
    }

    // Which absent value the language and the library give.
    [Theory]
    [InlineData("nothing found or given is undefined", """
        const items: (number | null)[] = [null];
        const map = new Map<string, number | null>([["a", null]]);
        function f(x?: number | null): string { return which(x); }
        function g(): number | undefined { return; }
        const o: { a?: { b: number | null } | null } = { a: null };
        console.log(which(items.at(0)), which(items.at(1)), which(items.find(x => x === 1)), which(items.pop()), which(items.pop()), which(map.get("a")), which(map.get("b")));
        console.log(f(), f(null), f(undefined), which(g()), which(o.a?.b), which(o.a), which("a".codePointAt(4)));
        """, """
        null undefined undefined null undefined null undefined
        undefined null undefined undefined undefined null undefined
        """)]
    [InlineData("the positions of a new array", """
        console.log(which(new Array<string | null>(1).fill(null)[0]), which(new Array<string | undefined>(1)[0]), which(new Array<string | null | undefined>(1)[0]));
        """, "null undefined undefined")]
    [InlineData("JSON's null", """
        console.log(which(JSON.parse("null")), JSON.stringify([null]), JSON.stringify({ a: null }));
        """, "null [null] {\"a\":null}")]
    public Task EachProducerGivesItsOwnAbsentValue(string what, string source, string expected)
    {
        Assert.NotEmpty(what);
        return PrintsAsync(source, expected);
    }

    [Theory]
    [InlineData("""
        function same(a: number | null | undefined, b: number | null | undefined): boolean { return a === b; }
        function equal<T>(a: T, b: T): boolean { return a === b; }
        console.log(same(null, undefined), same(null, null), same(undefined, undefined), same(null, 0));
        console.log(equal<unknown>(null, undefined), equal<unknown>(null, null), equal<string | null | undefined>(undefined, null));
        console.log(new Set<unknown>([null, undefined, null]).size);
        """, """
        false true true false
        false true false
        2
        """)]
    public Task TwoAbsentValuesAreNotEqual(string source, string expected) => PrintsAsync(source, expected);
}
