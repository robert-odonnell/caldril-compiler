using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using Caldril.TypeScript.Frontend.Hil;

namespace Caldril.TypeScript.Frontend;

// spec: CMP-HIL-001(1,5). Select a level once, with the same declaration
// check as caldril-compile. Compiling a project needs no further file access.
public sealed class TypeScriptLevel
{
    private readonly int level;
    private readonly ImmutableArray<TypeScriptSourceFile> declarations;

    public TypeScriptLevel(int level, string declarationDirectory)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(level, 2);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(level, 4);
        this.level = level;
        declarations = ReadDeclarations(declarationDirectory);
    }

    // spec: CMP-HIL-001(5). caldril-compile already verified this pack, including in the browser.
    internal TypeScriptLevel(int level, ImmutableArray<TypeScriptSourceFile> verified)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(level, 2);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(level, 4);
        this.level = level;
        declarations = verified;
    }

    public TypeScriptCompilation Compile(TypeScriptProject project, bool metadataOnly = false, CancellationToken cancellationToken = default)
    {
        TypeScriptCompiler.ValidateProject(project);
        TypeScriptCompiler.ValidateSources(project.Files, project.DiagnosticErrorLimit, project.AllocationLimit);
        return TypeScriptCompiler.CompileHil(project with
        {
            Files = [.. project.Files.Select(static file => file.WithoutLeadingBom())],
            References = project.References.IsDefault ? [] : project.References,
        }, level, declarations, cancellationToken, metadataOnly);
    }

    // spec: CMP-HIL-001(5). The checker depends on the order and text
    // of the declarations. A partial upgrade must not change a build.
    internal const string Expected = "C955F007B02DEC0CA114CDF59CD1BE0FF6CBC7693C155186BEA9B7FC07F03094";

    internal static ImmutableArray<TypeScriptSourceFile> ReadDeclarations(string directory)
    {
        var files = TypeScriptDeclarations.Read(directory, "lib.esnext.full.d.ts", required: true);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        WritePack(files, hash.AppendData);
        if (Convert.ToHexString(hash.GetHashAndReset()) != Expected)
            throw new InvalidDataException("TypeScript declarations do not match this compiler.");
        return files;
    }

    internal static void WritePack(ImmutableArray<TypeScriptSourceFile> files, Action<ReadOnlySpan<byte>> write)
    {
        foreach (var file in files)
        {
            write(Encoding.UTF8.GetBytes(file.Path));
            write([0]);
            write(Encoding.UTF8.GetBytes(file.Text));
            write([0]);
        }
    }
}
