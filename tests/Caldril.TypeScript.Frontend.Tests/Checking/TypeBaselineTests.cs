using System.Diagnostics;
using System.Text;
using Caldril.TypeScript.Frontend.Tests.Binding;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

// The measured checker port: the parser, adapter, binder and ported checker against the
// upstream .types baselines, read in place from the pinned checkout with the lib files they
// were produced with. The selection rule is UpstreamCorpus.Select. RILL_TS_TYPES_SAMPLE sets
// the sample size ("all" for every eligible case; default 300); RILL_TS_TYPES_SKIP starts the
// sample that many cases in (to run every eligible case in slices); RILL_TS_TYPES_CASE keeps only
// the cases whose path contains it; RILL_TS_TYPES_REPORT names a file to write the report to.
[Trait("Tier", "Weekly")]
public sealed class TypeBaselineTests(ITestOutputHelper output)
{
    private const int DefaultSampleSize = 300;

    // Examples quote source text, which can hold a lone surrogate; the report replaces it rather than throw.
    private static readonly Encoding ReportEncoding = new UTF8Encoding(false, false);

    [Fact]
    public void TheCheckerAgreesWithTheUpstreamTypeBaselines()
    {
        if (!UpstreamCorpus.IsAvailable)
            Assert.Skip(UpstreamCorpus.MissingMessage);

        var watch = Stopwatch.StartNew();
        var selection = UpstreamCorpus.Select();
        var requested = Environment.GetEnvironmentVariable("RILL_TS_TYPES_SAMPLE");
        var size = requested == "all" ? selection.Eligible.Count :
            int.TryParse(requested, out var parsed) ? parsed : DefaultSampleSize;
        var skip = int.TryParse(Environment.GetEnvironmentVariable("RILL_TS_TYPES_SKIP"), out var skipped) ? skipped : 0;
        var only = Environment.GetEnvironmentVariable("RILL_TS_TYPES_CASE");
        var sample = selection.Eligible.Where(c => only is not { Length: > 0 } || c.RelativePath.Contains(only, StringComparison.Ordinal)).Skip(skip).Take(size).ToList();

        var comparison = new TypeBaselineComparison();
        var reportPath = Environment.GetEnvironmentVariable("RILL_TS_TYPES_REPORT");
        var done = 0;
        var progressPath = Environment.GetEnvironmentVariable("RILL_TS_TYPES_PROGRESS");
        foreach (var testCase in sample)
        {
            // RILL_TS_TYPES_PROGRESS names a file that gets each case's path before it runs, so a
            // case that brings the process down can be found.
            if (progressPath is { Length: > 0 })
                File.AppendAllText(progressPath, testCase.RelativePath + "\n");
            comparison.Run(testCase);
            // A long run writes its report as it goes, so a run that is stopped still reports.
            if (++done % 500 == 0 && reportPath is { Length: > 0 })
                File.WriteAllText(reportPath, comparison.Report(selection, done, watch.Elapsed), ReportEncoding);
        }

        var report = comparison.Report(selection, sample.Count, watch.Elapsed) + comparison.Ledger.Publish(reportPath, "TYPES", sample);
        output.WriteLine(report);
        if (reportPath is { Length: > 0 })
            File.WriteAllText(reportPath, report, ReportEncoding);
        // RILL_TS_TYPES_CASES names a file to write each case's mismatched line count to, to compare runs.
        if (Environment.GetEnvironmentVariable("RILL_TS_TYPES_CASES") is { Length: > 0 } casesPath)
            File.WriteAllLines(casesPath, comparison.MismatchesByCase.OrderBy(static pair => pair.Key, StringComparer.Ordinal).Select(static pair => $"{pair.Value}\t{pair.Key}"));

        // A regression floor, not a target: every mismatch is reported above, never hidden.
        // Measured on ts-phase3 after wave 2's merges (see the merge commits): the floor only stops
        // the agreement from silently falling, and no case may bring the harness down.
        Assert.True(comparison.Compared > 0, report);
        Assert.Equal(sample.Count, comparison.Ledger.Units.Count);
        Assert.False(comparison.HasFailures, report);
        var attempted = comparison.Matched + comparison.MismatchedTotal;
        var isDefaultSample = requested is null && skip == 0 && only is not { Length: > 0 };
        var isEveryEligibleCase = requested == "all" && skip == 0 && only is not { Length: > 0 };
        // After wave 2's merges on ts-phase3: 99.0% on the default sample, 98.0% on every eligible case.
        Assert.True(comparison.Matched >= (isDefaultSample ? 0.985 : isEveryEligibleCase ? 0.975 : 0.85) * attempted, report);
    }
}
