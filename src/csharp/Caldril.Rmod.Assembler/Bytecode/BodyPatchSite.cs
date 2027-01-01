using Caldril.Modules;

namespace Caldril.Bytecode;

public enum RuntimeTypeIdPurpose : byte
{
    ExactType,
    OuterWitness
}

public readonly record struct OperandLocation(
    InstructionOffset Instruction,
    byte OperandOrdinal);

public abstract record BodyPatchSite
{
    private BodyPatchSite()
    {
    }

    public sealed record ConstTid(
        OperandLocation Destination,
        ModuleTypeReference Type,
        RuntimeTypeIdPurpose Purpose) : BodyPatchSite;

    public sealed record CallTemplate(
        InstructionOffset Instruction,
        InstantiationRequestId Request) : BodyPatchSite;

    // A CALL_VIRT with flags 1, a virtual generic call (VM-GEN-011): the
    // request names the method template that introduces the generic slot, at the dispatch
    // class's arguments and the call's own. Wire kind 2, CallTemplate's payload; the VM makes
    // the instruction's slot operand the program's site.
    public sealed record VirtualTemplate(
        InstructionOffset Instruction,
        InstantiationRequestId Request) : BodyPatchSite;
}

public abstract record CallableBindingRecipe
{
    private CallableBindingRecipe()
    {
    }

    public sealed record Closed(SymbolIdentity Function) : CallableBindingRecipe;
    public sealed record Template(InstantiationRequestId Request) : CallableBindingRecipe;

    // A class template's vtable or interface-dispatch slot that binds its
    // base's implementation of the same slot (wire kind
    // 2, no payload). Valid only in those two places, and only when the
    // template has a base that declares the slot.
    public sealed record Inherited : CallableBindingRecipe
    {
        public static Inherited Instance { get; } = new();
    }
}

public abstract record BodyRelocationSite
{
    private BodyRelocationSite()
    {
    }

    public sealed record TokenIndex(
        OperandLocation Destination,
        SymbolIdentity Token) : BodyRelocationSite;

    public sealed record CallableIndex(
        OperandLocation Destination,
        CallableBindingRecipe Callable) : BodyRelocationSite;
}
