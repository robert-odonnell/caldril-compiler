using System.Buffers.Binary;
using Caldril.TypeScript.Frontend.Hil;

namespace Caldril.TypeScript.Frontend.Tests;

// spec: CMP-DRIVER-008(5). One object version covers declarations and code.
public sealed class TypeRulesTests
{
    private const string App = """
        import { Cat, type Pet, name } from "Parts/pets.ts";
        class Kitten extends Cat { override speak(): string { return "mew"; } }
        const p: Pet = new Kitten();
        console.log(name(p));
        """;

    private static (string, string) File(string path, string text) => (path, text);

    private static Task<TypeScriptLibrary> PartsAsync() => TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Parts", [], File("pets.ts", """
        export class Pet { speak(): string { return "..."; } }
        export class Cat extends Pet { override speak(): string { return "meow"; } }
        export function name(p: Pet): string { return p.speak(); }
        """));

    [Fact]
    public async Task AnObjectStatesItsFormatAndOnlyItsOwnSourceScopes()
    {
        var parts = await PartsAsync();
        Assert.Equal("pets.ts", Assert.Single(parts.Module.Declarations).Path);
        Assert.Equal(HilObject.Version, BinaryPrimitives.ReadInt32LittleEndian(parts.Module.Bytes.Span[4..]));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [parts], [File("app.ts", App)]);
        Assert.Equal("mew\n", run.StandardOutput);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WrongVersionsAndDamagedObjectsAreRefused(bool runtime)
    {
        var library = runtime ? await Toolchain.RuntimeLibraryAsync() : (await PartsAsync()).Module;
        var bytes = library.Bytes.ToArray();
        bytes[^33] ^= 1;
        Assert.Contains("Damaged", Assert.Throws<InvalidDataException>(() =>
            Frontend.TypeScriptLibrary.Read(bytes)).Message, StringComparison.Ordinal);
        bytes[^33] ^= 1;
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), HilObject.Version + 1);
        Assert.Contains("version", Assert.Throws<InvalidDataException>(() =>
            Frontend.TypeScriptLibrary.Read(bytes)).Message, StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => Frontend.TypeScriptLibrary.Read(library.Bytes[..^1]));
    }

    // The reserved scope is a compiler record, not a file an importer names.
    // spec: RMOD-SECTIONS-009(1)
    [Fact]
    public async Task AnImporterCannotNameTheReservedScope()
    {
        var parts = await PartsAsync();
        var app = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [parts.Module],
            File("app.ts", "import { name } from \"Parts/<caldril:types>\";\nconsole.log(name);"));
        Assert.False(app.Succeeded);
        var refusal = Assert.Single(TypeScriptProjects.Messages(app), static message => message.StartsWith("TS2307", StringComparison.Ordinal));
        Assert.StartsWith("TS2307: Cannot find module 'Parts/<caldril:types>'", refusal, StringComparison.Ordinal);
    }

    // spec: CMP-OWNERSHIP-002(1)
    [Fact]
    public async Task ALibraryFileWhosePathBeginsWithAnAngleBracketIsRefused()
    {
        var lib = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "Units", null, [], File("<x>.ts", "export const unit: string = \"m\";"));
        Assert.False(lib.Succeeded);
        Assert.Contains(TypeScriptProjects.Messages(lib), static message => message.Contains("A library's file path cannot begin with '<': '<x>.ts'", StringComparison.Ordinal));
    }

    // spec: CMP-OWNERSHIP-001(2)
    [Fact]
    public async Task TheObjectDeclaresClassesNamedByExports()
    {
        var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "Parts", null, [], File("part.ts", """
            export class Entry { constructor(readonly name: string) {} }
            export function make(): Entry { return new Entry("a"); }
            export async function later(): Promise<number> { return 1; }
            """));
        Assert.True(compilation.Succeeded, TypeScriptProjects.Describe(compilation));
        var declarations = Assert.Single(compilation.Library!.Declarations).Text;
        Assert.Contains("class Entry", declarations, StringComparison.Ordinal);
        Assert.Contains("function make(): Entry", declarations, StringComparison.Ordinal);
    }

    // spec: CMP-OWNERSHIP-002(3)
    [Fact]
    public async Task AConstructorValueCrossesTheProjectBoundary()
    {
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], File("api.ts", """
            export class Factory { constructor(public size: number) {} }
            export class Api {
                make(): typeof Factory { return Factory; }
                pass(f: <T>(x: T) => T): void {}
                view(m: ReadonlyMap<string, number>, s: ReadonlySet<string>): void {}
            }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [lib], [File("app.ts", """
            import { Api } from "Lib/api.ts";
            const Maker = new Api().make();
            console.log(new Maker(7).size);
            """)]);
        Assert.True(run.StandardError.Length == 0, run.StandardError);
        Assert.Equal("7\n", run.StandardOutput);
    }

    // spec: CMP-SOURCE-009(6)
    [Fact]
    public async Task MembersTheCompilerMakesGiveNoWarning()
    {
        var library = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "Lib", null, [], File("api.ts", """
            export class Sizes {
                static count: number = Sizes.first();
                #hidden: number = 1;
                readonly bore: number = this.size(8);
                optional?: number;
                accessor width: number = 2;
                constructor(readonly depth: number = 3) {}
                static first(): number { return 1; }
                protected size(n: number): number { return n + this.#hidden; }
                get area(): number { return this.width * this.depth; }
                set area(value: number) { this.width = value; }
                async load(): Promise<number> { return this.bore; }
                scale(by: number = 2): number { return this.bore * by; }
            }
            export abstract class Shape { abstract make(): Shape; abstract readonly name: string; }
            export class Round extends Shape {
                readonly name: string = this.label();
                make(): Round { return new Round(); }
                private label(): string { return "round"; }
            }
            export function twice(value: number): number { return value * 2; }
            export const keep: (value: number) => number = twice;
            export function pick(value: number): number;
            export function pick(value: string): string;
            export function pick(value: number | string): number | string { return value; }
            """));
        Assert.True(library.Succeeded, TypeScriptProjects.Describe(library));
        Assert.True(library.Diagnostics.Items.IsEmpty, TypeScriptProjects.Describe(library));
    }
}
