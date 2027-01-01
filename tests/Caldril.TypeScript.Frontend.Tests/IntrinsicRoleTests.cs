using Caldril.Modules;
using Caldril.TypeScript.Frontend.Hil;
using ObjectLibrary = Caldril.TypeScript.Frontend.TypeScriptLibrary;

namespace Caldril.TypeScript.Frontend.Tests;

// The compiler and the VM find a type by the role its declaration states, whatever module declares it.
public sealed class IntrinsicRoleTests
{
    // spec: INTRINSIC-013(1), VM-LOAD-009(6)
    [Fact]
    public async Task ATypeScriptClassStatesAByteStorageRole()
    {
        var library = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "Views", null, [], ("views.ts", """
            /** The bytes of a page.
             * @intrinsic role(Uint8Array) */
            export class Page {}
            export class Plain {}
            """));
        Assert.True(library.Succeeded, TypeScriptProjects.Describe(library));
        var graph = HilLink.Create(await Toolchain.RuntimeLibraryAsync(), [ObjectLibrary.Read(library.Library!.Bytes)]);
        var roles = graph.Libraries.Single(unit => unit.Code.Name == "Views").Project.IntrinsicRoles;
        Assert.Equal(ExportedIntrinsicTypeRole.Uint8Array, roles[("Views/views.ts", "Page")]);
        Assert.Equal(ExportedIntrinsicTypeRole.Ordinary, roles.GetValueOrDefault(("Views/views.ts", "Plain")));
    }

    // spec: VM-LOAD-009(6)
    [Theory]
    [InlineData("role(Uint8Array)", "class Wrong { length = 0; }", "requires a class with no members")]
    [InlineData("role(Uint8Array)", "class Wrong<T> {}", "requires a class with no members")]
    [InlineData("role(Task)", "class Wrong {}", "is not a role a TypeScript class can declare")]
    [InlineData("role(Page)", "class Wrong {}", "is not a role a TypeScript class can declare")]
    [InlineData("role(Capability)", "class Wrong<T> {}", "is not a role a TypeScript class can declare")]
    [InlineData("role(Map)", "interface Wrong<T> {}", "is not a role a TypeScript interface can declare")]
    [InlineData("role(Token)", "interface Wrong<T> {}", "is not a role a TypeScript interface can declare")]
    [InlineData("role(Capability)", "interface Wrong<T> { a: T; }", "requires an interface with one type parameter")]
    [InlineData("role(Map)", "class Wrong<K, V> { size = 0; }", "role Map requires")]
    [InlineData("role(Providers)", "class Wrong<T> { constructor(readonly data: string[]) {} }", "role Providers requires")]
    public async Task ATypeScriptClassWithoutItsRolesShapeIsRefused(string tag, string declaration, string message)
    {
        var library = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "Views", null, [], ("views.ts", $"/** @intrinsic {tag} */\nexport {declaration}"));
        Assert.False(library.Succeeded);
        Assert.Contains(library.Diagnostics.Items, diagnostic => diagnostic.Message.Contains(message, StringComparison.Ordinal));
    }

    // spec: VM-LOAD-009(6)
    [Fact]
    public async Task AModuleGivesARoleToOneExportedType()
    {
        var two = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "Two", null, [], ("two.ts",
            "/** @intrinsic role(Capability) */\nexport interface One<T> {}\n/** @intrinsic role(Capability) */\nexport interface Other<T> {}"));
        Assert.Contains("'One' already has the role Capability", TypeScriptProjects.Describe(two), StringComparison.Ordinal);
        var hidden = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "Hidden", null, [], ("hidden.ts", "/** @intrinsic role(Uint8Array) */\nclass Page {}\nexport const page = 1;"));
        Assert.Contains("The role Uint8Array is for an exported declaration", TypeScriptProjects.Describe(hidden), StringComparison.Ordinal);
    }

    // The runtime library states the roles by which the compiler and a host find its types.
    // spec: VM-LOAD-009(6), CONTRACT-NATIVES-004(6)
    [Fact]
    public async Task TheRuntimeLibraryStatesTheRolesOfItsTypes()
    {
        var roles = HilLink.Create(await Toolchain.RuntimeLibraryAsync(), []).Runtime!.Project.IntrinsicRoles
            .ToDictionary(static entry => entry.Value, static entry => entry.Key.Name);
        Assert.Equal("Map", roles[ExportedIntrinsicTypeRole.Map]);
        Assert.DoesNotContain(ExportedIntrinsicTypeRole.Token, roles);
        Assert.Equal("Capability", roles[ExportedIntrinsicTypeRole.Capability]);
        Assert.Equal("Providers", roles[ExportedIntrinsicTypeRole.Providers]);
    }

    // spec: VM-LOAD-009(6)
    [Fact]
    public async Task TheVerifierRefusesARoleItsDeclarationDoesNotSatisfy()
    {
        var shapes = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Shapes", [], ("shapes.ts", "export class Plain { value = 0; }"));
        var runtime = await Toolchain.RuntimeLibraryAsync();
        foreach (var role in Enum.GetValues<ExportedIntrinsicTypeRole>().Where(static role => role >= ExportedIntrinsicTypeRole.TypedResult))
        {
            var claimed = await LibraryObjects.ChangeAsync(shapes.Module, unit => unit.Project.IntrinsicRoles.Add(("Shapes/shapes.ts", "Plain"), role));
            Assert.Throws<InvalidDataException>(() => HilLink.Create(runtime, [claimed]));
        }
    }

    // The project rejects a non-TypeScript reference before resolving the source imports.
    // spec: CMP-SOURCE-005(5)
    [Fact]
    public void AModuleWrittenInRillIsRefusedAsAnObjectFile()
    {
        var path = CaldrilPrograms.PathOf("Shapes");
        Assert.Throws<InvalidDataException>(() => ObjectLibrary.Load(path));
        Assert.Throws<InvalidDataException>(() => ObjectLibrary.Read(File.ReadAllBytes(path)));
    }
}
