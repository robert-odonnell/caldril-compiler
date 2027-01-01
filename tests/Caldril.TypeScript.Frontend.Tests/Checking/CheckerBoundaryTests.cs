using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Checking;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class CheckerBoundaryTests
{
    // Profile §1, rule 4. The language checker must publish errors even when
    // nothing asks for a profile check or for a module.
    [Theory]
    [InlineData("type Self = Self;", "TS2456")]
    [InlineData("const enum E { A } type T = typeof E.A;", "TS2475")]
    [InlineData("const value = 1; export = value;", "TS1203")]
    [InlineData("import x = require(\"./x\");", "TS1202")]
    public void FullFileErrorsAreVisibleBeforeTheProfile(string source, string code)
    {
        var diagnostics = new DiagnosticBag();
        var parsed = ParsedSources.Parse([new("test.ts", source)], diagnostics);
        parsed.Bind();
        var types = ProfileFixture.Project(Assert.Single(parsed.Files));
        Assert.False(diagnostics.HasErrors);
        Assert.Contains(types.Errors, d => $"TS{d.Code}" == code);
    }

    [Fact]
    public void AnErrorFoundAfterCheckingStopsCompilation()
    {
        var diagnostics = new DiagnosticBag();
        var parsed = ParsedSources.Parse([new("test.ts", "const x = 1;")], diagnostics);
        parsed.Bind();
        var file = Assert.Single(parsed.Files);
        var types = ProfileFixture.Project(file);
        types.Checker.Error(file.Statements()[0], new global::Caldril.TypeScript.Frontend.Checking.Diagnostic(99999, "New checker error"));
        var failure = Assert.Throws<CheckerFailureException>(types.RequireStable);
        Assert.Contains("New checker error", failure.ToString(), StringComparison.Ordinal);
    }
}
