using Caldril.Diagnostics;
using Caldril.Modules;
using Caldril.TypeScript.Frontend.Projects;

namespace Caldril.TypeScript.Frontend.Tests;

// Provision tokens whose service is a TypeScript interface:
// no module here is written in Caldril.
public sealed class TypeScriptProvisionTests
{
    private const string Contract = """
        export interface Part { readonly name: string; readonly sizes: readonly number[]; }
        export class Settings { constructor(readonly scale: number) {} }
        export interface IGenerator {
            readonly title: string;
            count: number;
            generate(settings: Settings, note?: string): Part;
            each(visit: (part: Part) => void): void;
        }
        export const Generators: Provision<IGenerator> = Symbol("generators");
        """;

    private const string Plate = """
        import { Generators, type IGenerator, type Part, type Settings } from "Contract/contract.ts";
        export class Plate implements IGenerator {
            readonly title = "plate";
            count = 0;
            constructor(private readonly base: number = 2) {}
            generate(settings: Settings, note?: string): Part {
                this.count++;
                return { name: this.title + (note ?? ""), sizes: [this.base * settings.scale] };
            }
            each(visit: (part: Part) => void): void { visit({ name: "each", sizes: [this.count] }); }
        }
        provide(Generators, Plate);
        """;

    private const string Gear = """
        import * as contract from "Contract/contract.ts";
        interface Described extends contract.IGenerator { describe(): string; }
        abstract class Base implements Described {
            abstract readonly title: string;
            count = 10;
            describe(): string { return this.title; }
            generate(settings: contract.Settings): contract.Part { return { name: this.describe(), sizes: [this.count, settings.scale] }; }
            each(visit: (part: contract.Part) => void): void { for (let i = 0; i < 2; i++) visit({ name: `${i}`, sizes: [] }); }
        }
        export class Gear extends Base { readonly title: string = "gear"; }
        export class BigGear extends Gear { override readonly title: string = "big gear"; }
        export class Unprovided extends BigGear { override readonly title: string = "unprovided"; }
        provide(contract.Generators, Gear);
        provide(contract.Generators, BigGear);
        """;

    private const string Program = """
        import { Generators, Settings, type IGenerator } from "Contract/contract.ts";
        import { Plate } from "Plates/plate.ts";
        import { Gear } from "Gears/gear.ts";
        function use(generator: IGenerator): string {
            const part = generator.generate(new Settings(3), "!");
            generator.count += 1;
            const seen: string[] = [];
            generator.each(p => { seen.push(p.name); });
            return `${generator.title} ${part.name} ${part.sizes.join(",")} ${generator.count} ${seen.join("+")}`;
        }
        const lines: string[] = [];
        for (const provider of providers(Generators)) {
            const made = provider.create();
            lines.push(`${provider.key().typeName()} ${use(made)} ${made instanceof Plate} ${made instanceof Gear}`);
        }
        for (const line of lines.sort()) console.log(line);
        """;

    private static Task<TypeScriptLibrary> Library(string name, string file, string text, params TypeScriptLibrary[] references) =>
        TypeScriptProjects.LibraryAsync(TestLevel.Level3, name, references, (file, text));

