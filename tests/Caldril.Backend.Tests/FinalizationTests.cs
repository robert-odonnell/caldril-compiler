using System.Collections.Immutable;
using Caldril.Backend.Emission;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Core;
using Caldril.Modules;
using static Caldril.Backend.Ir.IrCode;
using static Caldril.Backend.Tests.BackendSmokeTests;

namespace Caldril.Backend.Tests;

// How the backend finishes a module: the shared finalizer, the declared relocating-stores flag,
// the order of instantiation roots, and the pin of a linked module.
public sealed class FinalizationTests
{
    private static IrFunction Entry(params IrStatement[] body) =>
        new("main", IrFunctionKind.Free, null, 0, [], IrType.ExitCode, [.. body]);

    // spec: CMP-IR-010(4)
    // spec: CMP-IR-009(2)
    [Fact]
    public async Task TheFinalizerVerifiesTheImageItFinishes()
    {
        var std = await Toolchain.StandardLibraryAsync();
        var image = ModuleEmitter.Emit(Program(std, [], [Entry(Do(Print(std, Text("one"))))], []));
        var digests = new Dictionary<string, byte[]>(StringComparer.Ordinal) { ["Std"] = std.Digest.ToArray() };

        // An image that fails module verification is a compiler defect, unless the frontend
        // completes it later and verifies it then.
        var main = image.Functions[0];
        var broken = image with { Functions = [main with { Body = main.Body with { Code = [0xFF] } }] };
        Assert.Contains("failed verification", Assert.Throws<CompilerInvariantException>(
            () => ModuleFinalizer.Finalize(broken, new ModuleFinalization { Digests = digests })).Message, StringComparison.Ordinal);
        Assert.Equal([0xFF], ModuleFinalizer.Finalize(broken, new ModuleFinalization { Digests = digests, Verify = false }).Functions[0].Body.Code);
    }

    // spec: CMP-IR-011(1)
    // spec: CMP-IR-010(1), CMP-IR-010(2)
    [Fact]
    public async Task FinalizationWritesOnlyTheRequiredFlags()
    {
        var std = await Toolchain.StandardLibraryAsync();
        var program = Program(std, [], [Entry(Do(Print(std, Text("stores"))))], []);
        var declared = ModuleEmitter.Emit(program);
        Assert.Equal(3, ModuleContentDigest.Serialize(declared)[6]);
        var run = await Toolchain.RunImageAsync(declared);
        Assert.Equal("stores\n", run.StandardOutput);
    }

    // spec: CMP-IR-012(1)
    [Fact]
    public async Task InstantiationRootsFollowTheOrderTheModuleNamesThemIn()
    {
        var std = await Toolchain.StandardLibraryAsync();
        // class Box<T> { value: T }; new Box<string>(); new Box<number>(), with the constructed types
        // listed in the other order.
        var box = new IrClass("Box", null, [new IrField("value", IrType.ClassParameter(0))], []) { TypeParameterCount = 1 };
        var program = Program(std, [box], [Entry(
            Do(new IrExpression.NewGeneric(IrType.ConstructedOf(1), null, [])),
            Do(new IrExpression.NewGeneric(IrType.ConstructedOf(0), null, [])))], []) with
        {
            ConstructedTypes = [new IrConstructedType(0, [IrType.Number]), new IrConstructedType(0, [IrType.String])],
        };
        var image = ModuleEmitter.Emit(program);
        var roots = image.InstantiationRoots.Select(root => image.Instantiations[root])
            .Where(static request => request.Template is TemplateTargetIdentity.Type { Identity.Name: "Box" })
            .Select(static request => TypeContractFingerprintBuilder.EncodeClosedUse(((ModuleTypeReference.Closed)request.TypeArguments[0]).Type))
            .ToArray();
        // The order the module's type table first names each instantiation in.
        var named = image.Types.Values.OfType<ModuleTypeIdentity.Constructed>()
            .Where(static type => type.Definition is ModuleTypeIdentity.Nominal { Name: "Box" })
            .Select(static type => TypeContractFingerprintBuilder.EncodeClosedUse(type.Arguments[0]))
            .ToArray();
        Assert.Equal(2, roots.Length);
        Assert.Equal(named, roots);
        Assert.Equal(ModuleContentDigest.Serialize(image), ModuleContentDigest.Serialize(ModuleEmitter.Emit(program)));
    }

    // spec: CMP-IR-010(3), CMP-IR-020(1)
    [Fact]
    public async Task ATypeOfALinkedModuleIsImportedAndTheModulePinsItsOwner()
    {
        var std = await Toolchain.StandardLibraryAsync();
        var prelude = await Toolchain.PreludeAsync();
        var mailbox = prelude.Image.Contract.Types.Single(static type => type.Type.Name == "Mailbox");
        var holder = new IrFunction("hold", IrFunctionKind.Free, null, 1, [new IrLocal(0, "box", IrType.ForeignOf(0))], IrType.Void, []);
        var program = Program(std, [], [Entry(Do(Print(std, Text("pinned")))), holder], []) with { ForeignTypes = [new IrForeignType(mailbox, [])] };

        // Unlinked, its types are nobody's.
        Assert.Contains("No linked module exports the type Mailbox",
            Assert.Throws<InvalidOperationException>(() => ModuleEmitter.Emit(program)).Message, StringComparison.Ordinal);

        var image = ModuleEmitter.Emit(program with { References = [.. program.References, prelude] });
        var import = Assert.Single(image.Imports.OfType<ModuleImport.Type>(), type => type.ExpectedIdentity == mailbox.Type);
        Assert.Equal(mailbox.ContractFingerprint, import.ExpectedContractFingerprint);
        var pin = Assert.Single(image.DependencyDigests, digest => digest.Ordinal == new ModuleOrdinal(1));
        Assert.Equal(prelude.Digest, pin.Sha256);
        // The loader holds the pin to the module it loads (VM-LOAD-012).
        var run = await Toolchain.RunImageAsync(image);
        Assert.Equal("pinned\n", run.StandardOutput);
    }
}
