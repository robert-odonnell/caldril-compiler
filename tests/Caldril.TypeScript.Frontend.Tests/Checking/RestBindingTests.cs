namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class RestBindingTests
{
    // compiler/{restUnion3,restInvalidArgumentType,catchClauseRestProperties}.ts.
    // Profile §1 rule 4 applies before any restriction on the pattern or source.
    [Theory]
    [InlineData("const { ...rest } = 1;")]
    [InlineData("function f(value: unknown) { const { ...rest } = value; }")]
    [InlineData("function f(value: null | undefined) { const { ...rest } = value; }")]
    [InlineData("try {} catch ({ ...rest }) {}")]
    public async Task InvalidObjectRestIsDiagnosedAtItsBinding(string text)
    {
        var source = new TypeScriptSourceFile("main.ts", text);
        var result = TypeScriptCompiler.Analyze([source]);
        var error = Assert.Single(result.Diagnostics.Items, d => d.ExternalCode == "TS2700");
        Assert.Equal("rest", text[error.Span.Start..error.Span.End]);
        var compiled = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "project", source.Path, [], (source.Path, source.Text));
        Assert.Null(compiled.Image);
        Assert.Single(compiled.Diagnostics.Items, d => d.ExternalCode == "TS2700");
    }

    [Theory]
    [InlineData("function f<T extends object>(data: T) { const { ...rest } = data; }")]
    [InlineData("const { x, ...rest } = { x: 1, y: 2 };")]
    [InlineData("const [head, ...rest] = [1, 2];")]
    [InlineData("declare const input: any; const { ...rest } = input;")]
    public void AValidRestBindingIsUnchanged(string text)
    {
        Assert.Empty(TypeScriptCompiler.Analyze([new("main.ts", text)]).Diagnostics.Items);
    }
}
