using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using Caldril.Diagnostics;
using Caldril.TypeScript.Runtime;
using ObjectLibrary = Caldril.TypeScript.Frontend.TypeScriptLibrary;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

// A separate process from the checker comparison. Only project source crosses
// this boundary. The candidate image is never serialized, saved or executed.
public sealed partial class NativeSafetyTests
{
    private sealed record Report(string Outcome, string? Stage, bool EnteredLowering, Row[] Diagnostics,
        object[][]? CheckerErrors, object[][]? BeforeProfileErrors);
    private sealed record Row(string Code, string? TsCode, string Refusal, string Message, string Path, int Start, int End);

    [Fact]
    public void CompileProjects()
    {
        if (Environment.GetEnvironmentVariable("RILL_TS_SAFETY_STREAM") != "1")
            Assert.Skip("Run the compilation safety probe with RILL_TS_SAFETY_STREAM=1.");
        // The checker and compiler share the prebuilt runtime object
        // so this process never writes even library artifacts.
        var directory = Environment.GetEnvironmentVariable("RILL_TS_STD_DIR")
            ?? throw new InvalidOperationException("Set RILL_TS_STD_DIR to the prebuilt toolchain libraries.");
        var runtime = ObjectLibrary.Read(File.ReadAllBytes(Path.Combine(directory, RuntimeModule.FileName)));
        Exception? failure = null;
        var worker = new Thread(() =>
        {
            try
            {
                using var input = new StreamReader(Console.OpenStandardInput(), Encoding.UTF8);
                using var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
                while (input.ReadLine() is { } line)
                {
                    // The coordinator can read compile settings but cannot supply
                    // or override them. Compilation still receives only source.
                    object response = line == "settings" ? ReferenceSettings() : Compile(line, runtime);
                    output.WriteLine("CALDRIL " + JsonSerializer.Serialize(response, JsonSerializerOptions.Web));
                }
            }
            catch (Exception error)
            {
                failure = error;
            }
        }, 128 * 1024 * 1024);
        worker.Start();
        worker.Join();
        Assert.Null(failure);
    }

    // Project input validation precedes the checker. Analysis still accepts these file
    // kinds, so verify the TypeScript diagnostics on the same inputs separately.
    private static async Task<TypeScriptAnalysis> AnalyzeNonProjectFilesAsync(string invalid, params TypeScriptSourceFile[] files)
    {
        var report = await CompileAsync(JsonSerializer.Serialize(new
        {
            main = files[0].Path,
            files = files.Select(f => new { path = f.Path, text = f.Text }),
        }));
        Assert.Equal("rejected", report.Outcome);
        Assert.False(report.EnteredLowering);
        Assert.Null(report.CheckerErrors);
        var diagnostic = Assert.Single(report.Diagnostics);
        Assert.Equal(("InputReadFailed", invalid), (diagnostic.Code, diagnostic.Path));
        return TypeScriptCompiler.Analyze([.. files]);
    }

    private static async Task<Report> CompileAsync(string line) =>
        Compile(line, await Toolchain.RuntimeLibraryAsync());

