namespace Caldril.Compiler.Tests.Driver;

// The one wall-clock limit of the suite (engineering/test-suite-speed.html, "Deterministic
// measures"). A test asserts what a process printed and how it exited, never how long it
// took: the same program takes ten times as long when the machine is shared. The limit is
// only there so that a process that hangs fails its test instead of stopping the run, so it
// is minutes, far above any run on a loaded machine, and no test may depend on its value.
internal static class HangBackstop
{
    internal static readonly TimeSpan Limit = TimeSpan.FromMinutes(10);

    internal static string Text => $"{Limit.TotalMinutes:0} minutes (the hang backstop)";

    // A source that cancels at the backstop.
    internal static CancellationTokenSource Start() => new(Limit);
}
