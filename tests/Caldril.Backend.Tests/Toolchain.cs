using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using Caldril.Backend.Emission;
using Caldril.Backend.Ir;
using Caldril.Backend.Links;
using Caldril.Modules;

namespace Caldril.Backend.Tests;

// What a backend test needs: two compiled libraries to link, and the native VM built from this
// checkout (components/caldril-vm/out/build/<preset>/Release/caldril-run, or CALDRIL_RUN_PATH).
//
// The libraries are saved modules (Fixtures/Libraries). They were compiled from Caldril, whose compiler is no
// longer in this repository: Prelude.rmod declares the capability, token and other role types, and Std.rmod
// is a small module of that name with Console.println, equalsOf<T>, SourceMath.max and min, and
// SourceNumber.toFixed, which throws TypeMismatch for a precision out of range.
//
// The native/WASM parity check (scripts/verify/parity.mjs) reads a setting, as it does for the TypeScript suite:
// RILL_TS_KEEP_DIR keeps every module a test runs, as <test>-<n>.rmod, with the native VM's output beside it as
// <test>-<n>.native.txt, for a re-run on the WASM VM.
internal static class Toolchain
{
    // The instruction budget of every run, as the TypeScript suite's (ProgramCorpusTests).
    internal const int InstructionBudget = 1_000_000_000;

    internal const int BudgetExitCode = 3;

