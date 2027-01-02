using Caldril.TypeScript.Frontend.Projects;

namespace Caldril.TypeScript.Frontend.Tests;

// Readonly<Record<string, T>> is an ordinary dictionary that is not written through that type.
public sealed class ReadonlyDictionaryTests
{
    [Fact]
    public async Task AReadonlyDictionaryIsReadAsADictionary()
    {
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [], [("app.ts", """
            type Counts = Readonly<Record<string, number>>;
            interface Open { [key: string]: number }
            interface Holder { readonly counts: Counts; more?: Readonly<Record<string, string[]>>; open: Readonly<Open> }
            function total(counts: Counts): number {
                let sum = 0;
                for (const [, value] of Object.entries(counts)) sum += value;
                return sum + (Object.hasOwn(counts, "b") ? counts["b"] : 100);
            }
            const written: Record<string, number> = { a: 1, b: 2 };
            const holder: Holder = { counts: written, more: { x: ["y"] }, open: { o: 7 } };
            written["c"] = 3;
            console.log(total(holder.counts), total({}), total({ z: 5 }), Object.keys(holder.counts).join());
            console.log(holder.more?.["x"]?.[0] ?? "-", Object.hasOwn(holder.counts, "none"), holder.open["o"]);
            console.log(JSON.stringify(holder.counts));
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("8 100 105 a,b,c\ny false 7\n{\"a\":1,\"b\":2,\"c\":3}\n", run.StandardOutput);
    }

    [Theory]
    [InlineData("function f(d: Readonly<Record<string, number>>) { d['a'] = 1; }", "only permits reading")]
    [InlineData("function f(d: Readonly<Record<string, number>>) { d.a = 1; }", "only permits reading")]
    [InlineData("function f(d: Readonly<Record<string, number>>) { delete d['a']; }", "only permits reading")]
    [InlineData("declare const n: Record<string, number>; const d: Readonly<Record<string, string>> = n;", "not assignable")]
    [InlineData("function f(d: Readonly<Record<'a', number>>) { d.a = 1; }", "read-only")]
    public async Task ItIsNotWritten(string source, string message)
    {
        var diagnostics = await CompileDiagnostics.CheckAsync(source);
        Assert.Contains(diagnostics.Items, d => d.Message.Contains(message, StringComparison.Ordinal));
    }

    // spec: CMP-HIL-006(12)
    [Fact]
    public async Task AReadonlyDictionaryCanWidenItsValues()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            function f(n: Record<string, number>): Readonly<Record<string, number | string>> { return n; }
            const n: Record<string, number> = { a: 1 };
            const d = f(n);
            n["a"] = 2;
            console.log(d["a"]);
            """);
        Assert.Equal(("", "2\n"), (run.StandardError, run.StandardOutput));
    }

    [Fact]
    public async Task AReadonlyDictionaryCrossesProjects()
    {
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], ("lib.ts", """
            export function make(): Readonly<Record<string, number>> { return { up: 6 }; }
            export function total(counts: Readonly<Record<string, number>>): number { return counts["up"]; }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [lib], [("app.ts", """import { make, total } from "Lib/lib.ts"; console.log(total(make()), make()["up"], total({ up: 2 }));""")]);
        Assert.Equal(("", "6 6 2\n"), (run.StandardError, run.StandardOutput));
        var written = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "App", "app.ts", [lib.Module], ("app.ts", """import { make } from "Lib/lib.ts"; make()["up"] = 1;"""));
        Assert.Contains("only permits reading", TypeScriptProjects.Describe(written), StringComparison.Ordinal);
    }
}
