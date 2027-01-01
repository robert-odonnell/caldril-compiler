using Caldril.Bytecode;

namespace Caldril.Modules;

/// <summary>
/// The shape of one RMOD v6 enum-to-byte encoding. Implementing it lets a single generic test
/// prove a codec is a genuine bijection, so every wire vocabulary gets the same guarantee rather
/// than relying on someone remembering to write a bespoke test for each one.
/// </summary>
/// <remarks>
/// A codec is keyed by (enum, section), NOT by enum alone: <see cref="SymbolDeclarationKind"/>
/// encodes <c>Constructor</c> as 5 in the CONTRACT section and 3 in the FUNCTIONS section, so
/// those are two different codecs that must never be merged.
/// </remarks>
internal interface IRmodWireEnum<TValue>
{
    /// <summary>Every value that has a wire encoding in this section, in wire-byte order.</summary>
    static abstract ReadOnlySpan<TValue> Encodable { get; }

    static abstract bool TryToWire(TValue value, out byte wire);

    static abstract bool TryFromWire(byte wire, out TValue value);
}

/// <summary>
/// VALUE-KIND bytes, read back by the C++ VM. Previously hand-written in three places - once in
/// the serializer and twice in the decoder - with nothing tying them together.
/// </summary>
internal sealed class RmodV6ValueKindCodec : IRmodWireEnum<CompilerValueKind>
{
    public static ReadOnlySpan<CompilerValueKind> Encodable =>
    [
        CompilerValueKind.I32,
        CompilerValueKind.Bool,
        CompilerValueKind.Reference,
        CompilerValueKind.Handle,
        CompilerValueKind.TypeWitness,
        CompilerValueKind.Address,
        CompilerValueKind.Capability,
        CompilerValueKind.U8,
        CompilerValueKind.F32,
        CompilerValueKind.I64,
        CompilerValueKind.F64,
    ];

    public static bool TryToWire(CompilerValueKind value, out byte wire)
    {
        var result = value switch
        {
            CompilerValueKind.I32 => RmodV6FunctionSchema.ValueI32,
            CompilerValueKind.Bool => RmodV6FunctionSchema.ValueBool,
            CompilerValueKind.Reference => RmodV6FunctionSchema.ValueReference,
            CompilerValueKind.Handle => RmodV6FunctionSchema.ValueHandle,
            CompilerValueKind.TypeWitness => RmodV6FunctionSchema.ValueTypeWitness,
            CompilerValueKind.Address => RmodV6FunctionSchema.ValueAddress,
            CompilerValueKind.Capability => RmodV6FunctionSchema.ValueCapability,
            CompilerValueKind.U8 => RmodV6FunctionSchema.ValueU8,
            CompilerValueKind.F32 => RmodV6FunctionSchema.ValueF32,
            CompilerValueKind.I64 => RmodV6FunctionSchema.ValueI64,
            CompilerValueKind.F64 => RmodV6FunctionSchema.ValueF64,
            _ => (byte?)null,
        };

        wire = result ?? default;
        return result is not null;
    }

    public static bool TryFromWire(byte wire, out CompilerValueKind value)
    {
        var result = wire switch
        {
            RmodV6FunctionSchema.ValueI32 => CompilerValueKind.I32,
            RmodV6FunctionSchema.ValueBool => CompilerValueKind.Bool,
            RmodV6FunctionSchema.ValueReference => CompilerValueKind.Reference,
            RmodV6FunctionSchema.ValueHandle => CompilerValueKind.Handle,
            RmodV6FunctionSchema.ValueTypeWitness => CompilerValueKind.TypeWitness,
            RmodV6FunctionSchema.ValueAddress => CompilerValueKind.Address,
            RmodV6FunctionSchema.ValueCapability => CompilerValueKind.Capability,
            RmodV6FunctionSchema.ValueU8 => CompilerValueKind.U8,
            RmodV6FunctionSchema.ValueF32 => CompilerValueKind.F32,
            RmodV6FunctionSchema.ValueI64 => CompilerValueKind.I64,
            RmodV6FunctionSchema.ValueF64 => CompilerValueKind.F64,
            _ => (CompilerValueKind?)null,
        };

        value = result ?? default;
        return result is not null;
    }
}

