using System.Collections.Immutable;

namespace Caldril.TypeScript.Frontend;

// One compilation, an unsuccessful one included. Observers have no access to
// the checked tree, a profile decision or any means of requesting lowering.
internal readonly record struct CompilationObservation(
    string ModuleName, int FileCount, bool SingleSource, bool MetadataOnly,
    string Stage, TypeScriptCompilation Result)
{
    internal bool EnteredLowering => Stage is "Lower" or "HilBodies" or "Emit";
}

internal sealed record CompilationObserver(Action<string, string> Enter, Action<CompilationObservation> Completed);

// Plan reads the whole program before anything is built, Bodies builds the functions found so far, and Complete
// builds what depends on all of them: views, tests, readers and witnesses.
internal sealed record LoweringTimes
{
    internal TimeSpan Plan, Bodies, Complete, Whole;
    internal int Functions, Lowered, Rounds;
}

public static partial class TypeScriptCompiler
{
    internal static void ObserveErrors(IEnumerable<Checking.CheckerDiagnostic> errors) =>
        CheckedErrors?.Invoke([.. errors.Select(static d => d.File is { } file
            ? (file.FileName, d.Code, d.Pos, d.End) : ("", d.Code, 0, 0)).Distinct()]);

    // Only value data is observable. Preserve the checker's original spans
    // before profile remedies, coalescing and output limits can change them.
    internal static event Action<ImmutableArray<(string Path, int Code, int Start, int End)>>? CheckedErrors;
    // Include the project resolver and supplemental checks independently
    // of the raw observation above. Never expose the mutable diagnostic bag.
    internal static event Action<ImmutableArray<string>, Caldril.Diagnostics.DiagnosticSnapshot>? BeforeProfile;
    // Raised as lowering begins, with whether the profiled program was clean
    // and executable. Lowering never starts after an error or for inspection.
    internal static event Action<string, bool>? LoweringStarted;
    // Raised for each extra pass, when storage planned for one list, table
    // or callback did not fit another use and the lowering starts again.
    internal static event Action<string>? LoweringRepeated;
    internal static void RepeatLowering(string module) => LoweringRepeated?.Invoke(module);
    internal static event Action<CompilationObservation>? PassCompleted;
    // Raised for each pass of the lowering, with how long each of its parts took.
    internal static event Action<string, LoweringTimes>? LoweringTimed;
    internal static bool TimesLowering => LoweringTimed != null;
    internal static void TimeLowering(string module, LoweringTimes times) => LoweringTimed?.Invoke(module, times);
    // Raised when the program keeps a storage conflict that no further pass resolved. Its reads are checked.
    internal static event Action<string>? ConflictKept;
    internal static void KeepConflict(string module) => ConflictKept?.Invoke(module);

    // Takes what the lowering still has to do in another order, the same one for the same number. What a program does may
    // not depend on it. Tests set it for the compilations that they start.
    internal static AsyncLocal<int?> DiscoveryOrder { get; } = new();

}
