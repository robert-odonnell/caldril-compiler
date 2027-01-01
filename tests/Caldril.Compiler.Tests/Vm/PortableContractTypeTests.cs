namespace Caldril.Compiler.Tests.Vm;

// Unions, string choices and tuples in separately compiled contracts.
public sealed class PortableContractTypeTests
{
    // results exports records, a union of two of them, a string choice, aliases of both and a holder of all;
    // app reads each through the type it declares.
    // spec: RMOD-IDENTITY-003(4), VM-LOAD-010(1), VM-LOAD-010(2)
    [Fact]
    public async Task ImportersSeeTheExportedUnionsChoicesAndAliases()
    {
        using var directory = new VmProgram.TemporaryDirectory();
        var app = VmProgram.Publish("contract/seen/app", directory.Path);
        VmProgram.PublishModule("contract/seen/results", directory.Path);
        var run = await RunAsync(app);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    // spec: VM-LOAD-012(2)
    [Fact]
    public async Task AChangedUnionOrChoiceInAProviderFailsTheStaleImportersLoad()
    {
        using var directory = new VmProgram.TemporaryDirectory();
        var calls = VmProgram.Publish("contract/changed-union/calls", directory.Path);
        var fields = VmProgram.PublishModule("contract/changed-union/fields", directory.Path);
        VmProgram.PublishModule("contract/changed-union/results", directory.Path);
        Assert.Equal(0, (await RunAsync(calls)).ExitCode);
        Assert.Equal(0, (await RunAsync(fields)).ExitCode);

        // Only the provider is another one; its importers keep the old contract. Its parse returns one more
        // record, its choice gains a string, or its holder's field is another union.
        VmProgram.PublishModule("contract/changed-union/results-union", directory.Path, "results");
        var stale = await RunAsync(calls);
        Assert.NotEqual(0, stale.ExitCode);
        Assert.Contains("ImportDigestMismatch", stale.StandardError, StringComparison.Ordinal);

        VmProgram.PublishModule("contract/changed-union/results-choice", directory.Path, "results");
        stale = await RunAsync(calls);
        Assert.Contains("ImportDigestMismatch", stale.StandardError, StringComparison.Ordinal);

        VmProgram.PublishModule("contract/changed-union/results-field", directory.Path, "results");
        stale = await RunAsync(fields);
        Assert.Contains("ImportDigestMismatch", stale.StandardError, StringComparison.Ordinal);

        // The unchanged contract links again.
        VmProgram.PublishModule("contract/changed-union/results", directory.Path);
        Assert.Equal(0, (await RunAsync(calls)).ExitCode);
    }

    // spec: RMOD-IDENTITY-004(1), VM-LOAD-011(1), VM-LOAD-011(2)
    [Fact]
    public async Task ATupleIsOneTypeInEveryModule()
    {
        using var directory = new VmProgram.TemporaryDirectory();
        var app = VmProgram.Publish("contract/tuple/app", directory.Path);
        VmProgram.PublishModule("contract/tuple/pairs", directory.Path);
        var run = await RunAsync(app);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    // spec: VM-LOAD-012(2)
    [Fact]
    public async Task AChangedTupleInAProviderFailsTheStaleImportersLoad()
    {
        using var directory = new VmProgram.TemporaryDirectory();
        var app = VmProgram.Publish("contract/changed-tuple/app", directory.Path);
        VmProgram.PublishModule("contract/changed-tuple/pairs", directory.Path);
        Assert.Equal(0, (await RunAsync(app)).ExitCode);

        VmProgram.PublishModule("contract/changed-tuple/pairs-changed", directory.Path, "pairs");
        var run = await RunAsync(app);
        Assert.Contains("ImportDigestMismatch", run.StandardError, StringComparison.Ordinal);
    }

    private static Task<VmProgram.ToolRun> RunAsync(string module) =>
        VmProgram.RunToolAsync(VmProgram.LocateVmTool("caldril-run.exe"), module, true);
}
