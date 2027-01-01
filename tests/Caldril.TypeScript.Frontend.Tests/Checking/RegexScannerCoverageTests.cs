using System.Text.Json;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Binding;
using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Library;
using Caldril.TypeScript.Frontend.Syntax;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class RegexScannerCoverageTests
{
    public static TheoryData<int, string, string, int, int, int> Controls()
    {
        using var stream = typeof(RegexScannerCoverageTests).Assembly.GetManifestResourceStream("regex-coverage.json")!;
        using var cases = JsonDocument.Parse(stream);
        var data = new TheoryData<int, string, string, int, int, int>();
        foreach (var row in cases.RootElement.EnumerateArray())
            data.Add(row.GetProperty("code").GetInt32(), row.GetProperty("text").GetString()!,
                row.GetProperty("target").GetString()!, row.GetProperty("expectedCode").GetInt32(),
                row.GetProperty("start").GetInt32(), row.GetProperty("end").GetInt32());
        return data;
    }

    [Theory]
    [MemberData(nameof(Controls))]
    public async Task PinnedScannerControl(int code, string text, string target, int expectedCode, int start, int end)
    {
        var file = new TypeScriptSourceFile("main.ts", text);
        var analysis = TypeScriptCompiler.Analyze([file]).Diagnostics.Items;
        if (target != "es2026")
        {
            // The availability checks are errors only on the older target.
            Assert.Empty(analysis);
            var errors = Check(text, target);
            var error = Assert.Single(errors);
            Assert.Equal((code, start, end), (error.Code, error.Pos, error.End));
            return;
        }

        // Two branches in the scanner have no source-level regex trigger.
        // Check the actual error that takes precedence instead.
        Assert.Equal(code switch { 1488 => 1534, 1513 => 1161, 1369 => 1532, _ => code }, expectedCode);
        string expected = $"TS{expectedCode}";
        Assert.Contains(analysis, d => d.ExternalCode == expected && (d.Span.Start, d.Span.End) == (start, end));
        if (code != expectedCode) Assert.DoesNotContain(analysis, d => d.ExternalCode == $"TS{code}");
        if (code == 1369)
        {
            var error = Assert.Single(Check(text, target));
            var related = Assert.Single(error.RelatedInformation ?? []);
            Assert.Equal((code, start, end, "Did you mean 'foo'?"), (related.Code, related.Pos, related.End, related.Message));
        }

        // Profile §1, rule 4. An unrelated profile refusal cannot prove this guard.
        var compiled = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "project", file.Path, [], (file.Path, file.Text));
        Assert.Null(compiled.Image);
        Assert.Contains(compiled.Diagnostics.Items, d => d.ExternalCode == expected && (d.Span.Start, d.Span.End) == (start, end));
    }

    [Fact]
    public void SharedScannerMessageKeepsEachMissingGroupName()
    {
        const string text = @"const re = /(?<x>a)\k<left>\k<right>/;";
        var errors = Check(text, "es2026");
        Assert.Equal(["left", "right"], errors.Select(error => text[error.Pos..error.End]));
        Assert.All(errors, error =>
        {
            Assert.Equal(1532, error.Code);
            Assert.Equal($"There is no capturing group named '{text[error.Pos..error.End]}' in this regular expression.", error.Message);
        });
    }

    [Theory]
    [InlineData(@"\p{ascii}", "ASCII")]
    [InlineData(@"\p{Sc=Unknown}", "sc")]
    [InlineData(@"\p{sc=unknownX}", "Unknown")]
    [InlineData(@"\p{Script_Declensions=Inherited}", "Script_Extensions")]
    [InlineData(@"\p{scx=inherit}", "Inherited")]
    public void UnicodePropertySuggestionsAreRelatedInformation(string pattern, string suggestion)
    {
        var error = Assert.Single(Check($"const re = /{pattern}/u", "es2026"));
        var related = Assert.Single(error.RelatedInformation ?? []);
        Assert.Equal((1369, error.Pos, error.End), (related.Code, related.Pos, related.End));
        Assert.Equal($"Did you mean '{suggestion}'?", related.Message);
    }

    [Theory]
    [InlineData(@"/\k/")]
    [InlineData(@"/\k(?<=x)/")]
    [InlineData(@"/\k(?<!x)/")]
    [InlineData(@"/\k[(?<x>)]/")]
    [InlineData(@"/\k\(?<x>/")]
    public void LegacyIdentityEscapeAllowsPatternsWithoutNamedGroups(string regex) =>
        Assert.Empty(TypeScriptCompiler.Analyze([new("main.ts", $"const re = {regex}")]).Diagnostics.Items);

    [Fact]
    public async Task DecimalEscapeOutsideTheRegexUsesTheSharedStringDiagnostic()
    {
        var file = new TypeScriptSourceFile("main.ts", @"const s = ""\8""");
        var analysis = TypeScriptCompiler.Analyze([file]);
        Assert.Contains(analysis.Diagnostics.Items, d =>
            d.ExternalCode == "TS1488" && (d.Span.Start, d.Span.End) == (11, 13));
        var compiled = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "project", file.Path, [], (file.Path, file.Text));
        Assert.Null(compiled.Image);
        Assert.Contains(compiled.Diagnostics.Items, d =>
            d.ExternalCode == "TS1488" && (d.Span.Start, d.Span.End) == (11, 13));
    }

    private static IReadOnlyList<CheckerDiagnostic> Check(string text, string target)
    {
        var diagnostics = new DiagnosticBag(errorLimit: 100);
        var tree = SyntaxParser.Parse(new SourceId(1), text, diagnostics);
        Assert.NotNull(tree);
        Assert.False(diagnostics.HasErrors);
        var file = AstBuilder.Build("main.ts", text, tree);
        Binder.BindSourceFile(file);
        var checker = new Checker([ProfileLibrary.Instance.File, file], CompilerOptions.Profile with { Target = target });
        return checker.GetDiagnostics(file);
    }
}
