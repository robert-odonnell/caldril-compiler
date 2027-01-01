using System.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

// The one wall-clock limit of the suite (engineering/test-suite-speed.html, "Deterministic
// measures"). A test asserts what a process printed and how it exited, never how long it
// took: the same program takes ten times as long when the machine is shared. The limit is
// only there so that a process that hangs fails its test instead of stopping the run, so it
// is far above any run on a loaded machine, and no test may depend on its value. It is thirty
// minutes because the corpus's heaviest program (chess-perft) runs for over five on the Debug
// VM when the machine is shared. Toolchain bounds executing VM code by instructions as well.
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
