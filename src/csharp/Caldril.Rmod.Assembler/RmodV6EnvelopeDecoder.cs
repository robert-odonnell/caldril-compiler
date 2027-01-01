using System.Buffers.Binary;
using System.Collections.Immutable;

namespace Caldril.Rmod;

public readonly record struct RmodV6SectionDirectoryEntry(
    RmodSectionKind Kind,
    uint Offset,
    uint Size)
{
    public uint EndOffset => checked(Offset + Size);
}

public sealed class RmodV6Envelope
{
    internal RmodV6Envelope(
        ushort version,
        ushort flags,
        uint directoryOffset,
        ImmutableArray<RmodV6SectionDirectoryEntry> sections)
    {
        Version = version;
        Flags = flags;
        DirectoryOffset = directoryOffset;
        Sections = sections;
    }

    public ushort Version { get; }
    public ushort Flags { get; }
    public uint DirectoryOffset { get; }
    public ImmutableArray<RmodV6SectionDirectoryEntry> Sections { get; }

    public bool TryGetSection(
        RmodSectionKind kind,
        out RmodV6SectionDirectoryEntry section)
    {
        foreach (var candidate in Sections)
        {
            if (candidate.Kind != kind)
                continue;

            section = candidate;
            return true;
        }

        section = default;
        return false;
    }
}

/// <summary>
/// Validates and decodes only the RMOD v10 file envelope and section directory.
/// Section payload schemas are deliberately outside this type's responsibility.
/// </summary>
public static class RmodV6EnvelopeDecoder
{
    public const uint HeaderSize = 16;
    public const uint DirectoryEntrySize = 12;
    public const uint MaximumSectionCount = 37;

    public static RmodV6Envelope Decode(ReadOnlySpan<byte> file)
    {
        if (file.Length < HeaderSize)
            throw Malformed("The file is too small for an RMOD v10 header.");

        var magic = BinaryPrimitives.ReadUInt32LittleEndian(file);
        if (magic != RmodV6Catalog.Magic)
            throw Malformed("The RMOD magic number is invalid.");

        var version = BinaryPrimitives.ReadUInt16LittleEndian(file[4..]);
        // VM-CONF-002: reject an unsupported version or flag combination before reading sections.
        if (version != RmodV6Catalog.Version)
            throw Malformed($"RMOD version {version} is unsupported; expected version {RmodV6Catalog.Version}.");

        var flags = BinaryPrimitives.ReadUInt16LittleEndian(file[6..]);
        if ((flags & RmodV6Catalog.RequiredFlags) != RmodV6Catalog.RequiredFlags ||
            (flags & ~RmodV6Catalog.KnownFlags) != 0)
            throw Malformed($"RMOD flags 0x{flags:X4} are unsupported; expected required flags 0x0003.");

        var sectionCount = BinaryPrimitives.ReadUInt32LittleEndian(file[8..]);
        if (sectionCount > MaximumSectionCount)
        {
            throw Malformed(
                $"The RMOD section count exceeds the v10 limit of {MaximumSectionCount}.");
        }

        var directoryOffset = BinaryPrimitives.ReadUInt32LittleEndian(file[12..]);
        if (directoryOffset < HeaderSize)
            throw Malformed("The RMOD section directory overlaps the file header.");

        var directorySize = (ulong)sectionCount * DirectoryEntrySize;
        var directoryEnd = (ulong)directoryOffset + directorySize;
        if (directoryEnd > uint.MaxValue || directoryEnd > (ulong)file.Length)
            throw Malformed("The RMOD section directory exceeds the file bounds.");

        Span<RmodV6SectionDirectoryEntry> sections =
            stackalloc RmodV6SectionDirectoryEntry[checked((int)sectionCount)];
        ulong seenKinds = 0;

        for (var index = 0; index < sections.Length; index++)
        {
            var entryOffset = checked((int)(directoryOffset + (uint)index * DirectoryEntrySize));
            var kindValue = BinaryPrimitives.ReadUInt32LittleEndian(file[entryOffset..]);
            if (IsReservedSectionKind(kindValue))
            {
                throw Malformed(
                    $"RMOD section kind {(RmodSectionKind)kindValue} is reserved and must not be used.");
            }
            if (!IsSupportedSectionKind(kindValue))
                throw Malformed($"RMOD section kind {kindValue} is unknown.");

            var kindBit = 1UL << checked((int)(kindValue - 1));
            if ((seenKinds & kindBit) != 0)
                throw Malformed($"RMOD section kind {kindValue} appears more than once.");
            seenKinds |= kindBit;

            var payloadOffset = BinaryPrimitives.ReadUInt32LittleEndian(file[(entryOffset + 4)..]);
            var payloadSize = BinaryPrimitives.ReadUInt32LittleEndian(file[(entryOffset + 8)..]);
            var payloadEnd = (ulong)payloadOffset + payloadSize;
            if (payloadEnd > uint.MaxValue)
                throw Malformed("An RMOD section payload offset and size overflow uint32.");
            if (payloadEnd > (ulong)file.Length)
                throw Malformed("An RMOD section payload exceeds the file bounds.");

            if (RangesOverlap(payloadOffset, payloadSize, 0, HeaderSize))
                throw Malformed("An RMOD section payload overlaps the file header.");
            if (RangesOverlap(payloadOffset, payloadSize, directoryOffset, directorySize))
                throw Malformed("An RMOD section payload overlaps the section directory.");

            for (var previousIndex = 0; previousIndex < index; previousIndex++)
            {
                var previous = sections[previousIndex];
                if (RangesOverlap(
                    payloadOffset,
                    payloadSize,
                    previous.Offset,
                    previous.Size))
                {
                    throw Malformed("RMOD section payloads overlap.");
                }
            }

            sections[index] = new RmodV6SectionDirectoryEntry(
                (RmodSectionKind)kindValue,
                payloadOffset,
                payloadSize);
        }

        Require(seenKinds, RmodSectionKind.Strings);
        Require(seenKinds, RmodSectionKind.ModuleReferences);
        Require(seenKinds, RmodSectionKind.Types);
        Require(seenKinds, RmodSectionKind.Runtime);
        Require(seenKinds, RmodSectionKind.Functions);
        // VM-LOAD-002(2): class dispatch tables are published as a pair.
        var vtables = 1UL << ((int)RmodSectionKind.VTables - 1);
        var itables = 1UL << ((int)RmodSectionKind.ITables - 1);
        if (((seenKinds & vtables) != 0) != ((seenKinds & itables) != 0))
            throw Malformed("VTABLES and ITABLES must occur together.");

        // V7 has one canonical directory and no unaccounted bytes.
        if (directoryOffset != HeaderSize)
            throw Malformed("The RMOD directory must immediately follow the header.");
        var nextOffset = checked((uint)directoryEnd);
        uint previousKind = 0;
        foreach (var section in sections)
        {
            if ((uint)section.Kind <= previousKind || section.Offset != nextOffset)
                throw Malformed("The RMOD directory must have increasing kinds and contiguous payloads.");
            previousKind = (uint)section.Kind;
            nextOffset = section.EndOffset;
        }
        if (nextOffset != file.Length)
            throw Malformed("The RMOD file contains trailing bytes.");

        return new RmodV6Envelope(
            version,
            flags,
            directoryOffset,
            ImmutableArray.Create(sections));
    }

