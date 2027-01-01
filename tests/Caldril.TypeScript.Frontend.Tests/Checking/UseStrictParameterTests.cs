namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class UseStrictParameterTests
{
    // compiler/parameterInitializerBeforeDestructuringEmit.ts under the profile's ES2026 target.
    [Theory]
    [InlineData("function f({ x = 1 }: { x?: number } = {}) { \"use strict\"; }", "{ x = 1 }: { x?: number } = {}")]
    [InlineData("class C { constructor({ x = 1 }: { x?: number } = {}) { \"use strict\"; } }", "{ x = 1 }: { x?: number } = {}")]
    [InlineData("const f = function (x = 1) { \"use strict\"; };", "x = 1")]
    [InlineData("const f = (...xs: number[]) => { \"use strict\"; };", "...xs: number[]")]
    [InlineData("const o = { f([x]: number[]) { \"use strict\"; } };", "[x]: number[]")]
    [InlineData("class C { set value({ x }: { x: number }) { \"use strict\"; } }", "{ x }: { x: number }")]
    public void EachNonSimpleParameterAndTheDirectiveAreReportedOnce(string text, string parameter)
    {
        var analysis = TypeScriptCompiler.Analyze([new("main.ts", text)]);
        Assert.Equal([("TS1346", parameter), ("TS1347", "\"use strict\";")],
            analysis.Diagnostics.Items.Select(d => (d.ExternalCode ?? "", text[d.Span.Start..d.Span.End])));
    }

    [Fact]
    public void OnlyTheFirstStrictDirectiveAndNonSimpleParametersAreReported()
    {
        const string text = """
            function f(a: number, b = 1, { c }: { c: number }, ...rest: number[]) {
                "custom";
                /* comment */ 'use strict';
                "use strict";
            }
            """;
        var analysis = TypeScriptCompiler.Analyze([new("main.ts", text)]);
        Assert.Equal([("TS1346", "b = 1"), ("TS1346", "{ c }: { c: number }"),
                      ("TS1346", "...rest: number[]"), ("TS1347", "'use strict';")],
            analysis.Diagnostics.Items.Select(d => (d.ExternalCode ?? "", text[d.Span.Start..d.Span.End])));
    }

    [Theory]
    [InlineData("function f(x?: number) { 'use strict'; }")]
    [InlineData("function f(x = 1) { 'use\\x20strict'; }")]
    [InlineData("function f(x = 1) { ('use strict'); }")]
    [InlineData("function f(x = 1) { `use strict`; }")]
    [InlineData("function f(x = 1) { const a = 1; 'use strict'; }")]
    [InlineData("const f = (x = 1) => 'use strict';")]
    [InlineData("'use strict'; function f(x = 1) {}")]
    public void SimpleParametersAndOtherStringsRemainLegal(string text) =>
        Assert.Empty(TypeScriptCompiler.Analyze([new("main.ts", text)]).Diagnostics.Items);

    [Theory]
    [InlineData("ES2015", false)]
    [InlineData("ES2016", true)]
    public void TargetControlsTheGrammarCheck(string target, bool rejected)
    {
        const string text = "function f(x = 1) { 'use strict'; }";
        var result = NativeProgramTests.Check(new { target, noLib = true }, ("/main.ts", text));
        var codes = result.GetProperty("diagnostics").EnumerateArray()
            .Where(row => row[0].GetString() == "/main.ts").Select(row => row[1].GetInt32());
        if (rejected)
            Assert.Equal([1346, 1347], codes);
        else
            Assert.Empty(codes);
    }

    [Fact]
    public void AParameterGrammarErrorPreventsCascadingDirectiveErrors()
    {
        const string text = "function f(x?: number = 1) { 'use strict'; }";
        var result = TypeScriptCompiler.Analyze([new("main.ts", text)]);
        Assert.Contains(result.Diagnostics.Items, d => d.ExternalCode == "TS1015");
        Assert.DoesNotContain(result.Diagnostics.Items, d => d.ExternalCode is "TS1346" or "TS1347");
    }

    // TypeScript profile §1, rule 4. Even an unused function with a TypeScript error prevents emission.
    [Fact]
    public async Task InvalidDirectivePreventsAProjectImage()
    {
        var source = new TypeScriptSourceFile("main.ts", "function f(x: number = 1): number { 'use strict'; return x; }");
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "project", source.Path, [], (source.Path, source.Text));
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.ExternalCode == "TS1346");
        Assert.Contains(result.Diagnostics.Items, d => d.ExternalCode == "TS1347");
    }
}
