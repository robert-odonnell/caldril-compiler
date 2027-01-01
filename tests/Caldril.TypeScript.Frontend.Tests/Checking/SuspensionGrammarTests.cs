namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class SuspensionGrammarTests
{
    // TypeScript profile §1, rule 4. A TypeScript error anywhere refuses the program.
    // yieldStringLiteral, YieldExpression16_es6 and YieldExpression20_es6.
    [Theory]
    [InlineData("function yieldString() {\n    yield 'literal';\n}\n", 29)]
    [InlineData("function* foo() {\n  function bar() {\n    yield foo;\n  }\n}", 41)]
    [InlineData("function* test() {\n  return () => ({\n    b: yield 2, // error\n  });\n}", 44)]
    public async Task YieldOutsideTheCurrentGeneratorCannotReachLowering(string text, int start)
    {
        var source = new TypeScriptSourceFile("main.ts", text);
        var analysis = TypeScriptCompiler.Analyze([source]);
        var error = Assert.Single(analysis.Diagnostics.Items, d => d.ExternalCode == "TS1163");
        Assert.Equal((start, start + 5), (error.Span.Start, error.Span.End));
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "project", source.Path, [], (source.Path, source.Text));
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.ExternalCode == "TS1163" && d.Span.Start == start);
        Assert.DoesNotContain(result.Diagnostics.Items, d => d.Message.Contains("Internal error", StringComparison.Ordinal));
    }

    [Fact]
    public void AGeneratorBodyAllowsYieldAndAnInvalidContextStillChecksItsOperand()
    {
        var result = TypeScriptCompiler.Analyze([new("main.ts",
            "function* g() { yield 1; } function f() { yield missing; }")]);
        Assert.Single(result.Diagnostics.Items, d => d.ExternalCode == "TS1163");
        Assert.Contains(result.Diagnostics.Items, d => d.ExternalCode == "TS2304");
    }

    [Theory]
    [InlineData("function* f(x = yield 1) {}", "TS2523")]
    [InlineData("async function f(x = await 1) {}", "TS2524")]
    [InlineData("function f() { await 1; }", "TS1308")]
    [InlineData("class C { static { await 1; } }", "TS18037")]
    [InlineData("await 1;", "TS1375")]
    [InlineData("for await (const x of []) {}", "TS1431")]
    public void GrammarChecksUseTheImmediateContainer(string text, string code)
    {
        var analysis = TypeScriptCompiler.Analyze([new("main.ts", text)], AnalysisFixtures.Scripts);
        Assert.Contains(analysis.Diagnostics.Items, d => d.ExternalCode == code);
    }

    private const string TopLevel = "for await (const x of []) {}\nawait Promise.resolve();\n\nexport {};\n";

    [Theory]
    [InlineData("Preserve", "ES2016")]
    [InlineData("ESNext", "ES2015")]
    [InlineData("CommonJS", "ESNext")]
    [InlineData("ES2020", "ES2022")]
    public void TopLevelAwaitNeedsBothModuleAndTargetSupport(string module, string target) =>
        Assert.Equal([(1432, 4, 9), (1378, 29, 34)], AwaitErrors(module, target));

    [Theory]
    [InlineData("Preserve", "ES2017")]
    [InlineData("ES2022", "ES2022")]
    [InlineData("System", "ES2017")]
    [InlineData("ESNext", "ESNext")]
    public void SupportedTargetsAllowBothForms(string module, string target) =>
        Assert.Empty(AwaitErrors(module, target));

    [Fact]
    public void NodeFormatsFollowTheFileExtension()
    {
        Assert.Empty(AwaitErrors("NodeNext", "ES2022", "/index.mts"));
        Assert.Equal([(1309, 4, 9), (1309, 29, 34)], AwaitErrors("NodeNext", "ES2022", "/index.cts"));
    }

    private static IEnumerable<(int Code, int Start, int End)> AwaitErrors(string module, string target, string path = "/index.ts")
    {
        var result = NativeProgramTests.Check(new { noLib = true, module, target }, (path, TopLevel));
        Assert.Empty(result.GetProperty("syntax").EnumerateArray());
        return result.GetProperty("diagnostics").EnumerateArray()
            .Where(row => row[1].GetInt32() is 1378 or 1432 or 1309 or 1375 or 1431 or 1308 or 1103)
            .Select(row => (row[1].GetInt32(), row[2].GetInt32(), row[3].GetInt32()));
    }
}
