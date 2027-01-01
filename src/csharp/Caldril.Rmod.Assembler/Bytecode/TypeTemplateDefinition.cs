using System.Collections.Immutable;
using Caldril.Modules;

namespace Caldril.Bytecode;

public sealed record TypeTemplateField(
    uint Ordinal,
    string Name,
    ModuleTypeReference Type,
    CompilerValueKind Storage,
    bool IsMutable);

public sealed record TypeTemplateLayoutRecipe(
    uint HeaderSize,
    uint MinimumAlignment,
    ImmutableArray<TypeTemplateField> Fields);

public abstract record TypeTemplateMethodBody
{
    private TypeTemplateMethodBody()
    {
    }

    public sealed record Template(SymbolIdentity Definition) : TypeTemplateMethodBody;
}

public sealed record TypeTemplateClassMethod(
    SymbolIdentity Identity,
    FunctionSignature Signature,
    ImmutableArray<GenericParameterDeclaration> Parameters,
    TypeTemplateMethodBody Body);

public sealed record TypeTemplateInterfaceMember(
    SymbolIdentity Identity,
    ImmutableArray<GenericParameterDeclaration> Parameters,
    FunctionSignature Signature,
    uint Slot);

public sealed record TypeTemplateVTableEntry(
    uint Slot,
    FunctionSignature Signature,
    CallableBindingRecipe Implementation);

public sealed record TypeTemplateInterfaceDispatch(
    ModuleTypeReference Interface,
    ImmutableArray<FunctionSignature> Signatures,
    ImmutableArray<CallableBindingRecipe> MethodsBySlot);

public abstract record TypeTemplateDefinition
{
    private TypeTemplateDefinition(
        ModuleTypeIdentity.Nominal identity,
        ImmutableArray<GenericParameterDeclaration> parameters)
    {
        Identity = identity;
        Parameters = parameters;
    }

    public ModuleTypeIdentity.Nominal Identity { get; }
    public ImmutableArray<GenericParameterDeclaration> Parameters { get; }

    public sealed record Class(
        ModuleTypeIdentity.Nominal Identity,
        ImmutableArray<GenericParameterDeclaration> Parameters,
        ModuleTypeReference? BaseType,
        ImmutableArray<ModuleTypeReference> Interfaces,
        TypeTemplateLayoutRecipe Layout,
        ImmutableArray<TypeTemplateClassMethod> Methods,
        ImmutableArray<TypeTemplateVTableEntry> VTable,
        ImmutableArray<TypeTemplateInterfaceDispatch> InterfaceDispatch,
        CallableBindingRecipe? ClosureBody)
        : TypeTemplateDefinition(Identity, Parameters)
    {
        // Every instance is a capture cell (template kind 2, CMP-SHARE-004(3),
        // VM-RELOC-008(2)); valid only in a module that requires relocating stores.
        public bool IsCell { get; init; }
    }

    public sealed record Interface(
        ModuleTypeIdentity.Nominal Identity,
        ImmutableArray<GenericParameterDeclaration> Parameters,
        ImmutableArray<ModuleTypeReference> BaseInterfaces,
        ImmutableArray<TypeTemplateInterfaceMember> Members)
        : TypeTemplateDefinition(Identity, Parameters);
}
