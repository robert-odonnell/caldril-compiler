using Caldril.Compiler.Driver;
using Caldril.Diagnostics;
using Caldril.Modules;

namespace Caldril.Compiler.Tests.Vm;

// A role belongs to the declaration that states it, whatever module declares it (VM-LOAD-009(6)).
public sealed class IntrinsicRoleTests
{
    // This program links no standard library: it declares the provider list itself.
    // spec: CMP-TOKEN-003(1), VM-LOAD-009(6)
    [Fact]
    public async Task AnyModuleMayDeclareAProviderListAndItsDiscoveryFunction()
    {
        var run = await VmProgram.RunAsync("role/own-providers");
        Assert.True(run.ExitCode == 42, $"exit {run.ExitCode}: {run.StandardError}");
    }

    // spec: CMP-TOKEN-003(3), INTRINSIC-008(2)
    [Fact]
    public async Task AProviderBuiltOverAnotherArrayCreatesNothing()
    {
        var run = await VmProgram.RunAsync("role/built-provider");
        Assert.NotEqual(0, run.ExitCode);
        Assert.Contains("expected a VM-issued provider collection", run.StandardError, StringComparison.Ordinal);
    }
}
