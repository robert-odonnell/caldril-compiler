

namespace Caldril.Compiler.Tests.Vm;

// A child isolate's heap quota (VM-CAP-008): a manifest states it through
// Std.Grants.heapQuota, or the child gets an eighth of its spawner's heap
// budget. Either is reserved at spawn, so concurrent children never sum past
// the spawner's budget, and a child that outgrows its quota traps
// BudgetExhausted on its own. The same programs run on the WebAssembly VM in
// components/caldril-vm/tests/browser/isolate-heap-quota-wasm.test.mjs.
public sealed class ChildHeapQuotaTests
{
    private const int MiB = 1024 * 1024;

    // spec: VM-CAP-008(2), VM-CAP-008(3)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(7)]
    public async Task ConcurrentChildrenUnderTheDefaultQuotaAllComplete(int count)
    {
        var run = await VmProgram.RunAsync($"heap-quota/default-quota-{count}");
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("all held" + Environment.NewLine, run.StandardOutput.ReplaceLineEndings());
    }

    // spec: VM-CAP-008(2), VM-CAP-008(3)
    [Fact]
    public async Task AnEighthConcurrentDefaultChildIsRefusedBeforeTheSpawnersBudgetIsExceeded()
    {
        var run = await VmProgram.RunAsync("heap-quota/eighth-default");
        Assert.NotEqual(0, run.ExitCode);
        Assert.StartsWith("trap BudgetExhausted: child heap quota exhausted", run.StandardError, StringComparison.Ordinal);
        Assert.Equal("seven held" + Environment.NewLine, run.StandardOutput.ReplaceLineEndings());
    }

    // An 8 MiB root gives a default child 1 MiB: 1.5 MiB does not fit in that,
    // and does in a stated quota of 4 MiB.
    // spec: VM-CAP-008(1), VM-CAP-008(2), VM-CAP-008(4), VM-CAP-008(3)
    [Theory]
    [InlineData("4194304", true)]
    [InlineData("none", false)]
    [InlineData("-1", false)]
    [InlineData("1048576", false)]
    public async Task AStatedQuotaIsTheChildsWholeHeap(string quota, bool fits)
    {
        var run = await VmProgram.RunAsync($"heap-quota/stated-quota-{quota}", "--max-heap", (8 * MiB).ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal("spawned" + Environment.NewLine, run.StandardOutput.ReplaceLineEndings());
        if (fits)
        {
            Assert.True(run.ExitCode == 7, run.StandardError);
            Assert.Empty(run.StandardError);
        }
        else
        {
            Assert.NotEqual(7, run.ExitCode);
            Assert.StartsWith("trap BudgetExhausted: Joined isolate ", run.StandardError, StringComparison.Ordinal);
            Assert.Contains("heap byte budget exhausted", run.StandardError, StringComparison.Ordinal);
        }
    }

    // spec: VM-CAP-008(3)
    [Fact]
    public async Task StatedQuotasNeverSumPastTheSpawnersBudget()
    {
        var run = await VmProgram.RunAsync("heap-quota/stated-sum", "--max-heap", (8 * MiB).ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.NotEqual(0, run.ExitCode);
        Assert.StartsWith("trap BudgetExhausted: child heap quota exhausted", run.StandardError, StringComparison.Ordinal);
        Assert.Equal("two held" + Environment.NewLine, run.StandardOutput.ReplaceLineEndings());
    }

    // spec: VM-CAP-008(1), VM-CAP-004
    [Theory]
    [InlineData("8388609", "CapabilityWidening: isolate spawn: the heap quota exceeds the spawner's heap budget")]
    [InlineData("2147483647", "CapabilityWidening: isolate spawn: the heap quota exceeds the spawner's heap budget")]
    [InlineData("-2", "InvalidCallArgs: isolate spawn: negative heap quota")]
    public async Task AQuotaTheSpawnerCannotReserveIsRefusedNotClamped(string quota, string trap)
    {
        var run = await VmProgram.RunAsync($"heap-quota/quota-refused-{quota}", "--max-heap", (8 * MiB).ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.NotEqual(0, run.ExitCode);
        Assert.StartsWith("trap " + trap, run.StandardError, StringComparison.Ordinal);
        Assert.Empty(run.StandardOutput);
    }

    // A child of an 8 MiB root gets 1 MiB, and its own default child an eighth
    // of that, 128 KiB: so 100,000 bytes fit in the grandchild and 200,000 do
    // not, though the root has room for both.
    // spec: VM-CAP-008(2), VM-CAP-008(3), VM-CAP-008(4)
    [Theory]
    [InlineData(100000, true)]
    [InlineData(200000, false)]
    public async Task ADefaultQuotaIsAnEighthOfTheSpawnersOwnQuota(int size, bool fits)
    {
        var run = await VmProgram.RunAsync($"heap-quota/nested-quota-{size}", "--max-heap", (8 * MiB).ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (fits)
        {
            Assert.True(run.ExitCode == 5, run.StandardError);
        }
        else
        {
            Assert.NotEqual(5, run.ExitCode);
            Assert.StartsWith("trap BudgetExhausted: Joined isolate ", run.StandardError, StringComparison.Ordinal);
            Assert.Contains("heap byte budget exhausted", run.StandardError, StringComparison.Ordinal);
        }
    }

    // A heap budget is stated or the default; zero is refused rather than read
    // as the C ABI's "use the default".
    // spec: VM-CAP-008(5)
    [Theory]
    [InlineData("0", "error: --max-heap must be at least 1 byte")]
    [InlineData("8MiB", "error: invalid value for --max-heap: 8MiB")]
    public async Task TheCommandLineHostRefusesAHeapBudgetItCannotRead(string value, string error)
    {
        var run = await VmProgram.RunAsync("heap-quota/heap-option", "--max-heap", value);
        Assert.Equal(2, run.ExitCode);
        Assert.StartsWith(error, run.StandardError, StringComparison.Ordinal);
    }
}