    // spec: CMP-TOKEN-002(1), CMP-TOKEN-003(1), CMP-TOKEN-004(2)
    [Fact]
    public async Task ProvidersOfATypeScriptInterfaceAreFoundAndCreated()
    {
        var contract = await Library("Contract", "contract.ts", Contract);
        var plates = await Library("Plates", "plate.ts", Plate, contract);
        var gears = await Library("Gears", "gear.ts", Gear, contract);
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [contract, plates, gears], [("app.ts", Program)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("""
            gear.ts/BigGear big gear big gear 10,3 11 0+1 false true
            gear.ts/Gear gear gear 10,3 11 0+1 false true
            plate.ts/Plate plate plate! 6 2 each true false

            """.ReplaceLineEndings("\n"), run.StandardOutput);
    }

    // One library declares two interfaces, their tokens and one class that provides both.
    // spec: CMP-TOKEN-002(1), CMP-TOKEN-003(1)
    [Fact]
    public async Task ALibraryProvidesItsOwnInterfaces()
    {
        var parts = await Library("Parts", "parts.ts", """
            export interface Named { name(): string; }
            export interface Counted { readonly count: number; }
            export const Names: Provision<Named> = Symbol("names");
            export const Again: Provision<Named> = Symbol("again");
            export const Counts: Provision<Counted> = Symbol("counts");
            export class Both implements Named, Counted { readonly count = 4; name(): string { return "both"; } }
            provide(Names, Both);
            provide(Again, Both);
            provide(Counts, Both);
            """);
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [parts], [("app.ts", """
            import { Names, Again, Counts } from "Parts/parts.ts";
            for (const p of providers(Names)) console.log(p.create().name());
            console.log(providers(Again).count(), providers(Counts).at(0).create().count);
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("both\n1 4\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    // A provider can extend another project's provider or a generic class, and classes that extend it
    // need not be providers.
    // spec: CMP-TOKEN-003(1), VM-LAYOUT-008(2)
    [Fact]
    public async Task ProvidersMixWithOtherBaseClasses()
    {
        var contract = await Library("Contract", "contract.ts", PartContract);
        var first = await Library("First", "first.ts", """
            import { Parts, type Part } from "Contract/contract.ts";
            export class First implements Part { get(value: string): number { return value.length; } readonly size: number = 1; }
            export class Boxed<T> extends First { item: T | null = null; }
            provide(Parts, First);
            """, contract);
        var second = await Library("Second", "second.ts", """
            import { Parts, type Part } from "Contract/contract.ts";
            import { First } from "First/first.ts";
            export class Second extends First { override readonly size: number = 2; }
            export class Listed<T> { items: T[] = []; get(value: T): number { this.items.push(value); return this.items.length; } }
            export class Third extends Listed<string> implements Part { readonly size: number = 3; }
            provide(Parts, Second);
            provide(Parts, Third);
            """, contract, first);
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [contract, first, second], [("app.ts", """
            import { Parts, type Part } from "Contract/contract.ts";
            import { Boxed } from "First/first.ts";
            import { Third } from "Second/second.ts";
            const sizes: string[] = [];
            for (const p of providers(Parts)) { const part = p.create(); sizes.push(`${part.size}:${part.get("abcd")}`); }
            const boxed = new Boxed<number>();
            console.log(sizes.sort().join(" "), boxed.size, new Third().size);
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("1:4 2:4 3:1 1 3\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    // spec: CMP-TOKEN-002(1), CMP-TOKEN-004(2)
    [Theory]
    [InlineData("type Shape = { get(): number }; const Bad: Provision<Shape> = Symbol('bad');", "The type of a token is an interface with at least one member and without type parameters")]
    [InlineData("interface Of<T> { get(): T } const Bad: Provision<Of<number>> = Symbol('bad');", "The type of a token is an interface with at least one member and without type parameters")]
    [InlineData("interface Empty {} const Bad: Provision<Empty> = Symbol('bad');", "The type of a token is an interface with at least one member and without type parameters")]
    [InlineData("class Merged { get(): number { return 1; } } interface Merged { more(): void } const Bad: Provision<Merged> = Symbol('bad');", "Adding 'more' to a class through an interface is not in Caldril at level 3.")]
    [InlineData("const Bad: Provision<Unlisted> = Symbol('bad');", "'Contract' declares no provision token for its interface 'Unlisted'")]
    [InlineData("export class P { get(value: string): number { return 1; } readonly size = 1; } provide(Parts, P);", "must implement 'Part'")]
    [InlineData("export class P implements Twin { get(value: string): number { return 1; } readonly size = 1; } provide(Parts, P);", "must implement 'Part'")]
    [InlineData("export class P implements Part { get(value: string): number { return 1; } } provide(Parts, P);", "TS2420: Class 'P' incorrectly implements interface 'Part'")]
    [InlineData("export class P implements Part { get(value: string): string { return ''; } readonly size = 1; } provide(Parts, P);", "TS2416: Property 'get' in type 'P' is not assignable to the same property in base type 'Part'.")]
    [InlineData("export class P implements Part { get(value: number): number { return 1; } readonly size = 1; } provide(Parts, P);", "TS2416: Property 'get' in type 'P' is not assignable to the same property in base type 'Part'.")]
    [InlineData("export class P implements Part { get(value: string): number { return 1; } readonly size: 1 | undefined; } provide(Parts, P);", "TS2416: Property 'size' in type 'P' is not assignable to the same property in base type 'Part'.")]
    public async Task AClassThatDoesNotConformIsRefused(string source, string message)
    {
        var contract = await Library("Contract", "contract.ts", PartContract);
        var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "Refused", null, [contract.Module],
            ("api.ts", "import { Parts, type Part, type Twin, type Unlisted } from \"Contract/contract.ts\";\n" + source));
        Assert.False(compilation.Succeeded);
        Assert.Contains(message, TypeScriptProjects.Describe(compilation), StringComparison.Ordinal);
        Assert.DoesNotContain("Internal compiler error", TypeScriptProjects.Describe(compilation), StringComparison.Ordinal);
    }

    private const string PartContract = """
        export interface Part { get(value: string): number; readonly size: number; }
        export interface Twin { get(value: string): number; readonly size: number; }
        export interface Unlisted { get(): number; }
        export const Parts: Provision<Part> = Symbol("parts");
        """;

    // A provider object pins the contract against which its witnesses were checked.
    // spec: VM-LOAD-020, RMOD-PROVISIONS-001(1)
    [Theory]
    [InlineData("get(value: string): number; readonly size: number; readonly more: string;")]
    [InlineData("get(value: string): number;")]
    [InlineData("get(value: string): number; size: number;")]
    [InlineData("get(value: number): number; readonly size: number;")]
    [InlineData("get(value: string): number; readonly size?: number;")]
    public async Task AStaleProviderIsRefusedAtLink(string members)
    {
        var contract = await Library("Contract", "contract.ts", PartContract);
        var provider = await Library("Maker", "maker.ts", """
            import { Parts, type Part } from "Contract/contract.ts";
            export class Maker implements Part { get(value: string): number { return value.length; } readonly size = 1; }
            export const ready = 1;
            provide(Parts, Maker);
            """, contract);
        var changed = await Library("Contract", "contract.ts",
            PartContract.Replace("export interface Part { get(value: string): number; readonly size: number; }", $"export interface Part {{ {members} }}", StringComparison.Ordinal));
        // The program names nothing of the contract: only the provider is out of date.
        var program = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [contract.Module, provider.Module],
            ("app.ts", """import { ready } from "Maker/maker.ts"; console.log(ready);"""));
        Assert.True(program.Succeeded, TypeScriptProjects.Describe(program));
        Assert.Empty(program.Image!.References);
        var current = await Toolchain.RunImageAsync(program.Image);
        Assert.Equal("1\n", current.StandardOutput.ReplaceLineEndings("\n"));
        var stale = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [changed.Module, provider.Module],
            ("app.ts", """import { ready } from "Maker/maker.ts"; console.log(ready);"""));
        Assert.False(stale.Succeeded);
        Assert.Null(stale.Image);
        Assert.Contains(stale.Diagnostics.Items, diagnostic => diagnostic.Message.Contains("Conflicting HIL dependency 'Contract'", StringComparison.Ordinal));
    }
}