    private static bool IsSupportedSectionKind(uint kind) =>
        (RmodSectionKind)kind is
            RmodSectionKind.Strings or
            RmodSectionKind.ModuleReferences or
            RmodSectionKind.ExportConformance or
            RmodSectionKind.Sites or
            RmodSectionKind.Origins or
            RmodSectionKind.Provisions or
            RmodSectionKind.ErrorCodes or
            RmodSectionKind.GenericDispatch or
            RmodSectionKind.ModuleInit or
            RmodSectionKind.Declarations or
            RmodSectionKind.DependencyDigests or
            RmodSectionKind.Types or
            RmodSectionKind.Runtime or
            RmodSectionKind.Functions or
            RmodSectionKind.Code or
            RmodSectionKind.Imports or
            RmodSectionKind.Exports or
            RmodSectionKind.Tokens or
            RmodSectionKind.Templates or
            RmodSectionKind.Instantiations or
            RmodSectionKind.Closures or
            RmodSectionKind.Classes or
            RmodSectionKind.VTables or
            RmodSectionKind.ITables or
            RmodSectionKind.NativeTypes;

    private static bool IsReservedSectionKind(uint kind) =>
        (RmodSectionKind)kind is
            RmodSectionKind.Constants or
            RmodSectionKind.Debug or
            RmodSectionKind.CustomSections or
            RmodSectionKind.Extensions or
            RmodSectionKind.SourceEntries or
            RmodSectionKind.Interfaces or
            RmodSectionKind.Globals or
            RmodSectionKind.Signatures or
            RmodSectionKind.ModuleInterface;

    private static bool RangesOverlap(
        ulong firstOffset,
        ulong firstSize,
        ulong secondOffset,
        ulong secondSize)
    {
        if (firstSize == 0 || secondSize == 0)
            return false;

        return firstOffset < secondOffset + secondSize &&
            secondOffset < firstOffset + firstSize;
    }

    private static void Require(ulong seenKinds, RmodSectionKind required)
    {
        var kindBit = 1UL << checked((int)((uint)required - 1));
        if ((seenKinds & kindBit) == 0)
            throw Malformed($"The required {required.ToString().ToUpperInvariant()} section is missing.");
    }

    private static InvalidDataException Malformed(string message) => new(message);
}
