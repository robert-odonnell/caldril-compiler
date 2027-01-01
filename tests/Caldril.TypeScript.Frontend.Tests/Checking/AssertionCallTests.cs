namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class AssertionCallTests
{
    [Theory]
    [InlineData("const f: typeof check = check; f(2);")]
    [InlineData("(check)(2);")]
    [InlineData("const f = check; f?.(2);")]
    [InlineData("const f = check; const z = f(2);")]
    [InlineData("class C { test(x: number): asserts x is 1 {} } const c: C = new C(); c.test(2);")]
    public async Task ValidCallsStillCompile(string use)
    {
        var text = "function check(x: number): asserts x is 1 {} " + use;
        var file = new TypeScriptSourceFile("main.ts", text);
        Assert.Empty(TypeScriptCompiler.Analyze([file]).Diagnostics.Items);
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, text);
        Assert.Empty(result.Diagnostics.Items);
        Assert.NotNull(result.Image);
    }

    [Fact]
    public void RelatedInformationPointsToTheInferredReceiver()
    {
        const string text = "class C { check(x: number): asserts x is 1 {} } const c = new C(); c.check(2);";
        var file = new TypeScriptSourceFile("main.ts", text);
        var error = Assert.Single(TypeScriptCompiler.Analyze([file]).Diagnostics.Items);
        Assert.Equal("TS2775", error.ExternalCode);
        Assert.Equal("c.check", text[error.Span.Start..error.Span.End]);
        var note = Assert.Single(error.Notes);
        Assert.Equal("c", text[note.Span.Start..note.Span.End]);
        Assert.Equal("'c' needs an explicit type annotation.", note.Message);
    }
}
