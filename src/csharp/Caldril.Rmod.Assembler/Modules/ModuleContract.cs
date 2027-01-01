using System.Collections.Immutable;

namespace Caldril.Modules;

public sealed record ModuleContract(
    ImmutableArray<ExportedType> Types,
    ImmutableArray<ExportedCallable> Callables,
    ImmutableArray<ExportedToken> Tokens)
{
    // EXPORTS schema 4: each shape this module converts
    // into another, rows strictly ascending by their runtime forms.
    public ImmutableArray<ShapeObligation> ShapeObligations { get; init; } = [];
}

// A conversion from Source to Target that this module makes: an occupant of
// Source must list Target, or traps at its first access as Target.
public sealed record ShapeObligation(ModuleTypeIdentity.Shape Source, ModuleTypeIdentity.Shape Target);

public abstract record ExportedCallableBody
{
    private ExportedCallableBody()
    {
    }

    public sealed record Function(Caldril.Bytecode.FunctionIndex Index) : ExportedCallableBody;
    public sealed record Template(Caldril.Bytecode.TemplateIndex Index) : ExportedCallableBody;
}

public sealed record ExportedCallable(
    SymbolIdentity Identity,
    ImmutableArray<GenericParameterDeclaration> Parameters,
    FunctionSignature Signature,
    ExportedCallableBody Body);

public abstract record ExportedTypeBody
{
    private ExportedTypeBody()
    {
    }

    public sealed record ReExport(ModuleTypeId Type, VerifiedModuleFile Provider, int ExportIndex) : ExportedTypeBody;
    public sealed record Closed(ModuleTypeId Type) : ExportedTypeBody;
    public sealed record Template(Caldril.Bytecode.TypeTemplateIndex Index) : ExportedTypeBody;
}

public enum ExportedTypeKind : byte
{
    Class,
    Interface,
    Struct,
    Record,
    Enum,
    Alias
}

public enum ExportedIntrinsicTypeRole : byte
{
    Ordinary,
    Token,
    ResultCarrier,
    RuntimeTypeWitness,
    Task,
    Awaitable,
    Capability,
    TypedResult,
    Undefined,
    Map,
    Dictionary,
    Providers,
    // The buffer and views of INTRINSIC-013, in the order of their kinds.
    ArrayBuffer,
    Int8Array,
    Uint8Array,
    Uint8ClampedArray,
    Int16Array,
    Uint16Array,
    Int32Array,
    Uint32Array,
    Float32Array,
    Float64Array,
    BigInt64Array,
    BigUint64Array,
    DataView
}

public sealed record ExportedField(
    string Name,
    ModuleTypeReference Type,
    Caldril.Bytecode.CompilerValueKind Storage,
    bool IsMutable)
{
    public string? SymbolKey { get; init; }
    public string? WellKnownKey { get; init; }

    // Portable construction metadata, never an executable initializer body.
    public ModuleTypeReference? DefaultRecord { get; init; }
}

public sealed record ExportedMethod(
    SymbolIdentity Identity,
    string Name,
    ImmutableArray<GenericParameterDeclaration> Parameters,
    FunctionSignature Signature,
    uint? VirtualSlot,
    uint? InterfaceSlot)
{
    public string? SymbolKey { get; init; }
    public string? WellKnownKey { get; init; }
}

public sealed record ExportedTypeDescriptor(
    ExportedTypeKind Kind,
    ModuleTypeReference? BaseType,
    ImmutableArray<ModuleTypeReference> Interfaces,
    ImmutableArray<ExportedField> Fields,
    ImmutableArray<ExportedMethod> Methods,
    ModuleTypeReference? AliasTarget);

public sealed record ExportedType(
    SymbolIdentity Identity,
    ModuleTypeIdentity.Nominal Type,
    ExportedTypeBody Body,
    ExportedTypeDescriptor Descriptor,
    TypeContractFingerprint ContractFingerprint,
    ExportedIntrinsicTypeRole IntrinsicRole = ExportedIntrinsicTypeRole.Ordinary)
{
    public ModuleTypeId? ClosedType => Body switch
    {
        ExportedTypeBody.Closed local => local.Type,
        ExportedTypeBody.ReExport r when r.Provider is not null && (uint)r.ExportIndex < r.Provider.Image.Contract.Types.Length &&
            r.Provider.Image.Contract.Types[r.ExportIndex].Body is ExportedTypeBody.Closed => r.Type,
        _ => null
    };
}

public readonly record struct TypeContractFingerprint(ulong A, ulong B, ulong C, ulong D);

public sealed record ExportedToken(
    SymbolIdentity Identity,
    ModuleTokenId Token,
    ClosedModuleTypeUse ServiceType,
    TokenKind Kind);

public abstract record ModuleImport
{
    private ModuleImport()
    {
    }

    public abstract SymbolIdentity Target { get; }

    public sealed record Callable(
        SymbolIdentity TargetIdentity,
        ImmutableArray<GenericParameterDeclaration> ExpectedParameters,
        FunctionSignature ExpectedSignature) : ModuleImport
    {
        public override SymbolIdentity Target => TargetIdentity;
    }

    public sealed record Type(
        SymbolIdentity TargetIdentity,
        ModuleTypeIdentity ExpectedIdentity,
        TypeContractFingerprint ExpectedContractFingerprint) : ModuleImport
    {
        public override SymbolIdentity Target => TargetIdentity;
    }

    public sealed record Token(
        SymbolIdentity TargetIdentity,
        ClosedModuleTypeUse ExpectedServiceType,
        TokenKind Kind) : ModuleImport
    {
        public override SymbolIdentity Target => TargetIdentity;
    }

    // A module-defined error code: its identity, a
    // namespace-owned ErrorCode, and the payload type it expects, absent for a
    // code thrown without one. Named by exactly one ERROR_CODES entry.
    public sealed record ErrorCode(
        SymbolIdentity TargetIdentity,
        ClosedModuleTypeUse? ExpectedPayloadType) : ModuleImport
    {
        public override SymbolIdentity Target => TargetIdentity;
    }

    // A host native: a method of a sealed native interface, a
    // static native, or the interface's factory, resolved by the host at load.
    // It names no module symbol. InterfaceType is the interface's closed type,
    // the witness of a method's receiver and of what a factory makes.
    public sealed record Native(
        string Library,
        uint Version,
        string Interface,
        string Symbol,
        bool IsCreate,
        ImmutableArray<string> Rights,
        FunctionSignature ExpectedSignature,
        bool IsStatic,
        ModuleTypeReference InterfaceType) : ModuleImport
    {
        // Machine arguments: the receiver of a method, then its parameters.
        public int Arity => ExpectedSignature.Parameters.Length + (IsCreate || IsStatic ? 0 : 1);

        public override SymbolIdentity Target =>
            throw new InvalidOperationException("A native import names no module symbol.");
    }
}
