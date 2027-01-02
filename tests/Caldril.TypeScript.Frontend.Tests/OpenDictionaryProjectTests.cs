using Caldril.TypeScript.Frontend.Projects;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class OpenDictionaryProjectTests
{
    // spec: CMP-OWNERSHIP-002(3)
    // Both source spellings publish the same expression and carrier.
    [Theory]
    [InlineData("Record<string, QueryValue>")]
    [InlineData("CatalogueQuery")]
    [InlineData("{ [key: string]: QueryValue }")]
    public async Task CatalogueQueriesKeepValuesAndIterationOrder(string dictionary)
    {
        var libraryText = $$"""
            export class Dim { constructor(readonly mm: number) {} }
            export type QueryValue = string | number | Dim;
            export interface CatalogueQuery { [key: string]: QueryValue }
            export class CatalogueMatch { constructor(readonly text: string) {} }
            export class Catalogue {
                static one(catalogue: string, where: {{dictionary}}, about?: readonly Dim[]): CatalogueMatch {
                    let text = catalogue + ":";
                    for (const [field, given] of Object.entries(where)) {
                        const value = given instanceof Dim ? given.mm : given;
                        text += field + "=" + value + ";";
                    }
                    for (const key of Object.keys(where)) text += key + ",";
                    text += !Object.hasOwn(where, "missing") ? "missing;" : "present;";
                    return new CatalogueMatch(text + (about === undefined ? 0 : about.length));
                }
            }
            """;
        const string client = """
            const x = new Dim(12);
            console.log(Catalogue.one("sample.bearings.standard", { bore: x, type: "deep groove ball", width: 10 }).text);
            """;
        const string expected = "sample.bearings.standard:bore=12;type=deep groove ball;width=10;bore,type,width,missing;0\n";
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Parts", [], ("lib.ts", libraryText));

        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [lib], [("app.ts", """
            import { Catalogue, Dim } from "Parts/lib.ts";
            """ + "\n" + client)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal(expected, run.StandardOutput);

        var sameProject = await TypeScriptProjects.RunAsync(TestLevel.Level3, [], [("app.ts", libraryText + "\n" + client)]);
        Assert.Equal("", sameProject.StandardError);
        Assert.Equal(expected, sameProject.StandardOutput);
    }

    // spec: CMP-OWNERSHIP-002(3)
    [Fact]
    public async Task ARecordResultAndExportedFieldsCrossProjects()
    {
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], ("lib.ts", """
            export class Counts { counts: Record<string, number> = { right: 2, left: 3 }; }
            export interface View { counts: Record<string, number> }
            export function view(): View { return { counts: { first: 4, second: 5 } }; }
            export function make(): Record<string, number> { return { up: 6, down: 7 }; }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [lib], [("app.ts", """
            import { Counts, view, make } from "Lib/lib.ts";
            for (const source of [new Counts().counts, view().counts, make()]) {
                for (const [key, value] of Object.entries(source)) console.log(key, value);
            }
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("right 2\nleft 3\nfirst 4\nsecond 5\nup 6\ndown 7\n", run.StandardOutput);
    }

    [Fact]
    public async Task ReadonlyAndPatternDictionariesCrossProjects()
    {
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], ("lib.ts", """
            export type Prices = { readonly [name: string]: number };
            export type Both = { [key: `n-${string}`]: number; [key: `s-${string}`]: string };
            export function total(p: Prices): number { return Object.values(p).reduce((a, b) => a + b, 0); }
            export function both(): Both { return { "s-a": "one", "n-a": 1 }; }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [lib], [("app.ts", """
            import { total, both } from "Lib/lib.ts";
            const table: Record<string, number> = { b: 1, a: 2 };
            const price = total(table);
            const made = both();
            made["n-b"] = made["n-a"] + 1;
            console.log(price, made["s-a"].length, made["n-b"], Object.keys(made).join());
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("3 3 2 s-a,n-a,n-b\n", run.StandardOutput);
    }

    // The declarations carry the dictionary's value type, so TypeScript refuses a wrong literal value.
    [Theory]
    [InlineData("Record<string, number>")]
    [InlineData("Query")]
    public async Task LiteralValuesMustMatchTheLibraryValueType(string dictionary)
    {
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], ("lib.ts", $$"""
            export interface Query { [key: string]: number }
            export function take(query: {{dictionary}}): void {}
            """));
        var rejected = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [lib.Module], ("app.ts", """
            import { take } from "Lib/lib.ts";
            take({ value: false });
            """));
        Assert.False(rejected.Succeeded);
        Assert.Contains("TS2322", TypeScriptProjects.Describe(rejected));
    }

    // Named and computed accesses use the same ordered entries.
    [Theory]
    [InlineData("interface Counts { size: number; [key: string]: number }", "Counts")]
    [InlineData("", "{ size: number; [key: string]: number }")]
    [InlineData("type Counts = { [key: string]: number }", "Counts")]
    [InlineData("interface Base<T> { [key: string]: T } interface Counts extends Base<number> { size: number }", "Counts")]
    public async Task NamedAndComputedAccessShareEntries(string declaration, string type)
    {
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [], [("app.ts", $$"""
            {{declaration}}
            function replace(d: {{type}}, key: string): void { d[key] = 5; }
            const counts: {{type}} = { extra: 1, size: 2 };
            replace(counts, "size");
            console.log(counts.size, counts["size"], !Object.hasOwn(counts, "missing"));
            counts.size = 7;
            for (const [key, value] of Object.entries(counts)) console.log(key, value);
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("5 5 true\nextra 1\nsize 7\n", run.StandardOutput);
    }

    // The checker still requires named properties at construction.
    [Theory]
    [InlineData("{ other: 3 }", "size")]
    [InlineData("{ size: 'wrong' }", "'string' is not assignable to type 'number'")]
    public async Task MixedDictionaryRequiresItsDeclaredProperties(string initializer, string message)
    {
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [], ("app.ts",
            $"const counts: {{ [key: string]: number; size: number }} = {initializer};"));
        Assert.False(result.Succeeded);
        Assert.Contains(message, TypeScriptProjects.Describe(result));
    }

    [Theory]
    [InlineData("{ readonly [key: string]: number }")]
    [InlineData("{ readonly [key: string]: number; size: 1 }")]
    [InlineData("{ [key: string]: number | undefined; size?: number }")]
    [InlineData("{ [key: `id-${string}`]: number }")]
    [InlineData("{ [key: string]: number; [key: `id-${string}`]: number }")]
    public async Task AnIndexSignatureOfTheProfileIsADictionary(string type)
    {
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [], ("app.ts",
            $"function take(d: {type}): number {{ return Object.keys(d).length; }}"));
        Assert.True(result.Succeeded, TypeScriptProjects.Describe(result));
    }

    [Theory]
    [InlineData("{ [key: number]: number }")]
    [InlineData("{ [key: symbol]: number }")]
    [InlineData("{ [key: string]: () => number; size(): number }")]
    [InlineData("{ [key: string]: number; (): number }")]
    [InlineData("{ [key: string]: number; new(): object }")]
    [InlineData("{ [key: string]: number; readonly size: number }")]
    [InlineData("{ [key: string]: number; size: 1 }")]
    public async Task AnIndexSignatureAloneDoesNotWriteAProperty(string type)
    {
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [], ("app.ts",
            $"function take(d: {type}): void {{}}"));
        Assert.True(result.Succeeded, TypeScriptProjects.Describe(result));
        Assert.NotNull(result.Image);
    }

    // CMP-HIL-006(15)
    [Theory]
    [InlineData("{ [key: string]: number; readonly size: number }")]
    [InlineData("{ [key: string]: number; size: 1 }")]
    public async Task AComputedWriteMustRespectEveryReachableProperty(string type)
    {
        var source = $"function take(d: {type}, key: string): void {{ d[key] = 2; }}";
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Null(result.Image);
        var diagnostic = Assert.Single(result.Diagnostics.Items);
        Assert.Equal("d[key]", source[diagnostic.Span.Start..diagnostic.Span.End]);
        Assert.Equal("Writing by a key that can select the protected member 'size' is not in Caldril at level 3. " +
            "Use a known writable key and a value allowed by that member, or store the dictionary separately.", diagnostic.Message);
    }

    [Theory]
    [InlineData("const d: Record<string, number> = {}; d[0] = 1;")]
    [InlineData("const d: Record<string, number> = { 0: 1 };")]
    public async Task NumericKeysNameTheStringEntry(string source)
    {
        var run = await Toolchain.RunLevel4Async(source + " console.log(d['0'] ?? 9);");
        Assert.Equal((0, "1\n"), (run.ExitCode, run.StandardOutput));
    }

    [Theory]
    [InlineData("const d: Record<string, number> = {}; console.log(d[0]);",
        "An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.")]
    [InlineData("const d: Record<string, number> = {}; delete d[0];",
        "Deleting a property with `delete` is not in Caldril at level 4. Use a Map with delete or assign undefined to an optional slot.")]
    [InlineData("const key = Symbol(); const d: Record<string, number> = {}; console.log(d[key]);",
        "TS2538: Type 'unique symbol' cannot be used as an index type.")]
    public async Task UnsafeDictionaryOperationsAreRefused(string source, string message)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        Assert.True(Assert.Single(result.Diagnostics.Items).Matches(message));
    }

    // A dictionary literal stores data.
    [Fact]
    public async Task DictionaryLiteralCannotDeclareAMethod()
    {
        var result = await Toolchain.CompileAsync("const d: Record<string, () => number> = { size() { return 1; } };");
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Message ==
            "A dictionary holds only its entries, so its type declares no methods and cannot be called. Declare a class with these methods and a field for the dictionary.");
    }

    // A type annotation cannot manufacture required dictionary entries.
    [Theory]
    [InlineData("function asMixed(d: Record<string, number>) { return d as Mixed; } console.log(asMixed({}).size);", "Asserting an object type without a distinguishing tag is not in Caldril at level 3.")]
    [InlineData("function isMixed(d: Record<string, number>): d is Mixed { return true; } const d: Record<string, number> = {}; if (isMixed(d)) console.log(d.size);", "Caldril cannot yet compile checking all members of this object type at run time.")]
    public async Task RequiredKeysNeedEvidence(string declaration, string message)
    {
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [], ("app.ts",
            "interface Mixed { [key: string]: number; size: number } " + declaration));
        Assert.False(result.Succeeded);
        Assert.Contains(message, TypeScriptProjects.Describe(result), StringComparison.Ordinal);
    }
}
