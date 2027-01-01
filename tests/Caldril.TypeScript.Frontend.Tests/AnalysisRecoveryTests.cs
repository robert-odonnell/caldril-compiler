using System.Globalization;
using System.Text.Json;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.Tools.IndexTool;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class AnalysisRecoveryTests
{
    [Theory]
    [InlineData("const broken = ;")]
    [InlineData("const = ;")]
    [InlineData("const broken = \"unfinished")]
    [InlineData("const broken =")]
    [InlineData("const broken: = 0;")]
    [InlineData("const broken = 09;")]
    [InlineData("const broken = 2 3;")]
    [InlineData("const broken = ; let other = ;")]
    public void ValidStatementsKeepOriginalUtf16SpansAroundErrors(string broken)
    {
        const string start = "/* 🐟 */ export const leading: number = 7;\r\n";
        var text = start + broken + "\r\nexport const trailing = leading;";
        var result = TypeScriptCompiler.Analyze([new("main.ts", "\uFEFF" + text)]);
        Assert.True(result.Diagnostics.HasErrors);
        Assert.DoesNotContain(result.Diagnostics.Items, d => d.Message.Contains("Internal error", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Symbols, symbol => symbol.Name == "broken");
        var leading = Assert.Single(result.Symbols, symbol => symbol.Name == "leading");
        var reference = text.LastIndexOf("leading", StringComparison.Ordinal);
        Assert.Same(leading, result.SymbolAt("main.ts", reference));
        Assert.Equal("number", result.TypeAt("main.ts", reference)?.Display);
        var trailing = Assert.Single(result.Symbols, symbol => symbol.Name == "trailing");
        Assert.Equal(new SourceSpan(new SourceId(1), text.IndexOf("trailing", StringComparison.Ordinal), 8),
            Assert.Single(trailing.Declarations));
    }

    [Fact]
    public async Task RecoveredLocalsKeepTheirScopeAndSemanticDiagnosticsButCannotCompile()
    {
        const string text = """
            const before = "outer";
            function f() {
                const before: number = 1;
                const broken = ;
                const after: string = before;
                return after;
            }
            const last = f();
            """;
        TypeScriptSourceFile input = new("main.ts", text);
        var analysis = TypeScriptCompiler.Analyze([input]);
        var local = Assert.IsType<TypeScriptSymbol>(analysis.SymbolAt(input.Path, text.IndexOf("before:", StringComparison.Ordinal)));
        Assert.Same(local, analysis.SymbolAt(input.Path, text.LastIndexOf("before", StringComparison.Ordinal)));
        Assert.Contains(analysis.Diagnostics.Items, d => d.ExternalCode == "TS2322");
        Assert.Null(ParsedSources.ParseForAnalysis([input], new DiagnosticBag()).Trees[0]);
        var compilation = await Toolchain.CompileWithRuntimeAsync(new TypeScriptProject("Sample", [input], input.Path, []));
        Assert.Null(compilation.Image);
        var error = text.IndexOf(';', text.IndexOf("broken", StringComparison.Ordinal));
        Assert.Contains(compilation.Diagnostics.Items, d => d.Span.Start == error);
    }

    [Fact]
    public void ParserBudgetFailuresAreNeverRecovered()
    {
        var text = "const ok = 1; const deep = " + new string('(', 600) + "0" + new string(')', 600) + ";";
        var analysis = TypeScriptCompiler.Analyze([new("main.ts", text)]);
        Assert.True(analysis.LimitExceeded);
        Assert.Contains(analysis.Diagnostics.Items, d => d.Code == DiagnosticCode.ParserNestingLimit);
        Assert.Empty(analysis.Symbols);
    }

    [Fact]
    public void IndexRetainsBothReferenceAndOriginalSyntaxError()
    {
        using var root = TestDirectories.Create("index-recover");
        var path = Path.Combine(root.FullName, "main.ts");
        var index = Path.Combine(root.FullName, "index.jsonl");
        const string text = "const first = 1; const broken = ; const last = first;";
        File.WriteAllText(path, text);
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var completed = CompilationDriftGuard.CompletedHere;
        Assert.Equal(0, IndexToolApplication.Run(["index", path, "--out", index], TextWriter.Null, error));
        Assert.Equal(completed, CompilationDriftGuard.CompletedHere);
        var rows = File.ReadLines(index).Select(line => JsonSerializer.Deserialize<JsonElement>(line)).ToArray();
        Assert.Contains(rows, row => row.GetProperty("kind").GetString() == "symbol" && row.GetProperty("name").GetString() == "last");
        Assert.Contains(rows, row => row.GetProperty("kind").GetString() == "reference" &&
            row.GetProperty("start").GetInt32() == text.LastIndexOf("first", StringComparison.Ordinal));
        Assert.Contains(rows, row => row.GetProperty("kind").GetString() == "diagnostic" &&
            row.GetProperty("start").GetInt32() == text.IndexOf("; const last", StringComparison.Ordinal));
    }
}
