namespace Caldril.TypeScript.Frontend.Tests.Binding;

// The measured binder port trial: the RDPG parser, the AST adapter, the ported binder and
// name resolver against the upstream .symbols baselines, read in place from the pinned
// checkout. The selection rule is UpstreamCorpus.Select. RILL_TS_BINDER_SAMPLE sets the
// sample size ("all" for every eligible case; default 400); RILL_TS_BINDER_REPORT names a
// file to write the report to.
[Trait("Tier", "Weekly")]
public sealed class BinderBaselineTests(ITestOutputHelper output)
{
    private const int DefaultSampleSize = 400;

    [Fact]
    public void TheBinderAgreesWithTheUpstreamSymbolBaselines()
    {
        if (!UpstreamCorpus.IsAvailable)
            Assert.Skip(UpstreamCorpus.MissingMessage);

        var selection = UpstreamCorpus.Select();
        if (Environment.GetEnvironmentVariable("RILL_TS_PARSER_INPUT") is { Length: > 0 } input)
            File.WriteAllLines(input, selection.Eligible.Select(c => System.Text.Json.JsonSerializer.Serialize(new { Path = c.RelativePath, c.Content })));
        var requested = Environment.GetEnvironmentVariable("RILL_TS_BINDER_SAMPLE");
        var size = requested == "all" ? selection.Eligible.Count :
            int.TryParse(requested, out var parsed) ? parsed : DefaultSampleSize;
        var sample = selection.Eligible.Take(size).ToList();

        var comparison = new BinderBaselineComparison();
        foreach (var testCase in sample)
            comparison.Run(testCase);

        var reportPath = Environment.GetEnvironmentVariable("RILL_TS_BINDER_REPORT");
        var report = comparison.Report(selection, sample.Count) + comparison.Ledger.Publish(reportPath, "BINDER", sample);
        output.WriteLine(report);
        if (reportPath is { Length: > 0 })
            File.WriteAllText(reportPath, report);

        // A regression floor, not a target. The trial measured 99.9% on the default sample
        // and 99.8% on every eligible case; every mismatch is reported above, never
        // hidden. The floor only stops the agreement from silently falling, and no case may
        // crash the adapter, the binder or the locator.
        Assert.True(comparison.Compared > 0, report);
        Assert.Equal(sample.Count, comparison.Ledger.Units.Count);
        Assert.False(comparison.HasFailures, report);
        var attempted = comparison.MatchedTotal + comparison.MismatchedTotal;
        Assert.True(comparison.MatchedTotal >= 0.99 * attempted, report);
    }
}
