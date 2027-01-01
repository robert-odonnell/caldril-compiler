using System.Collections.Immutable;
using Caldril.Compiler.Driver;
using Caldril.Diagnostics;
using Caldril.Modules;
using Caldril.TypeScript.Frontend.Hil;
using Caldril.TypeScript.Frontend.Projects;

namespace Caldril.TypeScript.Frontend.Tests;

// Composition with an interface declared in TypeScript (03-profile.html section 8.6). The refusals
// and warnings at the call are CompositionDiagnosticTests'.
public sealed class TypeScriptCompositionTests
{
    private const string Contract = """
        export interface IGenerator { readonly inputs: readonly string[]; generate(scale?: number): string; }
        export const Generators: Provision<IGenerator> = Symbol("generators");
        /** Builds a generator once for each id.
         *  @composes generator */
        export function compose(id: string, generator: IGenerator, scale?: number): string {
            return `${id}(${generator.inputs.join(",")})=${generator.generate(scale)}`;
        }
        export function build(generator: IGenerator): string { return generator.generate(); }
        """;

    private const string Parts = """
        import { Generators, type IGenerator } from "Contract/contract.ts";
        export class Good implements IGenerator {
            readonly inputs = ["w", "h"];
            generate(scale = 1): string { return "good" + scale; }
        }
        export class Child extends Good { override generate(scale = 1): string { return "child" + scale; } }
        export class Counting implements IGenerator {
            readonly inputs = ["n"];
            private count = 0;
            generate(): string { this.count++; return "counting" + this.count; }
        }
        provide(Generators, Good);
        provide(Generators, Counting);
        """;

    private const string Refused = "The class 'Counting' cannot be given to 'compose': it has the instance field 'count', and only 'inputs' can be read when the program is built.";

    private static Task<TypeScriptLibrary> Library(string name, string file, string text, params TypeScriptLibrary[] references) =>
        TypeScriptProjects.LibraryAsync(TestLevel.Level3, name, references, (file, text));

    private static async Task<(TypeScriptLibrary Contract, TypeScriptLibrary Parts)> Libraries()
    {
        var contract = await Library("Contract", "contract.ts", Contract);
        return (contract, await Library("Parts", "parts.ts", Parts, contract));
    }

