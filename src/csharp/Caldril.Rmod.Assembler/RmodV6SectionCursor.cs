using System.Buffers.Binary;

namespace Caldril.Rmod;

/// <summary>
/// Bounds-checked forward cursor over a single RMOD v6 section payload, shared by the identity
/// and module decoders. Every read is validated against the bytes still remaining and reports the
/// owning section by name, so a truncated or malformed module surfaces a located
/// <see cref="InvalidDataException"/> rather than an index-out-of-range crash.
/// </summary>
internal ref struct RmodV6SectionCursor
{
    private readonly ReadOnlySpan<byte> bytes;
    private readonly string sectionName;
    private int position;

    internal RmodV6SectionCursor(ReadOnlySpan<byte> bytes, string sectionName)
    {
        this.bytes = bytes;
        this.sectionName = sectionName;
        position = 0;
    }

    internal string SectionName => sectionName;

    private int Remaining => bytes.Length - position;

    internal byte ReadByte(WireLabel context)
    {
        Require(sizeof(byte), context);
        return bytes[position++];
    }

    internal ushort ReadUInt16(WireLabel context)
    {
        Require(sizeof(ushort), context);
        var value = BinaryPrimitives.ReadUInt16LittleEndian(bytes[position..]);
        position += sizeof(ushort);
        return value;
    }

    // RMOD-ENVELOPE-002. FUNCTIONS and callable bodies use shortest varu32 throughout.
    internal bool Compact { get; set; }

    internal uint ReadUInt32(WireLabel context)
    {
        if (Compact)
        {
            var number = ReadVarUInt(context);
            if (number > uint.MaxValue)
                throw Malformed($"{sectionName} {context} overflows varu32.");
            return (uint)number;
        }
        Require(sizeof(uint), context);
        var value = BinaryPrimitives.ReadUInt32LittleEndian(bytes[position..]);
        position += sizeof(uint);
        return value;
    }

    internal ulong ReadUInt64(WireLabel context)
    {
        Require(sizeof(ulong), context);
        var value = BinaryPrimitives.ReadUInt64LittleEndian(bytes[position..]);
        position += sizeof(ulong);
        return value;
    }

    internal ReadOnlySpan<byte> ReadBytes(int count, WireLabel context)
    {
        Require(count, context);
        var value = bytes.Slice(position, count);
        position += count;
        return value;
    }

    /// <summary>
    /// Reads an item count and rejects it if the section cannot physically hold that many items
    /// of <paramref name="minimumItemSize"/> bytes - the cheap guard that stops a corrupt count
    /// from driving a huge allocation before any item is read. Pass 0 when items have no
    /// meaningful minimum size, which skips the fit check.
    /// </summary>
    internal int ReadCount(WireLabel context, int minimumItemSize)
    {
        var value = ReadVarUInt(context);
        if (value > int.MaxValue)
            throw Malformed($"{sectionName} {context} exceeds the implementation limit.");
        if (minimumItemSize > 0 && value > (ulong)(Remaining / minimumItemSize))
            throw Malformed($"{sectionName} {context} cannot fit in the section payload.");
        return checked((int)value);
    }

    internal int ReadLength(WireLabel context)
    {
        var value = ReadVarUInt(context);
        if (value > int.MaxValue || value > (ulong)Remaining)
            throw Malformed($"{sectionName} {context} exceeds the section payload.");
        return checked((int)value);
    }

    internal int ReadIntValue(WireLabel context)
    {
        var value = ReadVarUInt(context);
        if (value > int.MaxValue)
            throw Malformed($"{sectionName} {context} exceeds the implementation limit.");
        return checked((int)value);
    }

    internal ulong ReadVarUInt(WireLabel context)
    {
        ulong value = 0;
        var shift = 0;
        var byteCount = 0;
        byte next;
        do
        {
            next = ReadByte(context);
            byteCount++;
            if (byteCount == 10 && (next & 0x7e) != 0)
                throw Malformed($"{sectionName} {context} overflows varu64.");
            value |= (ulong)(next & 0x7f) << shift;
            if ((next & 0x80) == 0)
                break;
            if (byteCount == 10)
                throw Malformed($"{sectionName} {context} overflows varu64.");
            shift += 7;
        }
        while (true);

        if (byteCount > 1 && (next & 0x7f) == 0)
            throw Malformed($"{sectionName} {context} uses a non-minimal varu encoding.");
        return value;
    }

    internal bool IsAtEnd => position == bytes.Length;

    internal void RequireEnd()
    {
        if (position != bytes.Length)
            throw Malformed($"{sectionName} contains trailing payload bytes.");
    }

    private void Require(int count, WireLabel context)
    {
        if (count < 0 || count > Remaining)
            throw Malformed($"{sectionName} ended while reading {context}.");
    }

    private static InvalidDataException Malformed(string message) => new(message);
}
