using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using Caldril.Backend.Emission;
using Caldril.Backend.Ir;
using Caldril.Backend.Links;
using Caldril.Compiler.Driver;
using Caldril.Modules;
using Caldril.TypeScript.Runtime;
using ObjectLibrary = Caldril.TypeScript.Frontend.TypeScriptLibrary;

namespace Caldril.TypeScript.Frontend.Tests;

// What a test needs around the compiler: the native VM built from
// this checkout (components/caldril-vm/out/build/<preset>/Release/caldril-run, or CALDRIL_RUN_PATH).
//
// For the native/WASM parity check, RILL_TS_KEEP_DIR keeps every module a
// test runs, as <test>-<n>.rmod, with the native VM's output beside it as
// <test>-<n>.native.txt and its grants and exit code as <test>-<n>.run.json,
// for a re-run on the WASM VM.
//
// What the tests write goes under one directory for the run, which the run
// removes when it ends (TestDirectories); RILL_TS_KEEP_TEMP=1 keeps it.
//
// The TypeScript runtime library (34-runtime-library-in-typescript.md) is
// built from its project (TestData/runtime, copied from
// Caldril.TypeScript.Runtime/Library) by the compiler under test,
// once per test run, as package.build builds it for the toolchain. Every
// compilation links what it uses. The VM runs the resulting image alone.
internal static class Toolchain
{
    // Replay a kept run with the same random sequence in both hosts.
    private const int TestSeed = 1;

    private static readonly string RunDirectory = TestDirectories.Shared("runs");

    private static int keptModules;

    internal static TypeScriptCompilation Compile(string name, string text, ObjectLibrary? runtimeLibrary) =>
        CheckDiagnosticTypes(TypeScriptCompiler.Compile(name, text, runtimeLibrary), [new(name + ".ts", text)]);

    internal static TypeScriptCompilation CompileProject(TypeScriptProject project) =>
        CheckDiagnosticTypes(TypeScriptCompiler.CompileProject(project), project.Files);

    // Ordinary compilation and source inspection both need the runtime before checking begins.
    internal static async Task<TypeScriptCompilation> CompileWithRuntimeAsync(TypeScriptProject project, bool metadataOnly = false) =>
        TypeScriptCompiler.CompileProject(project with { RuntimeLibrary = await RuntimeLibraryAsync() }, metadataOnly);

    // Apply the assertion to every refusal, including secondary diagnostics and project files.
    private static TypeScriptCompilation CheckDiagnosticTypes(TypeScriptCompilation compilation, IReadOnlyList<TypeScriptSourceFile> files)
    {
        foreach (var diagnostic in compilation.Diagnostics.Items)
        {
            foreach (var spelling in new[] { "Object | null", "(Object) =>" })
            {
                if (!diagnostic.Message.Contains(spelling, StringComparison.Ordinal))
                    continue;
                var id = diagnostic.Span.Source.Value;
                var path = id > 0 && id <= compilation.SourcePaths.Length ? compilation.SourcePaths[id - 1] : null;
                Assert.True(files.Any(file => (path is null || file.Path == path) && file.Text.Contains(spelling, StringComparison.Ordinal)),
                    $"Diagnostic contains a carrier spelling absent from the source: {diagnostic.Message}");
            }
        }
        return compilation;
    }

    internal static readonly Lazy<Task<(ObjectLibrary Module, string Path)>> RuntimeLibraryBuild = new(BuildRuntimeLibraryAsync);

    // The runtime library as a toolchain keeps it, in the std directory a test gives caldril-compile.
    internal static async Task CopyRuntimeLibraryAsync(string std)
    {
        Directory.CreateDirectory(std);
        File.Copy((await RuntimeLibraryBuild.Value).Path, Path.Combine(std, RuntimeModule.FileName), overwrite: true);
    }

    public static async Task<ObjectLibrary> RuntimeLibraryAsync() => (await RuntimeLibraryBuild.Value).Module;

    public static async Task<TypeScriptCompilation> CompileAsync(string source) =>
        Compile("program", source, await RuntimeLibraryAsync());

    // spec: CMP-HIL-001(5). Use the declarations shipped with the test compiler.
    internal static readonly Lazy<TypeScriptLevel> Level4 = new(static () =>
        new TypeScriptLevel(4, Path.Combine(AppContext.BaseDirectory, "typescript")));

    internal static readonly Lazy<TypeScriptLevel> Level2 = new(static () =>
        new TypeScriptLevel(2, Path.Combine(AppContext.BaseDirectory, "typescript")));

