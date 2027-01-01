using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Immutable;
using Caldril.Bytecode;
using Caldril.Modules;

namespace Caldril.Rmod.FragmentTests;

// Union and string-choice TYPES identities.
public sealed class ContractIdentityTests
{
    private static readonly ModuleIdentity Module = new("contract.identities");
    private static readonly ModuleTypeIdentity.Nominal Ok = new(Module, new ModuleNamespace([]), "Ok", 0);
    private static readonly ModuleTypeIdentity.Nominal Err = new(Module, new ModuleNamespace([]), "Err", 0);
    private static readonly ModuleTypeIdentity.BuiltIn Float64 = new(ModuleBuiltInType.Float64);

    // spec: RMOD-IDENTITY-001(2), RMOD-IDENTITY-003(1), RMOD-IDENTITY-003(2), RMOD-IDENTITY-003(3)
    [Fact]
    public void UnionsAndStringChoicesRoundTripOnlyInTypesSchemaTwo()
    {
        var union = ModuleTypeIdentity.Union.Create([Err, Ok, Float64, Ok]);
        var choice = ModuleTypeIdentity.StringChoice.Create(["precise", "fast", "fast"]);
        Assert.Equal(["fast", "precise"], choice.Values);
        Assert.Equal(3, union.Members.Length);
        Assert.All(union.Members, static member => Assert.Equal(ModuleNullability.Oblivious, member.Nullability));

        var file = Write(union, choice);
        Assert.Equal(2, TypesSchema(file));
        var decoded = ModuleReader.Read(file);
        Assert.Contains(decoded.Types.Values, type => ModuleTypeIdentityComparer.Instance.Equals(type, union));
        Assert.Contains(decoded.Types.Values, type => ModuleTypeIdentityComparer.Instance.Equals(type, choice));

        // A table without either keeps schema 1 and its bytes.
        Assert.Equal(1, TypesSchema(Write()));
    }

    // spec: RMOD-IDENTITY-003(1), RMOD-IDENTITY-003(4)
    [Fact]
    public void UnionMembersTakeTheOrderOfTheirFingerprintEncodings()
    {
        Assert.Equal(
            "UI[B11?0,N19:contract.identities::2:Ok`0?0]?0",
            TypeContractFingerprintBuilder.EncodeClosedUse(new ClosedModuleTypeUse(
                ModuleTypeIdentity.Union.Create([Ok, Float64]),
                ModuleNullability.Oblivious)));
        Assert.Equal(
            "QI[4:fast,7:precise]?0",
            TypeContractFingerprintBuilder.EncodeClosedUse(new ClosedModuleTypeUse(
                ModuleTypeIdentity.StringChoice.Create(["precise", "fast"]),
                ModuleNullability.Oblivious)));
        // An atom carries its length first, so `2:Ok` precedes `3:Err`.
        var ordered = ModuleTypeIdentity.Union.Create([Err, Ok]).Members.Select(static member => member.Identity).ToArray();
        Assert.Equal([Ok, Err], ordered);
    }

    // spec: RMOD-IDENTITY-003(1), RMOD-IDENTITY-003(2), RMOD-IDENTITY-003(3)
    [Fact]
    public void ReadersRejectContractIdentitiesThatBreakTheirRules()
    {
        var union = ModuleTypeIdentity.Union.Create([Ok, Err]);
        var choice = ModuleTypeIdentity.StringChoice.Create(["fast", "precise"]);

        var legacy = Write(union, choice);
        BinaryPrimitives.WriteUInt16LittleEndian(legacy.AsSpan(FindSection(legacy, RmodSectionKind.Types).Offset), 1);
        Assert.Contains("unknown kind 5", Assert.Throws<InvalidDataException>(() => ModuleReader.Read(legacy)).Message, StringComparison.Ordinal);

        var reordered = Write(union, choice);
        SwapUnionMembers(reordered);
        Assert.Contains("canonical order", Assert.Throws<InvalidDataException>(() => ModuleReader.Read(reordered)).Message, StringComparison.Ordinal);

        var nullable = Write(union, choice);
        var at = UnionRecordOffset(nullable);
        nullable[at + 2 + 4] = (byte)ModuleNullability.Nullable;
        Assert.Contains("own nullability", Assert.Throws<InvalidDataException>(() => ModuleReader.Read(nullable)).Message, StringComparison.Ordinal);

        var unordered = Write(union, choice);
        SwapChoiceValues(unordered);
        Assert.Contains("not distinct and ordered", Assert.Throws<InvalidDataException>(() => ModuleReader.Read(unordered)).Message, StringComparison.Ordinal);
    }

