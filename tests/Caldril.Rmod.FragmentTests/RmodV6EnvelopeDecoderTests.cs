using System.Buffers.Binary;
using Caldril.Modules;

namespace Caldril.Rmod.FragmentTests;

public sealed class RmodV6EnvelopeDecoderTests
{
    private const int FlagsOffset = 6;
    private const int SectionCountOffset = 8;
    private const int DirectoryOffsetField = 12;
    private const int DirectoryOffset = 16;
    private const int DirectoryEntrySize = 12;

    // spec: RMOD-ENVELOPE-001(1)
    [Fact]
    public void RmodV6RuleEnvelopeIsAccepted()
    {
        var file = CreateMinimalEnvelope();

        var envelope = RmodV6EnvelopeDecoder.Decode(file);

        Assert.Equal(RmodV6Catalog.Version, envelope.Version);
        Assert.Equal(RmodV6Catalog.RequiredFlags, envelope.Flags);
        Assert.Equal((uint)DirectoryOffset, envelope.DirectoryOffset);
        Assert.Equal(5, envelope.Sections.Length);
        Assert.True(envelope.TryGetSection(RmodSectionKind.Strings, out var strings));
        Assert.Equal((uint)(DirectoryOffset + 5 * DirectoryEntrySize), strings.Offset);
        Assert.Equal(strings.Offset + 1, strings.EndOffset);
        Assert.False(envelope.TryGetSection(RmodSectionKind.Code, out _));
    }

