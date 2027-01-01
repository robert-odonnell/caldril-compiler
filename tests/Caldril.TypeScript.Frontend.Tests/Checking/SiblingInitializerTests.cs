namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class SiblingInitializerTests
{
    // Pinned conformance/es6/destructuring: destructuringArrayBindingPatternAndAssignment5SiblingInitializer
    // and destructuringObjectBindingPatternAndAssignment9SiblingInitializer.
    [Theory]
    [InlineData("const [first, second = first] = [1];", "number", "number")]
    [InlineData("const [first, second = 1 + first] = [1];", "number", "number")]
    [InlineData("const { first, second = first } = { first: 'hi' };", "string", "string")]
    [InlineData("const { first, second = first + '!' } = { first: 'hi' };", "string", "string")]
    [InlineData("const [first, second = first] = ['hi', 1];", "string", "string | number")]
    [InlineData("const { first, second = first + '!' } = { first: 'hi', second: 1 };", "string", "string | number")]
    [InlineData("const { pair: [first, second = first] } = { pair: [2] };", "number", "number")]
    public void DefaultsReadTheActualEarlierBinding(string source, string firstType, string secondType)
    {
        var analysis = TypeScriptCompiler.Analyze([new("main.ts", source)]);
        Assert.Empty(analysis.Diagnostics.Items);
        TypeScriptTypeInfo? At(int offset) => analysis.TypeAt("main.ts", offset);
        Assert.Equal(new TypeScriptTypeInfo(firstType, false), At(source.IndexOf("first", StringComparison.Ordinal)));
        var second = source.IndexOf("second", StringComparison.Ordinal);
        Assert.Equal(new TypeScriptTypeInfo(secondType, false), At(second));
        Assert.Equal(new TypeScriptTypeInfo(firstType, false), At(source.IndexOf("first", second, StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("declare const pair: [number, number] | undefined; const [a, b = a] = pair ?? [];")]
    [InlineData("declare const pair: { a?: number, b?: number } | undefined; const { a, b = a } = pair ?? {};")]
    public void OptionalSourcesPreserveUndefined(string source)
    {
        var analysis = TypeScriptCompiler.Analyze([new("main.ts", source)]);
        Assert.Empty(analysis.Diagnostics.Items);
        var second = source.IndexOf("b = a", StringComparison.Ordinal);
        var expected = new TypeScriptTypeInfo("number | undefined", false);
        Assert.Equal(expected, analysis.TypeAt("main.ts", second));
        Assert.Equal(expected, analysis.TypeAt("main.ts", second + "b = ".Length));
    }

    [Theory]
    [InlineData("const [x = x] = [];")]
    [InlineData("const { x = x } = {};")]
    [InlineData("const [x] = [x];")]
    [InlineData("const { x } = { x };")]
    public void ActualSelfReferencesStillReportCircularInference(string source)
    {
        var analysis = TypeScriptCompiler.Analyze([new("main.ts", source)]);
        var cycle = Assert.Single(analysis.Diagnostics.Items, d => d.ExternalCode == "TS7022");
        Assert.Equal(source.IndexOf('x'), cycle.Span.Start);
        Assert.Equal(1, cycle.Span.Length);
    }
}
