using System.Collections.Immutable;
using Caldril.Bytecode;
using Caldril.Modules;

namespace Caldril.Rmod.FragmentTests;

// Generic class bases in a type contract: an exported class template over a
// constructed base whose slot is an Inherited recipe. The fingerprint encodes the recipe as the
// atom `I`; the VM rebuilds the same export in generic_base_tests.cpp ("an exported Leaf's
// fingerprint matches the compiler vector"), and both sides must produce this hash.
public sealed class GenericBaseContractTests
{
    // spec: RMOD-TEMPLATE-004(2), VM-LOAD-008(2)
    [Fact]
    public void AnInheritedRecipesFingerprintMatchesTheNativeVector()
    {
        var module = new ModuleIdentity("Test");
        var builder = new ModuleBuilder(module);
        var node = new ModuleTypeIdentity.Nominal(module, new ModuleNamespace([]), "Node", 1);
        var leaf = new ModuleTypeIdentity.Nominal(module, new ModuleNamespace([]), "Leaf", 1);
        var i32 = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32);
        builder.InternType(node);
        builder.InternType(leaf);
        builder.InternType(i32);
        var t = new ModuleTypeReference.GenericParameter(GenericParameterOwnerKind.Type, 0, ModuleNullability.NonNullable);
        ImmutableArray<GenericParameterDeclaration> parameters = [new GenericParameterDeclaration(GenericParameterOwnerKind.Type, 0)];
        var template = builder.AddTypeTemplate(new TypeTemplateDefinition.Class(
            leaf,
            parameters,
            new ModuleTypeReference.Constructed(node, [t], ModuleNullability.NonNullable),
            [],
            new TypeTemplateLayoutRecipe(4, 4,
                [new TypeTemplateField(0, "tag", new ModuleTypeReference.Closed(new ClosedModuleTypeUse(i32, ModuleNullability.NonNullable)), CompilerValueKind.I32, IsMutable: true)]),
            [],
            [new TypeTemplateVTableEntry(0, new FunctionSignature([], t), CallableBindingRecipe.Inherited.Instance)],
            [],
            null));
        builder.Contract = new ModuleContract(
            [new ExportedType(
                new SymbolIdentity(new SymbolOwnerIdentity.Namespace(module, new ModuleNamespace([])), "Leaf", SymbolDeclarationKind.Type, 1),
                leaf,
                new ExportedTypeBody.Template(template),
                new ExportedTypeDescriptor(ExportedTypeKind.Class, null, [], [], [], null),
                default)],
            [],
            []);

        var image = TypeContractFingerprintBuilder.Stamp(builder.Build());
        var exported = Assert.Single(image.Contract.Types);

        Assert.Equal(
            new TypeContractFingerprint(
                0xE0542DC622BDA48FUL,
                0x50B47423F2715788UL,
                0x889E99EEF5B1B782UL,
                0x039D89DC20FBD887UL),
            exported.ContractFingerprint);
    }
}
