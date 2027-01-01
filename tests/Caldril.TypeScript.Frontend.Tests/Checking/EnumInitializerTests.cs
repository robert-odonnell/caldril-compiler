namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class EnumInitializerTests
{
    [Theory]
    [InlineData("enum E { 0 = 1 }", "TS2452", "0")]
    [InlineData("enum E { [1 + 1] = 1 }", "TS1164", "[1 + 1]")]
    [InlineData("const enum E { A = \"foo\".length }", "TS2474", "\"foo\".length")]
    [InlineData("enum E { A = \"foo\", B }", "TS1061", "B")]
    [InlineData("declare enum E { A = \"foo\".length }", "TS1066", "\"foo\".length")]
    [InlineData("enum E { A = true }", "TS18033", "true")]
    [InlineData("enum E { A = E.A }", "TS2565", "E.A")]
    public void AnalysisReportsTheOffendingNameOrInitializer(string text, string code, string span)
    {
        var analysis = TypeScriptCompiler.Analyze([new("main.ts", text)]);
        var error = Assert.Single(analysis.Diagnostics.Items, d => d.ExternalCode == code);
        Assert.Equal(span, text[error.Span.Start..error.Span.End]);
    }

    [Theory]
    [InlineData("enum E { \"00\" = 1, NaN, Infinity, \"-Infinity\" }")]
    [InlineData("enum E { A = 1 / 0, B = 0 / 0 }")]
    [InlineData("enum E { A = 3 } const enum C { B = E.A }")]
    public async Task ValidConstantDeclarationsRemainUsable(string text)
    {
        var source = new TypeScriptSourceFile("main.ts", text);
        Assert.Empty(TypeScriptCompiler.Analyze([source]).Diagnostics.Items);
        var result = await Toolchain.CompileWithRuntimeAsync(new("example", [source], source.Path, []));
        Assert.NotNull(result.Image);
    }

    [Fact]
    public async Task NonConstantNumericMemberGetsItsComputedValue()
    {
        var source = new TypeScriptSourceFile("main.ts", "enum E { A = \"foo\".length }");
        Assert.Empty(TypeScriptCompiler.Analyze([source]).Diagnostics.Items);
        var run = await Toolchain.CompileAndRunAsync(source.Text + " console.log(E.A);");
        Assert.Equal((0, "3\n"), (run.ExitCode, run.StandardOutput));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void IsolatedModulesRequireLocallyRecognizableValues(bool isolatedModules, bool verbatimModuleSyntax)
    {
        const string text = "enum E { A = other, B = n, C }";
        var result = NativeProgramTests.Check(new { noLib = true, isolatedModules, verbatimModuleSyntax },
            ("/constants.ts", "const other = 's'; const n = 1;"), ("/main.ts", text));
        var errors = result.GetProperty("diagnostics").EnumerateArray().Where(row => row[0].GetString() == "/main.ts");
        if (isolatedModules || verbatimModuleSyntax)
            Assert.Equal([(18055, "other"), (18056, "C")],
                errors.Select(row => (row[1].GetInt32(), text[row[2].GetInt32()..row[3].GetInt32()])));
        else
            Assert.Empty(errors);
    }
}
