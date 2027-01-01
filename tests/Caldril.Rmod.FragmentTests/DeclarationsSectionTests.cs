using System.Buffers;
using Caldril.Modules;

namespace Caldril.Rmod.FragmentTests;

// DECLARATIONS in the assembler (RMOD-SECTIONS-009): a
// TypeScript library's declarations, per file, written and read back byte for byte, and refused
// by the writer, the reader and the verifier in every form the VM refuses.
public sealed class DeclarationsSectionTests
{
    private static readonly ModuleDeclarations Declarations = new(DeclarationsLanguage.TypeScript,
    [
        new ModuleDeclarationScope("geometry/circle.ts", "export declare function area(r: number): number;\n"),
        new ModuleDeclarationScope("log.ts", ""),
    ]);

    private static byte[] Write(ModuleImage image)
    {
        var output = new ArrayBufferWriter<byte>();
        RmodV6Writer.Write(image, output);
        return output.WrittenSpan.ToArray();
    }

    // spec: RMOD-SECTIONS-009(1)
    [Fact]
    public void DeclarationsRoundTripByteForByte()
    {
        var image = FragmentModuleFactory.CreateArithmetic() with { Declarations = Declarations };
        var bytes = Write(image);
        Assert.True(RmodV6EnvelopeDecoder.Decode(bytes).TryGetSection(RmodSectionKind.Declarations, out _));
        var decoded = ModuleReader.Read(bytes);
        var read = Assert.IsType<ModuleDeclarations>(decoded.Declarations);
        Assert.Equal(DeclarationsLanguage.TypeScript, read.Language);
        Assert.Equal(Declarations.Scopes, read.Scopes);
        Assert.Equal(bytes, Write(decoded));
    }

    // spec: RMOD-SECTIONS-009(1)
    [Fact]
    public void AModuleWithoutDeclarationsWritesNoSection()
    {
        var bytes = Write(FragmentModuleFactory.CreateArithmetic());
        Assert.False(RmodV6EnvelopeDecoder.Decode(bytes).TryGetSection(RmodSectionKind.Declarations, out _));
        Assert.Null(ModuleReader.Read(bytes).Declarations);
    }

    // spec: RMOD-SECTIONS-009(4)
    [Fact]
    public void OnlyTypeScriptDeclarationsAreAdmitted()
    {
        var image = FragmentModuleFactory.CreateArithmetic() with { Declarations = Declarations };
        var file = Write(image);
        Assert.True(RmodV6EnvelopeDecoder.Decode(file).TryGetSection(RmodSectionKind.Declarations, out var entry));
        file[entry.Offset + 4] = 2;
        Assert.Throws<InvalidDataException>(() => ModuleReader.Read(file));
    }

    // spec: RMOD-SECTIONS-009(2)
    [Theory]
    [InlineData("language is unknown")]
    [InlineData("has no scope")]
    [InlineData("scope is incomplete")]
    [InlineData("scope names are not strictly ascending")]
    public void TheVerifierAndTheWriterRefuseMalformedDeclarations(string expected)
    {
        var declarations = expected switch
        {
            "language is unknown" => Declarations with { Language = (DeclarationsLanguage)2 },
            "has no scope" => Declarations with { Scopes = [] },
            "scope is incomplete" => Declarations with { Scopes = [new ModuleDeclarationScope("", "text")] },
            _ => Declarations with { Scopes = [Declarations.Scopes[1], Declarations.Scopes[0]] },
        };
        var image = FragmentModuleFactory.CreateArithmetic() with { Declarations = declarations };
        var verification = ModuleVerifier.Verify(image);
        Assert.Contains(verification.Errors, error => error.Contains(expected, StringComparison.Ordinal));
        Assert.ThrowsAny<Exception>(() => Write(image));
    }
}
