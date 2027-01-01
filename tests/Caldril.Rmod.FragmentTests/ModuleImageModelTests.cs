using Caldril.Bytecode;
using Caldril.Modules;

namespace Caldril.Rmod.FragmentTests;

public sealed class ModuleImageModelTests
{
    // spec: RMOD-SECTIONS-003, RMOD-SECTIONS-005
    [Fact]
    public void ModuleRuleBuiltInTypeSetMatchesTheNormativeSemanticModel()
    {
        Assert.Equal(
        [
            "Void",
            "Boolean",
            "Int32",
            "String",
            "Object",
            "Handle",
            "RuntimeTypeId",
            "Never",
            "UInt8",
            "Float32",
            "Int64",
            "Float64",
            "Settlement", // VM-FIBER-006(4), opaque settlement authority
            "BigInt" // VM-VAL-008, immutable signed magnitude
        ],
        Enum.GetNames<ModuleBuiltInType>());
    }

    [Fact]
    public void ModuleRulePoolsUseOneBasedTypedIdentifiers()
    {
        var module = new ModuleIdentity("model.ids");
        var builder = new ModuleBuilder(module);
        var i32 = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32);

        var stringId = builder.InternString("source.caldril");
        var duplicateStringId = builder.InternString("source.caldril");
        var typeId = builder.InternType(i32);
        var duplicateTypeId = builder.InternType(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32));
        var requestId = builder.AddInstantiationRequest(CreateInstantiationRequest(module, i32));
        var tokenId = builder.AddToken(CreateToken(module, i32));
        var image = builder.Build();

        Assert.Equal(new ModuleStringId(1), stringId);
        Assert.Equal(stringId, duplicateStringId);
        Assert.Equal(new ModuleTypeId(1), typeId);
        Assert.Equal(typeId, duplicateTypeId);
        Assert.Equal(new InstantiationRequestId(1), requestId);
        Assert.Equal(new ModuleTokenId(1), tokenId);
        Assert.Equal("source.caldril", image.Strings[stringId]);
        Assert.Equal(i32, image.Types[typeId]);
        Assert.Equal("service", image.Tokens[tokenId].Identity.Name);
        Assert.Throws<ArgumentOutOfRangeException>(() => image.Strings[default]);
        Assert.Throws<ArgumentOutOfRangeException>(() => image.Types[default]);
    }

    [Fact]
    public void ModuleRuleBuildFreezesDefensiveCollectionSnapshots()
    {
        var module = new ModuleIdentity("model.freeze");
        var builder = new ModuleBuilder(module);
        builder.InternString("first");
        var firstType = builder.InternType(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32));
        var first = builder.Build();

        builder.InternString("second");
        builder.InternType(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Boolean));
        builder.AddInstantiationRequest(
            CreateInstantiationRequest(module, new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32)));
        builder.AddToken(CreateToken(module, new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Handle)));
        builder.AddTypeLayout(
            firstType,
            new ModuleTypeLayout(ModuleLayoutKind.Struct, 0, 4, 4, [], []));
        builder.AddReference(new ModuleReference(new ModuleOrdinal(0), new ModuleIdentity("caldril.prelude")));
        var second = builder.Build();

        Assert.Single(first.Strings);
        Assert.Single(first.Types);
        Assert.Empty(first.Instantiations);
        Assert.Empty(first.Tokens);
        Assert.Empty(first.TypeLayouts);
        Assert.Empty(first.References);
        Assert.Collection(second.Strings, static _ => { }, static _ => { });
        Assert.Collection(second.Types, static _ => { }, static _ => { });
        Assert.Single(second.Instantiations);
        Assert.Single(second.Tokens);
        Assert.Single(second.TypeLayouts);
        Assert.Single(second.References);
    }

    // spec: RMOD-IDENTITY-001(1)
    [Fact]
    public void ModuleRuleTypeInterningUsesStructuralIdentityAcrossDistinctArrays()
    {
        var module = new ModuleIdentity("model.type-interning");
        var builder = new ModuleBuilder(module);
        var first = new ModuleTypeIdentity.Constructed(
            new ModuleTypeIdentity.Nominal(
                module,
                new ModuleNamespace(["Collections"]),
                "Box",
                1),
            [new ClosedModuleTypeUse(
                new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32),
                ModuleNullability.NonNullable)]);
        var equivalent = new ModuleTypeIdentity.Constructed(
            new ModuleTypeIdentity.Nominal(
                module,
                new ModuleNamespace(["Collections"]),
                "Box",
                1),
            [new ClosedModuleTypeUse(
                new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32),
                ModuleNullability.NonNullable)]);

        var firstId = builder.InternType(first);
        var equivalentId = builder.InternType(equivalent);

        Assert.Equal(firstId, equivalentId);
        Assert.Single(builder.Build().Types);
    }

    [Fact]
    public void ModuleRuleReferencesRetainTheirVerifiedOrdinalMapping()
    {
        var builder = new ModuleBuilder(new ModuleIdentity("model.references"));
        builder.AddReference(new ModuleReference(new ModuleOrdinal(0), new ModuleIdentity("caldril.prelude")));
        builder.AddReference(new ModuleReference(new ModuleOrdinal(1), new ModuleIdentity("dependency")));

        var image = builder.Build();
        var verification = ModuleVerifier.Verify(image);

        Assert.Equal(new ModuleOrdinal(0), image.References[0].Ordinal);
        Assert.Equal(new ModuleOrdinal(1), image.References[1].Ordinal);
        Assert.True(verification.IsValid, string.Join(Environment.NewLine, verification.Errors));
    }

    [Fact]
    public void ModuleRuleLayoutsDispatchTablesAndClosuresUseTypedTypeAndFunctionIds()
    {
        var builder = new ModuleBuilder(new ModuleIdentity("model.runtime"));
        var classType = builder.InternType(
            new ModuleTypeIdentity.Nominal(
                builder.Identity,
                new ModuleNamespace(["Model"]),
                "Widget",
                0));
        var interfaceType = builder.InternType(
            new ModuleTypeIdentity.Nominal(
                builder.Identity,
                new ModuleNamespace(["Model"]),
                "IRenderable",
                0));
        var body = new FunctionIndex(7);
        var signature = new FunctionSignature(
            [],
            new ModuleTypeReference.Closed(new ClosedModuleTypeUse(
                new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32),
                ModuleNullability.NonNullable)));
        var layout = new ModuleTypeLayout(
            ModuleLayoutKind.HeapObject,
            HeaderSize: 16,
            Size: 24,
            Alignment: 8,
            Fields: [new ModuleFieldLayout(16, 8, 8, IsReference: true)],
            ReferenceOffsets: [16]);
        var dispatch = new ModuleClassDispatchTable(
            classType,
            BaseType: null,
            VTableSignatures: [signature],
            VTable: [body],
            Interfaces: [new ModuleInterfaceDispatch(interfaceType, [signature], [body])]);

        builder.AddTypeLayout(classType, layout);
        builder.AddDispatchTable(dispatch);
        builder.AddClosure(new ClosureDefinition(classType, body));
        var image = builder.Build();

        Assert.Same(layout, image.TypeLayouts[classType]);
        Assert.Same(dispatch, image.DispatchTables[classType]);
        var closure = Assert.Single(image.Closures);
        Assert.Equal(classType, closure.EnvironmentType);
        Assert.Equal(body, closure.Body);
        Assert.Equal(interfaceType, Assert.Single(dispatch.Interfaces).InterfaceType);
    }

    private static InstantiationRequest CreateInstantiationRequest(
        ModuleIdentity module,
        ModuleTypeIdentity argument)
    {
        var target = new SymbolIdentity(
            new SymbolOwnerIdentity.Namespace(module, new ModuleNamespace([])),
            "identity",
            SymbolDeclarationKind.FreeFunction,
            1);
        return new InstantiationRequest(
            new TemplateTargetIdentity.Callable(target),
            [new ModuleTypeReference.Closed(
                new ClosedModuleTypeUse(argument, ModuleNullability.NonNullable))]);
    }

    private static TokenDefinition CreateToken(ModuleIdentity module, ModuleTypeIdentity serviceType) =>
        new(
            new SymbolIdentity(
                new SymbolOwnerIdentity.Namespace(module, new ModuleNamespace([])),
                "service",
                SymbolDeclarationKind.Token,
                0),
            new ClosedModuleTypeUse(serviceType, ModuleNullability.NonNullable), TokenKind.Provision);
}
