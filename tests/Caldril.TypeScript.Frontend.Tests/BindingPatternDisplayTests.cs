namespace Caldril.TypeScript.Frontend.Tests;

public sealed class BindingPatternDisplayTests
{
    // The native printer preserves list punctuation when it clones a parameter binding.
    [Theory]
    [InlineData("{ x, y, /*last*/ }", "{ x, y, }")]
    [InlineData("{ x, y }", "{ x, y }")]
    [InlineData("{ pair: [a, b,], }", "{ pair: [a, b,], }")]
    [InlineData("{ pair: [, b] }", "{ pair: [, b] }")]
    public void DestructuredSignatureKeepsTrailingCommas(string pattern, string expected)
    {
        var text = $$"""
            interface Input { x: number; y: number; pair: [number, number] }
            function inspect({{pattern}}: Input) { }
            """;
        var analysis = TypeScriptCompiler.Analyze([new("a.ts", text)]);
        Assert.Empty(analysis.Diagnostics.Items);
        Assert.Equal($"({expected}: Input) => void",
            analysis.TypeAt("a.ts", text.IndexOf("inspect", StringComparison.Ordinal))?.Display);
    }
}
