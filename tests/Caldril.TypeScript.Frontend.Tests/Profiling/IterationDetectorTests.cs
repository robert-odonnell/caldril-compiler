using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests.Profiling;

// § marks the start of each diagnostic.
public sealed class IterationDetectorTests
{
    [Theory]
    [InlineData("const a = [1,\u00a7 , 3];", "An omitted array element is not in Caldril at level 4. Use a dense list with a presence tag or store the present indices separately.")]
    [InlineData("const s: number[] = [3]; const a = \u00a7new Array<number>(...s);", "An array operation that can leave a hole is not in Caldril at level 4. Initialize every item. Use push to append or write an existing index.")]
    [InlineData("const t: [number, string?] = [1]; \u00a7t.reverse();", "Array.reverse on a tuple with incompatible position types is not in Caldril at level 4. Use toReversed() to make a copy.")]
    [InlineData("const o = { a: 1, m(): number { return 1; } }; const { a, \u00a7...r } = o;", "Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.")]
    [InlineData("const { \u00a7toFixed } = 5;", "Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.")]
    [InlineData("interface A { k: \"a\"; go(): number } interface B { k: \"b\"; go: number } function f(x: A | B): void { const { \u00a7go } = x; }", "Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.")]
    [InlineData("function f(x: Iterable<number> | Iterable<string>): void { const [\u00a7a] = x; console.log(a); }", "Destructuring an item that might be absent is not in Caldril at level 4. Give the binding a default value, as in const [first = 0] = items.")]
    public async Task ARefusalIsReportedAtItsPlace(string marked, string message)
    {
        var place = marked.IndexOf('§');
        var result = await Toolchain.CompileAsync(marked.Replace("§", "", StringComparison.Ordinal));
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, item => item.Refusal == DiagnosticRefusal.OutOfProfile &&
            item.Span.Start == place && item.Message == message);
    }

    [Fact]
    public async Task AnArrayLikeSourceForSetIsNotBuiltYet()
    {
        const string source = "const b = new Uint8Array(1); b.set({ length: 1, 1: 3 });";
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal(DiagnosticRefusal.NotBuiltYet, error.Refusal);
        Assert.Equal("b.set({ length: 1, 1: 3 })", source[error.Span.Start..error.Span.End]);
        Assert.Contains("cannot yet compile typed array set from another iterable", error.Message);
    }

    [Theory]
    [InlineData("const a = [1].filter((x): x is never => false); console.log(a.length);", "0")]
    [InlineData("function f(k: 'a' | 'b', d: { a: number; b: number }): void { const { [k]: v = 1 } = d; console.log(v); } f('b',{a:1,b:2});", "2")]
    [InlineData("function f(k: 'a' | 'b', d: { a: number; b: number }): void { let v = 0; ({ [k]: v = 1 } = d); console.log(v); } f('b',{a:1,b:2});", "2")]
    [InlineData("interface I { m<T extends { a: number; b: number }>(a: T): T } const t: I = { m<U extends { a: unknown }>(a: U): U { return a; } }; console.log(t.m({a:2,b:1}).a);", "2")]
    [InlineData("const b = Uint8Array.from({ length: 3 }, (_, i) => i); console.log(b.join());", "0,1,2")]
    [InlineData("const b = new Uint8Array({ length: 1, 1: 3 }); console.log(b.join());", "0")]
    [InlineData("const b = Uint8Array.from({ length: 1, 1: 3 }); console.log(b.join());", "0")]
    [InlineData("function f(x: Iterable<number> | Iterable<string>): number { return [...x].length; } console.log(f([1]),f([\"x\"]));", "1 1")]
    [InlineData("function f(x: Iterable<number> | Iterable<string>): void { for (const item of x) console.log(item); } f([1]); f([\"x\"]);", "1\nx")]
    [InlineData("async function f(): Promise<void> { for await (const x of new Uint8Array(1)) { console.log(x); } } await f();", "0")]
    [InlineData("function* g(): Generator<number, void, number> { yield 1; } const s: [number] = [1]; console.log(g().next(...s).value);", "1")]
    [InlineData("class A { *[Symbol.asyncIterator](): Generator<number> { yield 1; } } async function f(): Promise<void> { for await (const x of new A()) { console.log(x); } } await f();", "1")]
    [InlineData("class A { *[Symbol.iterator](): Generator<{ (): void; x: number }> { } } for (const x of new A()) { } console.log(\"done\");", "done")]
    [InlineData("type Shape = { a: number; b: string }; const m = new Map<string, Shape>(); m.set('x', {a:1,b:'y'}); for (const [a, b, ,] of m) console.log(a,b.b);", "x y")]
    public async Task AnAcceptedIterationProducesTheExpectedValues(string source, string expected)
    {
        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }
}