    [Fact]
    public async Task EligibleGeneratorsComposeAcrossProjects()
    {
        var (contract, parts) = await Libraries();
        // Eligibility is part of HIL. Only source files are exposed to the checker.
        Assert.Equal("parts.ts", Assert.Single(parts.Module.Declarations).Path);
        var graph = HilLink.Create(await Toolchain.RuntimeLibraryAsync(), [contract.Module, parts.Module]);
        var composer = Assert.Single(graph.Libraries.Single(unit => unit.Code.Name == "Contract").Project.Composers);
        Assert.Equal(1, composer.Value.Index);
        Assert.Equal("inputs", composer.Value.ReadProperty);
        var classes = graph.Libraries.Single(unit => unit.Code.Name == "Parts").Project.Eligibility;
        var refused = Assert.Single(classes, pair => pair.Value != null);
        Assert.Equal(composer.Value.Interface, refused.Key.Interface);
        Assert.Equal("Counting", refused.Key.Code.Called);
        Assert.Contains("instance field 'count'", refused.Value, StringComparison.Ordinal);
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [contract, parts], [("app.ts", """
            import { build, compose, Generators, type IGenerator } from "Contract/contract.ts";
            import { Child, Counting, Good } from "Parts/parts.ts";
            class Own implements IGenerator { readonly inputs: readonly string[] = []; generate(): string { return "own"; } }
            console.log(compose("a", new Good()), compose("b", new Child(), 3), compose("c", new Own()));
            console.log(build(new Counting()));
            console.log(providers(Generators).count());
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("a(w,h)=good1 b(w,h)=child3 c()=own\ncounting1\n2\n", run.StandardOutput);
    }

    // RILL0350: the class is known where the call runs.
    [Theory]
    [InlineData("compose('x', new Counting());", Refused)]
    [InlineData("const made = new Counting(); console.log(compose('x', made)); const text = compose('x', made);", Refused)]
    [InlineData("class Own implements IGenerator { readonly inputs: readonly string[] = []; #n = 1; generate(): string { return ''; } } compose('x', new Own());", "The class 'Own' cannot be given to 'compose': it has the instance field '#n'")]
    [InlineData("class Own implements IGenerator { constructor(readonly inputs: readonly string[] = []) {} generate(): string { return ''; } } compose('x', new Own());", "it or a base class has a constructor, and it is made without one")]
    [InlineData("class Own extends Good {} compose('x', new Own());", "one of its base classes comes from another project")]
    [InlineData("class Own { readonly inputs: readonly string[] = []; generate(): string { return ''; } } compose('x', new Own());", "it does not declare that it implements 'IGenerator'")]
    [InlineData("function late(): void { compose('x', { inputs: [], generate() { return ''; } }); } late();", "An object literal cannot be given to 'compose'")]
    [InlineData("class Own<T> implements IGenerator { readonly inputs: readonly string[] = []; generate(): string { return ''; } } compose('x', new Own<string>());", "The generic class 'Own' cannot implement 'IGenerator', which is composed")]
    public async Task AKnownIneligibleClassIsRefused(string source, string message)
    {
        var (contract, parts) = await Libraries();
        var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [contract.Module, parts.Module],
            ("app.ts", "import { compose, type IGenerator } from \"Contract/contract.ts\";\nimport { Counting, Good } from \"Parts/parts.ts\";\n" + source));
        Assert.False(compilation.Succeeded);
        Assert.Contains(message, TypeScriptProjects.Describe(compilation), StringComparison.Ordinal);
        Assert.DoesNotContain("Internal compiler error", TypeScriptProjects.Describe(compilation), StringComparison.Ordinal);
    }

    // RILL0351 for a class of this project, and the run-time check for every class.
    [Theory]
    [InlineData("function late(): string { return compose('x', new Own()); } console.log('start'); late();", "The class 'Own' cannot be given to 'IGenerator': it has the instance field 'n', and only 'inputs' can be read when the program is built.", true)]
    [InlineData("function late(g: IGenerator): string { return compose('x', g); } console.log('start'); late(new Counting());", "The class 'Counting' cannot be given to 'IGenerator': it has the instance field 'count', and only 'inputs' can be read when the program is built.", false)]
    [InlineData("console.log('start'); console.log([new Counting()].map(g => compose('x', g)).length);", "The class 'Counting' cannot be given to 'IGenerator'", false)]
    [InlineData("const g: IGenerator = { inputs: [], generate() { return ''; } }; console.log('start'); compose('x', g);", "class does not implement interface", false)]
    public async Task AnIneligibleGeneratorTrapsAtTheCompositionCall(string source, string message, bool warns)
    {
        var (contract, parts) = await Libraries();
        (string, string)[] files = [("app.ts", """
            import { compose, type IGenerator } from "Contract/contract.ts";
            class Own implements IGenerator { readonly inputs: readonly string[] = []; n = 1; generate(): string { return "own"; } }

            """ + (source.Contains("Counting", StringComparison.Ordinal) ? "import { Counting } from \"Parts/parts.ts\";\n" : "") + source)];
        var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [contract.Module, parts.Module], files);
        Assert.True(compilation.Succeeded, TypeScriptProjects.Describe(compilation));
        Assert.Equal(warns ? 1 : 0, compilation.Diagnostics.Items.Count(static item => item.Code == DiagnosticCode.IneligibleGenerator));
        var run = await Toolchain.RunImageAsync(compilation.Image!, nameof(AnIneligibleGeneratorTrapsAtTheCompositionCall), [], expectedTrap: "TypeMismatch");
        Assert.Equal("start\n", run.StandardOutput);
        Assert.Contains(message, run.StandardError, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/** @composes other */ export function f(g: G): void {}", "takes the name of one parameter, not 'other'")]
    [InlineData("/** @composes g */ export function f(g?: G): void {}", "has to be given in every call")]
    [InlineData("/** @composes g */ export function f(g: { run(): void }): void {}", "its type is one interface without type parameters")]
    [InlineData("/** @composes g */ export function f<T>(g: G): void {}", "without type parameters and without '*'")]
    [InlineData("/** @composes g */ export function f(g: Two): void {}", "'Two' has to have one method")]
    [InlineData("/** @composes g */ export function f(g: Writable): void {}", "'Writable' has to have one method")]
    [InlineData("export class C { /** @composes g */ f(g: G): void {} }", "belongs to a function declaration of a file")]
    [InlineData("import type { Plain } from \"Other/other.ts\"; /** @composes g */ export function f(g: Plain): void {}", "'Other' declares no function with '@composes' for its interface 'Plain'")]
    public async Task AMisplacedTagIsRefused(string source, string message)
    {
        var other = await Library("Other", "other.ts", "export interface Plain { run(): void; } export const Plains: Provision<Plain> = Symbol('plains');");
        var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "Tags", null, [other.Module], ("api.ts", """
            export interface G { run(): void; }
            export interface Two { run(): void; stop(): void; }
            export interface Writable { run(): void; size: number; }

            """ + source));
        Assert.False(compilation.Succeeded);
        Assert.Contains(message, TypeScriptProjects.Describe(compilation), StringComparison.Ordinal);
    }

    // One project holds the interface, the composing function and the generators.
    [Fact]
    public async Task AProgramComposesItsOwnInterface()
    {
        var run = await Toolchain.CompileProjectAndRunAsync("app.ts", [("contract.ts", """
            export interface Maker { make(): number; }
            /** @composes maker */
            export async function add(maker: Maker, n: number): Promise<number> { await Promise.resolve(); return maker.make() + n; }
            """), ("app.ts", """
            import { add, type Maker } from "./contract.ts";
            class Seven implements Maker { make(): number { return 7; } }
            class Odd implements Maker { x = 1; make(): number { return this.x; } }
            console.log(await add(new Seven(), 1));
            const odd: Maker[] = [new Odd()];
            await add(odd[0]!, 1);
            """)], expectedTrap: "TypeMismatch");
        Assert.Equal("8\n", run.StandardOutput);
        Assert.Contains("The class 'Odd' cannot be given to 'Maker': it has the instance field 'x', and 'Maker' has no read property.", run.StandardError, StringComparison.Ordinal);
    }

    // spec: 03-profile.html §4
    // A library's declarations keep the tags that the compiler reads, and no other comment.
    [Fact]
    public async Task ALibraryWritesOnlyTheCompilersTags()
    {
        var library = await Library("Tags", "tags.ts", """
            /** Prose. @deprecated use another
             * @table rows */
            export interface G { run(): void; }
            /**
             * @table rows
             * @composes g
             */
            export function compose(g: G): void { g.run(); }
            """);
        var text = Assert.Single(library.Module.Declarations).Text;
        Assert.Contains("@composes g", text, StringComparison.Ordinal);
        Assert.DoesNotContain("@table", text, StringComparison.Ordinal);
        Assert.DoesNotContain("@deprecated", text, StringComparison.Ordinal);
    }

    // spec: CMP-SOURCE-005(6). Changing eligibility invalidates every
    // object that depended on the old version.
    [Fact]
    public async Task ComposingAnInterfaceChangesItsContract()
    {
        var plain = await Library("Contract", "contract.ts", Contract.Replace("@composes generator", "", StringComparison.Ordinal));
        var composed = await Library("Contract", "contract.ts", Contract);
        Assert.NotEqual(plain.Module.Digest, composed.Module.Digest);
        var parts = await Library("Parts", "parts.ts", Parts, plain);
        var stale = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts",
            [composed.Module, parts.Module], ("app.ts", "export {};"));
        Assert.Contains("Conflicting HIL dependency 'Contract'", TypeScriptProjects.Describe(stale), StringComparison.Ordinal);
    }
}
