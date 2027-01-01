using System.Globalization;
using System.Text.Json;
using Caldril.Compiler.Driver;
using Caldril.Tools.CompileTool;

namespace Caldril.TypeScript.Frontend.Tests;

// The command `caldril-compile fix`. What a repair and the fix are is RepairSessionTests'.
public sealed class CompileToolFixTests
{
    private const string Project = "module: app\nlanguage: typescript\nmain: main.ts\nfiles:\n  main.ts\n  shape.ts\n";
    private const string Shapes = "export class Shape { side = 1; }\r\nexport const unit = 1;\r\nexport const square = new Shape();\r\n";
    private const string Main = "import { unit, square } from \"./shape.ts\";\r\nvar s = square;\r\nconsole.log(s.side, \"abcd\".substr(unit, 2));\r\n";

    private static async Task<(int Exit, string Output, string Error)> Invoke(TestDirectory directory, params string[] args)
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var exit = await CompileToolApplication.CreateDefault(output, error, directory.FullName).RunAsync(args);
        return (exit, output.ToString().ReplaceLineEndings("\n"), error.ToString().ReplaceLineEndings("\n"));
    }

    private static string At(TestDirectory directory, string name) => Path.Combine(directory.FullName, name);

    private static async Task<TestDirectory> ProjectAsync()
    {
        var directory = TestDirectories.Create("ts-fix");
        await Toolchain.CopyRuntimeLibraryAsync(At(directory, "std"));
        await File.WriteAllTextAsync(At(directory, "app.rproj"), Project);
        await File.WriteAllTextAsync(At(directory, "main.ts"), Main);
        await File.WriteAllTextAsync(At(directory, "shape.ts"), Shapes);
        return directory;
    }

    // spec: CMP-DRIVER-009(1)
    [Fact]
    public async Task ItListsEachRepairAndWritesNothing()
    {
        using var directory = await ProjectAsync();
        var result = await Invoke(directory, "fix", "app.rproj");
        Assert.True(result.Exit == 0, result.Error);
        Assert.Contains("main.ts:2:5/let: the fix\n", result.Output, StringComparison.Ordinal);
        Assert.Contains("main.ts:3:21/substr-slice: holds, and may change what the program does\n", result.Output, StringComparison.Ordinal);
        Assert.Contains("2 errors, 2 repairs, 1 fix.\n", result.Output, StringComparison.Ordinal);
        Assert.Equal(Main, await File.ReadAllTextAsync(At(directory, "main.ts")));
        Assert.False(File.Exists(At(directory, "app.rmod")));
    }

    // spec: CMP-DRIVER-009(3), CMP-SOURCE-006(3)
    [Fact]
    public async Task AllAppliesTheFixesAndApplyTheRepairsNamed()
    {
        using var directory = await ProjectAsync();
        var dry = await Invoke(directory, "fix", "app.rproj", "--all", "--dry-run");
        Assert.StartsWith("Would apply: main.ts:2:5/let.", dry.Output, StringComparison.Ordinal);
        Assert.Equal(Main, await File.ReadAllTextAsync(At(directory, "main.ts")));

        var all = await Invoke(directory, "fix", "app.rproj", "--all");
        Assert.True(all.Exit == 0, all.Error);
        var typed = Main.Replace("var s", "let s", StringComparison.Ordinal);
        Assert.Equal(typed, await File.ReadAllTextAsync(At(directory, "main.ts")));

        var one = await Invoke(directory, "fix", "app.rproj", "--apply", "main.ts:3:21/substr-slice");
        Assert.True(one.Exit == 0, one.Error);
        Assert.Equal(typed.Replace("substr(unit, 2)", "slice(unit, unit + 2)", StringComparison.Ordinal), await File.ReadAllTextAsync(At(directory, "main.ts")));
        Assert.Equal("The program has no errors.\n", (await Invoke(directory, "fix", "app.rproj")).Output);
        Assert.Equal(Shapes, await File.ReadAllTextAsync(At(directory, "shape.ts")));
        Assert.Equal(3, Directory.GetFiles(directory.FullName).Length);
    }

    // spec: CMP-DRIVER-009(3). One repair that is not there, or does not hold, and nothing is written.
    [Theory]
    [InlineData("main.ts:9:1/let", "has no repair 'main.ts:9:1/let'")]
    [InlineData("main.ts:2:11/insert-new", "Not applied: main.ts:2:11/insert-new. The edited program has an error")]
    public async Task ARepairThatCannotBeMadeLeavesTheSources(string id, string expected)
    {
        using var directory = await ProjectAsync();
        const string main = "class A {}\nconst a = A();\nvar n = 1;";
        await File.WriteAllTextAsync(At(directory, "main.ts"), main);
        var result = await Invoke(directory, "fix", "app.rproj", "--apply", id);
        Assert.Equal(1, result.Exit);
        Assert.Contains(expected, result.Error, StringComparison.Ordinal);
        Assert.Equal(main, await File.ReadAllTextAsync(At(directory, "main.ts")));
    }

    // spec: CMP-DRIVER-009(4). The file that changed need not be the one the repair edits.
    [Fact]
    public async Task ASourceThatChangedMeanwhileStopsTheCommand()
    {
        using var directory = await ProjectAsync();
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var application = new CompileToolApplication(output, error, directory.FullName, At(directory, "std"))
        {
            Files = new ChangedOnSecondRead(At(directory, "shape.ts"), "export const unit = 2;"),
        };
        Assert.Equal(1, await application.RunAsync(["fix", "app.rproj", "--all"]));
        Assert.Contains("shape.ts' changed while its repairs were checked. Nothing was written", error.ToString(), StringComparison.Ordinal);
        Assert.Equal(Main, await File.ReadAllTextAsync(At(directory, "main.ts")));
        Assert.Equal("export const unit = 2;", await File.ReadAllTextAsync(At(directory, "shape.ts")));
    }

    private sealed class ChangedOnSecondRead(string changed, string text) : ICompilerFileSystem
    {
        private readonly PhysicalCompilerFileSystem files = new();
        private int reads;

        public bool FileExists(string path) => files.FileExists(path);

        public string CanonicalPath(string path) => files.CanonicalPath(path);

        public ValueTask<string> ReadAllTextAsync(string path, CancellationToken cancellationToken) => files.ReadAllTextAsync(path, cancellationToken);

        public async ValueTask<ReadOnlyMemory<byte>> ReadAllBytesAsync(string path, CancellationToken cancellationToken)
        {
            if (path == changed && ++reads == 2)
                await File.WriteAllTextAsync(path, text, cancellationToken);
            return await files.ReadAllBytesAsync(path, cancellationToken);
        }
    }

    // spec: CMP-DRIVER-009(5), CMP-SOURCE-009(4)
    [Fact]
    public async Task DiagnosticsAreWrittenAsCompileWritesThemWithEachRepairsIdAndState()
    {
        using var directory = await ProjectAsync();
        const string main = "import { Shape, unit } from \"./shape.ts\";\nvar s: Shape = new Shape();\n\n" +
            "const n: number = 1;\nconsole.log(s.side, \"abcd\".substr(unit, 2), n);\n";
        await File.WriteAllTextAsync(At(directory, "main.ts"), main);
        await File.WriteAllTextAsync(At(directory, "shape.ts"), Shapes);
        Assert.Equal(1, (await Invoke(directory, "compile", "--level", "4", "app.rproj", "--diagnostics-out", "compile.json")).Exit);
        var result = await Invoke(directory, "fix", "app.rproj", "--diagnostics-out", "fix.json");
        Assert.True(result.Exit == 0, result.Error);
        Assert.Contains("main.ts:2:5/let: the fix\n", result.Output, StringComparison.Ordinal);
        Assert.Equal(main, await File.ReadAllTextAsync(At(directory, "main.ts")));

        using var compiled = JsonDocument.Parse(await File.ReadAllTextAsync(At(directory, "compile.json")));
        using var written = JsonDocument.Parse(await File.ReadAllTextAsync(At(directory, "fix.json")));
        Assert.Equal(compiled.RootElement.EnumerateArray().Select(Place), written.RootElement.EnumerateArray().Select(Place));
        Assert.DoesNotContain("\"state\"", compiled.RootElement.GetRawText(), StringComparison.Ordinal);
        var fixes = written.RootElement.EnumerateArray().SelectMany(static entry =>
            entry.TryGetProperty("fixes", out var found) ? found.EnumerateArray().ToArray() : []).ToArray();
        var states = fixes.Select(static fix => $"{fix.GetProperty("id").GetString()} {fix.GetProperty("state").GetString()}").ToArray();
        Assert.Contains("main.ts:2:5/let the-fix", states);
        Assert.Contains("main.ts:5:21/substr-slice holds", states);
        var edit = fixes.Single(static fix => fix.GetProperty("name").GetString() == "substr-slice").GetProperty("edits");
        Assert.All(edit.EnumerateArray(), place => Assert.Equal(At(directory, "main.ts"), place.GetProperty("path").GetString()));

        static string Place(JsonElement entry) => string.Join('|', "code message path line column start length".Split(' ')
            .Select(name => entry.TryGetProperty(name, out var value) ? value.ToString() : "-"));
    }

    // spec: CMP-DRIVER-009(5)
    [Fact]
    public async Task ARepairThatDoesNotHoldIsWrittenAsDeclined()
    {
        using var directory = await ProjectAsync();
        await File.WriteAllTextAsync(At(directory, "main.ts"), "class A {}\nconst a = A();\nvar n = 1;");
        await Invoke(directory, "fix", "app.rproj", "--diagnostics-out", "fix.json");
        using var written = JsonDocument.Parse(await File.ReadAllTextAsync(At(directory, "fix.json")));
        var states = written.RootElement.EnumerateArray().SelectMany(static entry => entry.GetProperty("fixes").EnumerateArray())
            .ToDictionary(static fix => fix.GetProperty("name").GetString()!, static fix => fix.GetProperty("state").GetString());
        Assert.Equal("declined", states["insert-new"]);
    }

    // spec: CMP-SOURCE-009(4). A project file's own errors are at their line of it.
    [Theory]
    [InlineData("fix")]
    [InlineData("compile")]
    public async Task AProjectFilesErrorsArePlacedInIt(string command)
    {
        using var directory = await ProjectAsync();
        await File.WriteAllTextAsync(At(directory, "app.rproj"), "module: app\r\nmain: main.ts\r\nfiles:\r\n  main.ts\r\n  shape.js \r\n");
        Assert.Equal(1, (await Invoke(directory, command, "--level", "4", "app.rproj", "--diagnostics-out", "out.json")).Exit);
        using var written = JsonDocument.Parse(await File.ReadAllTextAsync(At(directory, "out.json")));
        var entry = Assert.Single(written.RootElement.EnumerateArray());
        Assert.Equal(At(directory, "app.rproj"), entry.GetProperty("path").GetString());
        Assert.Equal((5, 3, 8), (entry.GetProperty("line").GetInt32(), entry.GetProperty("column").GetInt32(), entry.GetProperty("length").GetInt32()));
    }

    [Fact]
    public async Task ASourceKeepsItsByteOrderMarkAndPermissions()
    {
        using var directory = TestDirectories.Create("ts-fix-bytes");
        await Toolchain.CopyRuntimeLibraryAsync(At(directory, "std"));
        var path = At(directory, "app.ts");
        await File.WriteAllBytesAsync(path, [0xEF, 0xBB, 0xBF, .. "console.log(\"é\".substr(0));"u8]);
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var result = await Invoke(directory, "fix", "app.ts", "--all");
        Assert.True(result.Exit == 0, result.Error);
        Assert.Equal([0xEF, 0xBB, 0xBF, .. "console.log(\"é\".slice(0));"u8], await File.ReadAllBytesAsync(path));
        if (!OperatingSystem.IsWindows())
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(path));
    }

    [Fact]
    public async Task ASourceBehindALinkIsWrittenWhereItIs()
    {
        using var directory = TestDirectories.Create("ts-fix-link");
        await Toolchain.CopyRuntimeLibraryAsync(At(directory, "std"));
        await File.WriteAllTextAsync(At(directory, "real.ts"), "console.log(\"abc\".substr(1));");
        try
        {
            File.CreateSymbolicLink(At(directory, "app.ts"), At(directory, "real.ts"));
        }
        catch (IOException error) when (OperatingSystem.IsWindows() && (error.HResult & 0xffff) == 1314)
        {
            Assert.Skip("Creating symbolic links on Windows requires Developer Mode or the symbolic link privilege.");
        }
        var result = await Invoke(directory, "fix", "app.ts", "--all");
        Assert.True(result.Exit == 0, result.Error);
        Assert.Equal("console.log(\"abc\".slice(1));", await File.ReadAllTextAsync(At(directory, "real.ts")));
        Assert.NotNull(new FileInfo(At(directory, "app.ts")).LinkTarget);
    }

    [Theory]
    [InlineData("--level requires", "app.ts", "--level", "1")]
    [InlineData("--dry-run goes with", "app.ts", "--dry-run")]
    [InlineData("not both", "app.ts", "--all", "--apply", "x")]
    [InlineData("does not accept -o", "app.ts", "-o", "x.rmod")]
    [InlineData("does not accept --debug", "app.ts", "--debug")]
    [InlineData("does not accept --names", "app.ts", "--names")]
    [InlineData("goes with the list of repairs", "app.ts", "--all", "--diagnostics-out", "x.json")]
    [InlineData("exactly one", "--all")]
    [InlineData("requires a value", "app.ts", "--apply")]
    [InlineData("must use the .ts or .rproj extension", "missing.js")]
    public async Task AWrongCommandSaysWhatToWrite(string expected, params string[] args)
    {
        using var directory = TestDirectories.Create("ts-fix-usage");
        var result = await Invoke(directory, ["fix", .. args]);
        Assert.Equal(2, result.Exit);
        Assert.Contains(expected, result.Error, StringComparison.Ordinal);
    }

    // spec: CMP-DRIVER-009(2), CMP-HIL-001(1)
    [Fact]
    public async Task TheSelectedLevelAlsoChecksEdits()
    {
        using var directory = await ProjectAsync();
        const string source = "class A {}\nconst a = A();\nvar n = 1;";
        await File.WriteAllTextAsync(At(directory, "main.ts"), source);
        var run = await Invoke(directory, "fix", "app.rproj", "--level", "2", "--apply", "main.ts:2:11/insert-new");
        Assert.True(run.Exit == 0, run.Error);
        Assert.Equal(source.Replace("= A()", "= new A()", StringComparison.Ordinal), await File.ReadAllTextAsync(At(directory, "main.ts")));
    }

    [Fact]
    public async Task HelpNamesTheCommand()
    {
        using var directory = TestDirectories.Create("ts-fix-help");
        Assert.Contains("--apply <id>", (await Invoke(directory, "help", "fix")).Output, StringComparison.Ordinal);
        Assert.Equal((await Invoke(directory, "help", "fix")).Output, (await Invoke(directory, "fix", "--help")).Output);
        Assert.Contains("caldril-compile fix", (await Invoke(directory, "help")).Output, StringComparison.Ordinal);
    }
}
