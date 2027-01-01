using System.Collections;
using Caldril.Tests;

namespace Caldril.TypeScript.Frontend.Tests;

// What a run was asked for (TestGate.cs). Only its own setting asks for the weekly tier, which is long.
public sealed class TestGateTests
{
    [Theory]
    [InlineData("", "everyday", true)]
    [InlineData("RILL_TS_DETECTOR_COUNTS=counts.txt", "everyday", false)]
    [InlineData("RILL_TS_EXERCISM_RECORD=1", "everyday", false)]
    [InlineData("RILL_TS_KEEP_DIR=kept", "everyday", false)]
    [InlineData("RILL_TS_KEEP_TEMP=1", "everyday", true)]
    [InlineData("RILL_TEST_TIER=weekly", "weekly", true)]
    [InlineData("RILL_TEST_TIER=weekly;RILL_TS_EXERCISM_RECORD=1", "weekly", false)]
    [InlineData("RILL_TEST_TIER=all;RILL_TS_STD_DIR=std", "all", false)]
    public void OnlyItsOwnSettingChoosesTheTier(string settings, string tier, bool plain) =>
        Assert.Equal((tier, plain), GatedRun.AskedFor(Environment(settings)));

    [Fact]
    public void AnUnknownTierIsRefused() =>
        Assert.Throws<InvalidOperationException>(() => GatedRun.AskedFor(Environment("RILL_TEST_TIER=daily")));

    private static Hashtable Environment(string settings) =>
        new(settings.Split(';', StringSplitOptions.RemoveEmptyEntries).ToDictionary(static setting => setting.Split('=')[0], static setting => setting.Split('=')[1]));
}
