using System.Globalization;
using Caldril.Tools.Hil;
using Caldril.TypeScript.Frontend.Hil;

namespace Caldril.Hil.Run.Tests;

public sealed partial class Programs
{
    private static readonly string Root = Path.Combine(AppContext.BaseDirectory, "Programs");
    private static readonly string Lib = Caldril.TypeScript.Frontend.Hil.TypeScriptDeclarations.Directory;
    internal static readonly Lazy<System.Collections.Immutable.ImmutableArray<Caldril.TypeScript.Frontend.TypeScriptSourceFile>> Library =
        new(() => ProjectSources.Library(Lib, "lib.esnext.full.d.ts"));

    public static TheoryData<string> Files => [.. Directory.GetFiles(Root, "*.ts*").Select(path => Path.GetFileName(path)!).Order(StringComparer.Ordinal)];

    [Theory]
    [InlineData("while (true) {}", "Step limit")]
    [InlineData("/^(a+)+$/.test('aaaaaaaaaaaaaaaaaaaaaa!')", "Step limit")]
    [InlineData("new ArrayBuffer(100000000)", "Allocation limit")]
    [InlineData("function f(){return 1 + f()} f()", "Uncaught RangeError: Maximum call stack size exceeded")]
    [InlineData("async function f() { await 0; while(true) {} } f()", "Step limit")]
    public void LimitsEndTheRun(string source, string reason)
    {
        var program = HilCompiler.Compile("limits", [new("limits.ts", source)], Library.Value);
        var result = Runner.Run(program, TextWriter.Null, new(10_000, 20, 16 << 20));
        Assert.Equal(reason, result.Error);
    }

    // Update and object initializer early errors, ECMA-262 13.4 and 13.2.5.1.
    [Theory]
    [InlineData("throw 4; function unused() { return { __proto__: {}, '__proto__': null }; }")]
    [InlineData("throw 4; ++this;")]
    public void InvalidSyntaxPreventsExecution(string source)
    {
        var program = HilCompiler.Compile("literal", [new("literal.js", source)], Library.Value);
        Assert.Equal("SyntaxError", Runner.Run(program, TextWriter.Null).Thrown);
    }

    [Theory]
    [InlineData("source.js")]
    [InlineData("realms.js")]
    [InlineData("shadow.js")]
    [InlineData("atomics.js")]
    [InlineData("agent.js")]
    [InlineData("grow.js")]
    public void Hosted(string file)
    {
        var source = File.ReadAllText(Path.Combine(Root, file));
        var program = HilCompiler.Compile(file, [new(file, source) { Format = Caldril.TypeScript.Frontend.JavaScriptFormat.Script }], Library.Value);
        Check(program, source, host: new(BindingsGlobal: "host", Compile: Standard.Compiler(Library.Value)));
    }

    [Theory]
    [InlineData("eval.js")]
    [InlineData("construct.js")]
    [InlineData("method.js")]
    public void FromText(string file)
    {
        var source = File.ReadAllText(Path.Combine(Root, file));
        var program = HilCompiler.Compile(file, [new(file, source) { Format = Caldril.TypeScript.Frontend.JavaScriptFormat.Script }], Library.Value);
        Assert.Equal("EvalError", Runner.Run(program, TextWriter.Null).Thrown);
        Check(program, source, host: new(Compile: Standard.Compiler(Library.Value)));
    }

    [Theory, MemberData(nameof(Files))]
    public void WritesExpectedLines(string file)
    {
        var path = Path.Combine(Root, file);
        var source = File.ReadAllText(path);
        var options = file is "sloppy.ts" or "script.ts" ? HilCompiler.Ordinary with { Strict = false, AlwaysStrict = false, ModuleDetection = "legacy" } : HilCompiler.Ordinary;
        if (file == "element.tsx") options = options with { Jsx = "react" };
        if (file == "legacyDecorators.ts") options = options with { ExperimentalDecorators = true, EmitDecoratorMetadata = true };
        if (file == "assignFields.ts") options = options with { UseDefineForClassFields = false };
        var program = HilCompiler.Compile(file, [new(file, source)], Library.Value, options: options);
        Check(program, source);
    }