    internal static readonly Lazy<TypeScriptLevel> Level3 = new(static () =>
        new TypeScriptLevel(3, Path.Combine(AppContext.BaseDirectory, "typescript")));

    internal static TypeScriptCompilation CompileAtLevel(TypeScriptLevel level, TypeScriptProject project, CancellationToken? cancellation = null) =>
        CheckDiagnosticTypes(level.Compile(project, cancellationToken: cancellation ?? TestContext.Current.CancellationToken), project.Files);

    internal static async Task<TypeScriptCompilation> CompileAtLevelAsync(TypeScriptLevel level, string source) =>
        CompileAtLevel(level, new TypeScriptProject("program", [new("main.ts", source)], "main.ts", [])
        {
            RuntimeLibrary = await RuntimeLibraryAsync(),
        });

    internal static async Task<ExecutableProgram> LowerAsync(string source)
    {
        var declarations = TypeScriptLevel.ReadDeclarations(Path.Combine(AppContext.BaseDirectory, "typescript"));
        var program = Hil.HilCompiler.Compile("test", [new("test.ts", source)], declarations);
        var (typed, missing) = HilLowering.ProgramLowering.Lower(program, "test.ts", await RuntimeLibraryAsync());
        Assert.Empty(missing);
        Assert.NotNull(typed);
        return typed;
    }

    internal static Task<ToolRun> RunLevel4Async(string source, [CallerMemberName] string test = "") =>
        RunAtLevelAsync(Level4.Value, source, test);

