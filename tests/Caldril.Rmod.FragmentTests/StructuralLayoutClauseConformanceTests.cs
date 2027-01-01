using System.Buffers;
using System.Buffers.Binary;
using Caldril.Modules;
using Caldril.Bytecode;

namespace Caldril.Rmod.FragmentTests;

public sealed class StructuralLayoutClauseConformanceTests
{
    // spec: RMOD-SECTIONS-002
    [Fact]
    public void CapabilityValueAndFieldStorageHaveTheirDedicatedWireTags()
    {
        Assert.Equal(6, (byte)ExportedIntrinsicTypeRole.Capability);
        Assert.True(RmodV6ValueKindCodec.TryToWire(CompilerValueKind.Capability, out var tag));
        Assert.Equal(7, tag);
        Assert.True(RmodV6ValueKindCodec.TryFromWire(7, out var kind));
        Assert.Equal(CompilerValueKind.Capability, kind);
        var identity = new ModuleIdentity("capability.field");
        var builder = new ModuleBuilder(identity);
        var owner = builder.InternType(new ModuleTypeIdentity.Nominal(identity, new ModuleNamespace([]), "Owner", 0));
        var capability = builder.InternType(new ModuleTypeIdentity.Nominal(identity, new ModuleNamespace([]), "Authority", 0));
        builder.AddTypeLayout(owner, new ModuleTypeLayout(ModuleLayoutKind.HeapObject, 4, 8, 4,
            [new ModuleFieldLayout(4, 4, 4, IsReference: false, Type: capability, IsCapability: true)], []));
        var output = new ArrayBufferWriter<byte>();
        RmodV6Writer.Write(builder.Build(), output);
        var envelope = RmodV6EnvelopeDecoder.Decode(output.WrittenSpan);
        Assert.True(envelope.TryGetSection(RmodSectionKind.Classes, out var classes));
        Assert.Equal(2, output.WrittenSpan[checked((int)classes.Offset) + 35]);
        var field = Assert.Single(Assert.Single(ModuleReader.Read(output.WrittenMemory).TypeLayouts).Value.Fields);
        Assert.True(field.IsCapability);
        Assert.False(field.IsReference);
        Assert.Equal(4u, field.Size);
        Assert.Equal(capability, field.Type);
    }

    // spec: RMOD-SECTIONS-007(4), RMOD-SECTIONS-007(5), RMOD-SECTIONS-007(6)
    [Fact]
    public void MissingFieldTypesHaveAnExplicitSentinelAndShorterRecordsAreRejected()
    {
        var identity = new ModuleIdentity("absent.field.type");
        var builder = new ModuleBuilder(identity);
        var type = builder.InternType(new ModuleTypeIdentity.Nominal(identity, new ModuleNamespace([]), "Box", 0));
        builder.AddTypeLayout(type, new ModuleTypeLayout(ModuleLayoutKind.HeapObject,
            4, 8, 4, [new ModuleFieldLayout(4, 4, 4, IsReference: false)], []));
        var output = new ArrayBufferWriter<byte>();
        RmodV6Writer.Write(builder.Build(), output);
        var bytes = output.WrittenSpan.ToArray();
        var envelope = RmodV6EnvelopeDecoder.Decode(bytes);
        Assert.True(envelope.TryGetSection(RmodSectionKind.Classes, out var section));
        var offset = checked((int)section.Offset);
        var size = checked((int)section.Size);
        // Header(4), count(1), type(4), kind(1), sizes(12), field count(1),
        // field sizes(12), slot kind(1), required field type(4), reference count(1).
        Assert.Equal(41, size);
        Assert.Equal(1, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset)));
        Assert.Equal(uint.MaxValue, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset + 36)));
        var layout = Assert.Single(ModuleReader.Read(bytes).TypeLayouts).Value;
        Assert.Null(Assert.Single(layout.Fields).Type);

        bytes[offset + 36] = bytes[offset + 40];
        bytes = ModuleTestSections.Shorten(bytes, section, checked((uint)(size - 4)));
        var error = Assert.Throws<InvalidDataException>(() => ModuleReader.Read(bytes));
        Assert.Contains("CLASSES", error.Message, StringComparison.Ordinal);
    }
}
