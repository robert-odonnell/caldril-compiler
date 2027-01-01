using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Security.Cryptography;
using Caldril.Rmod;

namespace Caldril.Modules;

public static class ModuleContentDigest
{
    public static byte[] Compute(ReadOnlySpan<byte> bytes)
    {
        var envelope = RmodV6EnvelopeDecoder.Decode(bytes);
        var canonical = bytes.ToArray();
        if (envelope.TryGetSection(RmodSectionKind.DependencyDigests, out var section))
        {
            ReadDigests(bytes, envelope, int.MaxValue);
            var start = checked((int)section.Offset + 6);
            for (var offset = start; offset < section.EndOffset; offset += 36)
                canonical.AsSpan(offset + 4, 32).Clear();
        }
        return SHA256.HashData(canonical);
    }

    public static byte[] Serialize(ModuleImage image)
    {
        var buffer = new ArrayBufferWriter<byte>();
        RmodV6Writer.Write(image, buffer);
        return buffer.WrittenSpan.ToArray();
    }

    public static ImmutableArray<ModuleDependencyDigest> ReadDigests(
        ReadOnlySpan<byte> bytes, RmodV6Envelope envelope, int referenceCount)
    {
        if (!envelope.TryGetSection(RmodSectionKind.DependencyDigests, out var section))
            return [];
        var payload = bytes.Slice(checked((int)section.Offset), checked((int)section.Size));
        if (payload.Length < 6 || BinaryPrimitives.ReadUInt16LittleEndian(payload) != 1)
            throw new InvalidDataException("DEPENDENCY_DIGESTS schema is invalid.");
        var count = BinaryPrimitives.ReadUInt32LittleEndian(payload[2..]);
        if (count == 0 || 6UL + 36UL * count != (ulong)payload.Length)
            throw new InvalidDataException("DEPENDENCY_DIGESTS length is invalid.");
        var result = ImmutableArray.CreateBuilder<ModuleDependencyDigest>();
        uint? previous = null;
        for (var offset = 6; offset < payload.Length; offset += 36)
        {
            var ordinal = BinaryPrimitives.ReadUInt32LittleEndian(payload[offset..]);
            if (ordinal >= referenceCount || previous is not null && ordinal <= previous)
                throw new InvalidDataException("DEPENDENCY_DIGESTS ordinals are invalid.");
            previous = ordinal;
            result.Add(new(new ModuleOrdinal(ordinal), [.. payload.Slice(offset + 4, 32)]));
        }
        return result.ToImmutable();
    }

    public static string ImportedModule(ModuleImport import) => import.Target.Owner switch
    {
        SymbolOwnerIdentity.Namespace owner => owner.Module.Value,
        SymbolOwnerIdentity.Type owner => owner.Definition.Module.Value,
        _ => throw new InvalidDataException("Unknown import owner.")
    };

    public static ModuleImage Pin(ModuleImage image, IReadOnlyDictionary<string, byte[]> digests)
    {
        var names = image.Imports.Where(import => import is not ModuleImport.Native)
            .Select(ImportedModule).Where(name => name != image.Identity.Value).ToHashSet(StringComparer.Ordinal);
        foreach (var reference in image.References)
            if (reference.Identity != image.Identity)
                names.Add(reference.Identity.Value);
        if (names.Except(image.References.Select(reference => reference.Identity.Value), StringComparer.Ordinal).Any())
            throw new NotSupportedException("An imported module has no MODULE_REFERENCES identity.");
        return image with { DependencyDigests = [.. image.References
            .Where(reference => names.Contains(reference.Identity.Value))
            .Select(reference => new ModuleDependencyDigest(reference.Ordinal,
                digests.TryGetValue(reference.Identity.Value, out var digest) ? [.. digest] :
                    throw new NotSupportedException($"Exact RMOD bytes required for import '{reference.Identity.Value}'.")))] };
    }
}
