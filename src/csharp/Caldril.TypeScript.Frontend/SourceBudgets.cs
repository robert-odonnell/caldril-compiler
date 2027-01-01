using Caldril.TypeScript.Frontend.Findings;
using System.Collections.Immutable;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Checking;
using Diagnostic = Caldril.Diagnostics.Diagnostic;

namespace Caldril.TypeScript.Frontend;

// spec: CMP-DRIVER-008(3). Analysis gives every project source an allocation budget of its
// own, counted as the bytes its parse, tree, binding, checking, symbols and occurrences
// allocate in total. A source that reaches its budget, the parser's nesting or work limit or
// a checker type limit is refused: it keeps its place in SourcePaths as an empty file, and
// nothing from its partial work reaches the others. Parsing and binding are each source's
// own, so a refusal there needs nothing redone; a refusal once checking began starts the
// checking again without the source, on the same parsed and bound files.
internal sealed class SourceBudgets(int projectCount, long limit, CancellationToken token)
{
    private readonly SortedDictionary<int, Diagnostic> refused = [];
    private long[] spent = new long[projectCount];

    internal int ProjectCount => projectCount;
    internal int RefusedCount => refused.Count;
    internal ImmutableArray<Diagnostic> Refusals => [.. refused.Values];

    // Work no single source owns (validation, augmentations, global diagnostics, ordering)
    // may use one more source's budget.
    internal long RunLimit => limit == TypeScriptCompiler.UnlimitedAllocation || limit > long.MaxValue / (projectCount + 1L)
        ? TypeScriptCompiler.UnlimitedAllocation : limit * (projectCount + 1L);

    internal bool IsRefused(int index) => refused.ContainsKey(index);

    // Parsing and binding happen once (ParsedSources.PrepareForAnalysis); each checking attempt
    // starts again from what they spent.
    private long[] prepared = new long[projectCount];

    internal void EndPreparation() => prepared = [.. spent];

    internal void BeginAttempt() => spent = [.. prepared];

    // Runs work charged to project source `index`, zero based. False when the work reached a
    // limit and the source is refused; the caller discards whatever the work left behind.
    internal bool Charge(int index, Action work)
    {
        token.ThrowIfCancellationRequested();
        if (refused.ContainsKey(index))
        {
            // A refused source is an empty file: its remaining work is the run's.
            work();
            return true;
        }
        var start = GC.GetAllocatedBytesForCurrentThread();
        try
        {
            var remaining = limit == TypeScriptCompiler.UnlimitedAllocation ? limit : Math.Max(0, limit - spent[index]);
            using (new CompilationBudget(remaining, token))
                work();
            return true;
        }
        catch (Exception error) when (!token.IsCancellationRequested && TypeScriptCompiler.ResourceFailure(error) is { } failure)
        {
            Refuse(index, failure is CompilationAllocationLimitException
                ? $"analyzing it allocated more than its budget of {limit} bytes, counted as the total it allocated"
                : failure.Message);
            return false;
        }
        finally
        {
            spent[index] += GC.GetAllocatedBytesForCurrentThread() - start;
        }
    }

    internal void Refuse(int index, string reason) =>
        refused.TryAdd(index, Diagnostic.Error(DiagnosticCode.CompilationLimit, new SourceSpan(new SourceId(index + 1), 0, 0),
            $"This source was not analyzed: {reason.TrimEnd('.')}.").Refused(Findings.Refusals.SourceLimit));

    // The checker reports a type limit and carries on. The source whose work reached it is
    // refused, which also ends the attempt: the limit is sticky for its checker.
    internal bool RefuseAtTypeLimit(int index, Checker checker)
    {
        var limit = checker.Diagnostics.FirstOrDefault(static d => Checking.Diagnostic.IsTypeLimit(d.Code));
        Refuse(index, limit is null ? "a type reached the checker's work or depth limit" : $"TS{limit.Code}: {limit.Flatten()}");
        return true;
    }

    // A limit diagnostic the parser already reported at the source is its refusal.
    internal void Refuse(int index, Diagnostic limit) => refused.TryAdd(index, limit.Refused(Findings.Refusals.SourceLimit));
}

// Thrown inside an attempt once a source has been refused after its work could have reached
// the shared checker. Analyze starts the next attempt without that source.
internal sealed class AnalysisRestartException : Exception;
