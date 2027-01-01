using System.Diagnostics;

namespace Caldril.Backend.Tests;

// The one wall-clock limit of the suite, as in the other suites (engineering/test-suite-speed.html,
// "Deterministic measures"): a test asserts what a process printed and how it exited, never how
// long it took. The limit only turns a hang into a failed test; Toolchain bounds executing VM
// code by instructions as well.
internal static class HangBackstop
{
    internal static readonly TimeSpan Limit = TimeSpan.FromMinutes(30);

    internal static string Text => $"{Limit.TotalMinutes:0} minutes (the hang backstop)";

    // Waits for the process to exit; false when it had to be killed at the backstop. The
    // caller's own cancellation (a cancelled test run) kills it too, and is rethrown.
    internal static async Task<bool> WaitForExitAsync(Process process, CancellationToken cancellation = default)
    {
        using var backstop = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        backstop.CancelAfter(Limit);
        try
        {
            await process.WaitForExitAsync(backstop.Token);
            return true;
        }
        catch (OperationCanceledException)
        {
            try
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // The process exited between the check and the kill.
            }
            await process.WaitForExitAsync(CancellationToken.None);
            cancellation.ThrowIfCancellationRequested();
            return false;
        }
    }
}