    [Theory]
    [InlineData("modules")]
    [InlineData("cycles")]
    [InlineData("exports")]
    [InlineData("defaults")]
    [InlineData("dynamic")]
    [InlineData("imports")]
    [InlineData("common")]
    public void ModuleProgram(string directory)
    {
        var root = Path.Combine(Root, directory);
        var sources = new ProjectSources(root, [], ProjectSources.Sources(root));
        var entry = directory == "common" ? "main.cts" : "main.ts";
        Check(HilCompiler.Compile(directory, sources.Files, Library.Value, sources.Resolve),
            File.ReadAllText(Path.Combine(root, entry)), entry);
    }

    [Theory]
    [InlineData("later.mjs")]
    [InlineData("source.mjs")]
    [InlineData("data.mjs")]
    public void Phases(string entry)
    {
        ProjectSources.WithJavaScript = true;
        var root = Path.Combine(Root, "phases");
        var sources = new ProjectSources(root, [], ProjectSources.Sources(root));
        Dictionary<string, byte[]> bytes = new() { ["list.json"] = "[3,5]"u8.ToArray(), ["label.txt"] = "One"u8.ToArray() };
        Check(HilCompiler.Compile("phases", sources.Files, Library.Value, sources.Resolve),
            File.ReadAllText(Path.Combine(root, entry)), entry, new(DataModules: bytes));
    }

    // Files of JavaScript: a module that takes from CommonJS ones.
    [Fact]
    public void CommonJsProgram()
    {
        ProjectSources.WithJavaScript = true;
        var root = Path.Combine(Root, "common");
        var sources = new ProjectSources(root, [], ProjectSources.Sources(root));
        Check(HilCompiler.Compile("common", sources.Files, Library.Value, sources.Resolve), File.ReadAllText(Path.Combine(root, "main.mjs")), "main.mjs");
    }

    [Theory]
    [InlineData(null, "d8.ts", 1, "Uncaught ReferenceError: f is not defined")]
    [InlineData("steps.ts", "steps.ts", 11, "Uncaught ReferenceError: Cannot access 'un' before initialization")]
    public async Task Everything(string? entry, string file, int line, string reason)
    {
        // The ambient declaration in d8 supplies no global f for its default export.
        // In steps, un is read in the temporal dead zone. Neither path has logged yet.
        var root = Path.Combine(AppContext.BaseDirectory, "Everything");
        var sources = new ProjectSources(root, [], ProjectSources.Sources(root));
        // Checking the combined corpus with the full standard declarations can
        // exhaust a Windows test worker's default stack before the runner starts.
        var compiled = new TaskCompletionSource<Program>(TaskCreationOptions.RunContinuationsAsynchronously);
        new Thread(() =>
        {
            try { compiled.SetResult(HilCompiler.Compile("everything", sources.Own, Library.Value.AddRange(sources.Imported), sources.Resolve, isOwn: sources.IsOwn)); }
            catch (Exception e) { compiled.SetException(e); }
        }, 16 << 20).Start();
        var program = await compiled.Task;
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        var result = Runner.Run(program, writer, entry: entry);
        Assert.Empty(writer.ToString());
        Assert.Equal(reason, result.Error);
        Assert.Equal(file, result.At?.File);
        Assert.Equal(line, result.At?.Line);
    }

    private static void Check(Program program, string source, string? entry = null, Host? host = null)
    {
        Assert.Empty(program.Refused);
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        var result = Runner.Run(program, writer, entry: entry, host: host);
        if (program.Modules.Any(m => m.File == "depth.ts"))
            Assert.True(elapsed.Elapsed < TimeSpan.FromSeconds(8), $"Deep calls took {elapsed.Elapsed}");
        var expected = string.Join("\n", source.ReplaceLineEndings("\n").Split('\n').Where(s => s.StartsWith("// > ", StringComparison.Ordinal)).Select(s => s[5..]));
        var actual = (writer.ToString().ReplaceLineEndings("\n") + result.Error).TrimEnd('\n');
        Assert.True(expected == actual, $"Expected {expected}\nGot {actual} at {result.At}\n{string.Concat(program.Modules.Select(m => Printer.Print(m, true)))}");
    }
}
