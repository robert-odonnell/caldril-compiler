using Caldril.Core;
using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class DiagnosticOrderTests
{
    // spec: CMP-SOURCE-006(5)
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InputOrderPrecedesPositionAndPassOrder(bool inspect)
    {
        var result = TypeScriptCompiler.CompileProject(new("ordering", [
            new("z.ts", "const await = 1;\nconst n: number = 'oops';"),
            new("a.ts", "const m: string = 1;\nconst await = 1;"),
        ], "a.ts", []) { RuntimeLibrary = await Toolchain.RuntimeLibraryAsync() }, metadataOnly: inspect);
        Assert.Null(result.Image);
        var items = result.Diagnostics.Items;
        Assert.Equal([1, 1, 2, 2], items.Select(d => d.Span.Source.Value));
        Assert.Equal(["TS1262", "TS2322", "TS2322", "TS1262"], items.Select(d => d.ExternalCode));
        Assert.True(items[0].Span.Start < items[1].Span.Start);
        Assert.True(items[2].Span.Start < items[3].Span.Start);
    }

    // spec: CMP-SOURCE-006(5)
    [Fact]
    public void TiesAreStableAndMissingSpansFollowSourceDiagnostics()
    {
        static Diagnostic Error(SourceSpan span, string text) =>
            Diagnostic.Error(DiagnosticCode.HirLoweringError, span, text);
        var at = new SourceSpan(new SourceId(1), 0, 1);
        var result = TypeScriptCompiler.InSourceOrder(new([
            Error(SourceSpan.None, "global"), Error(at, "first"), Error(at, "second"),
        ], 3, true) { SuppressedErrorCount = 1 });
        Assert.Equal(["first", "second", "global"], result.Items.Select(d => d.Message));
        Assert.True(result.IsTruncated);
        Assert.Equal(1, result.SuppressedErrorCount);
    }
}
