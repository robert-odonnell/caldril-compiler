using System.Globalization;
using Caldril.Tools.CompileTool;

namespace Caldril.TypeScript.Frontend.Tests;

// How a TypeScript program's relative imports find their sources (profile section 8.1), and how
// caldril-compile finds them from one entry file (CMP-SOURCE-003(4)).
public sealed class TypeScriptEntryTests
{
    private static async Task<(int Exit, string Output, string Error)> CompileToolAsync(string root, params string[] args)
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var exit = await new CompileToolApplication(output, error, root, Path.Combine(root, "std")).RunAsync(args);
        return (exit, output.ToString(), error.ToString());
    }

    private static async Task<string> ToolchainBesideAsync(string root)
    {
        var std = Directory.CreateDirectory(Path.Combine(root, "std")).FullName;
        await Toolchain.CopyRuntimeLibraryAsync(std);
        return std;
    }

    private static async Task WriteAsync(string root, string path, string text)
    {
        var full = Path.Combine(root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        await File.WriteAllTextAsync(full, text);
    }

    // spec: CMP-SOURCE-003(4)
    [Fact]
    public async Task AnEntryFileBringsInTheSourcesItsImportsName()
    {
        using var dir = TestDirectories.Create("ts-entry");
        var root = dir.FullName;
        await ToolchainBesideAsync(root);
        // Only import and export declarations and import types are read: the comment and the string name a
        // source that does not compile, and the entry still does.
        await WriteAsync(root, "app/main.ts", """
            // import { broken } from "./broken";
            import { total } from "./lib";
            import { scale } from "./util.js";
            const text = "import './broken'";
            const count: import("./types").Count = scale(total());
            console.log(count, text);
            """);
        await WriteAsync(root, "app/lib/index.ts", """export { total } from "./sum";""");
        await WriteAsync(root, "app/lib/sum.ts", """import { base } from "../shared.ts"; export function total(): number { return base + 1; }""");
        await WriteAsync(root, "app/shared.ts", "export const base = 20;");
        await WriteAsync(root, "app/util.ts", "export function scale(n: number): number { return n * 2; }");
        await WriteAsync(root, "app/types.ts", "export type Count = number;");
        await WriteAsync(root, "app/broken.ts", "export const broken: number = ;");
        var result = await CompileToolAsync(root, "compile", "--level", "4", "app/main.ts");
        Assert.True(result.Exit == 0, result.Error);
        var run = await Toolchain.RunAsync(Toolchain.LocateRunTool(), Path.Combine(root, "app", "main.rmod"),
            "--allow", "console");
        Assert.Equal("", run.StandardError);
        Assert.Equal("42 import './broken'\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    // spec: CMP-SOURCE-003(4)
    [Fact]
    public async Task AnImportThatNamesNoSourceIsRefusedListingTheFound()
    {
        using var dir = TestDirectories.Create("ts-entry-missing");
        var root = dir.FullName;
        await ToolchainBesideAsync(root);
        await WriteAsync(root, "main.ts", """import { a } from "./a"; import { b } from "./missing"; console.log(a + b);""");
        await WriteAsync(root, "a.ts", "export const a = 1;");
        var result = await CompileToolAsync(root, "compile", "--level", "4", "main.ts");
        Assert.Equal((int)CompileToolExitCode.CompilationFailed, result.Exit);
        Assert.Contains("The project lists the files main.ts, a.ts", result.Error, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(root, "main.rmod")));
    }

    // spec: TS-PROJECT-002(2)
    [Fact]
    public async Task AnImportThatFitsTwoFilesBesideASingleFileIsRefused()
    {
        using var dir = TestDirectories.Create("ts-entry-two");
        var root = dir.FullName;
        await ToolchainBesideAsync(root);
        await WriteAsync(root, "main.ts", """import { value } from "./lib"; console.log(value);""");
        await WriteAsync(root, "lib.ts", "export const value = 1;");
        await WriteAsync(root, "lib/index.ts", "export const value = 2;");
        var refused = await CompileToolAsync(root, "compile", "--level", "4", "main.ts");
        Assert.Equal((int)CompileToolExitCode.CompilationFailed, refused.Exit);
        Assert.Contains("'./lib' fits more than one file: 'lib.ts' and 'lib/index.ts'", refused.Error, StringComparison.Ordinal);
    }

    // spec: CMP-SOURCE-003(4), CMP-EMIT-013(2)
    [Fact]
    public async Task ImportsStayInsideTheSourceRoot()
    {
        using var dir = TestDirectories.Create("ts-entry-root");
        var root = dir.FullName;
        await ToolchainBesideAsync(root);
        await WriteAsync(root, "app/main.ts", """import { value } from "../lib"; console.log(value);""");
        await WriteAsync(root, "lib.ts", "export const value = 42;");

        // The entry's directory is the root by default, and ../lib.ts is outside it.
        var refused = await CompileToolAsync(root, "compile", "--level", "4", "app/main.ts");
        Assert.Equal((int)CompileToolExitCode.CompilationFailed, refused.Exit);
        Assert.Contains("Cannot find module '../lib'", refused.Error, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(root, "app", "main.rmod")));

        // A root below the entry leaves the entry itself outside.
        var inner = await CompileToolAsync(root, "compile", "--level", "4", "app/main.ts", "--source-root", "app/inner");
        Assert.Equal((int)CompileToolExitCode.CompilationFailed, inner.Exit);
        Assert.Contains("outside the source root", inner.Error, StringComparison.Ordinal);

        var metadata = await CompileToolAsync(root, "compile", "--level", "4", "app/main.ts", "--source-root", ".", "--metadata");
        Assert.True(metadata.Exit == 0, metadata.Error);
        Assert.Contains("app/main.ts", metadata.Output, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(root, "app", "main.rmod")));

        var compiled = await CompileToolAsync(root, "compile", "--level", "4", "app/main.ts", "--source-root", ".");
        Assert.True(compiled.Exit == 0, compiled.Error);
        var run = await Toolchain.RunAsync(Toolchain.LocateRunTool(), Path.Combine(root, "app", "main.rmod"),
            "--allow", "console");
        Assert.Equal("42\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Theory]
    [InlineData("\"./lib/a.ts\"")]
    [InlineData("\"./lib/a\"")]
    [InlineData("'./lib/\\u0061'")]
    [InlineData("\"./lib/a.js\"")]
    [InlineData("\"./lib\"")]
    [InlineData("\"./lib/\"")]
    public async Task ARelativeSpecifierNamesTheListedSource(string literal)
    {
        var run = await Toolchain.CompileProjectAndRunAsync("app.ts",
        [
            ("app.ts", $"import {{ a }} from {literal};\nconsole.log(a);"),
            ("lib/a.ts", "export const a = 1;"),
            ("lib/index.ts", "export { a } from \"./a.js\";")
        ]);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("1\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task APathWithItsEndingNamesOneFileAndReExportsResolve()
    {
        var run = await Toolchain.CompileProjectAndRunAsync("main.ts",
        [
            ("main.ts", """import { n } from "./values.ts"; import { m } from "./util"; console.log(n + m);"""),
            ("values.ts", "export const n = 2;"),
            ("values/index.ts", "export const n = 0;"),
            ("util/index.ts", """export { m } from "../lib.js";"""),
            ("lib.ts", "export const m = 40;")
        ]);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("42\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    // A host may do the first command's one-time work before there is a command. What keeps it from
    // being done is thrown there, and reported again by the compile; once done, doing it again is harmless.
    // spec: CMP-SOURCE-005(7)
    [Fact]
    public async Task AHostCanDoTheFirstCommandsWorkAhead()
    {
        using var dir = TestDirectories.Create("ts-entry-warm");
        var root = dir.FullName;
        var library = Path.Combine(await ToolchainBesideAsync(root), "Caldril.TypeScript.Runtime.rhil");
        await WriteAsync(root, "main.ts", "await Promise.resolve(1).then(n => console.log(n));");
        var intact = await File.ReadAllBytesAsync(library);
        await File.WriteAllBytesAsync(library, intact[..(intact.Length / 2)]);

        using var output = new StringWriter(CultureInfo.InvariantCulture);
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var application = new CompileToolApplication(output, error, root, Path.Combine(root, "std"));
        var refused = await Assert.ThrowsAsync<InvalidDataException>(() => application.WarmTypeScriptAsync());
        Assert.StartsWith("Cannot read the TypeScript runtime library", refused.Message, StringComparison.Ordinal);
        Assert.Equal((int)CompileToolExitCode.CompilationFailed, await application.RunAsync(["compile", "--level", "4", "main.ts"]));
        Assert.Contains(refused.Message, error.ToString(), StringComparison.Ordinal);

        await File.WriteAllBytesAsync(library, intact);
        await application.WarmTypeScriptAsync();
        await application.WarmTypeScriptAsync();
        Assert.Equal((int)CompileToolExitCode.Success, await application.RunAsync(["compile", "--level", "4", "main.ts"]));
        var warmed = await File.ReadAllBytesAsync(Path.Combine(root, "main.rmod"));
        var plain = await CompileToolAsync(root, "compile", "--level", "4", "main.ts");
        Assert.True(plain.Exit == 0, plain.Error);
        Assert.Equal(await File.ReadAllBytesAsync(Path.Combine(root, "main.rmod")), warmed);
    }
}
