using Caldril.Modules;
using Caldril.TypeScript.Frontend.Projects;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed partial class NativeLibraryTests
{
    private static Task<TypeScriptLibrary> HostObject(string name, string value, string grant = "read") =>
        TypeScriptProjects.LibraryAsync(TestLevel.Level3, name, [], ("api.ts", $$"""
            /** @library storage
             * @grants {{grant}} */
            export declare const Host: { take(value: {{value}}): void; unused(): void; };
            export function send(value: {{value}}): void { Host.take(value); }
            """));

    // The only calls are in unselected functions of separately published objects.
    // The host still needs one registration and the result is self-contained.
    [Fact]
    public async Task SeparateObjectsShareOneCompatibleNativeImport()
    {
        var a = await HostObject("First", "number");
        var b = await HostObject("Second", "number");
        var app = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "main.ts", [a.Module, b.Module],
            ("main.ts", "console.log('ready');"));
        Assert.True(app.Succeeded, TypeScriptProjects.Describe(app));
        Assert.Empty(app.Image!.References);
        var import = Assert.Single(app.Image.Imports.OfType<ModuleImport.Native>());
        Assert.Equal(("storage", "Host.take", true), (import.Library, import.Symbol, import.IsStatic));
        Assert.Equal(["read"], import.Rights);
    }

    [Fact]
    public async Task ImplicitCopiesInAnUnusedFunctionAreAlsoLoadObligations()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Storage", [], ("api.ts", """
            /** @library storage */
            export type Counts = ReadonlyMap<string, number>;
            /** @library storage */
            export interface Numbers { readonly [name: string]: number; }
            /** @library storage */
            export declare const Numbers: { fromEntries(entries: readonly (readonly [string, number])[]): Numbers; };
            /** @library storage */
            export declare const Host: { sum(values: Numbers): number; };
            export function unused(values: Record<string, number>, counts: Counts): number {
                return Host.sum(values) + [...counts].length;
            }
            """));
        var app = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [library.Module], ("app.ts", ""));
        Assert.True(app.Succeeded, TypeScriptProjects.Describe(app));
        Assert.Equal(["Counts.get", "Counts.keys", "Host.sum", "Numbers.fromEntries"],
            app.Image!.Imports.OfType<ModuleImport.Native>().Select(i => i.Symbol).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("""
        /** @library storage
         * @grants read */
        export interface Host { take(value: number): void; }
        export function receive(host: Host): void { host.take(1); }
        """)]
    [InlineData("""
        /** @library storage
         * @version 2 */
        export declare const Counter: { increment(): void; };
        export function count(): void { Counter.increment(); }
        """)]
    public async Task AHostRegistrationHasOneVersionAndOneReceiverConvention(string source)
    {
        var a = await HostObject("First", "number");
        var b = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Second", [], ("other.ts", source));
        var app = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "main.ts", [a.Module, b.Module],
            ("main.ts", ""));
        Assert.False(app.Succeeded);
        Assert.Null(app.Image);
        Assert.Contains(app.Diagnostics.Items, d => d.Message.Contains("NativeSignatureMismatch", StringComparison.Ordinal) &&
            d.Message.Contains("storage", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("string", "read")]
    [InlineData("number", "write")]
    public async Task ConflictingNativeImportsFailAtLink(string value, string grant)
    {
        var a = await HostObject("First", "number");
        var b = await HostObject("Second", value, grant);
        var app = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "main.ts", [a.Module, b.Module],
            ("main.ts", "console.log('ready');"));
        Assert.False(app.Succeeded);
        Assert.Null(app.Image);
        Assert.Contains(app.Diagnostics.Items, d => d.Message.Contains("NativeSignatureMismatch", StringComparison.Ordinal) &&
            d.Message.Contains("Host.take", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AHandleRequiresAnInterfaceOwner(bool useStatics)
    {
        var library = await HostObject("First", "number");
        var altered = await LibraryObjects.ChangeAsync(library.Module, unit =>
        {
            var owner = Assert.Single(unit.Project.LocalNatives.Values);
            var id = useStatics ? owner.Id : new NativeName("Other/api.ts", "Handle");
            owner.Members["unused"] = owner.Members["unused"] with { Result = NativeValue.Handle(id) };
        });
        var app = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "main.ts", [altered], ("main.ts", ""));
        Assert.False(app.Succeeded);
        Assert.Null(app.Image);
        Assert.Contains(app.Diagnostics.Items, d => d.Message.Contains("Invalid HIL object", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeOwnerAndMapContractsAreValidatedBeforeUse(bool cycle)
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Store", [], ("api.ts", """
            /** @library storage */
            export interface Parent { name(): string; }
            /** @library storage */
            export interface Child extends Parent { count(): number; }
            /** @library storage */
            export type Counts = ReadonlyMap<string, number>;
            """));
        var altered = await LibraryObjects.ChangeAsync(library.Module, unit =>
        {
            var declarations = unit.Project.LocalNatives;
            if (cycle)
            {
                var parent = declarations.Values.Single(d => d.Id.Name == "Parent");
                var child = declarations.Values.Single(d => d.Id.Name == "Child");
                declarations[parent.Id] = parent with { Bases = [child.Id] };
            }
            else
            {
                var map = declarations.Values.Single(d => d.Id.Name == "Counts");
                map.Members["size"] = map.Members["size"] with { Result = new(NativeKind.Boolean) };
            }
        });
        var app = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "main.ts", [altered], ("main.ts", ""));
        Assert.False(app.Succeeded);
        Assert.Null(app.Image);
        Assert.Contains(app.Diagnostics.Items, d => d.Message.Contains("Invalid HIL object", StringComparison.Ordinal));
    }
}
