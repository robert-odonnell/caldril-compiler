using System.Buffers.Binary;
using Caldril.Bytecode;
using Caldril.Modules;

namespace Caldril.Rmod.FragmentTests;

public sealed class CheckSiteTests
{
    internal static ModuleImage WithSite()
    {
        var image = FragmentModuleFactory.CreateHello();
        var name = (uint)image.Strings.Values.IndexOf("hello");
        return image with { Sites = [new(name, 2, 3, 2, 5, name, TrapCode.InvalidArray)] };
    }

    // spec: RMOD-SECTIONS-012(1)
    [Fact]
    public void SitesRoundTripAndContributeToTheDigest()
    {
        var image = WithSite();
        var bytes = ModuleContentDigest.Serialize(image);
        var read = ModuleReader.Read(bytes);
        Assert.Equal(image.Sites, read.Sites);
        Assert.Equal(bytes, ModuleContentDigest.Serialize(read));
        var changed = image with { Sites = [image.Sites[0] with { Line = 1 }] };
        Assert.NotEqual(ModuleContentDigest.Compute(bytes), ModuleContentDigest.Compute(ModuleContentDigest.Serialize(changed)));
    }

    // spec: RMOD-SECTIONS-012(1)
    [Fact]
    public void MixedSitesRequireTheShortSchemaAndExactLengths()
    {
        var image = WithSite();
        var compact = new CheckSite(0, 0, 0, 0, 0, image.Sites[0].Reason, TrapCode.TypeMismatch, Unpositioned: true);
        image = image with { Sites = [compact, image.Sites[0]] };
        var bytes = ModuleContentDigest.Serialize(image);
        Assert.Equal(image.Sites, ModuleReader.Read(bytes).Sites);
        Assert.True(RmodV6EnvelopeDecoder.Decode(bytes).TryGetSection(RmodSectionKind.Sites, out var section));
        var at = (int)section.Offset;
        Assert.Equal(2u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(at)));
        Assert.Equal(6u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(at + 8)));
        foreach (var (offset, value) in new[] { (0, 1u), (4, 1u), (8, 5u), (8, 7u), (12, uint.MaxValue), (18, 6u) })
        {
            var broken = bytes.ToArray();
            BinaryPrimitives.WriteUInt32LittleEndian(broken.AsSpan(at + offset), value);
            Assert.Throws<InvalidDataException>(() => ModuleReader.Read(broken));
        }
    }

    // Every row is checked even when no instruction names it.
    // spec: RMOD-SECTIONS-012(1)
    [Theory]
    [InlineData(0, 2u)]
    [InlineData(2, 1u)]
    [InlineData(4, 0u)]
    [InlineData(4, 2u)]
    [InlineData(4, uint.MaxValue)]
    [InlineData(8, 25u)]
    [InlineData(8, 27u)]
    [InlineData(12, uint.MaxValue)]
    [InlineData(16, 0u)]
    [InlineData(20, 0u)]
    [InlineData(24, 1u)]
    [InlineData(28, 0u)]
    [InlineData(28, 2u)]
    [InlineData(32, uint.MaxValue)]
    [InlineData(36, 0u)]
    [InlineData(36, 258u)]
    [InlineData(36, (uint)TrapCode.InvalidHandle)]
    public void InvalidRowsAreRejected(int offset, uint value)
    {
        var bytes = ModuleContentDigest.Serialize(WithSite());
        Assert.True(RmodV6EnvelopeDecoder.Decode(bytes).TryGetSection(RmodSectionKind.Sites, out var sites));
        var payload = bytes.AsSpan((int)sites.Offset + offset);
        if (offset is 2 or 36)
            BinaryPrimitives.WriteUInt16LittleEndian(payload, (ushort)value);
        else
            BinaryPrimitives.WriteUInt32LittleEndian(payload, value);
        Assert.Throws<InvalidDataException>(() => ModuleReader.Read(bytes));
    }

    // spec: RMOD-SECTIONS-012(2)
    [Fact]
    public void TheWriterRejectsArbitraryTrapCodes()
    {
        var image = WithSite();
        var invalid = image with { Sites = [image.Sites[0] with { Code = TrapCode.InvalidHandle }] };
        Assert.Contains(ModuleVerifier.Verify(invalid).Errors, error => error.Contains("SITES", StringComparison.Ordinal));
        Assert.Throws<InvalidOperationException>(() => ModuleContentDigest.Serialize(invalid));
    }
}
