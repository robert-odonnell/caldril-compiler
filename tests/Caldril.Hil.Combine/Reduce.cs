namespace Caldril.Hil.Combine;

internal static class Reduce
{
    private static readonly bool[] Options = [false, true];

    // Search all subsets of the generated layers in order of source
    // length. Keep the operation, the level and the kind of failure.
    // spec: CMP-HIL-028(7)
    internal static (Sample Sample, Comparison Result) Smallest(Compare compare, Sample sample, int level, Observation failure)
    {
        var variants = sample.Plan is { } plan
            ? plan.Subsets().Select(p => sample with { Plan = p })
            : (from hold in new[] { Hold.Direct, sample.Hold }.Distinct()
                       from pass in new[] { Pass.Direct, sample.Pass }.Distinct()
                       from trace in Options
                       from factory in Options
                       select sample with { Hold = hold, Pass = pass, Trace = trace, Factory = factory })
            .Concat(sample.CanInline
                ? [sample with { Hold = Hold.Direct, Pass = Pass.Direct, Trace = false, Factory = false, Inline = true }]
                : Array.Empty<Sample>());
        var choices = variants.OrderBy(s => s.Sources().Sum(f => f.Text.Length)).ToArray();
        var attempts = choices.Select((s, i) => s with { Seed = i }).ToArray();
        foreach (var (candidate, trial) in compare.Batch(attempts))
        {
            if (!Same(trial.At(level))) continue;
            var isolated = compare.Batch([choices[candidate.Seed]]).Single();
            if (Same(isolated.Result.At(level))) return isolated;
        }
        throw new InvalidOperationException($"Seed {sample.Seed} did not reproduce on its own.");

        bool Same(Observation next) => next.Kind == failure.Kind && next.Reason == failure.Reason;
    }
}
