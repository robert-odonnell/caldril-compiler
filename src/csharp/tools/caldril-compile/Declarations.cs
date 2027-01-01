using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using Caldril.TypeScript.Frontend;

namespace Caldril.Tools.CompileTool;

internal static class Declarations
{
    internal const string Expected = TypeScriptLevel.Expected;

    private sealed record Library(ImmutableArray<TypeScriptSourceFile> Files);
    private static volatile Library? verified;

    // spec: CMP-HIL-001(5). On another command in the same process,
    // compare every character to the files whose digest we checked.
    // Identical text also gives the same references in the same order.
    private static bool Unchanged(string directory, ImmutableArray<TypeScriptSourceFile> files)
    {
        Span<char> buffer = stackalloc char[4096];
        foreach (var file in files)
        {
            using var reader = File.OpenText(Path.Combine(directory, file.Path));
            var expected = file.Text.AsSpan();
            int read;
            while ((read = reader.ReadBlock(buffer)) != 0)
            {
                if (!expected.StartsWith(buffer[..read])) return false;
                expected = expected[read..];
            }
            if (!expected.IsEmpty) return false;
        }
        return true;
    }

    // spec: CMP-HIL-001(5). The pack is the exact input to the native digest.
    internal static void WritePack(ImmutableArray<TypeScriptSourceFile> files, Action<ReadOnlySpan<byte>> write) =>
        TypeScriptLevel.WritePack(files, write);

    // spec: CMP-HIL-001(5). Verify the whole ordered pack before decoding any names or texts.
    internal static ImmutableArray<TypeScriptSourceFile> Unpack(ReadOnlySpan<byte> pack)
    {
        if (Convert.ToHexString(SHA256.HashData(pack)) != Expected)
            throw new InvalidDataException("TypeScript declarations do not match this compiler.");
        var files = ImmutableArray.CreateBuilder<TypeScriptSourceFile>();
        while (!pack.IsEmpty)
        {
            var name = Read(ref pack);
            files.Add(new(name, Read(ref pack)));
        }
        return files.ToImmutable();

        static string Read(ref ReadOnlySpan<byte> bytes)
        {
            var end = bytes.IndexOf((byte)0);
            if (end < 0) throw new InvalidDataException("Incomplete TypeScript declaration pack.");
            var text = Encoding.UTF8.GetString(bytes[..end]);
            bytes = bytes[(end + 1)..];
            return text;
        }
    }

    internal static ImmutableArray<TypeScriptSourceFile> Load(string directory)
    {
        var previous = verified;
        if (previous != null)
        {
            try
            {
                if (Unchanged(directory, previous.Files)) return previous.Files;
            }
            catch (IOException)
            {
                // The referring file may itself have changed. Diagnose
                // missing dependencies in the original traversal order.
            }
        }
        var files = TypeScriptLevel.ReadDeclarations(directory);
        verified = new(files);
        return files;
    }
}
