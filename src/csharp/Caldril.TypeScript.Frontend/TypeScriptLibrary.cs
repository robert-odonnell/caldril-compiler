using System.Collections.Immutable;
using Caldril.TypeScript.Frontend.Hil;

namespace Caldril.TypeScript.Frontend;

// The reusable input owns a snapshot of the file. Only the toolchain's
// self-contained runtime graph can be shared across compilations.
public sealed class TypeScriptLibrary
{
    private readonly byte[] contents;
    internal HilObject.Header Header { get; }
    public string Name => Header.Name;
    public string Digest => Header.Digest;
    public int Level => Header.Level;
    public ReadOnlyMemory<byte> Bytes => contents;

    // Source tools need only the leading declaration records. Never
    // construct a second graph of executable definitions for an index.
    public ImmutableArray<TypeScriptSourceFile> Declarations =>
        [.. HilObject.ReadScopes(Header).Select(scope => new TypeScriptSourceFile(scope.Name, scope.Text))];

    private TypeScriptLibrary(byte[] bytes)
    {
        contents = bytes;
        try
        {
            Header = HilObject.Read(contents);
        }
        catch (Exception error) when (error is IOException or FormatException or ArgumentException)
        {
            throw new InvalidDataException($"Invalid HIL object. Rebuild the library. {error.Message}", error);
        }
    }

    public static TypeScriptLibrary Read(ReadOnlyMemory<byte> file) => new(file.ToArray());
    public static TypeScriptLibrary Load(string path) => new(File.ReadAllBytes(path));

    // spec: CMP-SOURCE-005. Older manifests may name the previous
    // output. Both the driver and the indexer open only the object.
    internal static string ReferencePath(string path) =>
        path.EndsWith(".rmod", StringComparison.OrdinalIgnoreCase) ? Path.ChangeExtension(path, ".rhil") : path;
}
