namespace Caldril.TypeScript.Frontend.Tests;

// A spread that TypeScript refuses has its error alone: what the checker gives in place of an element is not a value of type any.
public sealed class SpreadOfNeverTests
{
    [Theory]
    [InlineData("class C { static v: number[] | undefined = undefined; } C.v = undefined; if (C.v == null) {} else { console.log(Math.max(...(C.v ?? [3]))); }", "TS2488")]
    [InlineData("const n: number[] = []; const v = 5; n.push(...v);", "TS2488")]
    [InlineData("function f(v: never) { console.log(Math.max(...v)); }", "TS2488")]
    [InlineData("function g(...xs: number[]) { return xs.length; } const v = { a: 1 }; g(...v);", "TS2488")]
    [InlineData("function g(...xs: number[]) { return xs.length; } const v = 5; g(1, ...v, 2);", "TS2488")]
    [InlineData("class K { constructor(...xs: number[]) { console.log(xs.length); } } const v = 5; new K(...v);", "TS2488")]
    [InlineData("function g(...xs: (() => number)[]) { return xs.length; } const v = true; g(...v);", "TS2488")]
    [InlineData("function g(...xs: number[]) { return xs.length; } g(...missing);", "TS2304")]
    [InlineData("function g(...xs: number[]) { return xs.length; } function f(v: number[] | undefined) { g(...v); }", "TS2488")]
    [InlineData("function g<T>(...xs: T[]) { return xs.length; } const v = 5; g<number>(...v);", "TS2488")]
    [InlineData("const v = 5; const n: number[] = [...v];", "TS2488")]
    [InlineData("const v = 5; const n: { a: number[][] } = { a: [[1], ([...v])] };", "TS2488")]
    [InlineData("const v = 5; function g(xs: number[]) { return xs.length; } g([0, ...v]);", "TS2488")]
    [InlineData("function f(): number[] { const v = 5; return [...v]; }", "TS2488")]
    [InlineData("const v = 5; const a = [...v]; const n: number[] = a;", "TS2488")]
    [InlineData("const v = 5; const a = [...v]; const b = [0, ...a]; const n: number[] = b;", "TS2488")]
    [InlineData("function g(...xs: number[]) { return xs.length; } const v = 5; const a = [...v]; g(...a);", "TS2488")]
    [InlineData("function g(xs: number[]) { return xs.length; } const v = 5; let a = { b: [...v] }; g(a.b);", "TS2488")]
    [InlineData("const v = 5; const a = [...v]; const n: number = a[0]; for (const x of a) { const m: number = x; }", "TS2488")]
    [InlineData("const v = 5; const a = [...v]; const n: number[] = a.slice(1);", "TS2488")]
    [InlineData("function f() { const v = 5; const a = [...v]; return a; } const n: number[] = f();", "TS2488")]
    [InlineData("const n: number[] = []; const v = { a: 1 }; for (const x of v) n.push(x);", "TS2488")]
    [InlineData("const v = 5; const [x] = v; const n: number = x; const m: number[] = [x];", "TS2488")]
    public async Task ItsErrorStandsAlone(string source, string code)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        Assert.Equal(code, string.Join(" | ", compilation.Diagnostics.Items.Select(static item => item.ExternalCode is { Length: > 0 } given ? given : item.Message)));
    }

    // A real any is still refused.
    [Theory]
    [InlineData("function g(...xs: number[]) { return xs.length; } const v: any[] = [1]; g(...v);")]
    [InlineData("function g(...xs: number[]) { return xs.length; } function f(v: any) { g(...v); }")]
    [InlineData("function g(...xs: number[]) { return xs.length; } const v: any[] = [1]; g(...[...v]);")]
    public async Task ASpreadOfAnyIsStillRefused(string source)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal(Caldril.Diagnostics.DiagnosticRefusal.OutOfProfile, error.Refusal);
        Assert.Equal("Spreading unchecked elements into 'number' is not in Caldril at level 4. Check each element first and spread a typed copy.", error.Message);
    }
}
