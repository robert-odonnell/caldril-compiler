namespace Caldril.TypeScript.Frontend.Tests;

// A generic call is made at the type arguments its destination needs, where that is proved
// by the checker. TypeScript's own answer for the
// call does not change.
public sealed class DestinationCallTests
{
    private const string Functions = """
        function wrap<T>(a: T): T[] { return [a]; }
        function keep<T>(items: T[]): T[] { return items; }
        function pair<T>(a: T, b: T): T[] { return [a, b]; }
        function build<T>(n: number, f: (i: number) => T): T[] { const o: T[] = []; for (let i = 0; i < n; i++) o.push(f(i)); return o; }
        function box<T>(a: T): { items: T[] } { return { items: [a] }; }
        function two<A, B>(a: A, b: B): [A, B] { return [a, b]; }
        function mapOf<T>(a: T): Map<string, T> { const m = new Map<string, T>(); m.set("a", a); return m; }
        async function later<T>(a: T): Promise<T[]> { return [a]; }
        interface P { a: number; b?: string }
        class M { wrap<T>(a: T): T[] { return [a]; } }
        type Mixed = (number | string)[];
        function show(r: Mixed): void { r.push("x"); console.log(r.join()); }
        const yes = Math.max(1, 2) > 1;

        """;

    [Theory]
    // Where the result goes.
    [InlineData("const r: Mixed = wrap(1); show(r);", "1,x")]
    [InlineData("show(wrap(1));", "1,x")]
    [InlineData("function g(): Mixed { return wrap(1); } show(g());", "1,x")]
    [InlineData("async function g(): Promise<Mixed> { return wrap(1); } show(await g());", "1,x")]
    [InlineData("const g: () => Mixed = () => wrap(1); show(g());", "1,x")]
    [InlineData("const g: () => Promise<Mixed> = async () => wrap(1); show(await g());", "1,x")]
    [InlineData("const o: { m(): Mixed } = { m() { return wrap(1); } }; show(o.m());", "1,x")]
    [InlineData("const o: { xs: Mixed } = { xs: wrap(1) }; show(o.xs);", "1,x")]
    [InlineData("const o: Mixed[] = [wrap(1), wrap('b')]; show(o[0]); show(o[1]);", "1,x\nb,x")]
    [InlineData("const r: Mixed = yes ? wrap(1) : wrap('s'); show(r);", "1,x")]
    [InlineData("const r: Mixed = yes ? wrap(1) : [2]; show(r);", "1,x")]
    [InlineData("function none(): Mixed | undefined { return undefined; } const r: Mixed = none() ?? wrap(1); show(r);", "1,x")]
    [InlineData("const r: Mixed | undefined = wrap(1); if (r !== undefined) show(r);", "1,x")]
    [InlineData("const r: readonly (number | string)[] = wrap(1); console.log(r.join());", "1")]
    [InlineData("const r: Mixed[] = [1, 2].map(x => wrap(x)); show(r[0]);", "1,x")]
    // What the result is.
    [InlineData("const r: { items: Mixed } = box(1); show(r.items);", "1,x")]
    [InlineData("const r: [number | string, boolean] = two(1, true); r[0] = 'x'; console.log(r[0], r[1]);", "x true")]
    [InlineData("const r: Map<string, number | string> = mapOf(1); r.set('b', 'x'); console.log(r.size, r.get('a'));", "2 1")]
    [InlineData("const p: Promise<Mixed> = later(1); show(await p);", "1,x")]
    [InlineData("const r: Mixed = await later(1); show(r);", "1,x")]
    [InlineData("const r: Mixed = new M().wrap(1); show(r);", "1,x")]
    // What the call is given: a value, a literal that is built for its parameter, a function, a call.
    [InlineData("const r: Mixed = keep([1, 2]); show(r);", "1,2,x")]
    [InlineData("const n = [1, 2]; const r: Mixed = keep([...n]); show(r); console.log(n.length);", "1,2,x\n2")]
    [InlineData("const r: Mixed = build(2, i => i + 1); show(r);", "1,2,x")]
    [InlineData("function g<U>(u: U): (U | string)[] { return wrap(u); } show(g(1));", "1,x")]
    // The task of a literal.
    [InlineData("const p: Promise<P> = Promise.resolve({ a: 1 }); const r = await p; r.b = 'x'; console.log(r.a, r.b);", "1 x")]
    [InlineData("class A { n = 1; } class B extends A { k = 2; } const p = new Promise<A>(r => r(Promise.resolve(new B()))); console.log((await p).n);", "1")]
    public async Task ACallIsMadeAtItsDestination(string text, string expected)
    {
        var run = await Toolchain.RunLevel4Async(Functions + text);
        Assert.Equal("", run.StandardError);
        Assert.Equal(expected + "\n", run.StandardOutput);
    }

