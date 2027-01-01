namespace Caldril.TypeScript.Frontend.Tests.Binding;

// The binder's control flow against the flow-decided diagnostics of the upstream
// .errors.txt baselines (FlowBaselineComparison), over the same selection as the .symbols
// comparison. It runs every eligible case by default, in a few seconds; RILL_TS_BINDER_SAMPLE
// limits it to the first N, and RILL_TS_FLOW_REPORT names a file to write the report to.
[Trait("Tier", "Weekly")]
public sealed class FlowBaselineTests(ITestOutputHelper output)
{
    [Fact]
    public void TheBinderFlowAgreesWithTheUpstreamFlowDiagnostics()
    {
        if (!UpstreamCorpus.IsAvailable)
            Assert.Skip(UpstreamCorpus.MissingMessage);

        var selection = UpstreamCorpus.Select();
        var requested = Environment.GetEnvironmentVariable("RILL_TS_BINDER_SAMPLE");
        var size = requested is null or "all" ? selection.Eligible.Count :
            int.TryParse(requested, out var parsed) ? parsed : selection.Eligible.Count;
        var sample = selection.Eligible.Take(size).ToList();

        var comparison = new FlowBaselineComparison();
        foreach (var testCase in sample)
            comparison.Run(testCase);

        var reportPath = Environment.GetEnvironmentVariable("RILL_TS_FLOW_REPORT");
        var report = comparison.Report(selection, sample.Count) + comparison.Ledger.Publish(reportPath, "FLOW", sample);
        output.WriteLine(report);
        if (reportPath is { Length: > 0 })
            File.WriteAllText(reportPath, report);

        // A regression floor, not a target: every mismatch is reported above, never hidden.
        // No case may crash the adapter, the binder or the measurement.
        Assert.True(comparison.Compared > 0, report);
        Assert.Equal(sample.Count, comparison.Ledger.Units.Count);
        Assert.False(comparison.HasFailures, report);
        var matched = FlowBaselineComparison.Measures.Sum(comparison.MatchedTotal);
        var attempted = matched + FlowBaselineComparison.Measures.Sum(comparison.MismatchedTotal);
        Assert.True(matched >= 0.99 * attempted, report);
    }
}
