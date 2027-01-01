using System.Buffers.Binary;
using System.Collections.Immutable;

namespace Caldril.Modules;

// spec: RMOD-ORIGINS-001
// ORIGINS is provenance, not a cross-module reference. Local symbols still name
// the one image that defines their bodies, state and dispatch tables.
internal static class OriginSection
{
    private const int Limit = 65536;
    private const int RowSize = 44;

    public static ImmutableArray<ModuleOrigin> Decode(ModuleStringPool strings, ReadOnlySpan<byte> payload)
    {
        if (payload.Length < 8 || BinaryPrimitives.ReadUInt32LittleEndian(payload) != 1)
            throw Invalid("header");
        var count = BinaryPrimitives.ReadUInt32LittleEndian(payload[4..]);
        payload = payload[8..];
        if (count is 0 or > Limit || payload.Length < count * (RowSize + 4))
            throw Invalid("library count");
        var origins = ImmutableArray.CreateBuilder<ModuleOrigin>((int)count);
        var scopes = new HashSet<uint>();
        for (var i = 0; i < count; ++i)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            if (payload.Length < RowSize)
                throw Invalid("truncated library");
            var identity = StringAt(BinaryPrimitives.ReadUInt32LittleEndian(payload));
            var effect = BinaryPrimitives.ReadUInt32LittleEndian(payload[4..]);
            if (string.IsNullOrWhiteSpace(identity) || effect > (uint)ModuleInitializationEffect.Effectful)
                throw Invalid("library identity or effect");
            var length = BinaryPrimitives.ReadUInt32LittleEndian(payload[40..]);
            if (length == 0 || length > Limit - scopes.Count || payload.Length - RowSize < length * 4)
                throw Invalid("file count");
            var files = ImmutableArray.CreateBuilder<string>((int)length);
            var digest = payload.Slice(8, 32);
            payload = payload[RowSize..];
            for (var f = 0; f < length; ++f)
            {
                var sid = BinaryPrimitives.ReadUInt32LittleEndian(payload);
                payload = payload[4..];
                var scope = StringAt(sid);
                if (!scopes.Add(sid) || scope.Length <= identity.Length + 1 || scope[identity.Length] != '/' ||
                    !scope.StartsWith(identity, StringComparison.Ordinal))
                    throw Invalid("file scope");
                files.Add(scope[(identity.Length + 1)..]);
            }
            origins.Add(new(new(identity), [.. digest], (ModuleInitializationEffect)effect, files.MoveToImmutable()));
        }
        if (!payload.IsEmpty)
            throw Invalid("trailing payload bytes");
        return origins.MoveToImmutable();

        string StringAt(uint sid) => sid < strings.Count ? strings.Values[(int)sid] : throw Invalid("string index");
    }

    public static Dictionary<string, ModuleOrigin> Index(ModuleImage image)
    {
        if (image.Origins.IsDefault || image.Origins.Length > Limit)
            throw Invalid("library count");
        Dictionary<string, ModuleOrigin> files = new(StringComparer.Ordinal);
        if (image.Origins.IsEmpty) return files;
        // A host image may take its source library's name. The file scope
        // and the object digest still distinguish their declarations.
        HashSet<ModuleIdentity> names = [];
        foreach (var reference in image.References)
            if (reference is not null && reference.Identity != image.Identity) names.Add(reference.Identity);
        foreach (var origin in image.Origins)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            if (origin is null || !origin.Identity.IsValid || origin.Identity.Value.Contains('\0') ||
                !names.Add(origin.Identity))
                throw Invalid("missing or duplicate identity");
            if (origin.Digest.IsDefault || origin.Digest.Length != 32 ||
                origin.Effect > ModuleInitializationEffect.Effectful)
                throw Invalid("digest or effect");
            if (origin.Files.IsDefaultOrEmpty || origin.Files.Length > Limit - files.Count)
                throw Invalid("file count");
            foreach (var file in origin.Files)
                if (string.IsNullOrWhiteSpace(file) || file.Contains('\0') ||
                    !files.TryAdd(origin.Identity.Value + "/" + file, origin))
                    throw Invalid("missing or duplicate file scope");
        }
        return files;
    }

    private static InvalidDataException Invalid(string reason) => new("ORIGINS invalid " + reason);
}
