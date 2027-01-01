using System.Buffers.Binary;
using Caldril.Backend.Links;
using Caldril.Bytecode;
using Caldril.Modules;
using Caldril.Rmod;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed partial class ProvisionTests
{
    // spec: RMOD-PROVISIONS-001(1), RMOD-PROVISIONS-001(2)
    [Fact]
    public async Task ReadersRefuseMalformedProvisionPayloads()
    {
        var contract = await Contract.Value;
        var image = await Compile("WireProviders", [contract.Module], Imports + Token + "\n" + Provider + "\nprovide(Parts, Plate);");
        var bytes = ModuleContentDigest.Serialize(image);
        await RefuseBytes(ReplaceSection(bytes, RmodSectionKind.Provisions, row => WithByte(row, 0, 2)),
            "provision-invalid: unsupported schema");
        await RefuseBytes(ReplaceSection(bytes, RmodSectionKind.Provisions, row => WithByte(row[..6], 2, 0)),
            "provision-invalid: invalid row count");
        await RefuseBytes(ReplaceSection(bytes, RmodSectionKind.Provisions, row => row[..^1]),
            "provision-invalid: truncated rows");
        await RefuseBytes(ReplaceSection(bytes, RmodSectionKind.Provisions, row => [.. row, 0]),
            "provision-invalid: trailing payload bytes");

        // A linked provider's initialization effect belongs to its origin.
        // The application itself may legitimately have side effects.
        var origin = Assert.Single(image.Origins, row => row.Identity.Value == "WireProviders");
        var effectful = image with
        {
            Provisions = [],
            Origins = image.Origins.Replace(origin, origin with { Effect = ModuleInitializationEffect.Effectful }),
        };
        var origins = Section(ModuleContentDigest.Serialize(effectful), RmodSectionKind.Origins);
        await RefuseBytes(ReplaceSection(bytes, RmodSectionKind.Origins, _ => origins),
            "provision-invalid: effectful module initialization");
    }

    // spec: RMOD-PROVISIONS-001(2)
    [Fact]
    public async Task ReadersRefuseParameterfulAndAliasWitnesses()
    {
        var image = CaldrilPrograms.Read("BadWitnesses");
        var bytes = ModuleContentDigest.Serialize(image);
        await RefuseWitness("Required", "witness constructor must be parameterless");
        await RefuseWitness("Alias", "witness must name a local exported class");

        async Task RefuseWitness(string name, string diagnostic)
        {
            var index = Assert.Single(Enumerable.Range(0, image.InterfaceConformances.Length),
                i => image.Contract.Types[(int)image.InterfaceConformances[i].Export].Type.Name == name);
            var payload = new byte[14];
            payload[0] = 1;
            payload[2] = 1;
            BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(10), (uint)index);
            await RefuseBytes(ReplaceSection(bytes, RmodSectionKind.Provisions, _ => payload), "provision-invalid: " + diagnostic);
        }
    }

    // spec: RMOD-PROVISIONS-001(2)
    [Fact]
    public async Task ReadersRefuseCaptureCellProvisionWitnesses()
    {
        var image = CaldrilPrograms.Read("CellWitness");
        var provision = Assert.Single(image.Provisions);
        var classType = image.InterfaceConformances[(int)provision.WitnessRow].Class;
        var captureCell = image with
        {
            TypeLayouts = image.TypeLayouts.SetItem(classType, image.TypeLayouts[classType] with { IsCell = true }),
            Provisions = [],
        };
        var bytes = ModuleContentDigest.Serialize(captureCell);
        Assert.True(ModuleReader.Read(bytes).TypeLayouts[classType].IsCell);
        var provisions = Section(ModuleContentDigest.Serialize(image), RmodSectionKind.Provisions);
        await RefuseBytes(ReplaceSection(bytes, RmodSectionKind.Provisions, _ => provisions),
            "provision-invalid: witness must name a concrete class");
    }

    // spec: RMOD-SECTIONS-010(1), RMOD-SECTIONS-010(3)
    [Theory]
    [InlineData("InvalidProvisionHolder")]
    [InlineData("InvalidProvisionNullableGenerator")]
    [InlineData("InvalidProvisionClosedGeneric")]
    public async Task ReadersRefuseNonInterfaceProvisionTypes(string module)
    {
        var bytes = File.ReadAllBytes(CaldrilPrograms.PathOf(module));
        Assert.Throws<InvalidDataException>(() => ModuleReader.Read(bytes));
        Assert.Equal(1, BinaryPrimitives.ReadUInt16LittleEndian(Section(bytes, RmodSectionKind.Tokens)));
        await RefuseBytes(ReplaceSection(bytes, RmodSectionKind.Tokens, row => WithByte([.. row, 1], 0, 2)),
            "provision-invalid: token 0 kind or interface", "provision-invalid: token requires a closed nominal interface");
    }

    // spec: RMOD-SECTIONS-010(1), RMOD-SECTIONS-010(2), RMOD-SECTIONS-010(3)
    [Fact]
    public async Task ReadersRefuseNoncanonicalTokenKindsAndRuntimeValues()
    {
        var definitionBytes = File.ReadAllBytes(CaldrilPrograms.PathOf("DiscoveryProvision"));
        var tokens = Section(definitionBytes, RmodSectionKind.Tokens);
        Assert.Equal(2, BinaryPrimitives.ReadUInt16LittleEndian(tokens));
        Assert.Equal(1, tokens[^1]);
        var consumerBytes = File.ReadAllBytes(CaldrilPrograms.PathOf("ImportedDiscovery"));
        var imports = Section(consumerBytes, RmodSectionKind.Imports);
        Assert.Equal(2, BinaryPrimitives.ReadUInt16LittleEndian(imports));
        // A namespace type import followed by the provision import.
        const int token = 5 + 16 + 4 + 32;
        const int kind = token + 16 + 5;
        Assert.Equal(2, imports[token]);
        Assert.Equal(1, imports[kind]);
        foreach (byte invalid in new byte[] { 0, 3, 255 })
        {
            await RefuseBytes(ReplaceSection(definitionBytes, RmodSectionKind.Tokens, row => WithByte(row, row.Length - 1, invalid)),
                $"TOKENS contains unknown token kind {invalid}", "TOKENS token kind is invalid");
            await RefuseBytes(ReplaceSection(consumerBytes, RmodSectionKind.Imports, row => WithByte(row, kind, invalid)),
                $"IMPORTS contains unknown token kind {invalid}", "IMPORTS token kind is invalid");
        }
        await RefuseBytes(ReplaceSection(definitionBytes, RmodSectionKind.Tokens, row => WithByte(row[..^1], 0, 1)),
            "TOKENS requires explicit kinds");
        await RefuseBytes(ReplaceSection(consumerBytes, RmodSectionKind.Imports,
            row => WithByte([.. row[..kind], .. row[(kind + 1)..]], 0, 1)),
            "A token import needs an explicit kind", "IMPORTS token kind is invalid");
        await RefuseBytes(ReplaceSection(definitionBytes, RmodSectionKind.Tokens, row => [.. row, 1]),
            "TOKENS contains trailing payload bytes");
        await RefuseBytes(ReplaceSection(consumerBytes, RmodSectionKind.Imports, row => [.. row, 1]),
            "IMPORTS contains trailing payload bytes");
    }

    // spec: TS-TOKEN-001(1), VM-VER-006(2)
    [Theory]
    [InlineData("ServiceWire")]
    [InlineData("UseServiceWire")]
    public async Task ALibraryWithTheFormerTokenTypeIsRefused(string module)
    {
        var bytes = File.ReadAllBytes(CaldrilPrograms.PathOf(module));
        Assert.Throws<InvalidDataException>(() => ModuleReader.Read(bytes));
        Assert.Throws<InvalidDataException>(() => LinkedModule.Read(bytes));
        var path = CaldrilPrograms.PathOf(module);
        var run = await Toolchain.RunAsync(Toolchain.LocateRunTool(), path, "--module-path", CaldrilPrograms.Directory);
        Assert.NotEqual(0, run.ExitCode);
        Assert.False(string.IsNullOrWhiteSpace(run.StandardError));
    }

    // spec: OPCODE-008(1), RMOD-SECTIONS-011(2), VM-VER-021(1)
    [Fact]
    public async Task BothReadersRefuseForgedProviderOperands()
    {
        var image = CaldrilPrograms.Read("DiscoveryWire");
        var body = Assert.Single(image.Functions).Body;
        var operations = Instructions.Of(body.Code);
        var instruction = Assert.Single(operations, op => op.OpCode == Caldril.Bytecode.OpCode.Providers);
        Assert.DoesNotContain(operations, op => (byte)op.OpCode == 39);
        var definitions = image.Tokens.Values;
        var provision = Assert.Single(Enumerable.Range(0, definitions.Length),
            index => definitions[index].Kind == TokenKind.Provision);
        var symbol = Assert.Single(Enumerable.Range(0, definitions.Length),
            index => definitions[index].Kind == TokenKind.SymbolDeclaration);
        Assert.Equal(provision, instruction.Operands[1]);
        var bytes = ModuleContentDigest.Serialize(image);
        await RefuseOperand((uint)symbol, "PROVIDERS requires a provision token", "PROVIDERS requires a provision token");
        await RefuseOperand(uint.MaxValue, "token index 4294967295 is out of range", "PROVIDERS token index is out of range");

        async Task RefuseOperand(uint operand, string managed, string native)
        {
            var forged = ReplaceSection(bytes, RmodSectionKind.Code, code =>
            {
                BinaryPrimitives.WriteUInt32LittleEndian(code.AsSpan((int)instruction.Offset + 3), operand);
                return code;
            });
            Assert.Contains(managed, Assert.Throws<InvalidDataException>(() => ModuleReader.Read(forged)).Message);
            var path = Path.Combine(TestDirectories.Shared("provision-wire"), $"discovery-{operand}.rmod");
            await File.WriteAllBytesAsync(path, forged);
            var run = await Toolchain.RunAsync(Toolchain.LocateRunTool(), path,
                "--module-path", CaldrilPrograms.Directory);
            Assert.NotEqual(0, run.ExitCode);
            Assert.Contains(native, run.StandardError);
        }
    }

    // spec: RMOD-SECTIONS-011(1)
    [Fact]
    public async Task RelocatedProvidersDiscoversProvidersForTheImportedProvision()
    {
        var definition = CaldrilPrograms.Read("DiscoveryProvision");
        var directory = TestDirectories.Shared("provision-wire");
        var definitionPath = Path.Combine(directory, "DiscoveryProvision.rmod");
        await File.WriteAllBytesAsync(definitionPath, ModuleContentDigest.Serialize(definition));
        var image = CaldrilPrograms.Read("ImportedDiscovery");
        var bytes = ModuleContentDigest.Serialize(image);
        var read = ModuleReader.Read(bytes);
        Assert.Empty(read.Tokens.Values);
        var import = Assert.Single(read.Imports.OfType<ModuleImport.Token>());
        Assert.Equal(TokenKind.Provision, import.Kind);
        var body = Assert.Single(read.Functions, static function => function.Identity.Name == "main").Body;
        var instruction = Assert.Single(Instructions.Of(body.Code), op => op.OpCode == OpCode.Providers);
        var relocation = Assert.Single(body.Relocations.OfType<BodyRelocationSite.TokenIndex>());
        Assert.Equal(new OperandLocation(new InstructionOffset(instruction.Offset), 1), relocation.Destination);
        Assert.Equal(import.TargetIdentity, relocation.Token);
        Assert.Equal(0, instruction.Operands[1]);

        var run = await Toolchain.RunImageAsync(read, nameof(RelocatedProvidersDiscoversProvidersForTheImportedProvision),
            [definitionPath]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("1", run.StandardOutput.Trim());
    }

    // spec: RMOD-SECTIONS-011(2), VM-VER-021(1)
    [Fact]
    public async Task BothReadersRefuseARelocatedServiceTokenOnProviders()
    {
        await RefuseBytes(File.ReadAllBytes(CaldrilPrograms.PathOf("DiscoveryService")), "TOKENS requires explicit kinds");
        var former = File.ReadAllBytes(CaldrilPrograms.PathOf("WrongRelocation"));
        Assert.Throws<InvalidDataException>(() => ModuleReader.Read(former));
        var consumer = File.ReadAllBytes(CaldrilPrograms.PathOf("ImportedDiscovery"));
        var imports = Section(consumer, RmodSectionKind.Imports);
        const int kind = 5 + 16 + 4 + 32 + 16 + 5;
        Assert.Equal(1, imports[kind]);
        // Replace the imported interface with the void type of a symbol declaration.
        var forged = ReplaceSection(consumer, RmodSectionKind.Imports, row =>
        {
            row.AsSpan(kind - 5, 5).Clear();
            return WithByte(row, kind, (byte)TokenKind.SymbolDeclaration);
        });
        Assert.Contains("PROVIDERS requires a provision token",
            Assert.Throws<InvalidDataException>(() => ModuleReader.Read(forged)).Message);
        var path = Path.Combine(TestDirectories.Shared("provision-wire"), "wrong-relocation.rmod");
        await File.WriteAllBytesAsync(path, forged);
        var run = await Toolchain.RunAsync(Toolchain.LocateRunTool(), path, "--module-path", CaldrilPrograms.Directory);
        Assert.NotEqual(0, run.ExitCode);
        Assert.Contains("token import", run.StandardError);
    }

    private static async Task RefuseBytes(byte[] bytes, string managed, string? native = null)
    {
        Assert.Contains(managed, Assert.Throws<InvalidDataException>(() => ModuleReader.Read(bytes)).Message);
        var path = Path.Combine(TestDirectories.Shared("provision-wire"), Guid.NewGuid() + ".rmod");
        await File.WriteAllBytesAsync(path, bytes);
        var disassembleTool = Path.Combine(Path.GetDirectoryName(Toolchain.LocateRunTool())!,
            OperatingSystem.IsWindows() ? "caldril-disassemble.exe" : "caldril-disassemble");
        var run = await Toolchain.RunAsync(disassembleTool, path);
        Assert.NotEqual(0, run.ExitCode);
        Assert.Contains(native ?? managed, run.StandardError);
    }

    private static byte[] WithByte(byte[] bytes, int offset, byte value)
    {
        bytes[offset] = value;
        return bytes;
    }

    private static byte[] Section(byte[] bytes, RmodSectionKind kind)
    {
        var section = RmodV6EnvelopeDecoder.Decode(bytes).Sections.Single(section => section.Kind == kind);
        return bytes[(int)section.Offset..(int)section.EndOffset];
    }

    private static byte[] ReplaceSection(byte[] file, RmodSectionKind kind, Func<byte[], byte[]> replace)
    {
        const int header = (int)RmodV6EnvelopeDecoder.HeaderSize;
        const int entry = (int)RmodV6EnvelopeDecoder.DirectoryEntrySize;
        var sections = RmodV6EnvelopeDecoder.Decode(file).Sections.ToDictionary(
            section => section.Kind, section => file[(int)section.Offset..(int)section.EndOffset]);
        sections[kind] = replace(sections.GetValueOrDefault(kind, []));
        var offset = header + sections.Count * entry;
        var result = new byte[offset + sections.Values.Sum(payload => payload.Length)];
        file.AsSpan(0, header).CopyTo(result);
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(8), (uint)sections.Count);
        var directory = header;
        foreach (var (section, payload) in sections.OrderBy(pair => pair.Key))
        {
            BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(directory), (uint)section);
            BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(directory + 4), (uint)offset);
            BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(directory + 8), (uint)payload.Length);
            payload.CopyTo(result, offset);
            directory += entry;
            offset += payload.Length;
        }
        return result;
    }
}
