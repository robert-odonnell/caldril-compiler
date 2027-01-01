using System.Collections.Immutable;
using Caldril.Backend.Emission;
using Caldril.Backend.Ir;
using Caldril.Backend.Links;
using Caldril.Backend.Verification;
using Caldril.Bytecode;
using Caldril.Modules;
using Caldril.Rmod;
using static Caldril.Backend.Ir.IrScalars;

namespace Caldril.Backend.Tests;

public sealed class AuthorityTests
{
    private static readonly ModuleIdentity Module = new("Authority");
    private static readonly ClosedModuleTypeUse Service = new(new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32), ModuleNullability.Oblivious);

    private static ModuleTypeReference.Closed Role(LinkedModule prelude, ExportedIntrinsicTypeRole role, ClosedModuleTypeUse argument)
    {
        var definition = Assert.Single(prelude.Image.Contract.Types, type => type.IntrinsicRole == role);
        return new ModuleTypeReference.Closed(new(new ModuleTypeIdentity.Constructed(definition.Type, [argument]), ModuleNullability.Oblivious));
    }

    private static TokenDefinition Token(LinkedModule prelude, string name) =>
        new(new SymbolIdentity(new SymbolOwnerIdentity.Namespace(Module, default), name, SymbolDeclarationKind.Token, 0),
            new(prelude.Image.Contract.Types.First(static type => type is { Descriptor.Kind: ExportedTypeKind.Interface, Type.GenericArity: 0 }).Type,
                ModuleNullability.Oblivious), TokenKind.Provision);

    private static IrFunction Entry(params IrStatement[] body) =>
        new("main", IrFunctionKind.Free, null, 0, [], IrType.I32, [.. body, new IrStatement.Return(I32(0))]);

    private static IrFunction Unary(string name, IrType parameter, IrType result, Func<IrExpression, IrExpression> build)
    {
        var input = new IrLocal(0, "input", parameter) { Kind = IrLocalKind.Parameter };
        return new(name, IrFunctionKind.Free, null, 1, [input], result, [new IrStatement.Return(build(new IrExpression.Local(input)))]);
    }

    // spec: CMP-IR-035(1), CMP-IR-035(4)
    [Fact]
    public async Task CapabilityFieldsKeepTheirStorageAndNativeWitnesses()
    {
        var prelude = await Toolchain.PreludeAsync();
        var cap = IrType.CapabilityOf(0);
        var marker = new ModuleTypeIdentity.Nominal(prelude.Identity, default, "Mailbox", 0);
        var references = ImmutableArray.Create<ModuleTypeReference>(Role(prelude, ExportedIntrinsicTypeRole.Capability, new(marker, ModuleNullability.Oblivious)));
        var fields = ImmutableArray.Create(new IrField("mailbox", cap), new IrField("key", IrType.I32));
        var ordinary = new IrClass("Carrier", null, fields, []);
        var generic = new IrClass("Box", null, fields, []) { TypeParameterCount = 1 };
        var parent = new ModuleTypeIdentity.Nominal(Module, default, "Resource", 0);
        var child = new ModuleTypeIdentity.Nominal(Module, default, "Stream", 0);
        var program = new ExecutableProgram(Module, [], [ordinary, generic], [Entry()], [])
        {
            References = [prelude], AuthorityTypes = references,
            NativeInterfaceBases = [new(child, [parent])], NativeWitnessClasses = [0],
        };
        var image = ModuleEmitter.Emit(program);
        var layout = Assert.Single(image.TypeLayouts.Values, layout => layout.Fields.Length == 2);
        Assert.Equal([(true, false), (false, false)], layout.Fields.Select(field => (field.IsCapability, field.IsReference)));
        Assert.Empty(layout.ReferenceOffsets);
        var template = Assert.Single(image.TypeTemplates.OfType<TypeTemplateDefinition.Class>());
        Assert.Equal([CompilerValueKind.Capability, CompilerValueKind.I32], template.Layout.Fields.Select(field => field.Storage));
        Assert.Equal(["mailbox", "key"], Assert.Single(image.NativeTypes).Fields.Select(field => field.Name));
        Assert.Equal(parent, image.Types[Assert.Single(Assert.Single(image.NativeInterfaceBases).Bases)]);
        Assert.False(ElementsAreTraced(IrType.ArrayOf(cap)));
    }

    // spec: CMP-IR-035(1)
    [Fact]
    public async Task CapabilityTypeAndConversionsAreVerifiedInBothDirections()
    {
        var prelude = await Toolchain.PreludeAsync();
        var cap = IrType.CapabilityOf(0);
        var program = new ExecutableProgram(Module, [], [],
            [Unary("to", IrType.I32, cap, value => new IrExpression.Reinterpret(value, cap)),
             Unary("from", cap, IrType.I32, value => new IrExpression.Reinterpret(value, IrType.I32))], [])
        { References = [prelude], AuthorityTypes = [Role(prelude, ExportedIntrinsicTypeRole.Capability, Service)] };
        var errors = IrVerifier.Verify(program).Errors;
        Assert.Contains(errors, error => error.Rule == IrRules.Authority + "(1)" && error.Function == "to");
        Assert.Contains(errors, error => error.Rule == IrRules.Authority + "(1)" && error.Function == "from");
        var mislabeled = program with { AuthorityTypes = [Role(prelude, ExportedIntrinsicTypeRole.Token, Service)] };
        Assert.Contains(IrVerifier.Verify(mislabeled).Errors, error => error.Message.Contains("linked type of the Capability role", StringComparison.Ordinal));
    }

    // spec: CMP-IR-035(1)
    [Fact]
    public void ALocalCapabilityRequiresItsDeclaredRoleAndItsDefinition()
    {
        var scope = new ModuleNamespace(["Caldril.TypeScript.Runtime/authority.ts"]);
        var capability = new ModuleTypeIdentity.Nominal(Module, scope, "Capability", 1);
        var marker = new ModuleTypeIdentity.Nominal(Module, scope, "Mailbox", 0);
        var reference = new ModuleTypeReference.Closed(new(new ModuleTypeIdentity.Constructed(capability,
            [new(marker, ModuleNullability.Oblivious)]), ModuleNullability.Oblivious));
        var carrier = new IrClass("Carrier", null, [new IrField("service", IrType.CapabilityOf(0))], []);
        var program = new ExecutableProgram(Module, [], [carrier], [Entry()], [])
        {
            AuthorityTypes = [reference],
            InterfaceTemplates = [new(capability, [new(GenericParameterOwnerKind.Type, 0)], [], [])],
            Exports = new IrExports([], [], []) { RoleInterfaces = [new(capability, ExportedIntrinsicTypeRole.Capability)] },
        };
        var image = ModuleEmitter.Emit(program);
        Assert.True(Assert.Single(Assert.Single(image.TypeLayouts.Values).Fields).IsCapability);
        Assert.Contains(IrVerifier.Verify(program with { Exports = null }).Errors, error => error.Rule == IrRules.Authority + "(1)");
        Assert.Contains(IrVerifier.Verify(program with { InterfaceTemplates = [] }).Errors, error => error.Rule == IrRules.Authority + "(1)");
    }

    // spec: CMP-IR-035(2)
    [Fact]
    public async Task SpawnUsesTheDedicatedOpcodeAndRequiresItsEntrySignature()
    {
        var prelude = await Toolchain.PreludeAsync();
        var supervision = new ModuleTypeIdentity.Nominal(prelude.Identity, default, "Supervision", 0);
        var bytes = IrType.ArrayOf(IrType.U8);
        var manifest = IrType.ArrayOf(IrType.I32);
        var cap = IrType.CapabilityOf(0);
        var fn = Unary("spawn", IrType.FunctionOf(0), cap, entry => new IrExpression.Intrinsic(IntrinsicId.IsolateSpawnGranted,
            [entry, new IrExpression.AllocateArray(bytes, false, I32(0)), new IrExpression.AllocateArray(manifest, false, I32(0))], cap));
        var program = new ExecutableProgram(Module, [], [], [fn], [new([bytes], bytes)])
        { References = [prelude], AuthorityTypes = [Role(prelude, ExportedIntrinsicTypeRole.Capability, new(supervision, ModuleNullability.Oblivious))] };
        var image = ModuleEmitter.Emit(program);
        var code = Instructions.Of(image.Functions[0].Body.Code);
        Assert.Single(code, instruction => instruction.OpCode == OpCode.IsolateSpawn);
        var invalid = program with { FunctionTypes = [new([IrType.I32], bytes)] };
        Assert.Contains(IrVerifier.Verify(invalid).Errors, error => error.Rule == IrRules.Authority + "(2)");
    }

    // spec: CMP-IR-035(3)
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ProviderDiscoveryResolvesAgainstLocalDefinitionsAndThePinnedProvider(bool inTemplate)
    {
        var prelude = await Toolchain.PreludeAsync();
        var names = IrType.ArrayOf(IrType.String);
        var key = Token(prelude, "Public");
        var read = new IrExpression.ProviderData(key);
        var use = Entry(new IrStatement.Evaluate(read));
        var program = new ExecutableProgram(Module, [], [], [use], [])
        {
            References = [prelude],
            Tokens = [Token(prelude, "Private"), key], Exports = new IrExports([], [], []) { Tokens = [key.Identity] },
        };
        var image = ModuleEmitter.Emit(program);
        var exported = Assert.Single(image.Contract.Tokens);
        Assert.Equal(key, image.Tokens[exported.Token]);
        var local = Assert.Single(Instructions.Of(image.Functions[0].Body.Code), instruction => instruction.OpCode == OpCode.Providers);
        Assert.Equal(1L, local.Operands[1]);

        var template = new IrFunction("read", IrFunctionKind.Free, null, 0, [], names, [new IrStatement.Return(read)])
        {
            TypeParameterCount = 1,
        };
        var generic = new IrExpression.Call(new IrCallee.Generic(0, [IrType.I32]), [], names);
        var consumer = program with
        {
            Identity = new("Consumer"),
            References = [LinkedModule.Read(ModuleContentDigest.Serialize(image)), prelude],
            Tokens = [],
            Exports = null,
            Functions = inTemplate ? [Entry(new IrStatement.Evaluate(generic))] : [use],
            Templates = inTemplate ? [template] : [],
        };
        var imported = ModuleEmitter.Emit(consumer);
        Assert.Equal(key.Identity, Assert.Single(imported.Imports.OfType<ModuleImport.Token>()).Target);
        var body = inTemplate ? imported.Templates[0].Body : imported.Functions[0].Body;
        Assert.Equal(key.Identity, Assert.Single(body.Relocations.OfType<BodyRelocationSite.TokenIndex>()).Token);
        // A local (unrelocated) index is still checked against this module's own definitions.
        // Also reject a relocation aimed at a register operand or at a private provider symbol.
        ModuleImage WithRelocations(ImmutableArray<BodyRelocationSite> relocations)
        {
            var changed = body with { Relocations = relocations };
            return inTemplate
                ? imported with { Templates = [imported.Templates[0] with { Body = changed }] }
                : imported with { Functions = [imported.Functions[0] with { Body = changed }] };
        }
        var relocation = Assert.IsType<BodyRelocationSite.TokenIndex>(Assert.Single(body.Relocations));
        Assert.False(ModuleVerifier.Verify(WithRelocations([])).IsValid);
        Assert.False(ModuleVerifier.Verify(WithRelocations([relocation with
        {
            Destination = relocation.Destination with { OperandOrdinal = 0 },
        }])).IsValid);
        Assert.False(ModuleVerifier.Verify(WithRelocations([relocation with { Token = Token(prelude, "Private").Identity }])).IsValid);
        Assert.False(ModuleVerifier.Verify(WithRelocations([relocation, relocation])).IsValid);
        using var modules = TestDirectories.Create("token-provider");
        var providerPath = Path.Combine(modules.FullName, "Authority.rmod");
        await File.WriteAllBytesAsync(providerPath, ModuleContentDigest.Serialize(image));
        var run = await Toolchain.RunImageAsync(imported, inTemplate ? "ImportedTokenTemplate" : "ImportedToken", [providerPath]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        var missing = consumer with { Functions = [Entry(new IrStatement.Evaluate(new IrExpression.ProviderData(Token(prelude, "Private"))))] };
        Assert.Contains(IrVerifier.Verify(missing).Errors, error => error.Rule == IrRules.Authority + "(3)");
    }
}
