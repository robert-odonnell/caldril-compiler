namespace Caldril.Compiler.Tests.Driver;

[Collection("Resource budgets")]
public sealed class FingerprintBudgetTests
{    [Fact]
    public void FingerprintChecksCachedTextBeforeAppending()
    {
        Caldril.Modules.ModuleTypeIdentity type = new Caldril.Modules.ModuleTypeIdentity.StringChoice([new string('x', 65_536)]);
        for (var i = 0; i < 8; i++)
            type = new Caldril.Modules.ModuleTypeIdentity.Tuple([
                new(type, Caldril.Modules.ModuleNullability.Oblivious), new(type, Caldril.Modules.ModuleNullability.Oblivious)]);
        var error = Assert.Throws<Caldril.Core.ResourceLimitException>(() =>
            Caldril.Modules.TypeContractFingerprintBuilder.EncodeClosedUse(new(type, Caldril.Modules.ModuleNullability.Oblivious)));
        Assert.Contains("budget", error.Message, StringComparison.Ordinal);
    }
}
