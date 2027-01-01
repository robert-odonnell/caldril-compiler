using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class CircularAccessorTests
{
    // compiler/circularAccessorAnnotations.ts and circularGetAccessor.ts.
    // Profile §1 rule 4 includes unused annotations and type-only declarations.
    [Theory]
    [InlineData("declare class C { get foo(): typeof this.foo; }")]
    [InlineData("declare const c: { get foo(): typeof c.foo; };")]
    [InlineData("declare const c: { set foo(value: typeof c.foo); };")]
    [InlineData("type C = { get foo(): C['foo']; };")]
    [InlineData("type C = { set foo(value: C['foo']); };")]
    [InlineData("class C { get foo(): typeof this.foo { return 1; } }")]
    public async Task AnnotationCycleIsReportedOnceAtAccessorName(string text)
    {
        var source = new TypeScriptSourceFile("main.ts", text);
        var analysis = TypeScriptCompiler.Analyze([source]);
        var error = Assert.Single(analysis.Diagnostics.Items);
        Assert.Equal("TS2502", error.ExternalCode);
        Assert.Equal(text.IndexOf("foo", StringComparison.Ordinal), error.Span.Start);
        Assert.Equal("foo", text[error.Span.Start..error.Span.End]);
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "project", source.Path, [], (source.Path, source.Text));
        Assert.Null(result.Image);
        Assert.DoesNotContain(result.Diagnostics.Items, d => d.Message.Contains("Internal error", StringComparison.Ordinal));
        Assert.Equal(DiagnosticRefusal.None, Assert.Single(result.Diagnostics.Items, d => d.ExternalCode == "TS2502").Refusal);
    }

    [Theory]
    [InlineData("type C = { get foo(): string; set foo(value: C['foo']); };")]
    [InlineData("declare const c: { get foo(): string; set foo(value: typeof c.foo); };")]
    [InlineData("class C { get foo(): C { return this; } }")]
    public void ReadingAPreviouslyDeterminedTypeIsAllowed(string text)
    {
        Assert.Empty(TypeScriptCompiler.Analyze([new("main.ts", text)]).Diagnostics.Items);
    }
}
