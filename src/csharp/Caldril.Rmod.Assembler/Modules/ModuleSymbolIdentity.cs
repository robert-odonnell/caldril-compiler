using System.Collections.Immutable;

namespace Caldril.Modules;

public enum SymbolDeclarationKind : byte
{
    FreeFunction,
    StaticMethod,
    InstanceMethod,
    Type,
    Token,
    Constructor,
    // A module-defined error code: only in ERROR_CODES and an
    // ErrorCode import.
    ErrorCode
}

public abstract record SymbolOwnerIdentity
{
    private SymbolOwnerIdentity()
    {
    }

    public sealed record Namespace(ModuleIdentity Module, ModuleNamespace Path) : SymbolOwnerIdentity;
    public sealed record Type(ModuleTypeIdentity.Nominal Definition) : SymbolOwnerIdentity;
}

public sealed record SymbolIdentity(
    SymbolOwnerIdentity Owner,
    string Name,
    SymbolDeclarationKind Kind,
    uint DeclaredGenericArity)
{
    public uint TypeOwnerArity => Owner is SymbolOwnerIdentity.Type type
        ? type.Definition.GenericArity
        : 0;

    public uint TotalTemplateArity => Kind is SymbolDeclarationKind.StaticMethod or
        SymbolDeclarationKind.InstanceMethod or
        SymbolDeclarationKind.Constructor
            ? checked(TypeOwnerArity + DeclaredGenericArity)
            : DeclaredGenericArity;
}

public sealed record FunctionSignature(
    ImmutableArray<ModuleParameterType> Parameters,
    ModuleTypeReference ReturnType)
{
    // The runtime form of a contract signature.
    public FunctionSignature Erase() => new(
        Parameters.IsDefault
            ? Parameters
            : Parameters.Select(static parameter => parameter with { Type = parameter.Type?.Erase()! }).ToImmutableArray(),
        ReturnType?.Erase()!);
}

public readonly record struct GenericParameterDeclaration(
    GenericParameterOwnerKind OwnerKind,
    uint Ordinal);

public abstract record TemplateTargetIdentity
{
    private TemplateTargetIdentity()
    {
    }

    public sealed record Callable(SymbolIdentity Identity) : TemplateTargetIdentity;
    public sealed record Type(ModuleTypeIdentity.Nominal Identity) : TemplateTargetIdentity;
}

public sealed record InstantiationRequest(
    TemplateTargetIdentity Template,
    ImmutableArray<ModuleTypeReference> TypeArguments);
