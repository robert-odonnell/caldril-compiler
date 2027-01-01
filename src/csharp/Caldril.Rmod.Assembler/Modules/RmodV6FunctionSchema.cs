namespace Caldril.Modules;

internal static class RmodV6FunctionSchema
{
    internal const ushort Version = 3;
    internal const ushort Flags = 0;
    internal const byte NamespaceOwner = 0;
    internal const byte TypeOwner = 1;

    internal const byte FreeFunction = 0;
    internal const byte StaticMethod = 1;
    internal const byte InstanceMethod = 2;
    internal const byte Constructor = 3;

    internal const byte Oblivious = 0;
    internal const byte NonNullable = 1;
    internal const byte Nullable = 2;

    internal const byte PassValue = 0;
    internal const byte PassRef = 1;
    internal const byte PassRefMut = 2;

    internal const byte Immutable = 0;
    internal const byte Mutable = 1;

    internal const byte ValueI32 = 0;
    internal const byte ValueBool = 1;
    internal const byte ValueReference = 2;
    internal const byte ValueHandle = 3;
    internal const byte ValueTypeWitness = 5;
    internal const byte ValueAddress = 6;
    internal const byte ValueCapability = 7;
    internal const byte ValueU8 = 8;
    internal const byte ValueF32 = 9;
    internal const byte ValueI64 = 10;
    internal const byte ValueF64 = 11;

    internal const byte OrdinarySlot = 0;
    internal const byte GenericAbiSlot = 1;
    internal const byte TransportSlot = 2;

    internal const byte CatchHandler = 0;
    internal const byte FinallyHandler = 1;
}
