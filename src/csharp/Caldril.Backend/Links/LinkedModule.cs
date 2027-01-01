using System.Collections.Immutable;
using Caldril.Modules;

namespace Caldril.Backend.Links;

// A compiled module the program links against (another project, the runtime library): its
// image, read through the assembler, and the digest of its exact bytes, which
// the importing module pins (DEPENDENCY_DIGESTS).
public sealed class LinkedModule
{
    private LinkedModule(VerifiedModuleFile file) => File = file;

    public VerifiedModuleFile File { get; }
    public ModuleImage Image => File.Image;
    public ImmutableArray<byte> Digest => File.Digest;
    public ModuleIdentity Identity => Image.Identity;

    public static LinkedModule Read(ReadOnlyMemory<byte> bytes) => new(VerifiedModuleFile.Read(bytes.Span));

    public static LinkedModule Load(string path) => Read(System.IO.File.ReadAllBytes(path));

    // The exported static method `type.method` with no generic parameters, or
    // null when the contract has none.
    public ExportedMethod? FindStaticMethod(string typeName, string methodName) =>
        Image.Contract.Types
            .Where(type => type.Identity.Name == typeName)
            .SelectMany(type => type.Descriptor.Methods)
            .FirstOrDefault(method =>
                method.Name == methodName &&
                method.Identity.Kind == SymbolDeclarationKind.StaticMethod &&
                method.Parameters.IsEmpty);
}
