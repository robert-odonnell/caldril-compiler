using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class JsxPreconditionTests
{
    private const string Declarations = """
        declare namespace JSX {
            interface Element {}
            interface IntrinsicElements { box: {}; item: { label: string } }
        }
        """;

    private const string Source = "/* 🔎 */ const view = <><box><item label='one' /></box></>;";

    // Pinned jsx.go checks the opening node of each tag and fragment. Closing
    // tags, child expressions and the outer element have no TS17004 of their own.
    [Fact]
    public void CompilationChecksEveryOpeningBeforeTheProfile()
    {
        var diagnostics = new DiagnosticBag();
        var parsed = ParsedSources.Parse([new("view.tsx", Source)], diagnostics);
        parsed.Bind();
        var types = ProfileFixture.Project(Assert.Single(parsed.Files));
        Assert.False(diagnostics.HasErrors);
        var errors = types.Errors.Where(d => d.Code == 17004).OrderBy(d => d.Pos);
        Assert.Equal(["<>", "<box>", "<item label='one' />"], errors.Select(e => Source[e.Pos..e.End]));
        Assert.Contains(TypeScriptCompiler.Analyze([new("view.tsx", Source)]).Diagnostics.Items, d => d.ExternalCode == "TS17004" && d.IsError);
    }

    [Theory]
    [InlineData(null, 3)]
    [InlineData("preserve", 0)]
    [InlineData("react-native", 0)]
    public void NoEmitStillChecksTheConfiguredJsxMode(string? jsx, int expected)
    {
        var checkedProgram = NativeProgramTests.Check(new { noEmit = true, jsx },
            ("/jsx.d.ts", Declarations), ("/view.tsx", Source));
        var diagnostics = checkedProgram.GetProperty("diagnostics").EnumerateArray()
            .Where(row => row[0].GetString() == "/view.tsx");
        Assert.Equal(Enumerable.Repeat(17004, expected), diagnostics.Select(row => row[1].GetInt32()));
    }

    [Fact]
    public async Task AnalysisPreservesJsxWithoutEnablingItForCompilation()
    {
        var analysis = TypeScriptCompiler.Analyze([new("jsx.d.ts", Declarations), new("view.tsx", Source)], AnalysisFixtures.Jsx);
        Assert.Empty(analysis.Diagnostics.Items);
        foreach (var level in new[] { TestLevel.Level4, TestLevel.Level3 })
        {
            var compiled = await TypeScriptProjects.CompileAsync(level, "p", "view.tsx", [], ("view.tsx", Source));
            Assert.Null(compiled.Image);
            var error = Assert.Single(compiled.Diagnostics.Items);
            Assert.Equal(DiagnosticCode.InputReadFailed, error.Code);
            Assert.Equal("A project lists only '.ts' source files, not 'view.tsx'.", error.Message);
        }
    }
}
