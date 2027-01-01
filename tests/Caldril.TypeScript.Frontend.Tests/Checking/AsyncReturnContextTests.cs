namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class AsyncReturnContextTests
{
    [Theory]
    [InlineData("return { x: 'x' };")]
    [InlineData("return Promise.resolve<{x:'x'}>({x:'x'});")]
    [InlineData("const p: Promise<{x:'x'}> = Promise.resolve({x:'x'}); return p;")]
    [InlineData("return await Promise.resolve<{x:'x'}>({x:'x'});")]
    public async Task DirectAndExplicitlyTypedValuesRetainTheirType(string body)
    {
        var text = $"async function f(): Promise<{{ x: 'x' }}> {{ {body} }}";
        Assert.Empty(TypeScriptCompiler.Analyze([new("main.ts", text)]).Diagnostics.Items);
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "program", "main.ts", [], ("main.ts", text));
        Assert.Empty(result.Diagnostics.Items);
        Assert.NotNull(result.Image);
    }

    // spec: TS-TOKEN-006(11)
    [Theory]
    [InlineData("String(s)")]
    [InlineData("String.raw`${s}`")]
    public async Task ExplicitSymbolConversionsHaveNoImplicitConversionError(string expression)
    {
        var text = $"function f(s: symbol) {{ return {expression}; }}";
        Assert.Empty(TypeScriptCompiler.Analyze([new("main.ts", text)]).Diagnostics.Items);
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "program", "main.ts", [], ("main.ts", text));
        Assert.Empty(result.Diagnostics.Items);
        Assert.NotNull(result.Image);
    }

    [Fact]
    public void ATagReceivesTheOriginalSymbol()
    {
        const string text = "function tag(parts: TemplateStringsArray, x: symbol) { return x; } function f(s: symbol) { return tag`${s}`; }";
        Assert.Empty(TypeScriptCompiler.Analyze([new("main.ts", text)]).Diagnostics.Items);
    }
}