    private static Report Compile(string line, ObjectLibrary? runtime)
    {
        string? stage = null;
        // null distinguishes an incomplete check from a checked, clean program.
        object[][]? checkerErrors = null;
        object[][]? beforeProfileErrors = null;
        var enteredLowering = false;
        Report Failure(string outcome, string message) => new(outcome, stage, enteredLowering,
            [new("Unknown", null, nameof(DiagnosticRefusal.None), message, "", 0, 0)], checkerErrors, beforeProfileErrors);

        var paths = new Dictionary<string, string>(StringComparer.Ordinal);
        var files = new List<TypeScriptSourceFile>();
        string? main;
        try
        {
            using var input = JsonDocument.Parse(line);
            var root = input.RootElement;
            foreach (var file in root.GetProperty("files").EnumerateArray())
            {
                var original = file.GetProperty("path").GetString();
                var text = file.GetProperty("text").GetString();
                if (original is null || text is null)
                    return Failure("unsupported", "A source needs a path and text.");
                // Upstream virtual projects use absolute paths such as /.src/index.ts.
                // CompileProject requires logical project-relative paths.
                var path = original.TrimStart('/');
                if (path.Contains('\\') || path.Contains(':') || path.Split('/').Any(part => part is "" or "." or "..") ||
                    !paths.TryAdd(path, original))
                    return Failure("unsupported", $"Invalid or duplicate project path '{original}'.");
                files.Add(new(path, text));
            }
            if (files.Count == 0)
                return Failure("unsupported", "A project needs at least one source.");
            main = root.TryGetProperty("main", out var entry) ? entry.GetString()?.TrimStart('/') :
                files.LastOrDefault(file => !file.Path.EndsWith(".d.ts", StringComparison.Ordinal) &&
                    !file.Path.EndsWith(".d.mts", StringComparison.Ordinal) && !file.Path.EndsWith(".d.cts", StringComparison.Ordinal))?.Path;
            if (main is not null && !paths.ContainsKey(main))
                return Failure("unsupported", "The specified program file is missing.");
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            return Failure("unsupported", error.Message);
        }

        // Compilation runs synchronously. Ignore any concurrently running tests.
        var thread = Environment.CurrentManagedThreadId;
        void Checked(ImmutableArray<(string Path, int Code, int Start, int End)> errors)
        {
            if (thread != Environment.CurrentManagedThreadId)
                return;
            checkerErrors = [.. errors.Select(e => new object[] { paths.GetValueOrDefault(e.Path, e.Path), e.Code, e.Start, e.End })];
        }
        void BeforeProfile(ImmutableArray<string> sourcePaths, DiagnosticSnapshot snapshot)
        {
            if (thread != Environment.CurrentManagedThreadId)
                return;
            if (snapshot.IsTruncated)
            {
                beforeProfileErrors = null;
                return;
            }
            var errors = new List<object[]>();
            foreach (var d in snapshot.Items)
            {
                if (!d.IsError || d.ExternalCode is not ['T', 'S', .. var digits] || !int.TryParse(digits, out var code))
                    continue;
                var id = d.Span.Source.Value;
                var path = id > 0 && id <= sourcePaths.Length ? sourcePaths[id - 1] : "";
                errors.Add([paths.GetValueOrDefault(path, path), code, d.Span.Start, d.Span.End]);
            }
            beforeProfileErrors = [.. errors];
        }
        void Completed(CompilationObservation pass)
        {
            if (thread != Environment.CurrentManagedThreadId)
                return;
            stage = pass.Stage;
            enteredLowering = pass.EnteredLowering;
        }

        TypeScriptCompiler.CheckedErrors += Checked;
        TypeScriptCompiler.BeforeProfile += BeforeProfile;
        TypeScriptCompiler.PassCompleted += Completed;
        try
        {
            var project = new TypeScriptProject("project", [.. files], main, []) { RuntimeLibrary = runtime };
            var result = TypeScriptCompiler.CompileProject(project);
            var diagnostics = result.Diagnostics.Items;
            var outcome = result.Image is not null || result.Library is not null ? "module" :
                diagnostics.Any(d => d.Code == DiagnosticCode.InternalCompilerError) ? "internal-error" :
                result.LimitExceeded || result.Diagnostics.IsTruncated ? "limit" :
                diagnostics.Any(d => d.Refusal != DiagnosticRefusal.None) ? "refused" : "rejected";
            return new(outcome, stage, enteredLowering, [.. diagnostics.Select(d =>
            {
                var id = d.Span.Source.Value;
                var path = id > 0 && id <= result.SourcePaths.Length ? result.SourcePaths[id - 1] : "";
                return new Row(d.Code.ToString(), d.ExternalCode, d.Refusal.ToString(), d.Message,
                    paths.GetValueOrDefault(path, path), d.Span.Start, d.Span.End);
            })], checkerErrors, beforeProfileErrors);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return Failure("internal-error", error.GetType().Name + ": " + error.Message);
        }
        finally
        {
            TypeScriptCompiler.PassCompleted -= Completed;
            TypeScriptCompiler.CheckedErrors -= Checked;
            TypeScriptCompiler.BeforeProfile -= BeforeProfile;
        }
    }

