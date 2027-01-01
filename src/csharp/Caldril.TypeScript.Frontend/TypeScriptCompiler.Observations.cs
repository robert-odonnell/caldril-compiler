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

}
