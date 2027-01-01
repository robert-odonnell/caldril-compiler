using System.Text.Json;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed partial class NativeSafetyTests
{
    // grammarchecks.go checkGrammarAsyncModifier. "async" can name a
    // field. Only the modifier on the second declaration is an error.
    [Theory]
    [InlineData("")]
    [InlineData("static ")]
    public async Task IllegalAsyncFieldModifierKeepsTheCheckerDiagnostic(string prefix)
    {
        var text = $"class A {{ {prefix}async = 1; {prefix}async x = 1; }}";
        var start = text.LastIndexOf("async", StringComparison.Ordinal);
        var analysis = TypeScriptCompiler.Analyze([new("main.ts", text)]);
        var error = Assert.Single(analysis.Diagnostics.Items);
        Assert.Equal("TS1042", error.ExternalCode);
        Assert.Equal((start, start + 5), (error.Span.Start, error.Span.End));

        var report = await CompileAsync(JsonSerializer.Serialize(new { files = new[] { new { path = "main.ts", text } } }));
        Assert.False(report.EnteredLowering);
        var diagnostic = Assert.Single(report.Diagnostics);
        Assert.Equal(error.ExternalCode, diagnostic.TsCode);
        Assert.Equal(error.Message, diagnostic.Message);
        Assert.Equal((error.Span.Start, error.Span.End), (diagnostic.Start, diagnostic.End));
    }
}