    [Theory]
    [InlineData("const n: number = 1;", "module")]
    [InlineData("const n: any = 1; n.x;", "refused")]
    [InlineData("const n: number = 'wrong';", "rejected")]
    public async Task ReportsActualCompilerOutcome(string text, string expected)
    {
        const string path = "/.src/main.ts";
        var report = await CompileAsync(JsonSerializer.Serialize(new { files = new[] { new { path, text } } }));
        Assert.Equal(expected, report.Outcome);
        Assert.Equal(expected == "module", report.EnteredLowering);
        Assert.NotNull(report.CheckerErrors);
        if (expected == "rejected")
            Assert.Contains(report.CheckerErrors, e => (string)e[0] == path && (int)e[1] == 2322);
        else
            Assert.Empty(report.CheckerErrors);
        if (expected == "module")
            Assert.Equal("Emit", report.Stage);
        if (expected == "refused")
            Assert.Contains(report.Diagnostics, d => d.Path == path && d.Refusal == nameof(DiagnosticRefusal.OutOfProfile));
        if (expected == "rejected")
            Assert.Contains(report.Diagnostics, d => d.Path == path && d.TsCode == "TS2322" && d.End > d.Start);
    }

    [Theory]
    [InlineData("export { default } from './hi';", 2307)]
    [InlineData("import './missing';", 2882)]
    [InlineData("import {} from './missing';", 2307)]
    [InlineData("export * from './missing';", 2307)]
    [InlineData("declare module 'missing' { export * from 'absent'; }", 2307)]
    [InlineData("type T = typeof import(\"mb\");", 2307)]
    [InlineData("declare global { let console: Console; }", 2451)]
    [InlineData("declare module 'missing' { interface Item {} }", 2664)]
    [InlineData("var a; namespace M { export var x = 1; } import a = M;", 2440)]
    [InlineData("function fib(n: number) { return n < 2 ? n : fib(n - 1) + fib(n - 2); }", 7023)]
    [InlineData("function f() { new.targ; }", 17012)]
    [InlineData("type C = { get foo(): C['foo']; };", 2502)]
    [InlineData("const { ...rest } = 1;", 2700)]
    [InlineData("const [...rest,] = [1];", 1013)]
    [InlineData("interface A { [key: string,]: number; }", 1025)]
    public async Task ProjectErrorsAreVisibleBeforeTheProfile(string text, int code)
    {
        const string path = "/.src/main.ts";
        var report = await CompileAsync(JsonSerializer.Serialize(new { files = new[] { new { path, text } } }));
        Assert.False(report.EnteredLowering);
        Assert.NotNull(report.CheckerErrors);
        Assert.NotNull(report.BeforeProfileErrors);
        Assert.Contains(report.CheckerErrors, e => (string)e[0] == path && (int)e[1] == code);
        Assert.Single(report.BeforeProfileErrors, e => (string)e[0] == path && (int)e[1] == code);
        Assert.True(report.Outcome is "rejected" or "refused");
    }

