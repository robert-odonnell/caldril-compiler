using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

// Pinned instanceofOperatorWithRHSHasSymbolHasInstance and
// instanceofOperatorWithInvalidOperands.es2015. Only the analysis input
// augments the bundled SymbolConstructor with this well-known symbol.
public sealed class HasInstanceTests
{
    private const string Ambient = "interface SymbolConstructor { readonly hasInstance: unique symbol; }";

    private static TypeScriptAnalysis Analyze(string source) =>
        TypeScriptCompiler.Analyze([new("protocol.d.ts", Ambient), new("test.ts", source)]);

    [Theory]
    [InlineData("""
        [Symbol.hasInstance](value: Point | Line): value is Point;
        [Symbol.hasInstance](value: unknown): boolean;
        """)]
    [InlineData("""
        readonly shape: Point;
        [Symbol.hasInstance]<T>(this: { shape: T }, value: unknown): value is T;
        """)]
    public void SelectedOverloadOrInferredReceiverDeterminesThePredicate(string members)
    {
        var source = $$"""
            interface Point { x: number }
            interface Line { length: string }
            declare const matcher: { {{members}} };
            declare const obj: Point | Line;
            if (obj instanceof matcher) {
                const yes = obj.x;
            } else {
                const no = obj.length;
            }
            """;
        var analysis = Analyze(source);
        Assert.False(analysis.Diagnostics.HasErrors, string.Join("\n", analysis.Diagnostics.Items));
        Assert.Equal("Point", analysis.TypeAt("test.ts", source.IndexOf("obj.x", StringComparison.Ordinal))?.Display);
        Assert.Equal("Line", analysis.TypeAt("test.ts", source.IndexOf("obj.length", StringComparison.Ordinal))?.Display);
    }

    [Fact]
    public void ChecksTheLeftArgumentAndBooleanReturnOnTheirOwnOperands()
    {
        const string source = """
            declare const constrained: { [Symbol.hasInstance](value: { x: number }): boolean };
            declare const invalid: { [Symbol.hasInstance](value: unknown): number };
            declare const obj: { y: string };
            obj instanceof constrained;
            obj instanceof invalid;
            """;
        var errors = Analyze(source).Diagnostics.Items;
        var left = Assert.Single(errors, d => d.ExternalCode == "TS2860");
        Assert.Equal(source.IndexOf("obj instanceof", StringComparison.Ordinal), left.Span.Start);
        var right = Assert.Single(errors, d => d.ExternalCode == "TS2861");
        Assert.Equal(source.LastIndexOf("invalid", StringComparison.Ordinal), right.Span.Start);
        Assert.All(errors, d => Assert.Equal(DiagnosticRefusal.None, d.Refusal));
    }

    [Fact]
    public async Task TheClassHookDeterminesInstanceMembership()
    {
        const string source = """
            class Point { static [Symbol.hasInstance](v: unknown): boolean { return true; } }
            const yes = {} instanceof Point;
            """;
        var analysis = Analyze(source);
        Assert.False(analysis.Diagnostics.HasErrors, string.Join("\n", analysis.Diagnostics.Items));
        var run = await Toolchain.CompileAndRunAsync(source + " console.log(yes);");
        Assert.Equal((0, "true\n"), (run.ExitCode, run.StandardOutput));
    }
}
