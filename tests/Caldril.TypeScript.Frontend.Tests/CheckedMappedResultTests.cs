namespace Caldril.TypeScript.Frontend.Tests;

public sealed class CheckedMappedResultTests
{
    [Fact]
    public async Task JoinedFieldsKeepTheirTypesAndRightmostValuesAcrossProjects()
    {
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Merge", [], ("lib.ts", """
            export class Layers {
                constructor(readonly first: { label: string; n: number }) {}
                add(next: { n: number; ok: boolean }) { return { ...this.first, ...next }; }
            }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [lib], [("app.ts", """
            import { Layers } from "Merge/lib.ts";
            const merged = new Layers({ label: "first", n: 1 }).add({ n: 4, ok: true });
            console.log(merged.label, merged.n + 1, merged.ok);
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("first 5 true\n", run.StandardOutput);
    }

    [Fact]
    public async Task EachFieldsMethodProducesItsMappedValueInOrder()
    {
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Fields", [], ("lib.ts", """
            export interface Field<T> { read(raw: string): { value: T } }
            export type Fields = { title: Field<string>; count: Field<number> };
            export type Values<S> = { [K in keyof S]: S[K] extends Field<infer T> ? T : never };
            export function get(fields: Fields): Values<Fields> {
                return { title: fields.title.read("title").value, count: fields.count.read("count").value };
            }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [lib], [("app.ts", """
            import { get, type Field } from "Fields/lib.ts";
            const text: Field<string> = { read(raw) { return { value: raw }; } };
            const size: Field<number> = { read(raw) { return { value: raw.length }; } };
            const made = get({ title: text, count: size });
            console.log(Object.keys(made).join(), made.title.toUpperCase(), made.count + 1);
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("title,count TITLE 6\n", run.StandardOutput);
    }

    [Fact]
    public async Task TwoOpenTypesDoNotEstablishAnIntersection()
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, """
            class Layers<A extends object> {
                constructor(readonly first: A) {}
                add<B extends object>(next: B): A & B { return { ...this.first, ...next }; }
            }
            """);
        Assert.Null(result.Image);
        Assert.Equal("Assuming a spread of open types satisfies their intersection is not in Caldril at level 2. Name the combined fields explicitly and resolve overlapping keys.",
            Assert.Single(result.Diagnostics.Items).Message);
    }

    [Fact]
    public async Task EntriesCannotProveAnOpenMappedType()
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, """
            interface Field<T> { read(raw: string): { value: T } }
            type Fields = Record<string, Field<unknown>>;
            type Values<S extends Fields> = { [K in keyof S]: S[K] extends Field<infer T> ? T : never };
            function collect<S extends Fields>(fields: S): Values<S> {
                const values: Record<string, unknown> = {};
                for (const [key, field] of Object.entries(fields)) {
                    const result = field.read(key);
                    values[key] = result.value;
                }
                return values as Values<S>;
            }
            """);
        Assert.Null(result.Image);
        Assert.Equal(Uncheckable, Assert.Single(result.Diagnostics.Items).Message);
    }

    private const string Uncheckable =
        "Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.";

    private const string Result = """
        type States<T> = { [K in keyof T]: "ready" | undefined };
        function make<T extends object>(shape: T): States<T> {
            const out: Record<string, unknown> = {};
        """;

    private const string Finish = """
            return out as States<T>;
        }
        const result = make({ state: 1 });
        console.log(Object.keys(result).join(), result.state);
        """;

    [Fact]
    public async Task ARequiredFieldAllowsExplicitUndefinedWhenDeclared()
    {
        var run = await Toolchain.RunLevel4Async("""
            type States<T> = { [K in keyof T]: "ready" | undefined };
            const result: States<{ state: number }> = { state: undefined };
            console.log(Object.keys(result).join(), result.state);
            """);
        Assert.Equal((0, "state undefined\n"), (run.ExitCode, run.StandardOutput));
    }

    // spec: CMP-HIL-006(9). An open assertion cannot verify the mapped fields at run time.
    [Theory]
    [InlineData("")]
    [InlineData("out['state'] = undefined;")]
    [InlineData("out['state'] = 'late';")]
    [InlineData("out['state'] = 'ready'; out['extra'] = 1;")]
    [InlineData("const alias = out; alias['state'] = 'ready';")]
    public async Task AClaimAboutAnOpenMappedResultCannotBeChecked(string fill)
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, Result + fill + Finish);
        Assert.Null(result.Image);
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal(Caldril.Diagnostics.DiagnosticRefusal.OutOfProfile, error.Refusal);
        Assert.Equal(Uncheckable, error.Message);
    }
}
