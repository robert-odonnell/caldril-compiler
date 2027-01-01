namespace Caldril.TypeScript.Frontend.Tests;

// Computed member names.
public sealed class ComputedMemberKeyTests
{
    [Fact]
    public async Task ConstantNamesShareLayoutAndDispatch()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const field = "unit-price";
            const count = "count";
            enum Keys { Method = "total", Label = "label" }
            class Base {
                [field] = 4;
                [Keys.Method](): number { return this["unit-price"]; }
                static [count] = 2;
            }
            class Derived extends Base {
                override ["total"](): number { return super.total() + Base["count"]; }
                get [Keys.Label](): number { return this.total(); }
                set label(v: number) { this["unit-price"] = v; }
            }
            const d: Base = new Derived();
            const changed = new Derived();
            changed.label = 9;
            console.log(d.total(), changed.label);
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("6 11\n", run.StandardOutput);
    }

    [Fact]
    public async Task ObjectKeysSelectTheCheckedProperties()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            enum NumberKey { Index = 0x10 }
            const key = "read-me";
            const o = { [NumberKey.Index]: 3, [key](): number { return 5; } };
            console.log(o[16], o["read-me"]());
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("3 5\n", run.StandardOutput);
    }

    [Fact]
    public async Task SpreadOverridesInSourceOrder()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const key = "score" as const;
            function mark(n: number): number { console.log(n); return n; }
            const source = { [key]: mark(1) };
            const result = { ...source, [key]: mark(2), next: mark(3) };
            console.log(source.score, result.score, result.next);
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("1\n2\n3\n1 2 3\n", run.StandardOutput);
    }

    [Fact]
    public async Task LibraryExportsTheResolvedName()
    {
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Rows", [], ("row.ts", """
            const field = "value";
            const method = "read";
            export class Row {
                [field] = 7;
                static [method](r: Row): number { return r.value; }
            }
            export class Numeric { [16] = 3; }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [lib], [("app.ts", """
            import { Row, Numeric } from "Rows/row.ts";
            const row = new Row();
            const k: keyof Numeric = 16;
            console.log(Row.read(row), new Numeric()[k]);
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("7 3\n", run.StandardOutput);
    }

    [Fact]
    public async Task FiniteRecordChecksItsKeyBeforeTheValue()
    {
        // Finite Record construction.
        var run = await Toolchain.CompileAndRunAsync("""
            function key(): "x" { console.log("key"); return "x"; }
            function value(): number { console.log("value"); return 7; }
            const r: Record<"x", number> = { [key()]: value() };
            console.log(r.x);
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("key\nvalue\n7\n", run.StandardOutput);
    }

    [Fact]
    public async Task NegativeNumericNameStaysNumericAtExport()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Rows", [], ("row.ts", "export class Row { [-1] = 1; }"));
        var importer = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [library.Module], ("app.ts", """
            import { Row } from "Rows/row.ts";
            function exact(key: keyof Row): -1 { return key; }
            console.log(new Row()[exact(-1)]);
            """));
        Assert.True(importer.Succeeded, TypeScriptProjects.Describe(importer));
    }

    [Fact]
    public async Task NonFiniteNumericNameCannotBeExported()
    {
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "Rows", null, [],
            ("row.ts", "export class Row { [1e999] = 1; }"));
        Assert.Contains(result.Diagnostics.Items, static d => d.Rule == "published-numeric-member-key");
    }

    [Fact]
    public async Task AClassKeyCannotReadALaterConstant()
    {
        var diagnostics = await CompileDiagnostics.CheckAsync("class C { [later]() {} } const later = 'x';");
        Assert.Contains(diagnostics.Items, d => d.Rule == "computed-key-before-initialization");
    }

    [Theory]
    [InlineData("function key(): 'x' { console.log('key'); return 'x'; } class C { [key()]() {} } new C(); new C();", "key")]
    [InlineData("class C { ['constructor']() { return 4; } } console.log(new C()['constructor']());", "4")]
    [InlineData("let k: 'x' = 'x'; const o = { [k]: 1 }; console.log(o.x);", "1")]
    [InlineData("function f(k: number) { return { [k]: 2 }; } console.log(f(5)[5] ?? 0);", "2")]
    [InlineData("class C { ['get:x']() { return 5; } } console.log(new C()['get:x']());", "5")]
    [InlineData("const o = { [' ']: 1 }; console.log(o[' ']);", "1")]
    public async Task ComputedNamesAreEvaluatedAndUsed(string source, string expected)
    {
        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }
}
