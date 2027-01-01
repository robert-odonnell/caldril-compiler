using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class PatternCapabilityTests
{
    // CMP-SOURCE-006. Each reduced example passes TypeScript checking.
    // The same operation must be refused on inspection and compilation.
    [Theory]
    [InlineData("const text = {} as string;", "{} as string", "Asserting a primitive type without a check")]
    [InlineData("function f<T extends { a: number }>(v: T) { const c = { ...v, get b() { return 1; } }; }", "{ ...v, get b() { return 1; } }", "Declaring getters or setters in object literals")]
    [InlineData("function f<T extends { a: number }>(v: T) { const { a, ...rest } = v; }", "...rest", "Copying properties missing from the declared type")]
    public async Task UnsupportedRepresentationsNeverReachLowering(string text, string site, string message)
    {
        var source = new TypeScriptSourceFile("main.ts", text);
        Assert.Empty(TypeScriptCompiler.Analyze([source]).Diagnostics.Items);
        foreach (var metadataOnly in new[] { true, false })
        {
            var result = await Toolchain.CompileWithRuntimeAsync(new("project", [source], source.Path, []), metadataOnly: metadataOnly);
            Assert.Null(result.Image);
            var error = Assert.Single(result.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile &&
                d.Message.StartsWith(message + " is not in Caldril at level 4.", StringComparison.Ordinal));
            Assert.Equal(site, text[error.Span.Start..error.Span.End]);
            Assert.Contains(message, error.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(result.Diagnostics.Items, d => d.Message.Contains("Internal error", StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData("function f(): Math { throw new Error(); }")]
    [InlineData("const { n } = { n: 1 }; const read = () => n;")]
    [InlineData("const { n, read }: { n: number, read: () => void } = { n: 1, read: () => { n; } }; function test() { return n; }")]
    [InlineData("class A { static n = 0; f() { A.n = 1; } }")]
    [InlineData("class A { n = 0; f() { ({ x: this.n } = { x: 1 }); } }")]
    [InlineData("const source = { a: 1, b: 2 }; const { a, ...rest } = source; const copy = { ...rest };", true)]
    [InlineData("for (const [key, value] of new Map([[1, true]])) {}")]
    [InlineData("function f(v: unknown): string { return v as string; }", true)]
    public async Task ExistingSupportedRepresentationsStillCompile(string text, bool needsRuntimeCheck = false)
    {
        var result = needsRuntimeCheck ? await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, text)
            : await Toolchain.CompileAsync(text);
        Assert.False(result.Diagnostics.HasErrors, TypeScriptProjects.Describe(result));
        Assert.NotNull(result.Image);
    }

    // A value a pattern takes apart, a default in it, and a statement of a namespace are checked as any other
    // value is. D inherits x from B, independently of its type parameter.
    [Theory]
    [InlineData("const [a] = [f(d)];")]
    [InlineData("const { a: { b } } = { a: { b: f(d) } };")]
    [InlineData("const [a = f(d)] = [undefined];")]
    [InlineData("function g({ a = f(d) }: { a?: number }): void { }")]
    [InlineData("for (const [i = f(d)] of [[1]]) { }")]
    [InlineData("const { a }: { a: B<unknown> } = { a: d };")]
    [InlineData("const t = { a: d }; const { a }: { a: B<unknown> } = t;")]
    [InlineData("function g({ a = d }: { a?: B<unknown> }): void { }")]
    [InlineData("const { a: [b = d] }: { a: B<unknown>[] } = { a: [] };")]
    [InlineData("namespace N { export const a = f(d); }")]
    [InlineData("namespace N.M { if (f(d) > 0) { console.log(1); } }")]
    public async Task AValueInAPatternOrANamespaceIsChecked(string text)
    {
        const string classes = "class B<T> { x = 1; } class D<U> extends B<U> { } function f<W>(b: B<W>): number { return b.x; } const d = new D<string>();\n";
        var result = await Toolchain.CompileWithRuntimeAsync(new("project", [new("main.ts", classes + text)], "main.ts", []));
        Assert.Empty(result.Diagnostics.Items);
        Assert.NotNull(result.Image);
    }
}
