using System.Text;

namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class InterfaceExpansionBudgetTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SharedInterfaceGraphsHaveBoundedElaboration(bool generic)
    {
        var source = new StringBuilder(generic ? "interface I0<T> { value: T; }\n" : "interface I0 {}\ninterface I1 {}\n");
        var count = generic ? 17 : 29;
        for (var i = generic ? 1 : 2; i <= count; i++)
            source.AppendLine(generic
                ? $"interface I{i}<T> extends I{i-1}<[T,T]> {{}}"
                : $"interface I{i} extends I{i-1}, I{i-2} {{}}");
        var runtime = await Toolchain.RuntimeLibraryAsync();
        var before = GC.GetAllocatedBytesForCurrentThread();
        var result = Toolchain.Compile("interfaces", source.ToString(), runtime);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        output.WriteLine($"{allocated:N0} allocated bytes");
        Assert.True(allocated < 128_000_000, $"Allocated {allocated:N0} bytes");
        Assert.True(result.Succeeded, string.Join("\n", result.Diagnostics.Items.Select(d => d.Message)));
    }
}
