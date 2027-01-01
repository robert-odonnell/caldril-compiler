using System.Collections.Immutable;
using Caldril.Bytecode;

namespace Caldril.Modules;

// Module initialization and per-isolate module state (// RMOD-SECTIONS-008): MODULE_INIT names the module's initializer, the
// class of its state object, whether its initialization is effectful (with the reason, written
// for a person: the statement that made it so) and the modules whose initialization precedes
// its own. Every isolate runs the program's initializers in the order the loader links, before
// its entry; the initializer builds the state and publishes it with IntrinsicId.ModuleStatePublish,
// and the module's code reads it with IntrinsicId.ModuleState.
public enum ModuleInitializationEffect : byte
{
    Inert = 0,
    Effectful = 1,
}

public sealed record ModuleInitialization(
    FunctionIndex Initializer,
    ModuleTypeId StateType,
    ModuleInitializationEffect Effect,
    string Reason,
    ImmutableArray<ModuleOrdinal> Dependencies);

public static class ModuleInitializationSection
{
    private const ushort Schema = 1;

    // u16 schema 1, u16 flags 0, u32 initializer (FUNCTIONS), u32 state type (TYPES), u8 effect,
    // u32 reason (STRINGS; empty exactly when inert), varu dependency count, then that many u32
    // MODULE_REFERENCES ordinals, strictly ascending.
    public static byte[] Encode(ModuleImage image, Func<string, uint> intern)
    {
        var init = image.Initialization ?? throw new InvalidOperationException("The module has no initialization.");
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
        if (!init.StateType.IsValid || init.StateType.Value > image.Types.Count)
            throw new InvalidOperationException($"MODULE_INIT state type {init.StateType.Value} is out of range.");
        U16(Schema);
        U16(0);
        U32(init.Initializer.Value);
        U32(checked((uint)(init.StateType.Value - 1)));
        output.Add((byte)init.Effect);
        U32(intern(init.Reason));
        VarU(checked((ulong)init.Dependencies.Length));
        foreach (var dependency in init.Dependencies)
            U32(dependency.Value);
        return [.. output];
    }

    public static ModuleInitialization Decode(ModuleImage image, ReadOnlySpan<byte> bytes)
    {
        var reader = new SpanReader(bytes);
        if (reader.ReadUInt16() != Schema || reader.ReadUInt16() != 0)
            throw Invalid("schema");
        var initializer = reader.ReadUInt32();
        if (initializer >= (uint)image.Functions.Length)
            throw Invalid("initializer");
        var stateType = reader.ReadUInt32();
        if (stateType >= (uint)image.Types.Count)
            throw Invalid("state type");
        var effect = reader.ReadByte();
        if (effect > (byte)ModuleInitializationEffect.Effectful)
            throw Invalid("effect");
        var reason = reader.ReadUInt32();
        if (reason >= (uint)image.Strings.Count)
            throw Invalid("reason");
        var count = reader.ReadVarUInt();
        if (count > (ulong)image.References.Length)
            throw Invalid("dependency count");
        var dependencies = ImmutableArray.CreateBuilder<ModuleOrdinal>((int)count);
        for (ulong index = 0; index < count; index++)
            dependencies.Add(new ModuleOrdinal(reader.ReadUInt32()));
        if (!reader.AtEnd)
            throw Invalid("trailing bytes");
        return new ModuleInitialization(
            new FunctionIndex(initializer),
            new ModuleTypeId(checked((int)stateType + 1)),
            (ModuleInitializationEffect)effect,
            image.Strings.Values[(int)reason],
            dependencies.MoveToImmutable());
    }

    private static InvalidDataException Invalid(string what) => new($"MODULE_INIT {what} is invalid.");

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
