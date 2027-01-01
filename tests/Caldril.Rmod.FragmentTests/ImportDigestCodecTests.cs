using System.Buffers.Binary;
using Caldril.Modules;

namespace Caldril.Rmod.FragmentTests;

public sealed class ImportDigestCodecTests
{
    // spec: RMOD-DEPENDENCY-001(1), RMOD-DEPENDENCY-001(3)
    [Fact]
    public void DigestsRoundTripAndOnlyTheirBytesAreZeroedForHashing()
    {
        var image = FragmentModuleFactory.CreateArithmetic() with
        {
            References = [new(new ModuleOrdinal(0), new ModuleIdentity("Dependency"))],
            DependencyDigests = [new(new ModuleOrdinal(0), [.. Enumerable.Repeat((byte)0xab, 32)])]
        };
        var bytes = ModuleContentDigest.Serialize(image);
        var decoded = ModuleReader.Read(bytes);
        Assert.Equal(image.DependencyDigests[0].Sha256, decoded.DependencyDigests[0].Sha256);
        Assert.Equal(bytes, ModuleContentDigest.Serialize(decoded));
        var differentPin = ModuleContentDigest.Serialize(image with
        {
            DependencyDigests = [new(new ModuleOrdinal(0), [.. Enumerable.Repeat((byte)0xcd, 32)])]
        });
        Assert.Equal(ModuleContentDigest.Compute(bytes), ModuleContentDigest.Compute(differentPin));
        var envelope = RmodV6EnvelopeDecoder.Decode(bytes);
        Assert.True(envelope.TryGetSection(RmodSectionKind.DependencyDigests, out var section));
        var canonical = bytes.ToArray();
        canonical.AsSpan((int)section.Offset + 10, 32).Clear();
        Assert.Equal(System.Security.Cryptography.SHA256.HashData(canonical), ModuleContentDigest.Compute(bytes));
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan((int)section.Offset), 2);
        Assert.Throws<InvalidDataException>(() => ModuleReader.Read(bytes));
    }

    // spec: RMOD-DEPENDENCY-001(1)
    [Theory]
    [InlineData(0)] // count
    [InlineData(1)] // ordinal
    [InlineData(2)] // trailing bytes
    public void MalformedDigestTablesAreRefused(int corruption)
    {
        var image = FragmentModuleFactory.CreateArithmetic() with
        {
            References = [new(new ModuleOrdinal(0), new ModuleIdentity("Dependency"))],
            DependencyDigests = [new(new ModuleOrdinal(0), [.. new byte[32]])]
        };
        var bytes = ModuleContentDigest.Serialize(image);
        var envelope = RmodV6EnvelopeDecoder.Decode(bytes);
        Assert.True(envelope.TryGetSection(RmodSectionKind.DependencyDigests, out var section));
        if (corruption == 0) BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan((int)section.Offset + 2), 0);
        if (corruption == 1) BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan((int)section.Offset + 6), 1);
        if (corruption == 2) BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan((int)section.Offset + 2), 2);
        Assert.Throws<InvalidDataException>(() => ModuleReader.Read(bytes));
    }
}
