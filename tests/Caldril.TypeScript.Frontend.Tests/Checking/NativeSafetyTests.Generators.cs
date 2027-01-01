using System.Text.Json;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed partial class NativeSafetyTests
{
    // conformance/generators/generatorYieldContextualType.ts.
    // For a mixed protocol the checker reads next() from
    // the union. Caldril's next() can finish with undefined even when the
    // generator explicitly returns a string.
    [Theory]
    [InlineData("Generator<number, T, unknown> | AsyncGenerator<number, T, unknown>", true)]
    [InlineData("Generator<number, T | undefined, unknown> | AsyncGenerator<number, T | undefined, unknown>", false)]
    [InlineData("Iterable<number> & Iterator<string>", true)]
    [InlineData("Iterable<number> & Iterator<number>", false)]
    public async Task GeneratorInstantiationMustSatisfyTheDeclaredReturnType(string protocol, bool incompatible)
    {
        const string annotation = "Result<string>";
        var text = $$"""
            type Result<T> = {{protocol}};
            function* steps(): {{annotation}} { yield 1; return "done"; }
            """;
        var analysis = TypeScriptCompiler.Analyze([new("main.ts", text)]);
        var result = await CompileAsync(JsonSerializer.Serialize(new { files = new[] { new { path = "main.ts", text } } }));
        if (!incompatible)
        {
            Assert.Empty(analysis.Diagnostics.Items);
            Assert.Empty(result.CheckerErrors!);
            return;
        }

        var start = text.IndexOf(annotation, StringComparison.Ordinal);
        var end = start + annotation.Length;
        var error = Assert.Single(analysis.Diagnostics.Items);
        Assert.Equal("TS2322", error.ExternalCode);
        Assert.Equal((start, end), (error.Span.Start, error.Span.End));
        // The standard Generator declaration returns T on completion. Only the
        // analysis library adds undefined to the mixed protocol's result here.
        if (protocol.StartsWith("Generator<", StringComparison.Ordinal))
        {
            Assert.Empty(result.CheckerErrors!);
            Assert.DoesNotContain(result.Diagnostics, d => d.TsCode == "TS2322");
            return;
        }
        Assert.Contains(result.CheckerErrors!, row => row.SequenceEqual(new object[] { "main.ts", 2322, start, end }));
        Assert.Contains(result.Diagnostics, d => d.TsCode == "TS2322" && d.Start == start && d.End == end);
        Assert.False(result.EnteredLowering);
    }
}