    // spec: CMP-HIL-005(2,6), CMP-HIL-006(1)
    [Theory]
    [InlineData("const r: P[] = wrap({ a: 1 }); r[0].b = 'x'; console.log(r[0].a, r[0].b);", "1 x", 3)]
    [InlineData("const r: P[] = wrap(yes ? { a: 1 } : { a: 2 }); r[0].b = 'x'; console.log(r[0].a, r[0].b);", "1 x", 3)]
    [InlineData("const r: { v: Mixed }[] = wrap({ v: [1] }); show(r[0].v);", "1,x", 1)]
    [InlineData("const r: Record<string, number>[] = wrap({ a: 1 }); r[0]['b'] = 2; console.log(Object.keys(r[0]).join());", "a,b", 2)]
    [InlineData("const r: P[] = build(2, i => ({ a: i })); r[1].b = 'x'; console.log(r[1].a, r[1].b);", "1 x", 3)]
    [InlineData("const r: Mixed[] = wrap(wrap(1)); show(r[0]);", "1,x", 1)]
    public async Task ACallWithUncheckedReadsNeedsBoundsAtLevelFour(string text, string expected, int reads)
    {
        var source = Functions + text;
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        Assert.Equal(reads, compilation.Diagnostics.Items.Length);
        Assert.All(compilation.Diagnostics.Items, error =>
        {
            Assert.Equal(Caldril.Diagnostics.DiagnosticRefusal.OutOfProfile, error.Refusal);
            Assert.Equal("An indexed read that assumes the position exists is not in Caldril at level 4. " +
                "Use items.at(index) and handle undefined before reading the item.", error.Message);
        });

        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal((0, "", expected + "\n"), (run.ExitCode, run.StandardError, run.StandardOutput));
    }

    [Theory]
    // `satisfies` compares and stores nothing.
    [InlineData("const r = wrap(1) satisfies Mixed; r.push(2); console.log(r[1] + 1);", "3")]
    [InlineData("const r = [1].map(x => x + 1) satisfies Mixed; r.push(2); console.log(r[1] + 1);", "3")]
    public async Task SatisfiesPreservesTheIndexedResult(string text, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, Functions + text);
        Assert.Equal("", run.StandardError);
        Assert.Equal(expected + "\n", run.StandardOutput);
    }

    // A wider view used only to read is allowed. A write must respect the original array.
    [Theory]
    [InlineData("const n = [1, 2]; const r: Mixed = keep(n); console.log(r === n, r.join());", "true 1,2")]
    [InlineData("function each<T>(a: T, f: (x: T) => void): T[] { f(a); return [a]; } const r: Mixed = each(1, (x: number) => { console.log(x); }); console.log(r.join());", "1\n1")]
    [InlineData("function only<T extends number>(a: T): T[] { return [a]; } const r: Mixed = only(1); console.log(r.join());", "1")]
    public async Task AReadDoesNotRequireTheWiderTypeArgument(string text, string expected)
    {
        var run = await Toolchain.RunLevel4Async(Functions + text);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task AWiderWriteThroughTheReturnedAliasIsRefused()
    {
        var result = await Toolchain.CompileAsync(Functions + "const n = [1, 2]; const r: Mixed = keep(n); r.push('s');");
        Assert.Null(result.Image);
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal(Caldril.Diagnostics.DiagnosticRefusal.OutOfProfile, error.Refusal);
        Assert.Equal("Writing or deleting a field through an incompatible type is not in Caldril at level 4. " +
            "The source type is 'number[]' and the destination is 'Mixed'. Write through the original type or make a separate copy.", error.Message);
    }

    // The language's type of the call stays `number[]`, and one that needs nothing else keeps it.
    [Theory]
    [InlineData("const r = wrap(1); r.push(2); console.log(r[0] + r[1]);", "3")]
    [InlineData("const r: number[] = pair(1, 2); console.log(r[0] + r[1]);", "3")]
    [InlineData("const r: number | string = keep([1])[0]; console.log(r);", "1")]
    public async Task ACallThatFitsIsLeftAlone(string text, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, Functions + text);
        Assert.Equal(expected + "\n", run.StandardOutput);
    }
}
