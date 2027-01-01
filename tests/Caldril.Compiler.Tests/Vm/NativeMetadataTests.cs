using System.Collections.Immutable;
using System.Buffers;
using Caldril.Bytecode;
using Caldril.Diagnostics;
using Caldril.Modules;
using Caldril.Rmod;

namespace Caldril.Compiler.Tests.Vm;

// Native imports, the types they witness and the interfaces' bases, as a compiled module holds them.
public sealed class NativeMetadataTests
{
    // spec: CMP-NATIVE-003(3), RMOD-NATIVE-002(4)
    [Fact]
    public async Task DerivedNativeInterfaceWithoutCallsStillEmitsItsBases()
    {
        var image = await ReadAsync("native/derived");
        var output = new ArrayBufferWriter<byte>();
        RmodV6Writer.Write(image, output);
        var read = ModuleReader.Read(output.WrittenMemory);
        Assert.Empty(read.Imports.OfType<ModuleImport.Native>());
        Assert.Empty(read.NativeTypes);
        var bases = Assert.Single(read.NativeInterfaceBases);
        Assert.Equal("IDerived", Assert.IsType<ModuleTypeIdentity.Nominal>(read.Types[bases.Interface]).Name);
        Assert.Equal("IBase", Assert.IsType<ModuleTypeIdentity.Nominal>(read.Types[Assert.Single(bases.Bases)]).Name);
    }

    // spec: CMP-NATIVE-003(1), CMP-NATIVE-003(2), CMP-NATIVE-004(2), RMOD-NATIVE-002(1), RMOD-NATIVE-002(2)
    [Fact]
    public async Task NativeTypesWitnessUnexportedRecordsUnionArmsAndSubclasses()
    {
        var image = await ReadAsync("native/witnesses");
        var output = new ArrayBufferWriter<byte>();
        RmodV6Writer.Write(image, output);
        var read = ModuleReader.Read(output.WrittenMemory);

        var witnessed = read.NativeTypes.ToDictionary(
            witness => Assert.IsType<ModuleTypeIdentity.Nominal>(read.Types[witness.Type]).Name,
            witness => string.Join(",", witness.Fields.Select(static field => field.Name)));
        Assert.Equal(
            new Dictionary<string, string>
            {
                ["Circle"] = "radius",
                ["Rect"] = "width,height",
                ["Tagged"] = "tag",
                ["Labelled"] = "tag,label",
            },
            witnessed);
        var version = Assert.Single(read.Imports.OfType<ModuleImport.Native>(), native => native.IsStatic);
        Assert.Equal("IShapes.Version", version.Symbol);
        Assert.Empty(version.ExpectedSignature.Parameters);
        // No grant on the interface or the method: an ambient native.
        Assert.Empty(version.Rights);
        Assert.Empty(read.NativeInterfaceBases);
    }

    // spec: VM-NATIVE-005(3), CMP-NATIVE-001(4), CMP-NATIVE-004(1), RMOD-NATIVE-002(3)
    [Fact]
    public async Task ANativeInterfaceExtendsNativeInterfaces()
    {
        var image = await ReadAsync("native/extends");
        var output = new ArrayBufferWriter<byte>();
        RmodV6Writer.Write(image, output);
        var read = ModuleReader.Read(output.WrittenMemory);

        var natives = read.Imports.OfType<ModuleImport.Native>().ToArray();
        // A base method on a derived receiver binds to the base's symbol.
        var area = Assert.Single(natives, native => native.Symbol == "IShape.Area");
        Assert.Equal("IShape", area.Interface);
        var bases = Assert.Single(read.NativeInterfaceBases);
        Assert.Equal("IBody", Assert.IsType<ModuleTypeIdentity.Nominal>(read.Types[bases.Interface]).Name);
        Assert.Equal(
            ["IShape", "INamed"],
            bases.Bases.Select(type => Assert.IsType<ModuleTypeIdentity.Nominal>(read.Types[type]).Name).ToArray());
    }

    // spec: RMOD-NATIVE-001(3)
    [Fact]
    public async Task AMalformedNativeImportFailsVerification()
    {
        var image = await ReadAsync("native/malformed");
        Assert.True(ModuleVerifier.Verify(image).IsValid);
        var imports = image.Imports.Select(import => import is ModuleImport.Native { IsCreate: false } native
            ? native with { Symbol = "" }
            : import).ToImmutableArray();
        Assert.False(ModuleVerifier.Verify(image with { Imports = imports }).IsValid);
        imports = image.Imports.Select(import => import is ModuleImport.Native native
            ? native with { InterfaceType = new ModuleTypeReference.Array(native.InterfaceType, ModuleNullability.NonNullable) }
            : import).ToImmutableArray();
        Assert.False(ModuleVerifier.Verify(image with { Imports = imports }).IsValid);
    }

    private static async Task<ModuleImage> ReadAsync(string program)
    {
        using var directory = new VmProgram.TemporaryDirectory();
        return ModuleReader.Read(await File.ReadAllBytesAsync(VmProgram.Publish(program, directory.Path)));
    }
}