    internal static async Task<ToolRun> RunAtLevelAsync(TypeScriptLevel level, string source, [CallerMemberName] string test = "", string? expectedTrap = null)
    {
        var result = await CompileAtLevelAsync(level, source);
        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Diagnostics.Items.Select(static d => d.Message)));
        return await RunImageAsync(result.Image!, test, [], expectedTrap: expectedTrap);
    }

    private static bool Names(ModuleImage image, string module) => image.References.Any(reference => reference.Identity.Value == module);

    // Compiles the source and runs the module on the native VM with the
    // console granted, under the instruction budget and wall-clock hang backstop;
    // runCancellation is for a caller's own reason to stop it (the test run's cancellation).
    public static async Task<ToolRun> CompileAndRunAsync(string source, [CallerMemberName] string test = "", CancellationToken? runCancellation = null, string? expectedTrap = null)
    {
        var compilation = await CompileAsync(source);
        Assert.True(compilation.Succeeded,
            string.Join(Environment.NewLine, compilation.Diagnostics.Items.Select(static d => d.Message)));
        return await RunImageAsync(compilation.Image!, test, [], runCancellation: runCancellation, expectedTrap: expectedTrap);
    }

    // Compiles a TypeScript project (TypeScriptCompiler.CompileProject): its files as the
    // manifest would list them, in order, and the program file, or null for a library.
    public static async Task<TypeScriptCompilation> CompileProjectAsync(string? main, params (string Path, string Text)[] files) =>
        await CompileProjectAsync(main, [], files);

    // A project that also references linked libraries.
    public static async Task<TypeScriptCompilation> CompileProjectAsync(string? main, ObjectLibrary[] references, params (string Path, string Text)[] files) =>
        CompileProject(new TypeScriptProject(
            "project",
            [.. files.Select(static file => new TypeScriptSourceFile(file.Path, file.Text))],
            main,
            [.. references])
        {
            RuntimeLibrary = await RuntimeLibraryAsync(),
        });

    // Compiles a project and runs its module on the native VM with the console granted.
    public static async Task<ToolRun> CompileProjectAndRunAsync(string main, (string Path, string Text)[] files, [CallerMemberName] string test = "", string? expectedTrap = null) =>
        await CompileProjectAndRunAsync(main, [], files, test, expectedTrap);

    // A project that links the requested object files.
    public static async Task<ToolRun> CompileProjectAndRunAsync(string main, BuiltModule[] references, (string Path, string Text)[] files, [CallerMemberName] string test = "", string? expectedTrap = null)
    {
        var compilation = await CompileProjectAsync(main, [.. references.Select(static reference => reference.Module)], files);
        Assert.True(compilation.Succeeded,
            string.Join(Environment.NewLine, compilation.Diagnostics.Items.Select(diagnostic =>
                $"{(diagnostic.Span.Source.Value is var id && id > 0 && id <= compilation.SourcePaths.Length ? compilation.SourcePaths[id - 1] : "?")}: {diagnostic.Message}")));
        return await RunImageAsync(compilation.Image!, test, [], expectedTrap: expectedTrap);
    }

    // Emits an executable program built directly in IR, with no frontend, and runs it on the native VM.
    public static async Task<ToolRun> EmitAndRunAsync(Func<ExecutableProgram> build, [CallerMemberName] string test = "", string? expectedTrap = null) =>
        await RunImageAsync(ModuleEmitter.Emit(build()), test, expectedTrap);

    // Runs a module whose program chooses by its argument what to trap on.
    internal static async Task<ToolRun> RunTrapAsync(ModuleImage image, string[] references, string argument)
    {
        references = [.. references.Where(static path => !path.EndsWith(".rhil", StringComparison.OrdinalIgnoreCase))];
        var path = Path.Combine(RunDirectory, $"program-{Guid.NewGuid():N}.rmod");
        await File.WriteAllBytesAsync(path, ModuleContentDigest.Serialize(image));
        try
        {
            return await RunVmAsync(path, [.. references.Select(static reference => Path.GetDirectoryName(reference)!).Distinct()
                .SelectMany(static directory => new[] { "--module-path", directory }), "--allow", "console", "--allow", "args:invoke", "--", argument],
                ProgramCorpusTests.InstructionBudget, recordTraps: true);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // Writes a module image and runs it on the native VM, with the console granted.
    public static async Task<ToolRun> RunImageAsync(ModuleImage image, [CallerMemberName] string test = "", string? expectedTrap = null) =>
        await RunImageAsync(image, test, [], expectedTrap: expectedTrap);

    // With the modules it references beyond the runtime library (RMOD paths), found beside them. A kept module's
    // references are kept beside it in <test>-<n>.refs/, for the WASM VM's re-run.
    public static async Task<ToolRun> RunImageAsync(ModuleImage image, string test, string[] references, int? instructionLimit = null, CancellationToken? runCancellation = null, string? expectedTrap = null, bool grantClock = false, bool grantSpawn = false, bool grantConsole = true)
    {
        references = [.. references.Where(static path => !path.EndsWith(".rhil", StringComparison.OrdinalIgnoreCase))];
        // Only a kept module names these (CaldrilPrograms).
        string[] rillLibraries = references.Select(static path => LinkedModule.Load(path).Image).Append(image)
            .Any(static module => Names(module, "Std") || Names(module, "Prelude")) ? ["--module-path", CaldrilPrograms.Directory] : [];
        var bytes = ModuleContentDigest.Serialize(image);
        var modulePath = Path.Combine(RunDirectory, $"program-{Guid.NewGuid():N}.rmod");
        await File.WriteAllBytesAsync(modulePath, bytes);
        try
        {
            string[] modulePaths = [.. references.Select(static reference => Path.GetDirectoryName(reference)!).Distinct()
                .SelectMany(static directory => new[] { "--module-path", directory })];
            var budget = instructionLimit ?? ProgramCorpusTests.InstructionBudget;
            string[] clock = grantClock ? ["--allow", "clock:invoke"] : [];
            string[] console = grantConsole ? ["--allow", "console"] : [];
            string[] spawn = grantSpawn ? ["--allow", "spawn"] : [];
            var run = await RunVmAsync(modulePath, [.. rillLibraries, .. modulePaths, .. console, .. clock, .. spawn],
                budget, report: instructionLimit.HasValue, expectedTrap, cancellation: runCancellation ?? CancellationToken.None);
            Assert.Null(run.BudgetDiagnostic(budget));
            Assert.False(run.TimedOut, $"caldril-run did not exit within {HangBackstop.Text}.");
            await KeepAsync($"{test}-{Interlocked.Increment(ref keptModules)}", bytes, run, references,
                [.. grantConsole ? ["console"] : Array.Empty<string>(), .. grantClock ? ["clock:invoke"] : Array.Empty<string>(), .. grantSpawn ? ["spawn"] : Array.Empty<string>()]);
            return run;
        }
        finally
        {
            File.Delete(modulePath);
        }
    }

    // With RILL_TS_KEEP_DIR, keeps a run for scripts/verify/parity.mjs, which holds the WASM VM to it: the
    // module, what it printed, and in <name>.run.json how it was run and how it ended. The references are
    // the run's own, under the names the VM looks them up by.
    internal static async Task KeepAsync(string name, byte[] module, ToolRun run, IReadOnlyCollection<string> references, string[] allow,
        string[]? arguments = null, string? input = null, string? files = null)
    {
        if (Environment.GetEnvironmentVariable("RILL_TS_KEEP_DIR") is not { Length: > 0 } keep)
            return;
        Directory.CreateDirectory(keep);
        var path = Path.Combine(keep, name);
        await File.WriteAllBytesAsync(path + ".rmod", module);
        await File.WriteAllTextAsync(path + ".native.txt", run.StandardOutput);
        await File.WriteAllTextAsync(path + ".run.json",
            System.Text.Json.JsonSerializer.Serialize(new { exitCode = run.ExitCode, seed = TestSeed, allow, arguments = arguments ?? [], input, error = run.StandardError }));
        foreach (var reference in references)
            Copy(reference, Path.Combine(path + ".refs", LinkedModule.Load(reference).Image.Identity.Value + ".rmod"));
        if (files is not null && Directory.Exists(files))
            foreach (var file in Directory.EnumerateFiles(files, "*", SearchOption.AllDirectories))
                Copy(file, Path.Combine(path + ".files", Path.GetFileName(files), Path.GetRelativePath(files, file)));

        static void Copy(string from, string to)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(from, to, overwrite: true);
        }
    }

    // The runtime library's project, compiled as caldril-compile compiles a TypeScript project
    // (CompileToolApplication.CompileTypeScriptProjectAsync), and written as Caldril.TypeScript.Runtime.rhil.
    private static async Task<(ObjectLibrary Module, string Path)> BuildRuntimeLibraryAsync()
    {
        var manifestPath = Path.Combine(AppContext.BaseDirectory, "TestData", "runtime", "Caldril.TypeScript.Runtime.rproj");
        var diagnostics = new Caldril.Diagnostics.DiagnosticBag();
        var manifest = ProjectManifestParser.Parse(manifestPath, await File.ReadAllTextAsync(manifestPath), diagnostics);
        Assert.True(manifest is not null, string.Join(Environment.NewLine, diagnostics.Freeze().Items.Select(static d => d.Message)));
        var files = new List<TypeScriptSourceFile>();
        foreach (var path in manifest.SourceFiles)
            files.Add(new(Path.GetRelativePath(manifest.ProjectDirectory, path).Replace('\\', '/'), await File.ReadAllTextAsync(path)));
        var compilation = CompileProject(new TypeScriptProject(manifest.Module.Value, [.. files], null, []));
        Assert.True(compilation.Succeeded, "The runtime library does not compile:" + Environment.NewLine +
            string.Join(Environment.NewLine, compilation.Diagnostics.Items.Select(diagnostic =>
                $"{(diagnostic.Span.Source.Value is var id && id > 0 && id <= compilation.SourcePaths.Length ? compilation.SourcePaths[id - 1] : "?")}: {diagnostic.Message}")));
        var bytes = compilation.Library!.Bytes;
        var directory = TestDirectories.Shared("runtime");
        var output = Path.Combine(directory, RuntimeModule.FileName);
        await File.WriteAllBytesAsync(output, bytes);
        return (ObjectLibrary.Read(bytes), output);
    }

    internal static string LocateRunTool()
    {
        if (Environment.GetEnvironmentVariable("CALDRIL_RUN_PATH") is { Length: > 0 } configured && File.Exists(configured))
            return Path.GetFullPath(configured);
        return LocateVmTool("caldril-run");
    }

    // The debugger's prompt, given its commands.
    internal static Task<ToolRun> RunDebugToolAsync(string modulePath, string commands) =>
        RunProcessAsync(LocateVmTool("caldril-debug"), modulePath, ["--allow", "console"], null, recordTraps: true, commands, CancellationToken.None);

    private static string LocateVmTool(string tool)
    {
        var name = OperatingSystem.IsWindows() ? tool + ".exe" : tool;
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (Caldril.Tests.VmTools.Find(directory.FullName, name) is { } found)
                return found;
        }
        throw new FileNotFoundException(Caldril.Tests.VmTools.Missing(name));
    }

    internal const int BudgetExitCode = 3;

    internal static async Task<ToolRun> RunAsync(string tool, string modulePath, params string[] arguments)
    {
        var run = tool == LocateRunTool()
            ? await RunVmAsync(modulePath, arguments, ProgramCorpusTests.InstructionBudget)
            : await RunProcessAsync(tool, modulePath, arguments, null, false, null, CancellationToken.None);
        Assert.False(run.TimedOut, $"'{Path.GetFileName(tool)}' did not exit within {HangBackstop.Text}.");
        Assert.Null(run.BudgetDiagnostic(ProgramCorpusTests.InstructionBudget));
        return run;
    }

    // recordTraps: the caller records whatever trap the run ends in (the cross-project matrix),
    // so no trap is asserted against.
    internal static async Task<ToolRun> RunVmAsync(string modulePath, string[] arguments, int budget,
        bool report = false, string? expectedTrap = null, bool recordTraps = false, string? input = null, CancellationToken cancellation = default)
    {
        // Math.random gives the same numbers in every run of a test.
        string[] options = [.. report ? ["--report-instructions"] : Array.Empty<string>(), .. arguments.Contains("--seed") ? Array.Empty<string>() : ["--seed", TestSeed.ToString(CultureInfo.InvariantCulture)]];
        var run = await RunProcessAsync(LocateRunTool(), modulePath,
            ["--max-instructions", budget.ToString(CultureInfo.InvariantCulture), .. options, .. arguments], expectedTrap, recordTraps, input, cancellation);
        if (!report || run.TimedOut)
            return run;
        if (run.BudgetDiagnostic(budget) is not null)
            return run with { Instructions = budget };

        // A completed drive reports on the final line. Keep every other diagnostic byte,
        // including a trap or a budget stop. A load failure never started a counted run.
        var stderr = run.StandardError;
        // RunProcessAsync has already normalized the native console's CRLF.
        var end = stderr.EndsWith('\n') ? stderr.Length - 1 : stderr.Length;
        var start = end == 0 ? 0 : stderr.LastIndexOf('\n', end - 1) + 1;
        const string prefix = "instructions: ";
        var line = stderr.AsSpan(start, end - start);
        if (line.StartsWith(prefix, StringComparison.Ordinal) &&
            int.TryParse(line[prefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var count))
            return run with { Instructions = count, StandardError = stderr[..start] };
        Assert.False(run.ExitCode == 0, $"caldril-run omitted its instruction count: {stderr}");
        return run;
    }

    private static async Task<ToolRun> RunProcessAsync(string tool, string modulePath, string[] arguments, string? expectedTrap,
        bool recordTraps, string? input, CancellationToken cancellation)
    {
        var start = new ProcessStartInfo
        {
            FileName = tool,
            WorkingDirectory = Path.GetDirectoryName(modulePath)!,
            RedirectStandardInput = input is not null,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
        };
        start.ArgumentList.Add(modulePath);
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new InvalidOperationException($"Could not start '{tool}'.");
        var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var error = process.StandardError.ReadToEndAsync(CancellationToken.None);
        var feed = input is null ? Task.CompletedTask : FeedInputAsync(process, input);
        var exited = await HangBackstop.WaitForExitAsync(process, cancellation);
        await feed;
        // Undo the native Windows console's CRLF translation without
        // rewriting a lone carriage return in the guest's output.
        static string Text(string value) => OperatingSystem.IsWindows()
            ? value.Replace("\r\n", "\n", StringComparison.Ordinal) : value;
        var run = new ToolRun(process.ExitCode, Text(await output), Text(await error), TimedOut: !exited);
        if (!recordTraps)
            run.AssertExpectedTrap(expectedTrap);
        return run;
    }

    private static async Task FeedInputAsync(Process process, string input)
    {
        await using var writer = process.StandardInput;
        await writer.WriteAsync(input);
    }
}

