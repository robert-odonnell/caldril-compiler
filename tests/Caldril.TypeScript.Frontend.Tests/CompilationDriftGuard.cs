using System.Collections.Concurrent;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Tests;

[assembly: AssemblyFixture(typeof(CompilationDriftGuard))]

namespace Caldril.TypeScript.Frontend.Tests;

// Observe the actual compilation of every input. This includes embedded and
// command-line callers, generated projects and theory data.
// A negative test may accept *any* failure. Keep failures for teardown so that
// neither that test nor a corpus baseline can hide a compiler defect.
public sealed class CompilationDriftGuard : IDisposable
{
    private readonly ConcurrentQueue<string> failures = new();
    private int passes, files, singleSources, inspections, lowerings, refusals;

    // The compiler's entry points are synchronous. A concurrently running test
    // cannot supply evidence that this thread's own compile was observed.
    [ThreadStatic] private static int completedHere;
    internal static int CompletedHere => completedHere;

    public CompilationDriftGuard()
    {
        TypeScriptCompiler.LoweringStarted += Starting;
        TypeScriptCompiler.PassCompleted += Completed;
    }

    // Lowering takes only a profiled project. It never starts after an error,
    // in particular after a profile refusal, or for a source inspection.
    private void Starting(string module, bool clean)
    {
        if (!clean)
            Fail(module, "Lowering started before successful profile checking or during inspection.");
    }

    private void Completed(CompilationObservation pass)
    {
        completedHere++;
        Interlocked.Increment(ref passes);
        Interlocked.Add(ref files, pass.FileCount);
        if (pass.SingleSource) Interlocked.Increment(ref singleSources);
        if (pass.MetadataOnly) Interlocked.Increment(ref inspections);
        if (pass.EnteredLowering) Interlocked.Increment(ref lowerings);
        foreach (var diagnostic in pass.Result.Diagnostics.Items)
            if (diagnostic.Refusal != DiagnosticRefusal.None)
                Interlocked.Increment(ref refusals);

        if (Violation(pass) is { } reason)
            Fail(pass.ModuleName, $"{pass.Stage} — {reason}");
    }

    private void Fail(string module, string reason)
    {
        var message = $"{TestContext.Current.Test?.TestDisplayName} [{module}] {reason}";
        failures.Enqueue(message);
        // The corpus worker must serialize the original stage, diagnostic and
        // span for the coordinator. Throwing here would interrupt the other
        // completion observers. Dispose still fails the run for every violation.
        if (Environment.GetEnvironmentVariable("RILL_TS_SAFETY_STREAM") == "1")
            return;
        Assert.Fail(message);
    }

    internal static string? Violation(CompilationObservation pass)
    {
        var result = pass.Result;
        foreach (var diagnostic in result.Diagnostics.Items)
        {
            if (diagnostic.Code == DiagnosticCode.InternalCompilerError)
                return $"{diagnostic.Span} {diagnostic.Message}";
            // Lowering starts without errors, so a refusal or a TypeScript
            // error in a pass that entered it was raised there: the profile
            // accepted a program it should have refused. Limits and link
            // errors (a missing runtime library) may still arise in lowering.
            if (pass.EnteredLowering && diagnostic.IsError &&
                // spec: CMP-HIL-007(4). HIL can still discover missing operations while planning bodies.
                (diagnostic.ExternalCode is not null || diagnostic.Refusal == DiagnosticRefusal.OutOfProfile ||
                 diagnostic.Refusal == DiagnosticRefusal.NotBuiltYet && pass.Stage != "HilBodies"))
                return $"Late {(diagnostic.ExternalCode ?? diagnostic.Refusal.ToString())} at {diagnostic.Span} — {diagnostic.Message}";
        }
        if (pass.MetadataOnly && pass.EnteredLowering)
            return "Source inspection entered lowering.";
        if (result.Image is not null && (pass.MetadataOnly || !pass.EnteredLowering || result.Diagnostics.HasErrors))
            return "An image escaped without a successful compilation.";
        // spec: CMP-HIL-007(7). A library published as HIL has no image.
        if (!pass.MetadataOnly && pass.Stage != "HilPublication" && !result.Diagnostics.HasErrors && result.Image is null)
            return "A clean compilation produced no image.";
        return null;
    }

    public void Dispose()
    {
        TypeScriptCompiler.LoweringStarted -= Starting;
        TypeScriptCompiler.PassCompleted -= Completed;
        var summary = $"Checked {passes} compiler passes over {files} files, including {singleSources} single-source passes, " +
            $"and {inspections} inspections. Observed {lowerings} lowerings and {refusals} refusals.";
        // `dotnet test` prints the type of an exception thrown here and not its message, so the message is written as well.
        var report = summary + string.Concat(failures.Select(static failure => Environment.NewLine + failure));
        TestContext.Current.SendDiagnosticMessage("{0}", report);
        Assert.True(failures.IsEmpty, report);
    }
}
