using System.Text.Json;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Library;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed partial class NativeSafetyTests
{
    private static TheoryData<int, string> GrammarCases(string status)
    {
        using var stream = typeof(NativeSafetyTests).Assembly.GetManifestResourceStream("grammar-coverage.json")!;
        using var cases = JsonDocument.Parse(stream);
        var data = new TheoryData<int, string>();
        foreach (var entry in cases.RootElement.EnumerateArray())
            if (entry.GetProperty("status").GetString() == status)
                data.Add(entry.GetProperty("code").GetInt32(), entry.GetRawText());
        return data;
    }

    public static TheoryData<int, string> FixedGrammarCases() => GrammarCases("compile");
    public static TheoryData<int, string> OptionGrammarCases() => GrammarCases("options");

    // spec: CMP-HIL-001(1). An unrelated diagnostic or a profile
    // refusal cannot stand in for the exact raw TypeScript grammar error.
    // grammar_controls.py checks the same programs against pinned TypeScript
    // and distinguishes isolated errors from unavoidable companion errors.
    [Theory]
    [MemberData(nameof(FixedGrammarCases))]
    public async Task GrammarErrorsBlockCompilation(int code, string row)
    {
        using var document = JsonDocument.Parse(row);
        var entry = document.RootElement;
        var path = entry.TryGetProperty("path", out var name) ? name.GetString()! : "main.ts";
        var start = entry.GetProperty("start").GetInt32();
        var end = entry.GetProperty("end").GetInt32();
        var files = new List<object> { new { path, text = entry.GetProperty("text").GetString()! } };
        if (entry.TryGetProperty("files", out var other))
            foreach (var file in other.EnumerateArray())
                files.Add(file);
        if (!path.EndsWith(".ts", StringComparison.Ordinal) || path.EndsWith(".d.ts", StringComparison.Ordinal))
        {
            TypeScriptSourceFile[] sources = [new(path, entry.GetProperty("text").GetString()!),
                .. files.Skip(1).Cast<JsonElement>().Select(f => new TypeScriptSourceFile(
                    f.GetProperty("path").GetString()!, f.GetProperty("text").GetString()!))];
            var analysis = await AnalyzeNonProjectFilesAsync(path, sources);
            Assert.Contains(analysis.Diagnostics.Items, d => d.Span.Source.Value == 1 &&
                d.ExternalCode == $"TS{code}" && d.Span.Start == start && d.Span.End == end);
            return;
        }
        var report = await CompileAsync(JsonSerializer.Serialize(new { main = path, files }));
        Assert.False(report.EnteredLowering);
        Assert.True(report.Outcome is "rejected" or "refused", report.Outcome);
        Assert.NotNull(report.CheckerErrors);
        Assert.Contains(report.CheckerErrors, e =>
            (string)e[0] == path && (int)e[1] == code && (int)e[2] == start && (int)e[3] == end);
        if (entry.GetProperty("public").GetBoolean())
            Assert.Contains(report.Diagnostics, d =>
                d.Path == path && d.TsCode == $"TS{code}" && d.Start == start && d.End == end);
    }

    // Settings such as a lower emit target, JSX or script detection
    // belong to analysis only. No override may reach CompileProject.
    [Theory]
    [MemberData(nameof(OptionGrammarCases))]
    public void GrammarOptionDiagnostics(int code, string row)
    {
        using var document = JsonDocument.Parse(row);
        var entry = document.RootElement;
        var path = entry.GetProperty("path").GetString()!;
        var text = entry.GetProperty("text").GetString()!;
        var start = entry.GetProperty("start").GetInt32();
        var end = entry.GetProperty("end").GetInt32();
        var settings = JsonSerializer.SerializeToElement(ReferenceSettings(), JsonSerializerOptions.Web);
        var options = settings.GetProperty("options").EnumerateObject().ToDictionary(p => p.Name, p => p.Value);
        foreach (var option in entry.GetProperty("options").EnumerateObject())
            options[option.Name] = option.Value;
        var configured = JsonSerializer.SerializeToElement(options).Deserialize<CompilerOptions>(JsonSerializerOptions.Web)!;
        var diagnostics = new DiagnosticBag(errorLimit: 100);
        var program = ParsedSources.ParseForAnalysis([new(path, text)], diagnostics, configured);
        Assert.False(diagnostics.HasErrors);
        var file = program.Files[0];
        program.Bind();
        var checker = new Checker([ProfileLibrary.Instance.File, file], configured);
        Assert.Contains(checker.GetDiagnostics(file), d =>
            d.Code == code && d.Pos == start && d.End == end);
    }
}