    [Fact]
    public void RmodV6RuleACompleteHeaderIsRequired()
    {
        var file = CreateMinimalEnvelope();

        var error = Assert.Throws<InvalidDataException>(
            () => RmodV6EnvelopeDecoder.Decode(file.AsSpan(0, 15)));

        Assert.Contains("too small", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RmodV6RuleMagicAndVersionAreExact()
    {
        var badMagic = CreateMinimalEnvelope();
        WriteUInt32(badMagic, 0, 0);
        AssertMalformed(badMagic, "magic");

        var badVersion = CreateMinimalEnvelope();
        WriteUInt16(badVersion, 4, RmodV6Catalog.Version - 1);
        AssertMalformed(badVersion, "unsupported");
    }

    // spec: RMOD-ENVELOPE-001(2)
    [Theory]
    [InlineData(0x0000)]
    [InlineData(RmodV6Catalog.LittleEndianFlag)]
    [InlineData(RmodV6Catalog.StructuredFormatFlag)]
    [InlineData(0x0005)]
    [InlineData(0x000B)]
    [InlineData(0x8003)]
    public void RmodV6RuleOnlyRequiredFlagsAreAccepted(ushort flags)
    {
        var file = CreateMinimalEnvelope();
        WriteUInt16(file, FlagsOffset, flags);

        AssertMalformed(file, "flags");
    }

    // spec: RMOD-ENVELOPE-001(2), VM-RELOC-001(2)
    [Fact]
    public void RmodV6RuleTheRelocatingStoresFlagIsRefused()
    {
        var file = CreateMinimalEnvelope();
        WriteUInt16(file, FlagsOffset, RmodV6Catalog.RequiredFlags | 4);

        AssertMalformed(file, "flags");
    }

    // spec: RMOD-GENERATOR-001(4)
    [Fact]
    public void RmodV6RuleTheDirectoryIsBoundedBeforeItsEntriesAreRead()
    {
        var tooMany = CreateMinimalEnvelope();
        WriteUInt32(tooMany, SectionCountOffset, RmodV6EnvelopeDecoder.MaximumSectionCount + 1);
        AssertMalformed(tooMany, "section count");

        var overlapsHeader = CreateMinimalEnvelope();
        WriteUInt32(overlapsHeader, DirectoryOffsetField, 15);
        AssertMalformed(overlapsHeader, "overlaps the file header");

        var outsideFile = CreateMinimalEnvelope();
        WriteUInt32(outsideFile, DirectoryOffsetField, (uint)outsideFile.Length - 1);
        AssertMalformed(outsideFile, "directory exceeds");

        var overflowsUInt32 = CreateMinimalEnvelope();
        WriteUInt32(overflowsUInt32, DirectoryOffsetField, uint.MaxValue - 4);
        AssertMalformed(overflowsUInt32, "directory exceeds");
    }

    // spec: RMOD-SECTIONS-001(1)
    [Theory]
    [InlineData(RmodSectionKind.Constants)]
    [InlineData(RmodSectionKind.Debug)]
    [InlineData(RmodSectionKind.Interfaces)]
    [InlineData(RmodSectionKind.Globals)]
    [InlineData(RmodSectionKind.Signatures)]
    [InlineData(RmodSectionKind.ModuleInterface)]
    public void RmodV6RuleObsoleteSectionsAreReserved(RmodSectionKind kind)
    {
        var file = CreateMinimalEnvelope();
        WriteUInt32(file, DirectoryOffset, (uint)kind);

        AssertMalformed(file, "reserved");
    }

    // spec: RMOD-SECTIONS-001(1)
    [Fact]
    public void RmodV6RuleSectionKindsAreKnownAndUnique()
    {
        // The tag after ORIGINS is the first unassigned one.
        var unknown = CreateMinimalEnvelope();
        WriteUInt32(unknown, DirectoryOffset, (uint)RmodSectionKind.Origins + 1);
        AssertMalformed(unknown, "unknown");

        var duplicate = CreateMinimalEnvelope();
        WriteUInt32(
            duplicate,
            DirectoryOffset + DirectoryEntrySize,
            (uint)RmodSectionKind.Strings);
        AssertMalformed(duplicate, "more than once");
    }

    [Fact]
    public void RmodV6RulePayloadRangesMustFitUint32AndTheFile()
    {
        var outsideFile = CreateMinimalEnvelope();
        WriteUInt32(outsideFile, DirectoryOffset + 4, (uint)outsideFile.Length);
        WriteUInt32(outsideFile, DirectoryOffset + 8, 1);
        AssertMalformed(outsideFile, "payload exceeds");

        var overflowsUInt32 = CreateMinimalEnvelope();
        WriteUInt32(overflowsUInt32, DirectoryOffset + 4, uint.MaxValue - 1);
        WriteUInt32(overflowsUInt32, DirectoryOffset + 8, 2);
        AssertMalformed(overflowsUInt32, "overflow");
    }

    [Fact]
    public void RmodV6RulePayloadsCannotOverlapTheEnvelopeOrEachOther()
    {
        var overlapsHeader = CreateMinimalEnvelope();
        WriteUInt32(overlapsHeader, DirectoryOffset + 4, 0);
        AssertMalformed(overlapsHeader, "overlaps the file header");

        var overlapsDirectory = CreateMinimalEnvelope();
        WriteUInt32(overlapsDirectory, DirectoryOffset + 4, DirectoryOffset);
        AssertMalformed(overlapsDirectory, "overlaps the section directory");

        var overlapsPayload = CreateMinimalEnvelope();
        var firstPayloadOffset = ReadUInt32(overlapsPayload, DirectoryOffset + 4);
        WriteUInt32(
            overlapsPayload,
            DirectoryOffset + DirectoryEntrySize + 4,
            firstPayloadOffset);
        AssertMalformed(overlapsPayload, "payloads overlap");
    }

    // spec: RMOD-SECTIONS-001(1)
    [Theory]
    [InlineData(0, "STRINGS")]
    [InlineData(4, "MODULEREFERENCES")]
    [InlineData(1, "TYPES")]
    [InlineData(3, "RUNTIME")]
    [InlineData(2, "FUNCTIONS")]
    public void RmodV6RuleRequiredSectionsMustBePresent(int entryIndex, string sectionName)
    {
        var file = CreateMinimalEnvelope();
        WriteUInt32(
            file,
            DirectoryOffset + entryIndex * DirectoryEntrySize,
            (uint)RmodSectionKind.Code);

        AssertMalformed(file, sectionName);
    }

    // spec: RMOD-ENVELOPE-001(1)
    [Fact]
    public void TheDirectoryIsOrderedContiguousAndAccountsForEveryByte()
    {
        var file = CreateMinimalEnvelope();
        Assert.Equal(RmodV6Catalog.Version, BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(4)));
        var unordered = (byte[])file.Clone();
        WriteUInt32(unordered, DirectoryOffset, (uint)RmodSectionKind.Types);
        WriteUInt32(unordered, DirectoryOffset + DirectoryEntrySize, (uint)RmodSectionKind.Strings);
        AssertMalformed(unordered, "increasing kinds");
        AssertMalformed([.. file, 0], "trailing bytes");

        var gap = file.Concat(new byte[] { 0 }).ToArray();
        var last = DirectoryOffset + 4 * DirectoryEntrySize + 4;
        WriteUInt32(gap, last, ReadUInt32(gap, last) + 1);
        AssertMalformed(gap, "contiguous");
    }

    [Fact]
    public void ModuleReaderValidatesTheEnvelopeBeforePayloadDecoding()
    {
        Assert.Throws<InvalidDataException>(
            () => ModuleReader.Read(new byte[checked((int)RmodV6EnvelopeDecoder.HeaderSize)]));
    }

    // spec: VM-LOAD-002(2)
    [Theory]
    [InlineData(RmodSectionKind.VTables)]
    [InlineData(RmodSectionKind.ITables)]
    public void ADispatchSectionRequiresItsPeer(RmodSectionKind kind)
    {
        AssertMalformed(CreateMinimalEnvelope(kind), "VTABLES and ITABLES");
        RmodV6EnvelopeDecoder.Decode(CreateMinimalEnvelope(RmodSectionKind.VTables, RmodSectionKind.ITables));
    }

    private static byte[] CreateMinimalEnvelope(params RmodSectionKind[] optionalKinds)
    {
        RmodSectionKind[] kinds =
        [
            RmodSectionKind.Strings,
            RmodSectionKind.ModuleReferences,
            RmodSectionKind.Types,
            RmodSectionKind.Runtime,
            RmodSectionKind.Functions,
            .. optionalKinds
        ];
        Array.Sort(kinds);
        var payloadOffset = checked(DirectoryOffset + kinds.Length * DirectoryEntrySize);
        var file = new byte[checked(payloadOffset + kinds.Length)];

        WriteUInt32(file, 0, RmodV6Catalog.Magic);
        WriteUInt16(file, 4, RmodV6Catalog.Version);
        WriteUInt16(file, FlagsOffset, RmodV6Catalog.RequiredFlags);
        WriteUInt32(file, SectionCountOffset, checked((uint)kinds.Length));
        WriteUInt32(file, DirectoryOffsetField, DirectoryOffset);

        for (var index = 0; index < kinds.Length; index++)
        {
            WriteEntry(
                file,
                DirectoryOffset + index * DirectoryEntrySize,
                kinds[index],
                payloadOffset + index);
            file[payloadOffset + index] = checked((byte)(index + 1));
        }
        return file;
    }

    private static void WriteEntry(
        byte[] file,
        int entryOffset,
        RmodSectionKind kind,
        int payloadOffset)
    {
        WriteUInt32(file, entryOffset, (uint)kind);
        WriteUInt32(file, entryOffset + 4, checked((uint)payloadOffset));
        WriteUInt32(file, entryOffset + 8, 1);
    }

    private static uint ReadUInt32(byte[] file, int offset) =>
        BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(offset));

    private static void WriteUInt16(byte[] file, int offset, ushort value) =>
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(offset), value);

    private static void WriteUInt32(byte[] file, int offset, uint value) =>
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(offset), value);

    private static void AssertMalformed(byte[] file, string expectedText)
    {
        var error = Assert.Throws<InvalidDataException>(
            () => RmodV6EnvelopeDecoder.Decode(file));
        Assert.Contains(expectedText, error.Message, StringComparison.OrdinalIgnoreCase);
    }
}
