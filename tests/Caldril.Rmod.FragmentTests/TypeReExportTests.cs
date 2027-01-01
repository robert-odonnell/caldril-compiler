using System.Buffers.Binary;
using System.Text;
using Caldril.Modules;

namespace Caldril.Rmod.FragmentTests;

public sealed class TypeReExportTests
{
    private static ExportedType Define(ModuleBuilder builder, ModuleIdentity owner, string name)
    {
        var nominal = new ModuleTypeIdentity.Nominal(owner, new([]), name, 0);
        return new(new(new SymbolOwnerIdentity.Namespace(owner, nominal.Namespace), name, SymbolDeclarationKind.Type, 0),
            nominal, new ExportedTypeBody.Closed(builder.InternType(nominal)),
            new(ExportedTypeKind.Interface, null, [], [], [], null), default);
    }

    private static (ModuleImage Consumer, VerifiedModuleFile Provider) Modules()
    {
        var owner = new ModuleIdentity("Owner");
        var source = new ModuleBuilder(owner);
        source.Contract = new([Define(source, owner, "Remote"), Define(source, owner, "Second")], [], []);
        var provider = VerifiedModuleFile.Read(ModuleContentDigest.Serialize(TypeContractFingerprintBuilder.Stamp(source.Build())));
        var definition = provider.Image.Contract.Types[0];

        var name = new ModuleIdentity("Entry");
        var builder = new ModuleBuilder(name);
        builder.AddReference(new(new(0), owner));
        var body = new ExportedTypeBody.ReExport(builder.InternType(definition.Type), provider, 0);
        builder.AddImport(new ModuleImport.Type(definition.Identity, definition.Type, definition.ContractFingerprint));
        builder.Contract = new([definition with { Body = body }, Define(builder, name, "Nearby")], [], []);
        var consumer = TypeContractFingerprintBuilder.Stamp(builder.Build());
        return (ModuleContentDigest.Pin(consumer, new Dictionary<string, byte[]> { ["Owner"] = provider.Digest.ToArray() }), provider);
    }

    // spec: RMOD-IDENTITY-001(4), CMP-EMIT-013(3), VM-LOAD-008(4)
    [Fact]
    public void ReExportRetainsProviderIdentityAndRoundTripsByteForByte()
    {
        var (consumer, provider) = Modules();
        var bytes = ModuleContentDigest.Serialize(consumer);
        var image = ModuleReader.Read(bytes);
        var exported = image.Contract.Types[0];
        Assert.Equal(provider.Image.Contract.Types[0].Type, exported.Type);
        Assert.Equal(provider.Image.Contract.Types[0].ContractFingerprint, TypeContractFingerprintBuilder.Rebuild(image, exported));
        Assert.Equal(bytes, ModuleContentDigest.Serialize(image));
    }

    // Exercise the two independent readers on identical wire mutations. The
    // last local row has a different public name until the collision case.
    // spec: VM-LOAD-008(4), VM-LOAD-012(1), RMOD-IDENTITY-001(4)
    [Theory]
    [InlineData("absent type")]
    [InlineData("different identity")]
    [InlineData("stale pin")]
    [InlineData("wrong contract")]
    [InlineData("unreferenced provider")]
    [InlineData("no type import")]
    [InlineData("self cycle")]
    [InlineData("local collision")]
    public async Task BothVerifiersRefuseInvalidEvidence(string defect)
    {
        var (consumer, provider) = Modules();
        var bytes = ModuleContentDigest.Serialize(consumer);
        var envelope = RmodV6EnvelopeDecoder.Decode(bytes);
        RmodV6SectionDirectoryEntry Section(RmodSectionKind kind) => envelope.Sections.Single(s => s.Kind == kind);
        void Word(int offset, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset), value);
        void ReplaceName(string before, string after)
        {
            var strings = Section(RmodSectionKind.Strings);
            var payload = bytes.AsSpan((int)strings.Offset, (int)strings.Size);
            var at = payload.IndexOf(Encoding.UTF8.GetBytes(before));
            Assert.True(at >= 0);
            Encoding.UTF8.GetBytes(after, payload[at..]);
        }

        var imports = Section(RmodSectionKind.Imports);
        switch (defect)
        {
            case "absent type":
            case "different identity":
                // One evidence image, then the count, namespace symbol (empty
                // namespace), nominal index, body tag, provider and export indexes.
                var evidence = bytes.AsSpan().IndexOf(provider.Bytes.AsSpan());
                Assert.True(evidence >= 0);
                var index = evidence + provider.Bytes.Length + 1 + 15 + 4 + 1 + 4;
                Word(index, defect == "absent type" ? uint.MaxValue : 1);
                break;
            case "stale pin":
                bytes[(int)Section(RmodSectionKind.DependencyDigests).EndOffset - 1] ^= 1;
                break;
            case "wrong contract":
                bytes[(int)imports.EndOffset - 1] ^= 1;
                break;
            case "unreferenced provider":
                // Redirect the outer reference and import while keeping the evidence intact.
                ReplaceName("Owner", "Other");
                break;
            case "no type import":
                // Keep the empty schema header and count in a canonical envelope.
                bytes[(int)imports.Offset + 4] = 0;
                bytes = ModuleTestSections.Shorten(bytes, imports, 5);
                break;
            case "self cycle":
                ReplaceName("Entry", "Owner");
                break;
            case "local collision":
                ReplaceName("Nearby", "Remote");
                break;
        }
        Assert.Throws<InvalidDataException>(() => ModuleReader.Read(bytes));
        using var directoryInfo = new ScratchDirectory();
        var path = Path.Combine(directoryInfo.Path, "Entry.rmod");
        await File.WriteAllBytesAsync(path, bytes);
        await File.WriteAllBytesAsync(Path.Combine(directoryInfo.Path, "Owner.rmod"), provider.Bytes.ToArray());
        var refused = await VmRunner.RunAsync(path);
        Assert.False(refused.IsSuccess);
        Assert.Contains("re-export", refused.StandardError, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class ScratchDirectory : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("reexports-").FullName;
        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
