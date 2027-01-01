namespace Caldril.TypeScript.Frontend.Tests;

// caldril-compile and caldril-index, run as their users run them.
public sealed class ToolchainCommandTests
{
    private static string Tool(string name)
    {
        var output = new DirectoryInfo(AppContext.BaseDirectory);
        var tools = Path.GetFullPath("../../../../../src/csharp/tools", output.FullName);
        return Path.Combine(tools, name, "bin", output.Parent!.Name, output.Name, name + ".dll");
    }

    private static Task<ToolRun> RunAsync(string tool, params string[] arguments) => Toolchain.RunAsync("dotnet", Tool(tool), arguments);

    // spec: CMP-DRIVER-008(8)
    [Theory]
    [InlineData("caldril-compile")]
    [InlineData("caldril-index")]
    public void NoPartOfTheRillLanguageShipsWithATool(string tool)
    {
        var files = Directory.GetFiles(Path.GetDirectoryName(Tool(tool))!, "*.dll").Select(Path.GetFileNameWithoutExtension).ToArray();
        Assert.Contains("Caldril.TypeScript.Frontend", files);
        Assert.DoesNotContain(files, static name => name is "Caldril.Compiler.Syntax" or "Caldril.Compiler.Semantics" or "Caldril.Compiler.Lowering" or "Caldril.Compiler.Driver");
    }

    // The tool is copied to an empty directory, so the only modules it can find are its own.
    [Fact]
    public async Task ItBuildsItsOwnRuntimeLibraryAndThenPrograms()
    {
        using var directory = TestDirectories.Create("typescript-only");
        var root = directory.FullName;
        foreach (var file in Directory.GetFiles(Path.GetDirectoryName(Tool("caldril-compile"))!))
            File.Copy(file, Path.Combine(root, Path.GetFileName(file)));
        var declarations = Directory.CreateDirectory(Path.Combine(root, "typescript"));
        foreach (var file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "typescript"), "*.d.ts"))
            File.Copy(file, Path.Combine(declarations.FullName, Path.GetFileName(file)));
        var compileTool = Path.Combine(root, "caldril-compile.dll");
        var runtime = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "std")).FullName, "Caldril.TypeScript.Runtime.rhil");

        var source = Path.Combine(root, "app.ts");
        await File.WriteAllTextAsync(source, "export function build() { console.log('built', Math.max(1, 2)); }");
        // CMP-SOURCE-004. Publish a library object and link it from an executable.
        var manifest = Path.Combine(root, "app.rproj");
        await File.WriteAllTextAsync(manifest, "module: App\nlanguage: typescript\nfiles:\n  app.ts\n");
        var early = await Toolchain.RunAsync("dotnet", compileTool, "compile", manifest, "--level", "4");
        Assert.Equal(1, early.ExitCode);
        Assert.Contains("Caldril.TypeScript.Runtime.rhil", early.StandardError, StringComparison.Ordinal);

        var library = Path.Combine(AppContext.BaseDirectory, "TestData", "runtime", "Caldril.TypeScript.Runtime.rproj");
        var built = await Toolchain.RunAsync("dotnet", compileTool, "compile", library, "--output", runtime);
        Assert.True(built.ExitCode == 0, built.StandardError);
        Assert.Equal(await File.ReadAllBytesAsync((await Toolchain.RuntimeLibraryBuild.Value).Path), await File.ReadAllBytesAsync(runtime));

        var compiled = await Toolchain.RunAsync("dotnet", compileTool, "compile", manifest, "--level", "4");
        Assert.True(compiled.ExitCode == 0, compiled.StandardError);
        var main = Path.Combine(root, "main.ts");
        await File.WriteAllTextAsync(main, "import { build } from 'App/app.ts'; build();");
        var linked = await Toolchain.RunAsync("dotnet", compileTool, "compile", main, "--level", "4", "-r", Path.Combine(root, "app.rhil"));
        Assert.True(linked.ExitCode == 0, linked.StandardError);
        var run = await Toolchain.RunAsync(Toolchain.LocateRunTool(), Path.Combine(root, "main.rmod"), "--allow", "console");
        Assert.Equal("built 2\n", run.StandardOutput.ReplaceLineEndings("\n"));
        Assert.Equal(0, run.ExitCode);

        var index = Path.Combine(root, "app.jsonl");
        Assert.Equal(0, (await RunAsync("caldril-index", "index", source, "--out", index)).ExitCode);
        Assert.Contains("\"build\"", await File.ReadAllTextAsync(index), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("caldril-compile", 2, "must use the .ts or .rproj extension", "compile", "a.caldril")]
    [InlineData("caldril-compile", 2, "Unknown command or option 'dump'", "dump", "parse", "a.caldril")]
    [InlineData("caldril-compile", 2, "Unknown option '--no-stdlib'", "compile", "a.ts", "--no-stdlib")]
    [InlineData("caldril-compile", 2, "Unknown language 'caldril'. Use ts or typescript.", "compile", "a.ts", "--lang", "caldril")]
    [InlineData("caldril-compile", 1, "does not exist", "compile", "absent.rproj")]
    [InlineData("caldril-index", 2, "unknown command or option 'lex'", "lex", "a.caldril")]
    public async Task RillInputIsRefused(string tool, int exit, string message, params string[] arguments)
    {
        var run = await RunAsync(tool, arguments);
        Assert.Equal(exit, run.ExitCode);
        Assert.Contains(message, run.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARillProjectIsRefused()
    {
        using var directory = TestDirectories.Create("caldril-project");
        var project = Path.Combine(directory.FullName, "Old.rproj");
        await File.WriteAllTextAsync(project, "module: Old\nfiles:\n  - old.caldril\n");
        var run = await RunAsync("caldril-compile", "compile", project, "--level", "4");
        Assert.Equal(1, run.ExitCode);
        Assert.Contains("'old.caldril' is a Caldril source, and this compiler builds only TypeScript.", run.StandardError, StringComparison.Ordinal);
    }
}
