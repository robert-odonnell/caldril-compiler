using System.Text;

namespace Caldril.TypeScript.Frontend.Tests;

// A changed declaration cannot be used to type-check against another body.
public sealed class ProjectPositionTests
{
    private static (string, string) File(string path, string text) => (path, text);

    private const string Pets = """
        export class Pet {
            name: string = "Rex";
            get size(): number { return 5; }
            set size(value: number) {}
            weigh(extra: number): number { return 7 + extra; }
            either(): number | string { return 1; }
        }
        export class Cat extends Pet { constructor(readonly lives: number) { super(); } }
        export const limit: number = 3;
        export function call(f: (n: number) => string): string { return f(1); }
        export function first<T>(xs: T[]): T { return xs[0]; }
        export function query(q: Record<string, number>): void {}
        export interface Part { size(): number; }
        export interface Wheel { size(): number; }
        export const Key: Provision<Part> = Symbol("key");
        """;

    // spec: CMP-DRIVER-008(5). Even a same-length change to one
    // character of a parameter, result or member invalidates the object.
    [Theory]
    [InlineData("lives")]
    [InlineData("weigh")]
    [InlineData("either")]
    [InlineData("first")]
    [InlineData("string")]
    public async Task ChangedDeclarationsAreRefusedBeforeUse(string name)
    {
        var parts = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Parts", [], File("pets.ts", Pets));
        var bytes = parts.Module.Bytes.ToArray();
        var position = bytes.AsSpan().IndexOf(Encoding.Unicode.GetBytes(name));
        Assert.True(position > 0, name);
        bytes[position] ^= 1;
        Assert.Throws<InvalidDataException>(() => Frontend.TypeScriptLibrary.Read(bytes));
    }

    // spec: TS-LINK-022(3)
    [Fact]
    public async Task AnExportWithAMappedTypeAtAClosedObjectIsUsedWithoutAWarning()
    {
        var library = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "Lib", null, [], File("api.ts", """
            export interface Options { a: number; b: string; }
            export type Flags<T> = { [K in keyof T]: boolean };
            export class Api { flags(value: Flags<Options>): boolean { return value.a; } }
            """));
        Assert.True(library.Succeeded, TypeScriptProjects.Describe(library));
        Assert.Empty(library.Diagnostics.Items);
        var used = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [library.Library!],
            File("app.ts", """import { Api } from "Lib/api.ts"; new Api().flags({ a: true, b: false });"""));
        Assert.True(used.Succeeded, TypeScriptProjects.Describe(used));
    }
}