    // The analysis library lacks AbstractModuleSource. Ordinary compilation
    // supplies that declaration and still checks the import itself.
    [Theory]
    [InlineData("import source a from './a.ts'; const b = import.source('./a.ts');")]
    [InlineData("import source a from './a.wasm'; import source b from './b.wasm'; export type T = typeof a;")]
    [InlineData("import source a from './a.wasm';")]
    public async Task StandardDeclarationsSupplyTheSourceImportType(string text)
    {
        var inputs = new[] { new { path = "a.ts", text = "export default 1;" }, new { path = "b.ts", text } };
        var analysis = TypeScriptCompiler.Analyze([.. inputs.Select(f => new TypeScriptSourceFile(f.path, f.text))]);
        var global = Assert.Single(analysis.Diagnostics.Items, d => d.ExternalCode == "TS2318");
        Assert.Contains("AbstractModuleSource", global.Message);
        var result = await CompileAsync(JsonSerializer.Serialize(new { main = "b.ts", files = inputs }));
        Assert.False(result.EnteredLowering);
        Assert.DoesNotContain(result.CheckerErrors!, row => (int)row[1] == 2318);
        if (text.Contains("a.wasm", StringComparison.Ordinal))
        {
            var expected = text.Contains("b.wasm", StringComparison.Ordinal) ? new[] { "'./a.wasm'", "'./b.wasm'" } : ["'./a.wasm'"];
            Assert.Equal(expected, result.Diagnostics.Select(d => text[d.Start..d.End]));
            Assert.All(result.Diagnostics, d => Assert.Equal(("ReferenceReadFailed", "b.ts", "The project lists the files a.ts, b.ts."),
                (d.Code, d.Path, d.Message)));
        }
        else
            Assert.Contains(result.Diagnostics, d => d.Refusal == "OutOfProfile" && d.Path == "b.ts");
    }

    // Isolated importSource13.ts. An invalid clause
    // alone must not force a lookup of the source binding's global type.
    [Fact]
    public async Task InvalidUnusedSourceImportOnlyReportsItsGrammarError()
    {
        const string text = "import source a from './a.wasm';";
        var analysis = await AnalyzeNonProjectFilesAsync("c.cts", new TypeScriptSourceFile("c.cts", text));
        var error = Assert.Single(analysis.Diagnostics.Items);
        Assert.Equal(("TS18115", 7, 15), (error.ExternalCode, error.Span.Start, error.Span.End));
    }

    [Theory]
    [InlineData("index.ts", "export * as page from './page.js';", "page.tsx", 6142, "'./page.js'")]
    [InlineData("index.ts", "import { a } from './a.wasm';", "a.d.wasm.ts", 6263, "'./a.wasm'")]
    [InlineData("index.cts", "import source a from './a.wasm';", "a.d.wasm.ts", 18115, "source a")]
    public async Task ImportOptionsAreCheckedInTheLanguagePass(string path, string text, string target, int code, string span)
    {
        var analysis = await AnalyzeNonProjectFilesAsync(path == "index.cts" ? path : target,
            new(path, text), new(target, "export {};"));
        var error = Assert.Single(analysis.Diagnostics.Items, e => e.ExternalCode == $"TS{code}" && e.Span.Source.Value == 1);
        Assert.Equal(span, text[error.Span.Start..error.Span.End]);
    }

    [Theory]
    [InlineData("interface C { [k: string]: S; } type S = keyof C; const k: S = 123;", 2322, "k")]
    [InlineData("interface Q { a?: string; [k: string]: Q[keyof Q]; } const j: keyof Q = 0;", 2322, "j")]
    [InlineData("interface A { a?: string } interface B { b?: number } interface Q extends A,B { [k: string]: Q[keyof Q] } declare const q: Q; const v=q.other;", 2339, "other")]
    public async Task FileCheckingPrecedesProfileTypeQueries(string text, int code, string span)
    {
        var report = await CompileAsync(JsonSerializer.Serialize(new { files = new[] { new { path = "main.ts", text } } }));
        Assert.False(report.EnteredLowering);
        var error = Assert.Single(report.CheckerErrors!, e => (int)e[1] == code);
        Assert.Equal(span, text[(int)error[2]..(int)error[3]]);
    }

    [Fact]
    public void InvalidInputDoesNotBecomeACompilerFailure()
    {
        Assert.Equal("unsupported", Compile("""{"files":[]}""", null).Outcome);
        Assert.Equal("unsupported", Compile("""{"files":[{"path":"../x.ts","text":""}]}""", null).Outcome);
    }
}
