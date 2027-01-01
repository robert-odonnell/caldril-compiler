using System.Buffers.Binary;
using Caldril.Backend.Emission;
using Caldril.Backend.Ir;
using Caldril.Modules;
using Caldril.Rmod;
using static Caldril.Backend.Ir.IrCode;
using static Caldril.Backend.Ir.IrScalars;

namespace Caldril.Backend.Tests;

public sealed class LinkedOriginTests
{
    // Two different libraries provide a class of exactly the same file and
    // export name. Neither is referenced by the entry, except through discovery.
    private static ModuleImage Linked()
    {
        var module = new ModuleIdentity("Host");
        var scope = new ModuleNamespace(["@scope/api/tokens.ts"]);
        var token = new TokenDefinition(
            new(new SymbolOwnerIdentity.Namespace(module, scope), "Parts", SymbolDeclarationKind.Token, 0),
            new(new ModuleTypeIdentity.Nominal(module, scope, "Part", 0), ModuleNullability.NonNullable),
            TokenKind.Provision);
        static ModuleOrigin Library(string name, byte digest, params string[] files) =>
            new(new(name), [.. Enumerable.Repeat(digest, 32)], ModuleInitializationEffect.Inert, [.. files]);
        static IrClass Provider(string library, int method) => new("Gear", null, [], [])
        {
            Namespace = [library + "/gear.ts"],
            Implementations = [new(IrType.InterfaceOf(0), [method])],
        };
        ProvisionDeclaration Provides(string library) =>
            new(token, new(module, new([library + "/gear.ts"]), "Gear", 0));
        static IrLocal Receiver(int type) => new(0, "this", IrType.Of(type)) { Kind = IrLocalKind.Parameter };
        static IrFunction Constructor(int type) => new(ProvisionDeclaration.ConstructorName, IrFunctionKind.Constructor,
            type, 0, [Receiver(type)], IrType.Void, [new IrStatement.Return(null)]);
        static IrFunction Method(int type) =>
            new("size", IrFunctionKind.Method, type, 0, [Receiver(type)], IrType.I32, [Return(I32(1))]);

        var list = new IrLocal(0, "providers", IrType.ArrayOf(IrType.String));
        string[] expected = ["@scope/api", "tokens.ts/Parts", "Alpha", new('a', 64), "gear.ts/Gear",
            "Zeta", new('b', 64), "gear.ts/Gear"];
        var entry = new IrFunction("main", IrFunctionKind.Free, null, 0, [list], IrType.I32,
        [
            Set(list, new IrExpression.ProviderData(token)),
            If(Ne(Length(Get(list)), Num(expected.Length)), Return(I32(99))),
            .. expected.Select((value, index) => If(Ne(At(Get(list), Num(index)), Text(value)), Return(I32(index + 1)))),
            Return(I32(0)),
        ]);
        var state = new IrClass("State", null, [], []);
        var init = new IrFunction("<init>", IrFunctionKind.Free, null, 0, [], IrType.Void,
            [Do(Intrinsic(IntrinsicId.ModuleStatePublish, IrType.Of(2), new IrExpression.InitializeObject(2, []))),
                new IrStatement.Return(null)]);
        var serve = entry with { Name = "serve", Namespace = ["@scope/api/serve.ts"] };
        var program = new ExecutableProgram(module, [], [Provider("Zeta", 2), Provider("Alpha", 4), state],
            [entry, Constructor(0), Method(0), Constructor(1), Method(1), init, serve], [])
        {
            Origins = [Library("Zeta", 0xbb, "gear.ts"), Library("Alpha", 0xaa, "gear.ts"),
                Library("@scope/api", 1, "tokens.ts", "serve.ts")],
            Tokens = [token],
            Interfaces = [new IrInterface("Part", [new("size", [], IrType.I32)]) { Namespace = scope.Segments }],
            Exports = new IrExports([6], [], [new(0, []), new(1, [])]) { Interfaces = [0], Tokens = [token.Identity] },
            Provisions = [Provides("Zeta"), Provides("Alpha")],
            Initialization = new(5, 2, true, "the host has effects", []),
        };
        return ModuleEmitter.Emit(program);
    }

    // spec: VM-LOAD-020(2), CONTRACT-HOST-004(9)
    [Fact]
    public async Task ProvidersUseSourceKeysAndTheHostCanNameALinkedFile()
    {
        var image = Linked();
        Assert.Empty(image.References);
        Assert.Equal(2, image.Provisions.Length);
        var run = await Toolchain.RunImageAsync(image);
        Assert.True(run.ExitCode == 0, $"provider field {run.ExitCode}: {run.StandardError}");
        using var directory = TestDirectories.Create("host-origins");
        var path = Path.Combine(directory.FullName, "Host.rmod");
        await File.WriteAllBytesAsync(path, ModuleContentDigest.Serialize(image));
        foreach (var name in new[] { "serve.ts.serve", "@scope/api/serve.ts.serve", "serve" })
        {
            var named = await Toolchain.RunAsync(Toolchain.LocateRunTool(), path, "--entry", name);
            Assert.True(named.ExitCode == 0, $"{name}: {named.StandardError}");
        }
    }

    // spec: RMOD-PROVISIONS-001
    [Fact]
    public async Task AForgedProviderCollectionCannotCreateAnObject()
    {
        var fake = new IrExpression.NewArray(IrType.ArrayOf(IrType.String), Num(5), Text(""));
        var create = Intrinsic(IntrinsicId.ProviderCreate, IrType.Object, fake, I32(0));
        var entry = new IrFunction("main", IrFunctionKind.Free, null, 0, [], IrType.I32,
            [Do(create), Return(I32(0))]);
        var image = ModuleEmitter.Emit(new ExecutableProgram(new("ForgedProvider"), [], [], [entry], []));
        var run = await Toolchain.RunImageAsync(image, expectedTrap: "InvalidArray");
        Assert.Contains("expected a VM-issued provider collection", run.StandardError, StringComparison.Ordinal);
    }

    // spec: RMOD-PROVISIONS-001
    [Fact]
    public async Task TheLibraryThatProvidesMustBeInertEvenInALinkedHost()
    {
        var image = Linked();
        var invalid = image with
        {
            Origins = image.Origins.SetItem(0, image.Origins[0] with { Effect = ModuleInitializationEffect.Effectful }),
        };
        Assert.Contains(ModuleVerifier.Verify(invalid).Errors, e => e.Contains("effectful module", StringComparison.Ordinal));
        Assert.False(ModuleVerifier.Verify(image with { Origins = [] }).IsValid);
        var bytes = ModuleContentDigest.Serialize(image);
        Assert.True(RmodV6EnvelopeDecoder.Decode(bytes).TryGetSection(RmodSectionKind.Origins, out var section));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan((int)section.Offset + 12), 1);
        Assert.Throws<InvalidDataException>(() => ModuleReader.Read(bytes));
        using var directory = TestDirectories.Create("host-effects");
        var path = Path.Combine(directory.FullName, "Host.rmod");
        await File.WriteAllBytesAsync(path, bytes);
        var run = await Toolchain.RunAsync(Toolchain.LocateRunTool(), path);
        Assert.NotEqual(0, run.ExitCode);
        Assert.Contains("effectful module", run.StandardError, StringComparison.Ordinal);
    }
}
