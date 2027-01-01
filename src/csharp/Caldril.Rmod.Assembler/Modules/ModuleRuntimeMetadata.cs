using System.Collections.Immutable;
using Caldril.Bytecode;

namespace Caldril.Modules;

public enum TokenKind : byte
{
    Provision = 1,
    SymbolDeclaration = 2
}

public sealed record TokenDefinition(
    SymbolIdentity Identity,
    ClosedModuleTypeUse ServiceType,
    TokenKind Kind)
{
    // A type of the Token or Capability role, applied to a service.
    public static ModuleTypeReference TypeOf(ModuleTypeIdentity.Nominal definition, ModuleTypeReference service)
    {
        return service is ModuleTypeReference.Closed closed
            ? new ModuleTypeReference.Closed(new ClosedModuleTypeUse(
                new ModuleTypeIdentity.Constructed(definition, [closed.Type]), ModuleNullability.Oblivious))
            : new ModuleTypeReference.Constructed(definition, [service], ModuleNullability.Oblivious);
    }
}

public sealed record ClosureDefinition(
    ModuleTypeId EnvironmentType,
    FunctionIndex Body);

// A field slot is a traced reference, an untraced capability binding, or a
// plain value. Capability slots let isolate transfer re-mint authority rather
// than copy bits. A struct or record field also names its exact type, which
// the VM's structural equality and hashing read.
public readonly record struct ModuleFieldLayout(
    uint Offset,
    uint Size,
    uint Alignment,
    bool IsReference,
    bool IsCapability = false,
    ModuleTypeId? Type = null,
    string? OutputName = null,
    (int Field, int Bit)? OutputPresence = null,
    bool LookupOnly = false,
    // RMOD-SECTIONS-007. Nonzero permits an optional object? write and
    // records the number of named fields in its initial order.
    uint WritePrefix = 0);

// spec: RMOD-SECTIONS-007(7). Output alone never authorizes a dynamic lookup.
[Flags]
public enum LayoutAccess : byte
{
    None = 0,
    Read = 1,
    Own = 2,
    Has = 4,
    ObjectPrototype = 8,
    Write = 16,
}

public enum ModuleLayoutKind : byte
{
    Struct = 0,
    HeapObject = 1,
    Enum = 2
}

// IsRecord marks a heap object compared structurally, field by field.
public sealed record ModuleTypeLayout(
    ModuleLayoutKind Kind,
    uint HeaderSize,
    uint Size,
    uint Alignment,
    ImmutableArray<ModuleFieldLayout> Fields,
    ImmutableArray<uint> ReferenceOffsets,
    bool IsRecord = false,
    // A compiler-generated capture cell: layout kind 4, valid only in a module
    // that requires relocating stores (VM-RELOC-008(2)).
    bool IsCell = false,
    bool JsonData = false,
    string? DisplayPrefix = null,
    int? OutputOrder = null,
    LayoutAccess Access = LayoutAccess.None);

public abstract record ModuleDispatchTarget
{
    private ModuleDispatchTarget()
    {
    }

    public sealed record Local(FunctionIndex Function) : ModuleDispatchTarget;
    public sealed record Imported(ImportIndex Import) : ModuleDispatchTarget;

    // The base's implementation of the same slot (VM-GEN-010(9)): how a
    // closed class over a constructed base, or below one, binds a slot it inherits, which
    // no closed function of its hierarchy implements. Valid only in a table with a base;
    // encoded as the all-ones word (RmodV6ContractSchema.InheritedDispatchTarget).
    public sealed record Inherited : ModuleDispatchTarget
    {
        public static Inherited Instance { get; } = new();
    }

    public static implicit operator ModuleDispatchTarget(FunctionIndex function) => new Local(function);
}

public sealed record ModuleInterfaceDispatch(
    ModuleTypeId InterfaceType,
    ImmutableArray<FunctionSignature> Signatures,
    ImmutableArray<ModuleDispatchTarget> Methods);

public sealed record ModuleClassDispatchTable(
    ModuleTypeId ClassType,
    ModuleTypeId? BaseType,
    ImmutableArray<FunctionSignature> VTableSignatures,
    ImmutableArray<ModuleDispatchTarget> VTable,
    ImmutableArray<ModuleInterfaceDispatch> Interfaces);