    internal static readonly Lazy<Task<string>> StandardLibraryDirectory = new(() =>
        Task.FromResult(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Libraries")));

    private static readonly string RunDirectory = TestDirectories.Shared("runs");

    private static int keptModules;

    private static readonly Lazy<Task<LinkedModule>> StandardLibraryModule = new(static () => Task.Run(static async () =>
        LinkedModule.Load(Path.Combine(await StandardLibraryDirectory.Value, "Std.rmod"))));

    private static readonly Lazy<Task<LinkedModule>> PreludeModule = new(static () => Task.Run(static async () =>
        LinkedModule.Load(Path.Combine(await StandardLibraryDirectory.Value, "Prelude.rmod"))));

    internal static LinkedModule StandardLibrary => StandardLibraryModule.Value.GetAwaiter().GetResult();

    public static Task<LinkedModule> StandardLibraryAsync() => StandardLibraryModule.Value;

    // The Prelude Std was built with, which every module lists at ordinal 0.
    public static Task<LinkedModule> PreludeAsync() => PreludeModule.Value;

    // Emits an executable program built directly in IR, linked against Std, and runs it on the
    // native VM.
    public static async Task<ToolRun> EmitAndRunAsync(Func<LinkedModule, ExecutableProgram> build, [CallerMemberName] string test = "", string? expectedTrap = null) =>
        await RunImageAsync(ModuleEmitter.Emit(build(await StandardLibraryAsync())), test, expectedTrap);

    public static async Task<ToolRun> RunImageAsync(ModuleImage image, [CallerMemberName] string test = "", string? expectedTrap = null) =>
        await RunImageAsync(image, test, [], expectedTrap);

    // With the modules it references beyond Std (RMOD paths), found beside them. A kept module's
    // references are kept beside it in <test>-<n>.refs/, for the WASM VM's re-run.
    public static async Task<ToolRun> RunImageAsync(ModuleImage image, string test, string[] references, string? expectedTrap = null)
    {
        var standardLibrary = await StandardLibraryDirectory.Value;
        var bytes = ModuleContentDigest.Serialize(image);
        var modulePath = Path.Combine(RunDirectory, $"program-{Guid.NewGuid():N}.rmod");
        await File.WriteAllBytesAsync(modulePath, bytes);
        try
        {
            string[] modulePaths = [.. references.Select(static reference => Path.GetDirectoryName(reference)!).Distinct()
                .SelectMany(static directory => new[] { "--module-path", directory })];
            var run = await RunVmAsync(modulePath, [.. modulePaths, "--module-path", standardLibrary, "--allow", "console"], expectedTrap);
            Assert.Null(run.BudgetDiagnostic(InstructionBudget));
            Assert.False(run.TimedOut, $"caldril-run did not exit within {HangBackstop.Text}.");
            if (Environment.GetEnvironmentVariable("RILL_TS_KEEP_DIR") is { Length: > 0 } keep)
            {
                Directory.CreateDirectory(keep);
                var name = Path.Combine(keep, $"backend-{test}-{Interlocked.Increment(ref keptModules)}");
                await File.WriteAllBytesAsync(name + ".rmod", bytes);
                await File.WriteAllTextAsync(name + ".native.txt", run.StandardOutput);
                if (references.Length != 0)
                {
                    var kept = Directory.CreateDirectory(name + ".refs").FullName;
                    foreach (var reference in references)
                        File.Copy(reference, Path.Combine(kept, Path.GetFileName(reference)), overwrite: true);
                }
            }
            return run;
        }
        finally
        {
            File.Delete(modulePath);
        }
    }

    internal static async Task<ToolRun> RunAsync(string tool, string modulePath, params string[] arguments)
    {
        var run = tool == LocateRunTool()
            ? await RunVmAsync(modulePath, arguments, null)
            : await RunProcessAsync(tool, modulePath, arguments, null);
        Assert.False(run.TimedOut, $"'{Path.GetFileName(tool)}' did not exit within {HangBackstop.Text}.");
        Assert.Null(run.BudgetDiagnostic(InstructionBudget));
        return run;
    }

    private static Task<ToolRun> RunVmAsync(string modulePath, string[] arguments, string? expectedTrap) =>
        RunProcessAsync(LocateRunTool(), modulePath,
            ["--max-instructions", InstructionBudget.ToString(CultureInfo.InvariantCulture), .. arguments], expectedTrap);

    internal static async Task<ToolRun> RunProcessAsync(string tool, string modulePath, string[] arguments, string? expectedTrap)
    {
        var start = new ProcessStartInfo
        {
            FileName = tool,
            WorkingDirectory = Path.GetDirectoryName(modulePath)!,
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
        var exited = await HangBackstop.WaitForExitAsync(process);
        // The Windows CRT inserts a CR before each LF on these text streams.
        // Undo only that translation so guest CR characters survive unchanged.
        static string Text(string stream) =>
            OperatingSystem.IsWindows() ? stream.Replace("\r\n", "\n", StringComparison.Ordinal) : stream;
        var run = new ToolRun(process.ExitCode, Text(await output), Text(await error), TimedOut: !exited);
        run.AssertExpectedTrap(expectedTrap);
        return run;
    }

    internal static string LocateRunTool()
    {
        if (Environment.GetEnvironmentVariable("CALDRIL_RUN_PATH") is { Length: > 0 } configured && File.Exists(configured))
            return Path.GetFullPath(configured);
        var name = OperatingSystem.IsWindows() ? "caldril-run.exe" : "caldril-run";
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (Caldril.Tests.VmTools.Find(directory.FullName, name) is { } found)
                return found;
        }
        throw new FileNotFoundException(Caldril.Tests.VmTools.Missing(name));
    }
}

internal sealed record ToolRun(int ExitCode, string StandardOutput, string StandardError, bool TimedOut = false)
{
    // Trap tests declare the expected code on the run that should fail; any other run must not
    // trap TypeMismatch or NullDeref, which would mean the backend emitted unsound code.
    internal void AssertExpectedTrap(string? expected)
    {
        var trap = StandardError.Split('\n').FirstOrDefault(line => line.StartsWith("trap ", StringComparison.Ordinal));
        if (expected is not null)
            Assert.StartsWith($"trap {expected}:", trap ?? StandardError, StringComparison.Ordinal);
        else if (trap is not null)
            Assert.False(trap.StartsWith("trap TypeMismatch:", StringComparison.Ordinal) ||
                trap.StartsWith("trap NullDeref:", StringComparison.Ordinal), StandardError);
    }

    // Only the tool's matching final diagnostic identifies a budget stop.
    internal string? BudgetDiagnostic(int budget)
    {
        if (ExitCode != Toolchain.BudgetExitCode || TimedOut)
            return null;
        // The count reached is at least the budget: a charge can overdraw it (VM-DIAG-014(3)).
        var prefix = FormattableString.Invariant($"instruction budget {budget} exhausted at ");
        var end = StandardError.EndsWith('\n') ? StandardError.Length - 1 : StandardError.Length;
        var start = end == 0 ? 0 : StandardError.LastIndexOf('\n', end - 1) + 1;
        var message = StandardError[start..end];
        return message.StartsWith(prefix, StringComparison.Ordinal) &&
            ulong.TryParse(message.AsSpan(prefix.Length), System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var reached) && reached >= (ulong)budget
            ? message : null;
    }
}
