using System.Diagnostics;
using System.Text;

namespace Caldril.Rmod.FragmentTests;

internal enum VmRunOutcome
{
    Success,
    Trap,
    Error,
    TimedOut
}

internal sealed record VmRunResult(
    VmRunOutcome Outcome,
    int? ExitCode,
    string StandardOutput,
    string StandardError)
{
    internal bool IsSuccess => Outcome == VmRunOutcome.Success;
    internal bool IsTrap => Outcome == VmRunOutcome.Trap;
}

internal static class VmRunner
{
    private const string RunToolPathEnvironmentVariable = "CALDRIL_RUN_PATH";
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);
    private static readonly string[] RepositoryMarkers = ["components/caldril-compiler", "spec", "components/caldril-vm"];
    private static readonly string RunToolFileName = OperatingSystem.IsWindows() ? "caldril-run.exe" : "caldril-run";

    internal static string LocateRunTool(string? startDirectory = null) =>
        LocateRunTool(
            Environment.GetEnvironmentVariable(RunToolPathEnvironmentVariable),
            startDirectory ?? AppContext.BaseDirectory);

    internal static async Task<VmRunResult> RunAsync(
        string modulePath,
        IEnumerable<string>? arguments = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modulePath);

        var effectiveTimeout = timeout ?? DefaultTimeout;
        if (effectiveTimeout != Timeout.InfiniteTimeSpan && effectiveTimeout <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(timeout), "The VM timeout must be positive or infinite.");

        cancellationToken.ThrowIfCancellationRequested();

        var fullModulePath = Path.GetFullPath(modulePath);
        var startInfo = new ProcessStartInfo
        {
            FileName = LocateRunTool(),
            WorkingDirectory = Path.GetDirectoryName(fullModulePath) ?? Directory.GetCurrentDirectory(),
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        startInfo.ArgumentList.Add(fullModulePath);
        // caldril-run grants nothing until --allow names a service (VM-CAP-001);
        // a fragment under test is not about authority, so give it all of it,
        // before any "--" that hands the rest to the program.
        var grantAll = arguments is null || !arguments.Contains("--allow");
        if (arguments is not null)
        {
            foreach (var argument in arguments)
            {
                ArgumentNullException.ThrowIfNull(argument);
                if (grantAll && argument == "--")
                {
                    startInfo.ArgumentList.Add("--allow");
                    startInfo.ArgumentList.Add("all");
                    grantAll = false;
                }
                startInfo.ArgumentList.Add(argument);
            }
        }

        if (grantAll)
        {
            startInfo.ArgumentList.Add("--allow");
            startInfo.ArgumentList.Add("all");
        }

        using var process = new Process { StartInfo = startInfo };
        if (!process.Start())
            throw new InvalidOperationException($"Failed to start the Caldril VM at '{startInfo.FileName}'.");

        var standardOutput = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var standardError = process.StandardError.ReadToEndAsync(CancellationToken.None);

        using var timeoutSource = new CancellationTokenSource();
        if (effectiveTimeout != Timeout.InfiniteTimeSpan)
            timeoutSource.CancelAfter(effectiveTimeout);

        using var waitSource = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            timeoutSource.Token);

        try
        {
            await process.WaitForExitAsync(waitSource.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            await TerminateAsync(process).ConfigureAwait(false);
            return new VmRunResult(
                VmRunOutcome.TimedOut,
                ExitCode: null,
                await standardOutput.ConfigureAwait(false),
                await standardError.ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
            await TerminateAsync(process).ConfigureAwait(false);
            await ObserveOutputAsync(standardOutput, standardError).ConfigureAwait(false);
            throw;
        }

        var output = await standardOutput.ConfigureAwait(false);
        var error = await standardError.ConfigureAwait(false);
        return new VmRunResult(Classify(process.ExitCode, error), process.ExitCode, output, error);
    }

    internal static VmRunOutcome Classify(int exitCode, string standardError)
    {
        _ = exitCode;
        ArgumentNullException.ThrowIfNull(standardError);

        if (ContainsDiagnostic(standardError, "trap ") ||
            ContainsDiagnostic(standardError, "vm.trap:"))
            return VmRunOutcome.Trap;
        if (ContainsDiagnostic(standardError, "error:"))
            return VmRunOutcome.Error;

        // caldril-run returns the Caldril entry value as its process exit code. Any value,
        // including 1, is therefore a successful VM result without a diagnostic.
        return VmRunOutcome.Success;
    }

    internal static string LocateRunTool(string? overridePath, string startDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(startDirectory);

        if (!string.IsNullOrWhiteSpace(overridePath))
        {
            var resolvedOverride = Path.GetFullPath(overridePath);
            if (!File.Exists(resolvedOverride))
            {
                throw new FileNotFoundException(
                    $"{RunToolPathEnvironmentVariable} points to a missing file.",
                    resolvedOverride);
            }

            return resolvedOverride;
        }

        var current = new DirectoryInfo(Path.GetFullPath(startDirectory));
        while (current is not null)
        {
            if (IsRepositoryRoot(current.FullName))
            {
                // CMP-CONFORM-004(1)
                return Caldril.Tests.VmTools.Find(current.FullName, RunToolFileName) is { } found
                    ? Path.GetFullPath(found)
                    : throw new FileNotFoundException(
                        $"{Caldril.Tests.VmTools.Missing(RunToolFileName)} Or set {RunToolPathEnvironmentVariable}.");
            }

            current = current.Parent;
        }

        throw new DirectoryNotFoundException(
            $"Could not locate the Caldril repository root from '{startDirectory}'. " +
            $"Set {RunToolPathEnvironmentVariable} to the full path of caldril-run.");
    }

    private static bool IsRepositoryRoot(string path) =>
        RepositoryMarkers.All(marker => Directory.Exists(Path.Combine(path, marker)));

    private static bool ContainsDiagnostic(string text, string prefix)
    {
        using var reader = new StringReader(text);
        while (reader.ReadLine() is { } line)
        {
            if (line.TrimStart().StartsWith(prefix, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private static async Task TerminateAsync(Process process)
    {
        try
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // The process exited between HasExited and Kill.
        }

        await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
    }

    private static async Task ObserveOutputAsync(Task<string> standardOutput, Task<string> standardError)
    {
        await Task.WhenAll(standardOutput, standardError).ConfigureAwait(false);
    }
}
