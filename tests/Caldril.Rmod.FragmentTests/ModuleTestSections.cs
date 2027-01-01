using System.Buffers.Binary;

namespace Caldril.Rmod.FragmentTests;

internal static class ModuleTestSections
{
    // The module's bytes with one section's payload replaced and the sections after it moved.
    internal static byte[] Replace(byte[] module, RmodV6SectionDirectoryEntry section, ReadOnlySpan<byte> payload)
    {
        var envelope = RmodV6EnvelopeDecoder.Decode(module);
        var grown = payload.Length - (int)section.Size;
        byte[] result = [.. module.AsSpan(0, (int)section.Offset), .. payload, .. module.AsSpan((int)section.EndOffset)];
        for (var index = 0; index < envelope.Sections.Length; index++)
        {
            var entry = envelope.Sections[index];
            var record = result.AsSpan((int)envelope.DirectoryOffset + index * (int)RmodV6EnvelopeDecoder.DirectoryEntrySize);
            if (entry.Kind == section.Kind)
                BinaryPrimitives.WriteUInt32LittleEndian(record[8..], (uint)payload.Length);
            else if (entry.Offset > section.Offset)
                BinaryPrimitives.WriteUInt32LittleEndian(record[4..], (uint)(entry.Offset + grown));
        }
        return result;
    }

    // Keep later sections contiguous when a test shortens a single payload.
    internal static byte[] Shorten(byte[] bytes, RmodV6SectionDirectoryEntry section, uint size)
    {
        var envelope = RmodV6EnvelopeDecoder.Decode(bytes);
        var removed = checked(section.Size - size);
        var firstRemoved = checked((int)(section.Offset + size));
        var result = new byte[checked(bytes.Length - (int)removed)];
        bytes.AsSpan(0, firstRemoved).CopyTo(result);
        bytes.AsSpan(checked((int)section.EndOffset)).CopyTo(result.AsSpan(firstRemoved));
        for (var i = 0; i < envelope.Sections.Length; i++)
        {
            var entry = envelope.Sections[i];
            var record = result.AsSpan(checked((int)envelope.DirectoryOffset + i * 12));
            if (entry.Kind == section.Kind)
                BinaryPrimitives.WriteUInt32LittleEndian(record[8..], size);
            else if (entry.Kind > section.Kind)
                BinaryPrimitives.WriteUInt32LittleEndian(record[4..], entry.Offset - removed);
        }
        return result;
    }
}
