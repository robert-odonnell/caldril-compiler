using System.Collections.Immutable;

namespace Caldril.Modules;

// Keep the exact bytes used for the pin and the verified view of those same bytes together.
public sealed class VerifiedModuleFile
{
    private VerifiedModuleFile(ImmutableArray<byte> bytes)
    {
        Bytes = bytes;
        Image = ModuleReader.Read(bytes.AsMemory());
        Digest = [.. ModuleContentDigest.Compute(bytes.AsSpan())];
    }

    public ImmutableArray<byte> Bytes { get; }
    public ModuleImage Image { get; }
    public ImmutableArray<byte> Digest { get; }

    public static VerifiedModuleFile Read(ReadOnlySpan<byte> bytes) => new([.. bytes]);
}
