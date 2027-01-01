using System.Collections.Immutable;
using Caldril.Bytecode;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.Modules;

namespace Caldril.Compiler.Tests.Vm;

// The module exports an interface Value and two classes, First and Second, that implement it.
public sealed class InterfaceConformanceTests
{
    // spec: RMOD-CONFORMANCE-001(1), RMOD-CONFORMANCE-001(2), RMOD-CONFORMANCE-001(3)
    [Fact]
    public async Task GenericWitnessIsDerivedAndVerified()
    {
        var image = await ReadAsync();
        Assert.Equal(2, image.InterfaceConformances.Length);
        var decoded = ModuleReader.Read(ModuleContentDigest.Serialize(image));
        Assert.Equal(2, decoded.InterfaceConformances.Length);
        Assert.All(decoded.InterfaceConformances, row => Assert.Single(row.Members));
        Assert.DoesNotContain(decoded.Strings.Values, text => text.Contains("Sample", StringComparison.Ordinal) || text.Contains("sample.generator", StringComparison.Ordinal));
    }

    // spec: RMOD-CONFORMANCE-001(2), RMOD-CONFORMANCE-001(3)
    [Fact]
    public async Task ForgedConstructionMembersAndNominalIdentityFail()
    {
        var image = await ReadAsync(); var row = image.InterfaceConformances[0];
        void Invalid(InterfaceConformance changed) => Assert.False(ModuleVerifier.Verify(image with { InterfaceConformances = [changed] }).IsValid);
        Invalid(row with { Export = uint.MaxValue });
        Invalid(row with { Class = row.Interface });
        Invalid(row with { Interface = row.Class });
        Invalid(row with { Constructor = new FunctionIndex(uint.MaxValue) });
        Invalid(row with { Constructor = ((ModuleDispatchTarget.Local)row.Members[0]).Function });
        Invalid(row with { Members = [new ModuleDispatchTarget.Local(row.Constructor)] });
        Invalid(row with { Members = [] });
        Assert.False(ModuleVerifier.Verify(image with { InterfaceConformances = [row, row] }).IsValid);
        Assert.False(ModuleVerifier.Verify(image with { InterfaceConformances = [image.InterfaceConformances[1], row] }).IsValid);
    }

    // spec: RMOD-CONFORMANCE-001(1), RMOD-CONFORMANCE-001(3)
    [Fact]
    public async Task WitnessCodecAccountsForEveryByte()
    {
        var image = await ReadAsync(); var bytes = InterfaceConformanceWitness.Encode(image);
        for (var length = 0; length < bytes.Length; length++)
            Assert.Throws<InvalidDataException>(() => InterfaceConformanceWitness.Decode(image, bytes.AsSpan(0, length)));
        Assert.Throws<InvalidDataException>(() => InterfaceConformanceWitness.Decode(image, [.. bytes, 0]));
    }

    // spec: RMOD-CONFORMANCE-001(3), VM-LOAD-014(1)
    [Fact]
    public async Task TheVmVerifiesTheGenericWitnessAtLoad()
    {
        await HostAbiConformanceTests.RunScenarioAsync("interface-conformance");
    }

    private static async Task<ModuleImage> ReadAsync()
    {
        using var directory = new VmProgram.TemporaryDirectory();
        return ModuleReader.Read(await File.ReadAllBytesAsync(VmProgram.Publish("host/interface-conformance", directory.Path)));
    }
}
