using System.Globalization;
using System.Text.Json;
using Caldril.Modules;
using Caldril.Tools.CompileTool;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class CompileToolOptionTests
{
    private static async Task<(int Exit, string Output, string Error)> Invoke(string root, params string[] args)
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var exit = await new CompileToolApplication(output, error, root, Path.Combine(root, "std")).RunAsync(args);
        return (exit, output.ToString(), error.ToString());
    }

    // spec: CMP-DRIVER-003(1), CMP-SOURCE-005(3), CMP-SOURCE-005(6)
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExplicitReferencesSupplyNamedModules(bool project)
    {
        using var dir = TestDirectories.Create("ts-references");
        var root = dir.FullName;
        var greeter = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Greeter", [], ("greet.ts", "export function greet(name: string): string { return 'hello ' + name; }"));
        var roots = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Roots", [], ("roots.ts", "export function root(value: number): number { return Math.sqrt(value); }"));
        await File.WriteAllTextAsync(Path.Combine(root, "app.ts"),
            "import { greet } from 'Greeter/greet.ts'; import { root } from 'Roots/roots.ts'; console.log(greet('Caldril'), root(4));");
        // Paths in the manifest resolve from its directory. A module is found by its identity,
        // whatever its file is called.
        File.Copy(roots.Path, Path.Combine(root, "explicit.rhil"));
        File.Copy(greeter.Path, Path.Combine(root, "Greeter.rhil"));
        await Toolchain.CopyRuntimeLibraryAsync(Path.Combine(root, "std"));
        await File.WriteAllTextAsync(Path.Combine(root, "app.rproj"),
            "module: app\nlanguage: typescript\nmain: app.ts\nfiles:\n  app.ts\nreferences:\n  Greeter.rhil\n");
        string[] input = project ? ["app.rproj"] : ["--lang", "typescript", "app.ts", "-r", "Greeter.rhil"];
        var result = await Invoke(root, ["compile", "--level", "4", .. input, "--reference", "explicit.rhil"]);
        Assert.True(result.Exit == 0, result.Error);
        var path = Path.Combine(root, "app.rmod");
        var image = ModuleReader.Read(await File.ReadAllBytesAsync(path));
        Assert.Empty(image.References);
        Assert.Equal(["Greeter", "Roots"], image.Origins.Where(o => o.Identity.Value != "Caldril.TypeScript.Runtime")
            .Select(o => o.Identity.Value).Order(StringComparer.Ordinal));
        var run = await Toolchain.RunAsync(Toolchain.LocateRunTool(), path, "--allow", "console");
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("hello Caldril 2\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // spec: CMP-DRIVER-003(1), CMP-EMIT-013(2)
    [Theory]
    [InlineData(null)]
    [InlineData("ts")]
    [InlineData("typescript")]
    public async Task SourceRootDoesNotChangeAStdFreeProgramsBytes(string? language)
    {
        using var dir = TestDirectories.Create("ts-source-root");
        var root = dir.FullName;
        await Toolchain.CopyRuntimeLibraryAsync(Path.Combine(root, "std"));
        var source = Directory.CreateDirectory(Path.Combine(root, "src")).FullName;
        await File.WriteAllTextAsync(Path.Combine(source, "app.ts"), "function twice(x: number) { return x * 2; } twice(21);");
        string[] args = ["compile", "src/app.ts", .. language is null ? Array.Empty<string>() : ["--lang", language]];
        var first = await Invoke(root, args);
        Assert.True(first.Exit == 0, first.Error);
        var path = Path.Combine(source, "app.rmod");
        var bytes = await File.ReadAllBytesAsync(path);
        Assert.Empty(ModuleReader.Read(bytes).References);
        var second = await Invoke(root, [.. args, "--source-root", "elsewhere"]);
        Assert.True(second.Exit == 0, second.Error);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(path));
        var run = await Toolchain.RunAsync(Toolchain.LocateRunTool(), path);
        Assert.Equal(0, run.ExitCode);
    }

    // spec: CMP-SOURCE-005(7). The driver must identify the missing implicit reference.
    [Theory]
    [InlineData("Math.hypot(3, 4);")]
    [InlineData("new Error('failure');")]
    [InlineData("async function answer(): Promise<number> { return 42; } await answer();")]
    public async Task AUseRequiringALibraryNamesItsDependency(string source)
    {
        using var dir = TestDirectories.Create("ts-no-std");
        await File.WriteAllTextAsync(Path.Combine(dir.FullName, "app.ts"), source);
        var result = await Invoke(dir.FullName, "compile", "app.ts", "--lang", "typescript");
        Assert.Equal((int)CompileToolExitCode.CompilationFailed, result.Exit);
        var path = Path.Combine(dir.FullName, "std", "Caldril.TypeScript.Runtime.rhil");
        Assert.Equal($"error RILL0600: Missing TypeScript runtime library '{path}'.", result.Error.TrimEnd());
        Assert.False(File.Exists(Path.Combine(dir.FullName, "app.rmod")));
    }

    // Printing and letter case are the program's own code.
    [Fact]
    public async Task AProgramPrintsAndConvertsCase()
    {
        using var dir = TestDirectories.Create("ts-no-std-print");
        var root = dir.FullName;
        await Toolchain.CopyRuntimeLibraryAsync(Path.Combine(root, "std"));
        await File.WriteAllTextAsync(Path.Combine(root, "app.ts"),
            "console.log('straße é'.toUpperCase(), 1.5, true); console.error('ΟΔΟΣ ΣΑΣ'.toLowerCase()); console.log('');");
        var build = await Invoke(root, "compile", "--level", "4", "app.ts", "--lang", "typescript");
        Assert.True(build.Exit == 0, build.Error);
        var path = Path.Combine(root, "app.rmod");
        Assert.Empty(ModuleReader.Read(await File.ReadAllBytesAsync(path)).References);
        var run = await Toolchain.RunAsync(Toolchain.LocateRunTool(), path, "--allow", "console");
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("STRASSE É 1.5 true\n\n", run.StandardOutput.Replace("\r\n", "\n"));
        Assert.Equal("οδος σας\n", run.StandardError.Replace("\r\n", "\n"));
    }

    // A host keeps the runtime library it verified, for the same bytes only: changed ones are read and refused.
    [Fact]
    public async Task ARuntimeLibraryThatChangesBetweenCommandsIsReadAgain()
    {
        using var dir = TestDirectories.Create("ts-runtime-library-kept");
        var root = dir.FullName;
        var (std, app) = (Path.Combine(root, "std"), Path.Combine(root, "app.rmod"));
        await Toolchain.CopyRuntimeLibraryAsync(std);
        var library = Path.Combine(std, Caldril.TypeScript.Runtime.RuntimeModule.FileName);
        var sound = await File.ReadAllBytesAsync(library);
        await File.WriteAllTextAsync(Path.Combine(root, "app.ts"), "console.log(Math.hypot(3, 4));");
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var host = new CompileToolApplication(TextWriter.Null, error, root, Path.Combine(root, "std"));
        Task<int> Compile() => host.RunAsync(["compile", "--level", "4", "app.ts", "--lang", "typescript"]);

        Assert.True(await Compile() == 0, error.ToString());
        var first = await File.ReadAllBytesAsync(app);
        Assert.True(await Compile() == 0, error.ToString());
        Assert.Equal(first, await File.ReadAllBytesAsync(app));

        await File.WriteAllBytesAsync(library, sound[..^1]);
        Assert.Equal((int)CompileToolExitCode.CompilationFailed, await Compile());
        Assert.Contains("Cannot read the TypeScript runtime library", error.ToString());

        await File.WriteAllBytesAsync(library, sound);
        Assert.Equal(0, await Compile());
        Assert.Equal(first, await File.ReadAllBytesAsync(app));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InspectionHonorsTheRequestedDiagnosticLimit(bool project)
    {
        using var dir = TestDirectories.Create("ts-error-limit");
        await Toolchain.CopyRuntimeLibraryAsync(Path.Combine(dir.FullName, "std"));
        await File.WriteAllTextAsync(Path.Combine(dir.FullName, "bad.ts"),
            string.Join("\n", Enumerable.Range(0, 65).Select(i => $"unknown{i};")));
        await File.WriteAllTextAsync(Path.Combine(dir.FullName, "app.rproj"), "module: App\nfiles:\n  bad.ts\n");
        string input = project ? "app.rproj" : "bad.ts";
        var capped = await Invoke(dir.FullName, "compile", "--level", "4", input, "--metadata", "--error-limit", "2");
        Assert.Equal(1, capped.Exit);
        Assert.Contains("after 2.", capped.Error);
        var all = await Invoke(dir.FullName, "compile", "--level", "4", input, "--metadata", "--error-limit", "100000");
        Assert.Equal(1, all.Exit);
        Assert.Contains("unknown64", all.Error);
        Assert.DoesNotContain("Too many errors", all.Error);
    }

    // Inspect the project on disk and report diagnostics against the original source paths.
    // spec: CMP-DRIVER-003(1)
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InspectCorpusProjectChecksWithoutPublishing(bool typeError)
    {
        using var dir = TestDirectories.Create("ts-inspection");
        await Toolchain.CopyRuntimeLibraryAsync(Path.Combine(dir.FullName, "std"));
        var root = dir.FullName;
        var copy = Directory.CreateDirectory(Path.Combine(root, "src")).FullName;
        var project = Path.Combine(root, "corpus.rproj");
        var app = Path.Combine(copy, "part.ts");
        var barrel = Path.Combine(copy, "names.ts");
        var leaf = Path.Combine(copy, "models.ts");
        var other = Path.Combine(copy, "other.ts");
        await File.WriteAllTextAsync(project,
            "module: CorpusInspection\nlanguage: typescript\nfiles:\n  src/part.ts\n  src/models.ts\n  src/names.ts\n  src/other.ts\nreferences:\n");
        await File.WriteAllTextAsync(app,
            "export { Model as default } from './names.ts'; export type { Count } from './models.ts';");
        await File.WriteAllTextAsync(barrel, "export * from './models.ts';");
        await File.WriteAllTextAsync(leaf, "export abstract class Model {} export type Count = number;" +
            (typeError ? " const count: number = 'bad';" : ""));
        await File.WriteAllTextAsync(other, "export default 42;");
        // spec: CMP-DRIVER-003(1)
        var result = await Invoke(root, ["compile", "--level", "4", project, "--metadata", "--source-root", copy]);
        Assert.True(result.Exit == (typeError ? 1 : 0), result.Error);
        Assert.False(File.Exists(Path.ChangeExtension(project, ".rmod")));
        Assert.False(File.Exists(Path.ChangeExtension(project, ".rhil")));
        using var json = JsonDocument.Parse(result.Output);
        var rows = json.RootElement.EnumerateArray().ToDictionary(row => row.GetProperty("path").GetString()!);
        Assert.Equal(4, rows.Count);
        var part = rows[app];
        Assert.Equal([app, barrel, leaf], part.GetProperty("closure").EnumerateArray().Select(p => p.GetString()));
        Assert.True(part.GetProperty("defaultExport").GetBoolean());
        Assert.Equal("src/models.ts.Model", part.GetProperty("defaultName").GetString());
        var exports = part.GetProperty("exports").EnumerateArray().ToDictionary(e => e.GetProperty("export").GetString()!);
        Assert.Equal("src/models.ts.Count", exports["Count"].GetProperty("identity").GetString());
        var model = Assert.Single(rows[leaf].GetProperty("classes").EnumerateArray());
        Assert.Equal("src/models.ts.Model", model.GetProperty("identity").GetString());
        Assert.True(model.GetProperty("abstract").GetBoolean());
        Assert.Null(rows[other].GetProperty("defaultName").GetString());
        foreach (var path in new[] { app, barrel, leaf, other })
        {
            var diagnostics = rows[path].GetProperty("diagnostics").EnumerateArray();
            if (typeError && path != other)
                Assert.Contains(diagnostics, d => d.GetProperty("path").GetString() == leaf &&
                    d.GetProperty("severity").GetString() == "error" && d.GetProperty("externalCode").GetString() == "TS2322");
            else
                Assert.Empty(diagnostics);
        }
    }

    // spec: CMP-SOURCE-003(3)
    [Fact]
    public async Task AnUnreadableSourceStopsMetadataInspection()
    {
        using var dir = TestDirectories.Create("ts-source-load");
        var path = Path.Combine(dir.FullName, "broken.ts");
        await File.WriteAllBytesAsync(path, new byte[] { 0xff });
        var result = await Invoke(dir.FullName, "compile", "--level", "4", "broken.ts", "--metadata");
        Assert.Equal((int)CompileToolExitCode.CompilationFailed, result.Exit);
        Assert.Contains(path, result.Error);
        using var rows = JsonDocument.Parse(result.Output);
        Assert.Equal(0, rows.RootElement.GetArrayLength());
    }

    // spec: CMP-CONFORM-007(1), CMP-CONFORM-007(2), CMP-DRIVER-001(3), CMP-PIPELINE-004(1), CMP-SOURCE-008(2)
    [Theory]
    [InlineData("function (")]
    [InlineData("const n: number = 'text';")]
    [InlineData("var outsideTheProfile = 1;")]
    public async Task ACompilationWithAnErrorLeavesTheExistingModuleAlone(string source)
    {
        using var dir = TestDirectories.Create("ts-failed-output");
        await Toolchain.CopyRuntimeLibraryAsync(Path.Combine(dir.FullName, "std"));
        byte[] sentinel = [1, 2, 3, 4];
        var output = Path.Combine(dir.FullName, "app.rmod");
        await File.WriteAllBytesAsync(output, sentinel);
        await File.WriteAllTextAsync(Path.Combine(dir.FullName, "app.ts"), source);
        var result = await Invoke(dir.FullName, "compile", "--level", "4", "app.ts");
        Assert.Equal((int)CompileToolExitCode.CompilationFailed, result.Exit);
        Assert.Contains("error", result.Error, StringComparison.Ordinal);
        Assert.Equal(sentinel, await File.ReadAllBytesAsync(output));
        Assert.Equal(["app.rmod", "app.ts"], Directory.GetFiles(dir.FullName).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    // spec: CMP-SOURCE-005(4), CMP-SOURCE-008(3)
    [Fact]
    public async Task ManifestAndRequestReferencesAreOneListWithoutDuplicates()
    {
        using var dir = TestDirectories.Create("ts-reference-list");
        var root = dir.FullName;
        var project = Directory.CreateDirectory(Path.Combine(root, "project")).FullName;
        var units = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Units", [], ("one.ts", "export const one = 1;"));
        File.Copy(units.Path, Path.Combine(project, "Units.rhil"));
        await Toolchain.CopyRuntimeLibraryAsync(Path.Combine(root, "std"));
        await File.WriteAllTextAsync(Path.Combine(project, "app.ts"), "import { one } from 'Units/one.ts'; export function two(): number { return one + one; }");
        // The manifest's path is relative to the manifest, the option's to the working directory.
        await File.WriteAllTextAsync(Path.Combine(project, "app.rproj"), "module: app\nlanguage: typescript\nfiles:\n  app.ts\nreferences:\n  Units.rhil\n");
        var output = Path.Combine(project, "app.rhil");
        var missing = await Invoke(root, "compile", "--level", "4", "project/app.rproj", "--reference", "absent.rhil");
        Assert.Equal((int)CompileToolExitCode.CompilationFailed, missing.Exit);
        Assert.Contains("absent.rhil", missing.Error, StringComparison.Ordinal);
        Assert.False(File.Exists(output));

        var result = await Invoke(root, "compile", "--level", "4", "project/app.rproj", "--reference", "project/../project/Units.rhil");
        Assert.True(result.Exit == 0, result.Error);
        var dependency = Assert.Single(global::Caldril.TypeScript.Frontend.TypeScriptLibrary.Load(output).Header.Dependencies);
        Assert.Equal("Units", dependency.Key);
        Assert.Equal(units.Module.Digest, dependency.Value);
    }

    // spec: CMP-CONFORM-003(1), CMP-CONFORM-003(2)
    [Fact]
    public async Task ThreeToolsRunOneCompiledProgram()
    {
        using var dir = TestDirectories.Create("ts-three-tools");
        await Toolchain.CopyRuntimeLibraryAsync(Path.Combine(dir.FullName, "std"));
        var root = dir.FullName;
        await File.WriteAllTextAsync(Path.Combine(root, "app.ts"),
            "function twice(x: number): number { return x + x; } export function check(): boolean { return twice(21) === 42; } if (!check()) { for (;;) { } }");
        var build = await Invoke(root, "compile", "--level", "4", "app.ts");
        Assert.True(build.Exit == 0, build.Error);
        var module = Path.Combine(root, "app.rmod");
        var vm = Path.GetDirectoryName(Toolchain.LocateRunTool())!;
        var suffix = OperatingSystem.IsWindows() ? ".exe" : "";

        var disassembleTool = await Toolchain.RunAsync(Path.Combine(vm, "caldril-disassemble" + suffix), module);
        Assert.Equal(0, disassembleTool.ExitCode);
        Assert.Contains("F64_ADD", disassembleTool.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("CALL_WINDOW f", disassembleTool.StandardOutput, StringComparison.Ordinal);
        Assert.Empty(disassembleTool.StandardError);

        var runTool = await Toolchain.RunAsync(Toolchain.LocateRunTool(), module);
        Assert.Equal(0, runTool.ExitCode);
        Assert.Empty(runTool.StandardOutput);
        Assert.Empty(runTool.StandardError);

        var trace = await Toolchain.RunAsync(Path.Combine(vm, "caldril-trace" + suffix), module);
        Assert.Equal(0, trace.ExitCode);
        Assert.Empty(trace.StandardOutput);
        Assert.Contains("twice", trace.StandardError, StringComparison.Ordinal);
        Assert.Contains("exit 0", trace.StandardError, StringComparison.Ordinal);
    }

    // spec: CMP-DRIVER-004, CMP-SOURCE-008(3)
    [Fact]
    public async Task AnUnwritableModuleReportsCompilationFailure()
    {
        using var dir = TestDirectories.Create("ts-output-write");
        await Toolchain.CopyRuntimeLibraryAsync(Path.Combine(dir.FullName, "std"));
        await File.WriteAllTextAsync(Path.Combine(dir.FullName, "app.ts"), "export function value(): number { return 1; }");
        Directory.CreateDirectory(Path.Combine(dir.FullName, "app.rmod"));
        var result = await Invoke(dir.FullName, "compile", "--level", "4", "app.ts", "--lang", "ts");
        Assert.Equal((int)CompileToolExitCode.CompilationFailed, result.Exit);
        Assert.Contains("Could not write RMOD output", result.Error);
    }

    // spec: CMP-DRIVER-003(1)
    [Fact]
    public async Task AParseFailureKeepsOtherRowsAndAnExistingOutput()
    {
        using var dir = TestDirectories.Create("ts-bad-source");
        await Toolchain.CopyRuntimeLibraryAsync(Path.Combine(dir.FullName, "std"));
        var root = dir.FullName;
        await File.WriteAllTextAsync(Path.Combine(root, "project.rproj"),
            "module: Lib\nlanguage: typescript\nfiles:\n  invalid.ts\n  good.ts\n");
        await File.WriteAllTextAsync(Path.Combine(root, "invalid.ts"), "function (");
        await File.WriteAllTextAsync(Path.Combine(root, "good.ts"), "export default function good(): number { return 7; }");
        var previous = Path.Combine(root, "project.rhil");
        await File.WriteAllTextAsync(previous, "previous output");
        var result = await Invoke(root, "compile", "--level", "4", "project.rproj", "--metadata");
        Assert.Equal((int)CompileToolExitCode.CompilationFailed, result.Exit);
        using var json = JsonDocument.Parse(result.Output);
        Assert.NotEmpty(json.RootElement[0].GetProperty("diagnostics").EnumerateArray());
        Assert.Equal("good.ts.good", json.RootElement[1].GetProperty("defaultName").GetString());
        Assert.Empty(json.RootElement[1].GetProperty("diagnostics").EnumerateArray());
        Assert.Equal("previous output", await File.ReadAllTextAsync(previous));
    }

    [Fact]
    public async Task InspectSingleSourceReportsAnUnreadableReference()
    {
        using var dir = TestDirectories.Create("ts-bad-reference");
        await Toolchain.CopyRuntimeLibraryAsync(Path.Combine(dir.FullName, "std"));
        var root = dir.FullName;
        await File.WriteAllTextAsync(Path.Combine(root, "main.ts"), "export class Example {}");
        await File.WriteAllTextAsync(Path.Combine(root, "bad.rhil"), "bad header");
        // spec: CMP-DRIVER-003(1)
        var result = await Invoke(root, "compile", "--level", "4", "main.ts", "--lang", "typescript", "--metadata", "-r", "bad.rhil");
        Assert.Equal((int)CompileToolExitCode.CompilationFailed, result.Exit);
        Assert.Contains("bad.rhil", result.Error);
        using var json = JsonDocument.Parse(result.Output);
        var row = Assert.Single(json.RootElement.EnumerateArray());
        Assert.Equal(Path.Combine(root, "main.ts"), row.GetProperty("path").GetString());
        Assert.Equal("main.ts.Example", Assert.Single(row.GetProperty("classes").EnumerateArray()).GetProperty("identity").GetString());
    }

    // spec: CMP-DRIVER-008(3)
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AllocationBudgetStopsCompilationButTheDefaultSucceeds(bool project)
    {
        using var directory = TestDirectories.Create("ts-allocation-limit");
        var root = directory.FullName;
        await File.WriteAllTextAsync(Path.Combine(root, "main.ts"), "const value = 42;");
        await Toolchain.CopyRuntimeLibraryAsync(Path.Combine(root, "std"));
        var input = project ? "app.rproj" : "main.ts";
        if (project)
            await File.WriteAllTextAsync(Path.Combine(root, input), "module: App\nlanguage: typescript\nmain: main.ts\nfiles:\n  main.ts\n");
        var limited = await Invoke(root, "compile", input, "--output", "result.rmod", "--allocation-limit", "1");
        Assert.Equal((int)CompileToolExitCode.CompilationFailed, limited.Exit);
        Assert.Equal("error RILL0202: Compilation exceeds the allocation budget of 1 bytes, counted as the total it allocated.", limited.Error.TrimEnd());
        Assert.False(File.Exists(Path.Combine(root, "result.rmod")));

        var normal = await Invoke(root, "compile", input, "--output", "result.rmod");
        Assert.Equal((int)CompileToolExitCode.Success, normal.Exit);
        Assert.True(File.Exists(Path.Combine(root, "result.rmod")));
    }

    // spec: CMP-DRIVER-008(3)
    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1.5")]
    [InlineData("9223372036854775808")]
    [InlineData("Unlimited")]
    [InlineData("none")]
    public void InvalidAllocationBudgetsAreUsageErrors(string value)
    {
        var result = CompileToolCommandLine.Parse(["compile", "main.ts", "--allocation-limit", value], Path.GetTempPath());
        Assert.False(result.Succeeded);
        Assert.Contains("positive decimal integer or unlimited", result.Error);
    }

    // spec: CMP-DRIVER-008(3). `unlimited` is the caller's explicit choice to lift the budget,
    // as it is for caldril-index index.
    [Fact]
    public async Task UnlimitedLiftsTheAllocationBudget()
    {
        var parsed = CompileToolCommandLine.Parse(["compile", "main.ts", "--allocation-limit", "unlimited"], Path.GetTempPath());
        Assert.True(parsed.Succeeded, parsed.Error);
        Assert.Equal(TypeScriptCompiler.UnlimitedAllocation, ((CompileCommand)parsed.Command!).AllocationLimit);

        using var directory = TestDirectories.Create("ts-allocation-unlimited");
        await Toolchain.CopyRuntimeLibraryAsync(Path.Combine(directory.FullName, "std"));
        var root = directory.FullName;
        await File.WriteAllTextAsync(Path.Combine(root, "main.ts"), "const value = 42;");
        var result = await Invoke(root, "compile", "--level", "4", "main.ts", "--output", "result.rmod", "--allocation-limit", "unlimited");
        Assert.Equal((int)CompileToolExitCode.Success, result.Exit);
        Assert.True(File.Exists(Path.Combine(root, "result.rmod")));
    }
}
