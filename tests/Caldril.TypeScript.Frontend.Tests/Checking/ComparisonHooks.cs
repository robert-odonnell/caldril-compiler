namespace Caldril.TypeScript.Frontend.Tests.Checking;

// Per-run fault injection. No process-wide settings or cross-test races.
internal sealed class ComparisonHooks
{
    internal Action? Check { get; init; }
    internal Action? OnTimeout { get; init; }
    internal Action<Action>? Precheck { get; init; }
    internal Action<List<TypeRecord>>? Walk { get; init; }
    internal TimeSpan? Timeout { get; init; }
}
