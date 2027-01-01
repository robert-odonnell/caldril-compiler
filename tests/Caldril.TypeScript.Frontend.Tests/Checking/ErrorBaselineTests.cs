using System.Diagnostics;
using Caldril.TypeScript.Frontend.Tests.Binding;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

// The checker port's diagnostics against the upstream .errors.txt baselines, read in place from
// the pinned checkout with the lib files they were produced with, in the .types comparison's
// discipline. The selection rule is UpstreamCorpus.Select. RILL_TS_ERRORS_SAMPLE sets the sample
// size ("all" for every eligible case; default 300); RILL_TS_ERRORS_SKIP starts the sample that
// many cases in; RILL_TS_ERRORS_CASE keeps only the cases whose path contains it;
// RILL_TS_ERRORS_REPORT names a file to write the report to; RILL_TS_ERRORS_TIMEOUT sets the
// seconds a case may take (default: the hang backstop) and RILL_TS_ERRORS_EXAMPLES the examples per category
// (default 4).
[Trait("Tier", "Weekly")]
public sealed class ErrorBaselineTests(ITestOutputHelper output)
{
    private const int DefaultSampleSize = 300;

    [Fact]
    public void TheCheckerAgreesWithTheUpstreamErrorBaselines()
    {
        if (!UpstreamCorpus.IsAvailable)
            Assert.Skip(UpstreamCorpus.MissingMessage);

        var watch = Stopwatch.StartNew();
        var selection = UpstreamCorpus.Select();
        var requested = Environment.GetEnvironmentVariable("RILL_TS_ERRORS_SAMPLE");
        var size = requested == "all" ? selection.Eligible.Count :
            int.TryParse(requested, out var parsed) ? parsed : DefaultSampleSize;
        var skip = int.TryParse(Environment.GetEnvironmentVariable("RILL_TS_ERRORS_SKIP"), out var skipped) ? skipped : 0;
        var only = Environment.GetEnvironmentVariable("RILL_TS_ERRORS_CASE");
        var sample = selection.Eligible.Where(c => only is not { Length: > 0 } || c.RelativePath.Contains(only, StringComparison.Ordinal)).Skip(skip).Take(size).ToList();

        var comparison = new ErrorBaselineComparison();
        var reportPath = Environment.GetEnvironmentVariable("RILL_TS_ERRORS_REPORT");
        var done = 0;
        foreach (var testCase in sample)
        {
            comparison.Run(testCase);
            if (++done % 500 == 0 && reportPath is { Length: > 0 })
                File.WriteAllText(reportPath, comparison.Report(selection, done, watch.Elapsed));
        }

        comparison.Finish();
        var report = comparison.Report(selection, sample.Count, watch.Elapsed) + comparison.Ledger.Publish(reportPath, "ERRORS", sample);
        output.WriteLine(report);
        if (reportPath is { Length: > 0 })
            File.WriteAllText(reportPath, report);

        // A regression floor, not a target: every disagreement is reported above, never hidden.
        // The port measured 58.1% of attempted diagnostics on the default sample and 57.2% on every
        // eligible case. Flow analysis (most of the missing diagnostics and the narrowing behind
        // many extra ones) and the relater's elaboration (most mismatched chains) are the other
        // wave-2 streams'. The floor only stops the agreement from silently falling, and no case
        // may bring the harness down.
        Assert.True(comparison.Compared > 0, report);
        Assert.Equal(sample.Count, comparison.Ledger.Units.Count);
        Assert.False(comparison.HasFailures, report);
        var isDefaultSample = requested is null && skip == 0 && only is not { Length: > 0 };
        var isEveryEligibleCase = requested == "all" && skip == 0 && only is not { Length: > 0 };
        // After wave 2's merges on ts-phase3, with the flow analysis in place: 97.5% on the default
        // sample, 94.5% on every eligible case. Other slices of the corpus keep the stream's floor.
        Assert.True(comparison.Matched >= (isDefaultSample ? 0.97 : isEveryEligibleCase ? 0.94 : 0.57) * comparison.Attempted, report);
    }
}