    // spec: RMOD-IDENTITY-003(1), RMOD-IDENTITY-003(2)
    [Fact]
    public void ProducersRejectContractIdentitiesThatBreakTheirRules()
    {
        var builder = Builder();
        builder.InternType(new ModuleTypeIdentity.Union([
            new ClosedModuleTypeUse(Err, ModuleNullability.Oblivious),
            new ClosedModuleTypeUse(Ok, ModuleNullability.Oblivious)]));
        builder.InternType(new ModuleTypeIdentity.Union([new ClosedModuleTypeUse(Ok, ModuleNullability.Oblivious)]));
        builder.InternType(new ModuleTypeIdentity.StringChoice(["precise", "fast"]));
        builder.InternType(new ModuleTypeIdentity.StringChoice([]));

        var errors = ModuleVerifier.Verify(builder.Build()).Errors;

        Assert.Contains(errors, static error => error.Contains("canonical order", StringComparison.Ordinal));
        Assert.Contains(errors, static error => error.Contains("fewer than two members", StringComparison.Ordinal));
        Assert.Contains(errors, static error => error.Contains("not distinct and ordered", StringComparison.Ordinal));
        Assert.Contains(errors, static error => error.Contains("no values", StringComparison.Ordinal));
    }

    // spec: RMOD-IDENTITY-003(4), VM-LOAD-010(2)
    [Fact]
    public void AContractSignatureMayRefineItsBodyOnlyByUnionsAndChoices()
    {
        var union = ModuleTypeIdentity.Union.Create([Ok, Err]);
        var choice = ModuleTypeIdentity.StringChoice.Create(["fast"]);
        var refined = new FunctionSignature(
            [new ModuleParameterType(Closed(choice), ModulePassStyle.Value, ModuleMutability.Immutable)],
            Closed(union));
        var executable = new FunctionSignature(
            [new ModuleParameterType(Closed(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.String)), ModulePassStyle.Value, ModuleMutability.Immutable)],
            Closed(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Object)));

        var erased = refined.Erase();

        Assert.Equal(executable.ReturnType, erased.ReturnType);
        Assert.Equal(executable.Parameters, erased.Parameters);
        Assert.Equal(
            new ModuleTypeIdentity.Array(new ClosedModuleTypeUse(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Object), ModuleNullability.Nullable)),
            new ModuleTypeIdentity.Array(new ClosedModuleTypeUse(union, ModuleNullability.Nullable)).Erase());
    }

    // The same export is rebuilt by the VM in module_loader_tests; both sides
    // must produce this hash.
    // spec: RMOD-IDENTITY-003(4), RMOD-IDENTITY-004(2), VM-LOAD-010(3)
    [Fact]
    public void ContractIdentityFingerprintMatchesTheNativeEvidenceVector()
    {
        var module = new ModuleIdentity("Test");
        var builder = new ModuleBuilder(module);
        var identity = new ModuleTypeIdentity.Nominal(module, new ModuleNamespace([]), "Shape", 1);
        var ok = new ModuleTypeIdentity.Nominal(module, new ModuleNamespace([]), "Ok", 0);
        var err = new ModuleTypeIdentity.Nominal(module, new ModuleNamespace([]), "Err", 0);
        var union = ModuleTypeIdentity.Union.Create([ok, err]);
        var choice = ModuleTypeIdentity.StringChoice.Create(["precise", "fast"]);
        builder.InternType(identity);
        builder.InternType(ok);
        builder.InternType(err);
        builder.InternType(union);
        builder.InternType(choice);
        var text = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.String);
        var number = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Float64);
        var pair = new ModuleTypeIdentity.Tuple([
            new ClosedModuleTypeUse(text, ModuleNullability.NonNullable),
            new ClosedModuleTypeUse(number, ModuleNullability.Nullable)]);
        builder.InternType(text);
        builder.InternType(number);
        builder.InternType(pair);
        var template = builder.AddTypeTemplate(new TypeTemplateDefinition.Interface(
            identity,
            [new GenericParameterDeclaration(GenericParameterOwnerKind.Type, 0)],
            [],
            []));
        builder.Contract = new ModuleContract(
            [new ExportedType(
                new SymbolIdentity(
                    new SymbolOwnerIdentity.Namespace(module, new ModuleNamespace([])),
                    "Shape",
                    SymbolDeclarationKind.Type,
                    1),
                identity,
                new ExportedTypeBody.Template(template),
                new ExportedTypeDescriptor(
                    ExportedTypeKind.Interface,
                    null,
                    [],
                    [
                        new ExportedField("result", Closed(union), CompilerValueKind.Reference, IsMutable: false),
                        new ExportedField("mode", new ModuleTypeReference.Closed(new ClosedModuleTypeUse(choice, ModuleNullability.Nullable)), CompilerValueKind.Reference, IsMutable: false),
                        new ExportedField("pair", Closed(pair), CompilerValueKind.Reference, IsMutable: true)
                    ],
                    [],
                    null),
                default)],
            [],
            []);

        var image = TypeContractFingerprintBuilder.Stamp(builder.Build());
        var exported = Assert.Single(image.Contract.Types);

        Assert.Equal(
            new TypeContractFingerprint(
                0xAC5CC20680F234D5UL,
                0x5DB4C62A9334E07DUL,
                0x667088993A00E3A3UL,
                0xB75B4EE777B69D9AUL),
            exported.ContractFingerprint);
    }

    // spec: RMOD-IDENTITY-004(1), RMOD-IDENTITY-004(2)
    [Fact]
    public void TuplesAreStructuralIdentitiesInTypesSchemaTwo()
    {
        var text = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.String);
        var pair = new ModuleTypeIdentity.Tuple([
            new ClosedModuleTypeUse(text, ModuleNullability.NonNullable),
            new ClosedModuleTypeUse(Float64, ModuleNullability.Nullable)]);

        var file = Write(text, pair);

        Assert.Equal(2, TypesSchema(file));
        var decoded = ModuleReader.Read(file);
        Assert.Contains(decoded.Types.Values, type => ModuleTypeIdentityComparer.Instance.Equals(type, pair));
        Assert.Equal(
            "TI[B3?1,B11?2]?0",
            TypeContractFingerprintBuilder.EncodeClosedUse(new ClosedModuleTypeUse(pair, ModuleNullability.Oblivious)));
        // A tuple keeps its element order and is its own runtime form, with
        // its elements' runtime forms inside.
        var union = ModuleTypeIdentity.Union.Create([Ok, Err]);
        var tagged = new ModuleTypeIdentity.Tuple([new ClosedModuleTypeUse(union, ModuleNullability.NonNullable)]);
        Assert.Equal(
            new ModuleTypeIdentity.Tuple([new ClosedModuleTypeUse(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Object), ModuleNullability.NonNullable)]),
            tagged.Erase(),
            ModuleTypeIdentityComparer.Instance);
    }

    // spec: RMOD-IDENTITY-004(1)
    [Fact]
    public void ProducersRejectEmptyTuplesAndValuelessElements()
    {
        var builder = Builder();
        builder.InternType(new ModuleTypeIdentity.Tuple([]));
        var nothing = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Void);
        builder.InternType(nothing);
        builder.InternType(new ModuleTypeIdentity.Tuple([new ClosedModuleTypeUse(nothing, ModuleNullability.NonNullable)]));

        var errors = ModuleVerifier.Verify(builder.Build()).Errors;

        Assert.Contains(errors, static error => error.Contains("tuple with no elements", StringComparison.Ordinal));
        Assert.Contains(errors, static error => error.Contains("tuple element holds no value", StringComparison.Ordinal));
    }

    private static ModuleTypeReference.Closed Closed(ModuleTypeIdentity identity) =>
        new ModuleTypeReference.Closed(new ClosedModuleTypeUse(identity, ModuleNullability.NonNullable));

    private static ModuleBuilder Builder()
    {
        var builder = new ModuleBuilder(Module);
        builder.InternType(Ok);
        builder.InternType(Err);
        builder.InternType(Float64);
        return builder;
    }

    private static byte[] Write(params ModuleTypeIdentity[] types)
    {
        var builder = Builder();
        foreach (var type in types)
            builder.InternType(type);
        var output = new ArrayBufferWriter<byte>();
        RmodV6Writer.Write(builder.Build(), output);
        return output.WrittenSpan.ToArray();
    }

    private static int TypesSchema(byte[] file) =>
        BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(FindSection(file, RmodSectionKind.Types).Offset));

    // The union record is kind 5, a member count of 2, then two closed uses.
    private static int UnionRecordOffset(byte[] file)
    {
        var types = FindSection(file, RmodSectionKind.Types);
        for (var index = types.Offset + 3; index + 12 <= types.Offset + types.Size; index++)
        {
            if (file[index] == 5 && file[index + 1] == 2 && file[index + 6] == 0 && file[index + 11] == 0)
                return index;
        }
        throw new InvalidOperationException("The union record was not found.");
    }

    private static void SwapUnionMembers(byte[] file)
    {
        var at = UnionRecordOffset(file);
        var first = file.AsSpan(at + 2, 5).ToArray();
        file.AsSpan(at + 7, 5).CopyTo(file.AsSpan(at + 2, 5));
        first.CopyTo(file.AsSpan(at + 7, 5));
    }

    // The choice record is kind 6, a value count of 2, then two string indexes.
    private static void SwapChoiceValues(byte[] file)
    {
        var types = FindSection(file, RmodSectionKind.Types);
        for (var index = types.Offset + 3; index + 10 <= types.Offset + types.Size; index++)
        {
            if (file[index] != 6 || file[index + 1] != 2)
                continue;
            var first = file.AsSpan(index + 2, 4).ToArray();
            file.AsSpan(index + 6, 4).CopyTo(file.AsSpan(index + 2, 4));
            first.CopyTo(file.AsSpan(index + 6, 4));
            return;
        }
        throw new InvalidOperationException("The string choice record was not found.");
    }

    private static (int Offset, int Size) FindSection(byte[] file, RmodSectionKind kind)
    {
        var envelope = RmodV6EnvelopeDecoder.Decode(file);
        Assert.True(envelope.TryGetSection(kind, out var section));
        return (checked((int)section.Offset), checked((int)section.Size));
    }
}
