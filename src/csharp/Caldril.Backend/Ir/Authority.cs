using System.Collections.Immutable;
using Caldril.Modules;

namespace Caldril.Backend.Ir;

public sealed partial record ExecutableProgram
{
    // Exact Cap<S> applications, including open uses in templates.
    public ImmutableArray<ModuleTypeReference> AuthorityTypes { get; init; } = [];
    public ImmutableArray<TokenDefinition> Tokens { get; init; } = [];
    public ImmutableArray<TokenDefinition> SymbolImports { get; init; } = [];
    public ImmutableArray<TokenDefinition> ProvisionReferences { get; init; } = [];
    public ImmutableArray<ProvisionDeclaration> Provisions { get; init; } = [];
    // The host checks every declared native even when no surviving call uses it.
    public ImmutableArray<ModuleImport.Native> NativeImports { get; init; } = [];
    public ImmutableArray<int> NativeWitnessClasses { get; init; } = [];

    // Pairs of views where some object that is held as the first is not one of the second: a conversion tests it, and traps.
    public ImmutableHashSet<(int From, int To)> TestedViews { get; init; } = [];
    public ImmutableArray<IrNativeInterfaceBases> NativeInterfaceBases { get; init; } = [];
}

public sealed record IrNativeInterfaceBases(ModuleTypeIdentity.Nominal Interface,
    ImmutableArray<ModuleTypeIdentity.Nominal> Bases);

public readonly partial record struct IrType
{
    public static IrType CapabilityOf(int index) => new(IrTypeKind.Capability, index);
    public static readonly IrType Settlement = new(IrTypeKind.Capability, -1);
    public bool IsCapability => Kind == IrTypeKind.Capability;
}

public abstract partial record IrExpression
{
    // The providers of a provision token, resolved by its declaring module and identity.
    public sealed record ProviderData(TokenDefinition Token) : IrExpression(IrType.ArrayOf(IrType.String));
}