/// <summary>NULLABILITY bytes, shared by the CONTRACT and FUNCTIONS sections.</summary>
internal sealed class RmodV6NullabilityCodec : IRmodWireEnum<ModuleNullability>
{
    public static ReadOnlySpan<ModuleNullability> Encodable =>
    [
        ModuleNullability.Oblivious,
        ModuleNullability.NonNullable,
        ModuleNullability.Nullable,
    ];

    public static bool TryToWire(ModuleNullability value, out byte wire)
    {
        var result = value switch
        {
            ModuleNullability.Oblivious => RmodV6FunctionSchema.Oblivious,
            ModuleNullability.NonNullable => RmodV6FunctionSchema.NonNullable,
            ModuleNullability.Nullable => RmodV6FunctionSchema.Nullable,
            _ => (byte?)null,
        };

        wire = result ?? default;
        return result is not null;
    }

    public static bool TryFromWire(byte wire, out ModuleNullability value)
    {
        var result = wire switch
        {
            RmodV6FunctionSchema.Oblivious => ModuleNullability.Oblivious,
            RmodV6FunctionSchema.NonNullable => ModuleNullability.NonNullable,
            RmodV6FunctionSchema.Nullable => ModuleNullability.Nullable,
            _ => (ModuleNullability?)null,
        };

        value = result ?? default;
        return result is not null;
    }
}

/// <summary>PASS-STYLE bytes, shared by the CONTRACT and FUNCTIONS sections.</summary>
internal sealed class RmodV6PassStyleCodec : IRmodWireEnum<ModulePassStyle>
{
    public static ReadOnlySpan<ModulePassStyle> Encodable =>
    [
        ModulePassStyle.Value,
        ModulePassStyle.Ref,
        ModulePassStyle.RefMut,
    ];

    public static bool TryToWire(ModulePassStyle value, out byte wire)
    {
        var result = value switch
        {
            ModulePassStyle.Value => RmodV6FunctionSchema.PassValue,
            ModulePassStyle.Ref => RmodV6FunctionSchema.PassRef,
            ModulePassStyle.RefMut => RmodV6FunctionSchema.PassRefMut,
            _ => (byte?)null,
        };

        wire = result ?? default;
        return result is not null;
    }

    public static bool TryFromWire(byte wire, out ModulePassStyle value)
    {
        var result = wire switch
        {
            RmodV6FunctionSchema.PassValue => ModulePassStyle.Value,
            RmodV6FunctionSchema.PassRef => ModulePassStyle.Ref,
            RmodV6FunctionSchema.PassRefMut => ModulePassStyle.RefMut,
            _ => (ModulePassStyle?)null,
        };

        value = result ?? default;
        return result is not null;
    }
}

/// <summary>MUTABILITY bytes, shared by the CONTRACT and FUNCTIONS sections.</summary>
internal sealed class RmodV6MutabilityCodec : IRmodWireEnum<ModuleMutability>
{
    public static ReadOnlySpan<ModuleMutability> Encodable =>
    [
        ModuleMutability.Immutable,
        ModuleMutability.Mutable,
    ];

    public static bool TryToWire(ModuleMutability value, out byte wire)
    {
        var result = value switch
        {
            ModuleMutability.Immutable => RmodV6FunctionSchema.Immutable,
            ModuleMutability.Mutable => RmodV6FunctionSchema.Mutable,
            _ => (byte?)null,
        };

        wire = result ?? default;
        return result is not null;
    }

    public static bool TryFromWire(byte wire, out ModuleMutability value)
    {
        var result = wire switch
        {
            RmodV6FunctionSchema.Immutable => ModuleMutability.Immutable,
            RmodV6FunctionSchema.Mutable => ModuleMutability.Mutable,
            _ => (ModuleMutability?)null,
        };

        value = result ?? default;
        return result is not null;
    }
}
