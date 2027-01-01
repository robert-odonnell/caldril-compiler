namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class DestructuringLiteralDiagnosticTests
{
    // conformance/es6/destructuring/missingAndExcessProperties.ts
    [Theory]
    [InlineData("const { x: value } = { x: 1, extra: 2 };")]
    [InlineData("let value: number; ({ x: value } = { x: 1, extra: 2 });")]
    [InlineData("const { a: { x } } = { a: { x: 1, extra: 2 } };")]
    public void AnExcessPropertyIsLocatedAtItsName(string text)
    {
        var error = Assert.Single(TypeScriptCompiler.Analyze([new("main.ts", text)]).Diagnostics.Items);
        Assert.Equal("TS2353", error.ExternalCode);
        Assert.Equal("extra", text[error.Span.Start..error.Span.End]);
    }

    [Theory]
    [InlineData("const { x, ...rest } = { x: 1, extra: 2 };")]
    [InlineData("const {} = { x: 1, extra: 2 };")]
    [InlineData("const source = { x: 1, extra: 2 }; const { x } = source;")]
    [InlineData("declare const k: 'x' | 'extra'; const { [k]: value } = { x: 1, extra: 2 };")]
    public void APatternOnlyRestrictsFreshLiteralsWithKnownKeys(string text)
    {
        Assert.Empty(TypeScriptCompiler.Analyze([new("main.ts", text)]).Diagnostics.Items);
    }

    // compiler/destructuringWithLiteralInitializers2.ts
    [Theory]
    [InlineData("function f([x, y] = [1, 2]) {}")]
    [InlineData("function f([x, y = 2] = [1]) {}")]
    [InlineData("function f([x, ...rest] = [1]) {}")]
    [InlineData("function f([x, y]: [number, number?] = [1]) {}")]
    public void TuplePaddingRespectsDefaultsAndRestBindings(string text)
    {
        Assert.Empty(TypeScriptCompiler.Analyze([new("main.ts", text)]).Diagnostics.Items);
    }
}
