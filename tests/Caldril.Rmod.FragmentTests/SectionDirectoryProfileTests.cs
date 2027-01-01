using System.Buffers;
using System.Buffers.Binary;
using Caldril.Modules;

namespace Caldril.Rmod.FragmentTests;

// Two modules that an earlier compiler built from Caldril, which has no compiler here.
public sealed class SectionDirectoryProfileTests
{
    // spec: RMOD-SECTIONS-001(1)
    [Fact]
    public void SeventeenSectionsVerifyAndRoundTripWithTemplates()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "TestData", "seventeen.rmod"));
        Assert.Equal(37U, RmodV6EnvelopeDecoder.MaximumSectionCount);
        var envelope = RmodV6EnvelopeDecoder.Decode(bytes);
        Assert.Equal(17, envelope.Sections.Length);
        var image = ModuleReader.Read(bytes);
        Assert.True(ModuleVerifier.Verify(image).IsValid);
        Assert.NotEmpty(image.InterfaceConformances);
        Assert.NotEmpty(image.Templates);
        Assert.NotEmpty(image.NativeTypes);
        Assert.NotEmpty(image.DependencyDigests);
        Assert.NotEmpty(image.Closures);
        var output = new ArrayBufferWriter<byte>();
        RmodV6Writer.Write(image, output);
        var roundTrip = ModuleReader.Read(output.WrittenMemory);
        Assert.Equal(17, RmodV6EnvelopeDecoder.Decode(output.WrittenSpan).Sections.Length);
        Assert.True(ModuleVerifier.Verify(roundTrip).IsValid);
        Assert.Equal(InterfaceConformanceWitness.Encode(image), InterfaceConformanceWitness.Encode(roundTrip));
    }

    // What a compiler extension wrote into a module: custom sections (kind 25), its provenance (26)
    // and its source entries (27). Extensions are gone, and with them these sections; eighteen.rmod
    // still holds source entries.
    // spec: RMOD-CUSTOM-001(1)
    [Theory]
    [InlineData(RmodSectionKind.CustomSections)]
    [InlineData(RmodSectionKind.Extensions)]
    [InlineData(RmodSectionKind.SourceEntries)]
    public void ARemovedSectionIsRefused(RmodSectionKind kind)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "TestData", "eighteen.rmod"));
        var directory = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(12));
        var count = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(8));
        var entry = Enumerable.Range(0, count).Select(index => directory + index * (int)RmodV6EnvelopeDecoder.DirectoryEntrySize)
            .Single(at => BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(at)) == (uint)RmodSectionKind.SourceEntries);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(entry), (uint)kind);
        var error = Assert.Throws<InvalidDataException>(() => ModuleReader.Read(bytes));
        Assert.Contains($"section kind {kind} is reserved", error.Message, StringComparison.Ordinal);
    }

    // spec: RMOD-SECTIONS-001(1)
    [Fact]
    public void ThirtyEightSectionsRetainTheExistingOverflowRefusal()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "TestData", "seventeen.rmod"));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), 38);
        var error = Assert.Throws<InvalidDataException>(() => ModuleReader.Read(bytes));
        Assert.Contains("section count exceeds the v10 limit of 37", error.Message);
    }
}