internal sealed record ToolRun(int ExitCode, string StandardOutput, string StandardError, int Instructions = 0, bool TimedOut = false)
{
    // Inspect every native invocation, including trace and corpus record mode.
    // Trap tests declare the expected code on the particular run that should fail.
    internal void AssertExpectedTrap(string? expected)
    {
        var trap = StandardError.Split('\n').FirstOrDefault(line => line.StartsWith("trap ", StringComparison.Ordinal));
        if (expected is not null)
            Assert.StartsWith($"trap {expected}:", trap ?? StandardError, StringComparison.Ordinal);
        else if (trap is not null)
            Assert.False(trap.StartsWith("trap TypeMismatch:", StringComparison.Ordinal) ||
                trap.StartsWith("trap NullDeref:", StringComparison.Ordinal), StandardError);
    }

    // A program is free to return 3. Only the tool's matching final diagnostic
    // identifies a budget stop, even when the program printed partial output.
    internal string? BudgetDiagnostic(int budget)
    {
        if (ExitCode != Toolchain.BudgetExitCode || TimedOut)
            return null;
        // The count reached is at least the budget: a charge can overdraw it (VM-DIAG-014(3)).
        var prefix = FormattableString.Invariant($"instruction budget {budget} exhausted at ");
        var end = StandardError.Length;
        if (end > 0 && StandardError[end - 1] == '\n') --end;
        if (end > 0 && StandardError[end - 1] == '\r') --end;
        var start = end == 0 ? 0 : StandardError.LastIndexOf('\n', end - 1) + 1;
        var message = StandardError[start..end];
        return message.StartsWith(prefix, StringComparison.Ordinal) &&
            ulong.TryParse(message.AsSpan(prefix.Length), System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var reached) && reached >= (ulong)budget
            ? message : null;
    }
}
