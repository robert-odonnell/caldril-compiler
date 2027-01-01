using System.Collections.Immutable;
using System.Text.Json;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class CompileSafetyReductionTests
{
    // spec: CMP-HIL-001(1). Even an unused declaration with
    // a TypeScript error must prevent module creation. The standing
    // check also verifies the reference spans and observes lowering.
    public static TheoryData<string, string, int, int, string, string, string?> InvalidPrograms()
    {
        using var stream = typeof(CompileSafetyReductionTests).Assembly.GetManifestResourceStream("safety-reductions.json")!;
        using var cases = JsonDocument.Parse(stream);
        var data = new TheoryData<string, string, int, int, string, string, string?>();
        foreach (var row in cases.RootElement.EnumerateArray())
            data.Add(row.GetProperty("text").GetString()!, "TS" + row.GetProperty("code").GetInt32(),
                row.GetProperty("start").GetInt32(), row.GetProperty("end").GetInt32(),
                row.TryGetProperty("files", out var files) ? files.GetRawText() : "[]",
                row.TryGetProperty("path", out var path) ? path.GetString()! : "main.ts",
                row.TryGetProperty("main", out var main) ? main.GetString() : null);
        return data;
    }

    [Theory]
    [MemberData(nameof(InvalidPrograms))]
    public async Task TypeScriptErrorsBlockModuleCreation(string text, string code, int start, int end, string files, string path, string? main)
    {
        var source = new TypeScriptSourceFile(path, text);
        using var dependencies = JsonDocument.Parse(files);
        ImmutableArray<TypeScriptSourceFile> sources = [source, .. dependencies.RootElement.EnumerateArray().Select(static f =>
            new TypeScriptSourceFile(f.GetProperty("path").GetString()!, f.GetProperty("text").GetString()!))];
        var analysis = TypeScriptCompiler.Analyze(sources);
        Assert.Contains(analysis.Diagnostics.Items, d =>
            d.ExternalCode == code && (d.Span.Start, d.Span.End) == (start, end));
        var result = await Toolchain.CompileWithRuntimeAsync(new("example", sources, main ?? source.Path, []));
        Assert.Null(result.Image);
        // Analysis can check declarations and JSX. A project rejects those inputs before checking.
        var invalid = sources.FirstOrDefault(f => f.Path.EndsWith(".tsx", StringComparison.Ordinal) ||
            f.Path.EndsWith(".d.ts", StringComparison.Ordinal));
        if (invalid is null)
            Assert.Contains(result.Diagnostics.Items, d =>
                d.ExternalCode == code && (d.Span.Start, d.Span.End) == (start, end));
        else
        {
            var error = Assert.Single(result.Diagnostics.Items);
            Assert.Equal(Caldril.Diagnostics.DiagnosticCode.InputReadFailed, error.Code);
            Assert.Equal(invalid.Path, result.SourcePaths[error.Span.Source.Value - 1]);
        }
    }
}
