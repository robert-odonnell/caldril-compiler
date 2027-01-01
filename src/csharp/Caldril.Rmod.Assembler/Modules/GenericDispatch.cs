using System.Collections.Immutable;
using Caldril.Bytecode;

namespace Caldril.Modules;

// Virtual generic methods (VM-GEN-011): GENERIC_DISPATCH, each class's generic
// slots. A method with type parameters of its own that is overridden, or overrides, takes a
// generic slot instead of a v-table slot: a class lists its base's generic slots first, then
// its own, each bound to a method template of the class itself whose own arity is at least 1,
// or to its base's binding of the same slot. A virtual generic call is a CALL_VIRT with flags
// 1 and a BodyPatchSite.VirtualTemplate naming the method template that introduces the slot,
// at the dispatch class's arguments and the call's own; the VM stamps, at load, every class's
// implementation the call can reach (the load set is a closed world).
public abstract record GenericSlotBinding
{
    private GenericSlotBinding()
    {
    }

    // A method template of the class (TEMPLATES index), wire kind 0.
    public sealed record Template(TemplateIndex Index) : GenericSlotBinding;

    // The base's binding of the same slot, wire kind 2.
    public sealed record Inherited : GenericSlotBinding
    {
        public static Inherited Instance { get; } = new();
    }
}

public static class GenericDispatchSection
{
    private const ushort Schema = 1;

    // varu class count; per class in ascending TYPES order: u32 class type index, varu slot
    // count, per slot a u8 kind (0 with a u32 TEMPLATES index, 2 with none).
    public static byte[] Encode(ModuleImage image)
    {
        var output = new List<byte>();
        void U16(ushort value) { output.Add((byte)value); output.Add((byte)(value >> 8)); }
        void U32(uint value) { for (var shift = 0; shift < 32; shift += 8) output.Add((byte)(value >> shift)); }
        void VarU(ulong value)
        {
            do
            {
                var next = (byte)(value & 0x7F);
                value >>= 7;
                output.Add(value == 0 ? next : (byte)(next | 0x80));
            }
            while (value != 0);
        }
        U16(Schema);
        U16(0);
        var rows = image.GenericDispatch.OrderBy(static pair => pair.Key.Value).ToArray();
        VarU(checked((ulong)rows.Length));
        foreach (var (classType, slots) in rows)
        {
            if (!classType.IsValid || classType.Value > image.Types.Count || slots.IsDefaultOrEmpty)
                throw new InvalidOperationException($"Generic dispatch of type {classType.Value} is invalid.");
            U32(checked((uint)(classType.Value - 1)));
            VarU(checked((ulong)slots.Length));
            foreach (var slot in slots)
            {
                switch (slot)
                {
                    case GenericSlotBinding.Template template:
                        if (template.Index.Value >= (uint)image.Templates.Length)
                            throw new InvalidOperationException($"Generic slot template {template.Index.Value} is out of range.");
                        output.Add(0);
                        U32(template.Index.Value);
                        break;
                    case GenericSlotBinding.Inherited:
                        output.Add(2);
                        break;
                    default:
                        throw new InvalidOperationException("A generic slot binding is a template or Inherited.");
                }
            }
        }
        return [.. output];
    }

    public static ImmutableDictionary<ModuleTypeId, ImmutableArray<GenericSlotBinding>> Decode(ModuleImage image, ReadOnlySpan<byte> bytes)
    {
        var reader = new SpanReader(bytes);
        if (reader.ReadUInt16() != Schema || reader.ReadUInt16() != 0)
            throw Invalid("schema");
        var count = reader.ReadVarUInt();
        if (count == 0 || count > (ulong)image.Types.Count)
            throw Invalid("class count");
        var result = ImmutableDictionary.CreateBuilder<ModuleTypeId, ImmutableArray<GenericSlotBinding>>();
        uint? previous = null;
        for (ulong row = 0; row < count; row++)
        {
            var index = reader.ReadUInt32();
            if (index >= (uint)image.Types.Count || previous is { } last && index <= last)
                throw Invalid("class");
            previous = index;
            var slotCount = reader.ReadVarUInt();
            if (slotCount == 0 || slotCount > 65536)
                throw Invalid("slot count");
            var slots = ImmutableArray.CreateBuilder<GenericSlotBinding>((int)slotCount);
            for (ulong slot = 0; slot < slotCount; slot++)
            {
                slots.Add(reader.ReadByte() switch
                {
                    0 => reader.ReadUInt32() is var template && template < (uint)image.Templates.Length
                        ? new GenericSlotBinding.Template(new TemplateIndex(template))
                        : throw Invalid("template"),
                    2 => GenericSlotBinding.Inherited.Instance,
                    _ => throw Invalid("slot kind"),
                });
            }
            result.Add(new ModuleTypeId(checked((int)index + 1)), slots.MoveToImmutable());
        }
        if (!reader.AtEnd)
            throw Invalid("trailing bytes");
        return result.ToImmutable();
    }

    private static InvalidDataException Invalid(string what) => new($"GENERIC_DISPATCH {what} is invalid.");

    private ref struct SpanReader(ReadOnlySpan<byte> bytes)
    {
        private readonly ReadOnlySpan<byte> bytes = bytes;
        private int position;

        public readonly bool AtEnd => position == bytes.Length;

        public byte ReadByte() => position < bytes.Length ? bytes[position++] : throw Invalid("payload");

        public ushort ReadUInt16() => (ushort)(ReadByte() | ReadByte() << 8);

        public uint ReadUInt32() => ReadByte() | (uint)ReadByte() << 8 | (uint)ReadByte() << 16 | (uint)ReadByte() << 24;

        public ulong ReadVarUInt()
        {
            ulong value = 0;
            for (var shift = 0; shift < 64; shift += 7)
            {
                var next = ReadByte();
                value |= (ulong)(next & 0x7F) << shift;
                if ((next & 0x80) == 0)
                    return value;
            }
            throw Invalid("varu");
        }
    }
}
