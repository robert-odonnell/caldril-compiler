using System.Globalization;
using System.Text.Json;
using Caldril.Tools.CompileTool;

namespace Caldril.Compiler.Tests.Driver;

public sealed class LevelDiagnosticTests
{
    // spec: CMP-HIL-001(1). Analysis directives cannot silence compilation errors.
    [Theory]
    [InlineData("2", "ignore")]
    [InlineData("3", "expect-error")]
    [InlineData("4", "ignore")]
    public async Task AConsumedErrorStillStopsCompilation(string level, string directive)
    {
        using var dir = new Vm.VmProgram.TemporaryDirectory();
        await File.WriteAllTextAsync(Path.Combine(dir.Path, "main.ts"), $"// @ts-{directive}\nconst n: number = 'bad';");
        foreach (var inspect in new[] { false, true })
        {
            using var error = new StringWriter(CultureInfo.InvariantCulture);
            var app = CompileToolApplication.CreateDefault(TextWriter.Null, error, dir.Path);
            string[] args = ["compile", "main.ts", "--level", level];
            Assert.Equal((int)CompileToolExitCode.CompilationFailed, await app.RunAsync(inspect ? [.. args, "--metadata"] : args));
            Assert.Contains("TS2322", error.ToString(), StringComparison.Ordinal);
            Assert.Empty(Directory.GetFiles(dir.Path, "*.rmod"));
        }
    }

    // spec: CMP-HIL-001(2,6), CMP-SOURCE-006(5), CMP-SOURCE-007(2)
    [Theory]
    [InlineData("2", true, "RILL0354,RILL0354")]
    [InlineData("3", false, "RILL0354,RILL0400,RILL0354")]
    [InlineData("4", false, "RILL0354,RILL0400,RILL0400")]
    public async Task AllOutputsKeepWarningsInSourceOrder(string level, bool succeeds, string codes)
    {
        using var dir = new Vm.VmProgram.TemporaryDirectory();
        await File.WriteAllTextAsync(Path.Combine(dir.Path, "main.ts"), """
            function first(rows: number[][]): number { if (rows.length > 0) return rows[0] && rows[0].length; return 0; }
            var n = 1;
            function other(rows: number[][]): number { return (rows[1]) && rows[1].length; }
            """);
        string[] args = ["compile", "main.ts", "--level", level, "--diagnostics-out", "issues.json"];
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var app = CompileToolApplication.CreateDefault(output, error, dir.Path);
        var expected = (int)(succeeds ? CompileToolExitCode.Success : CompileToolExitCode.CompilationFailed);
        Assert.Equal(expected, await app.RunAsync([.. args, "--metadata"]));
        var path = Path.Combine(dir.Path, "issues.json");
        var json = await File.ReadAllTextAsync(path);
        using var metadata = JsonDocument.Parse(output.ToString());
        var issues = Assert.Single(metadata.RootElement.EnumerateArray()).GetProperty("diagnostics");
        Assert.Equal(json, issues.GetRawText());
        Assert.Equal(codes.Split(','), issues.EnumerateArray().Select(row => row.GetProperty("code").GetString()));
        var messages = error.ToString();
        error.GetStringBuilder().Clear();
        Assert.Equal(expected, await app.RunAsync(args));
        Assert.Equal(json, await File.ReadAllTextAsync(path));
        Assert.Equal(messages, error.ToString());
        Assert.Equal(succeeds, File.Exists(Path.Combine(dir.Path, "main.rmod")));
    }
}
