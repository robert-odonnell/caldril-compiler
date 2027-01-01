using System.Globalization;
using System.Text;
using System.Text.Json;
using Caldril.Compiler.Driver;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.Tools.CompileTool;

namespace Caldril.Compiler.Tests.Driver;

public sealed class CompileToolApplicationTests
{
    // spec: CMP-DRIVER-004(1)
    [Theory]
    [InlineData("test")]
    [InlineData("test-run")]
    [InlineData("run-tests")]
    public async Task TestRunnerCommandsAreRejectedWithoutInvokingTheCompiler(string command)
    {
        var run = CreateApplication(new ThrowingFiles(new InvalidOperationException("The compiler must not run.")));
        var exitCode = await run.Application.RunAsync([command]);
        Assert.Equal((int)CompileToolExitCode.UsageError, exitCode);
        Assert.Contains("Unknown command", run.Error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task StatusReportsTheInstalledSourcePipelineWithoutInvokingTheCompiler()
    {
        var run = CreateApplication(new ThrowingFiles(new InvalidOperationException("The compiler must not run.")));

        var exitCode = await run.Application.RunAsync(["status"]);

        Assert.Equal((int)CompileToolExitCode.Success, exitCode);
        Assert.Contains("RMOD v10 emission       available", run.Output.ToString(), StringComparison.Ordinal);
        Assert.Empty(run.Error.ToString());
    }

    // spec: CMP-DRIVER-004(1)
    [Fact]
    public async Task Stage1ExitContractReturnsUsageErrorWithoutInvokingTheCompiler()
    {
        var run = CreateApplication(new ThrowingFiles(new InvalidOperationException("The compiler must not run.")));

        var exitCode = await run.Application.RunAsync(["unknown"]);

        Assert.Equal((int)CompileToolExitCode.UsageError, exitCode);
        Assert.Contains("Unknown command", run.Error.ToString(), StringComparison.Ordinal);
    }

    // spec: CMP-DRIVER-004(1), CMP-SOURCE-009(1)
    [Fact]
    public async Task Stage1InputFailureReturnsCompilationFailureAndPrintsTheDiagnostic()
    {
        var baseDirectory = Path.Combine(Path.GetTempPath(), $"caldril-missing-{Guid.NewGuid():N}");
        var run = CreateApplication(currentDirectory: baseDirectory);

        var exitCode = await run.Application.RunAsync(["compile", "--level", "4", "missing.ts"]);

        Assert.Equal((int)CompileToolExitCode.CompilationFailed, exitCode);
        Assert.Contains("error RILL0111", run.Error.ToString(), StringComparison.Ordinal);
        Assert.Contains("missing.ts", run.Error.ToString(), StringComparison.Ordinal);
    }

    // spec: CMP-PIPELINE-005(2)
    [Fact]
    public async Task Stage1InvariantFailureUsesTheInternalErrorExitCode()
    {
        var run = CreateApplication(new ThrowingFiles(new CompilerInvariantException("broken invariant")));

        var exitCode = await run.Application.RunAsync(["compile", "--level", "4", "main.ts"]);

        Assert.Equal((int)CompileToolExitCode.InternalError, exitCode);
        Assert.Contains("broken invariant", run.Error.ToString(), StringComparison.Ordinal);
    }

    // spec: CMP-SOURCE-009(4)
    [Theory]
    [InlineData(DiagnosticSeverity.Note)]
    [InlineData(DiagnosticSeverity.Warning)]
    [InlineData(DiagnosticSeverity.Error)]
    public void TheSameDiagnosticIsWrittenInTextAndJson(DiagnosticSeverity severity)
    {
        const string message = "quoted \"é\"\tand \u0001";
        var source = new SourceId(1);
        var diagnostic = new Diagnostic(DiagnosticCode.TypeCheckError, severity, new SourceSpan(source, 2, 1), message,
            [new(SourceSpan.None, "follow up")]) { ExternalCode = "TS2322" };
        using var text = new StringWriter(CultureInfo.InvariantCulture);
        DiagnosticWriter.Write(new DiagnosticSnapshot([diagnostic], severity == DiagnosticSeverity.Error ? 1 : 0, false), text);
        var published = DiagnosticWriter.Publish(diagnostic, _ => "main.ts",
            _ => new(source, "main.ts", Caldril.Source.SourceText.From("💡é")));
        using var json = JsonDocument.Parse(JsonSerializer.Serialize([published], MetadataJsonContext.Default.ListPartDiagnostic));

        var row = Assert.Single(json.RootElement.EnumerateArray());
        var spelling = severity.ToString().ToLowerInvariant();
        Assert.Equal(spelling, row.GetProperty("severity").GetString());
        Assert.Equal("RILL0400", row.GetProperty("code").GetString());
        Assert.Equal("TS2322", row.GetProperty("externalCode").GetString());
        Assert.Equal(message, row.GetProperty("message").GetString());
        Assert.Equal("main.ts", row.GetProperty("path").GetString());
        Assert.Equal(2, row.GetProperty("start").GetInt32());
        Assert.Equal(1, row.GetProperty("length").GetInt32());
        Assert.Equal(1, row.GetProperty("line").GetInt32());
        Assert.Equal(3, row.GetProperty("column").GetInt32());
        var note = Assert.Single(row.GetProperty("notes").EnumerateArray());
        Assert.Equal("follow up", note.GetProperty("message").GetString());
        Assert.Single(note.EnumerateObject());
        Assert.False(row.TryGetProperty("fixes", out _));
        Assert.False(row.TryGetProperty("data", out _));
        Assert.Equal($"{spelling} RILL0400 [source#1@2+1]: TS2322: {message}{Environment.NewLine}  note: follow up{Environment.NewLine}",
            text.ToString());
    }

    // spec: CMP-SOURCE-009(4)
    [Fact]
    public async Task CompileRoundTripsAnExtensionFixInDiagnosticsAndMetadata()
    {
        const string source = "/* 💡é */ var value = 1;\nconsole.log(value);";
        const string expected = "/* 💡é */ let value = 1;\nconsole.log(value);";
        var directory = Directory.CreateTempSubdirectory("caldril-ts-fix-");
        try
        {
            var input = Path.Combine(directory.FullName, "main.ts");
            await File.WriteAllTextAsync(input, source, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "a.ts"), "export class Shape { n = 0; }");
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "main.rproj"),
                "module: Main\nlanguage: typescript\nmain: main.ts\nfiles:\n  main.ts\n  a.ts\n");
            using var output = new StringWriter(CultureInfo.InvariantCulture);
            using var error = new StringWriter(CultureInfo.InvariantCulture);
            var app = CompileToolApplication.CreateDefault(output, error, directory.FullName);
            string[] args = ["compile", "main.rproj", "--metadata", "--diagnostics-out", "diag.json"];
            Assert.Equal((int)CompileToolExitCode.CompilationFailed, await app.RunAsync(args));

            var diagnosticsPath = Path.Combine(directory.FullName, "diag.json");
            using var json = JsonDocument.Parse(await File.ReadAllTextAsync(diagnosticsPath));
            using var metadata = JsonDocument.Parse(output.ToString());
            var row = Assert.Single(json.RootElement.EnumerateArray(), row => row.TryGetProperty("fixes", out _));
            var fix = Assert.Single(row.GetProperty("fixes").EnumerateArray());
            Assert.Equal("Declare with 'let'.", fix.GetProperty("description").GetString());
            Assert.Equal("let", fix.GetProperty("name").GetString());
            Assert.True(fix.GetProperty("preservesMeaning").GetBoolean());
            Assert.Equal("out-of-profile", row.GetProperty("refusal").GetString());
            var edit = Assert.Single(fix.GetProperty("edits").EnumerateArray());
            Assert.Equal(4, edit.EnumerateObject().Count());
            Assert.Equal(input, edit.GetProperty("path").GetString());
            var start = edit.GetProperty("start").GetInt32();
            var length = edit.GetProperty("length").GetInt32();
            var replacement = edit.GetProperty("replacement").GetString();
            // UTF-16 offsets after the BOM: the edit falls in the declaration, after the comment's
            // surrogate pair, and applying it gives the corrected source.
            Assert.Equal(source.IndexOf("var", StringComparison.Ordinal), start);
            Assert.Equal(expected, source[..start] + replacement + source[(start + length)..]);
            var mainRow = Assert.Single(metadata.RootElement.EnumerateArray(), entry => entry.GetProperty("path").GetString() == input);
            Assert.Contains(mainRow.GetProperty("diagnostics").EnumerateArray(), diagnostic => JsonElement.DeepEquals(diagnostic, row));

            await File.WriteAllTextAsync(input, source[..start] + replacement + source[(start + length)..]);
            Assert.Equal((int)CompileToolExitCode.Success, await app.RunAsync(args));
            using var corrected = JsonDocument.Parse(await File.ReadAllTextAsync(diagnosticsPath));
            Assert.Empty(corrected.RootElement.EnumerateArray());
        }
        finally { directory.Delete(recursive: true); }
    }

    // spec: CMP-SOURCE-009(4)
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TypeScriptMetadataAndDiagnosticsUseUtf16AfterTheBom(bool bom)
    {
        const string source = "const prefix = '💡é'; const value: number = 'text';";
        var directory = Directory.CreateTempSubdirectory("caldril-ts-diagnostics-");
        try
        {
            var input = Path.Combine(directory.FullName, "main.ts");
            var encoding = new UTF8Encoding(bom);
            await File.WriteAllTextAsync(input, source, encoding);
            using var output = new StringWriter(CultureInfo.InvariantCulture);
            using var error = new StringWriter(CultureInfo.InvariantCulture);
            var app = CompileToolApplication.CreateDefault(output, error, directory.FullName);
            Assert.Equal((int)CompileToolExitCode.CompilationFailed,
                await app.RunAsync(["compile", "--level", "4", "main.ts", "--metadata", "--diagnostics-out", "diag.json"]));

            using var json = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(directory.FullName, "diag.json")));
            using var metadata = JsonDocument.Parse(output.ToString());
            var check = Assert.Single(json.RootElement.EnumerateArray(), row =>
                row.TryGetProperty("externalCode", out var code) && code.GetString() == "TS2322");
            const string offending = "value";   // where TypeScript reports it
            var start = source.IndexOf(offending, StringComparison.Ordinal);
            Assert.Equal(input, check.GetProperty("path").GetString());
            Assert.Equal(start, check.GetProperty("start").GetInt32());
            Assert.Equal(offending.Length, check.GetProperty("length").GetInt32());
            Assert.Equal(1, check.GetProperty("line").GetInt32());
            Assert.Equal(start + 1, check.GetProperty("column").GetInt32());
            Assert.Contains($"@{start}+{offending.Length}]: TS2322:", error.ToString(), StringComparison.Ordinal);
            var row = Assert.Single(metadata.RootElement.EnumerateArray());
            Assert.Contains(row.GetProperty("diagnostics").EnumerateArray(),
                diagnostic => JsonElement.DeepEquals(diagnostic, check));
        }
        finally { directory.Delete(recursive: true); }
    }

    // spec: CMP-SOURCE-009(4)
    [Fact]
    public async Task AnUnwritableDiagnosticsFileIsAnOutputError()
    {
        var directory = Directory.CreateTempSubdirectory("caldril-diagnostics-unwritable-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "main.ts"), "export const value = 1;");
            var run = CreateApplication(currentDirectory: directory.FullName);
            Assert.Equal((int)CompileToolExitCode.CompilationFailed,
                await run.Application.RunAsync(["compile", "--level", "4", "main.ts", "--diagnostics-out", directory.FullName]));
            Assert.Contains("error RILL0700: Could not write diagnostic output", run.Error.ToString(), StringComparison.Ordinal);
        }
        finally { directory.Delete(recursive: true); }
    }

    private static ApplicationRun CreateApplication(ICompilerFileSystem? files = null, string? currentDirectory = null)
    {
        var output = new StringWriter(CultureInfo.InvariantCulture);
        var error = new StringWriter(CultureInfo.InvariantCulture);
        var application = new CompileToolApplication(output, error, currentDirectory ?? Path.GetTempPath())
        {
            Files = files ?? new PhysicalCompilerFileSystem(),
        };
        return new ApplicationRun(application, output, error);
    }

    private sealed record ApplicationRun(
        CompileToolApplication Application,
        StringWriter Output,
        StringWriter Error);

    // Every read fails, so a command that must not compile shows it did not try.
    private sealed class ThrowingFiles(Exception error) : ICompilerFileSystem
    {
        public bool FileExists(string path) => throw error;
        public ValueTask<string> ReadAllTextAsync(string path, CancellationToken cancellationToken) => throw error;
        public ValueTask<ReadOnlyMemory<byte>> ReadAllBytesAsync(string path, CancellationToken cancellationToken) => throw error;
    }
}
