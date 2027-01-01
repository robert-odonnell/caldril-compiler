using System.Buffers;
using System.Buffers.Binary;
using Caldril.Bytecode;
using Caldril.Modules;

namespace Caldril.Rmod.FragmentTests;

public sealed class ExportedFieldDefaultTests
{
    // spec: RMOD-SECTIONS-001(1)
    [Fact]
    public void EmptyRecordDefaultRoundTripsInSchemaThreeAndChangesOnlyItsContractFingerprint()
    {
        var ordinary = Build(false);
        var portable = Build(true);
        var ordinaryBytes = Write(ordinary);
        var bytes = Write(portable);
        Assert.Equal(2, Schema(ordinaryBytes));
        Assert.Equal(3, Schema(bytes));
        Assert.NotEqual(ordinary.Contract.Types[0].ContractFingerprint, portable.Contract.Types[0].ContractFingerprint);
        var decoded = ModuleReader.Read(bytes);
        Assert.Equal(portable.Contract.Types[0].Descriptor.Fields[0].DefaultRecord,
            decoded.Contract.Types[0].Descriptor.Fields[0].DefaultRecord);
        Assert.Equal(bytes, Write(decoded));
        Assert.Equal(ordinaryBytes, Write(ModuleReader.Read(ordinaryBytes)));
    }

    // spec: RMOD-SECTIONS-001(1)
    [Theory]
    [InlineData("type-index")]
    [InlineData("field-index")]
    [InlineData("nullable")]
    [InlineData("builtin")]
    [InlineData("open")]
    [InlineData("duplicate")]
    public void DecoderRejectsMalformedDefaultTables(string mutation)
    {
        var bytes = Write(Build(true));
        var section = Exports(bytes);
        var payload = bytes.AsSpan(section.Offset, section.Size).ToArray();
        // One footer entry: count, export index, field index, Closed, type-u32, nullability.
        var footer = payload.Length - 9;
        Assert.Equal(1, payload[footer]);
        switch (mutation)
        {
            case "type-index": payload[footer + 1] = 127; break;
            case "field-index": payload[footer + 2] = 127; break;
            case "nullable": payload[^1] = (byte)ModuleNullability.Nullable; break;
            case "builtin": BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(footer + 4), 0); break;
            case "open": payload[footer + 3] = 1; break;
            case "duplicate":
                payload[footer] = 2;
                payload = [.. payload, .. payload.AsSpan(footer + 1, 8).ToArray()];
                break;
        }
        var error = Assert.Throws<InvalidDataException>(() => ModuleReader.Read(ReplaceExports(bytes, payload)));
        Assert.Contains("default", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    // spec: RMOD-SECTIONS-001(1)
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void ProducerRejectsDefaultTargetsThatAreNotEmptyRecords(bool record, bool populated)
    {
        var image = Build(true);
        var target = image.TypeLayouts.Single(pair => pair.Key.Value == 2);
        var layout = target.Value with { IsRecord = record };
        if (populated) layout = layout with
        {
            Size = 8,
            Fields = [new ModuleFieldLayout(4, 4, 4, true, Type: new ModuleTypeId(1))],
            ReferenceOffsets = [4]
        };
        image = TypeContractFingerprintBuilder.Stamp(image with { TypeLayouts = image.TypeLayouts.SetItem(target.Key, layout) });
        var error = Assert.Throws<InvalidOperationException>(() => Write(image));
        Assert.Contains("empty record", error.Message, StringComparison.Ordinal);
    }

    private static ModuleImage Build(bool includeDefault)
    {
        var module = new ModuleIdentity("field.defaults");
        var builder = new ModuleBuilder(module);
        var objectType = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Object);
        var objectId = builder.InternType(objectType);
        var emptyType = new ModuleTypeIdentity.Nominal(module, new ModuleNamespace([]), "Empty", 0);
        var emptyId = builder.InternType(emptyType);
        builder.AddTypeLayout(emptyId, new ModuleTypeLayout(ModuleLayoutKind.HeapObject, 4, 4, 4, [], [], IsRecord: true));
        var owner = new ModuleTypeIdentity.Nominal(module, new ModuleNamespace([]), "Slot", 0);
        var ownerId = builder.InternType(owner);
        builder.AddTypeLayout(ownerId, new ModuleTypeLayout(ModuleLayoutKind.HeapObject, 4, 8, 4,
            [new ModuleFieldLayout(4, 4, 4, true, Type: objectId)], [4], IsRecord: true));
        var field = new ExportedField("value", new ModuleTypeReference.Closed(new ClosedModuleTypeUse(objectType, ModuleNullability.NonNullable)), CompilerValueKind.Reference, false)
        {
            DefaultRecord = includeDefault ? new ModuleTypeReference.Closed(new ClosedModuleTypeUse(emptyType, ModuleNullability.NonNullable)) : null
        };
        builder.Contract = new ModuleContract([new ExportedType(
            new SymbolIdentity(new SymbolOwnerIdentity.Namespace(module, new ModuleNamespace([])), "Slot", SymbolDeclarationKind.Type, 0),
            owner, new ExportedTypeBody.Closed(ownerId),
            new ExportedTypeDescriptor(ExportedTypeKind.Record, null, [], [field], [], null), default)], [], []);
        return TypeContractFingerprintBuilder.Stamp(builder.Build());
    }

    private static byte[] Write(ModuleImage image)
    {
        var output = new ArrayBufferWriter<byte>();
        RmodV6Writer.Write(image, output);
        return output.WrittenSpan.ToArray();
    }
    private static int Schema(byte[] bytes) => BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(Exports(bytes).Offset));
    private static (int Offset, int Size) Exports(byte[] bytes)
    {
        var envelope = RmodV6EnvelopeDecoder.Decode(bytes);
        Assert.True(envelope.TryGetSection(RmodSectionKind.Exports, out var section));
        return (checked((int)section.Offset), checked((int)section.Size));
    }
    private static byte[] ReplaceExports(byte[] bytes, byte[] payload)
    {
        var section = Exports(bytes);
        byte[] result = [.. bytes.AsSpan(0, section.Offset).ToArray(), .. payload, .. bytes.AsSpan(section.Offset + section.Size).ToArray()];
        var directory = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(result.AsSpan(12)));
        var count = BinaryPrimitives.ReadUInt32LittleEndian(result.AsSpan(8));
        var delta = payload.Length - section.Size;
        for (var index = 0; index < count; index++)
        {
            var entry = directory + index * 12;
            var offset = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(result.AsSpan(entry + 4)));
            if (offset == section.Offset) BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(entry + 8), (uint)payload.Length);
            else if (offset > section.Offset) BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(entry + 4), (uint)(offset + delta));
        }
        return result;
    }
}
