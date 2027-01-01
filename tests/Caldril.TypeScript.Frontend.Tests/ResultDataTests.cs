using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ResultDataTests
{
    private const string Emit = """
        function emit(value: JsonValue): void { console.log(JSON.stringify(value)); }

        """;

    private static Task<TypeScriptLibrary> ResultLibraryAsync() => TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Results", [],
        ("result.ts", """
            export class Rule { constructor(public key: string) {} }
            export class NamedRule extends Rule { toString(): string { return this.key; } }
            export function emit(value: JsonValue): void { console.log(JSON.stringify(value)); }
            export function emitUnion(value: JsonValue | Rule): void {}
            export function keys(): string[] { return ["b", "a"]; }
            """));

    [Fact]
    public async Task TypeScriptRejectsALinkedClassAtAJsonStore()
    {
        var library = await ResultLibraryAsync();
        var source = """
            import { Rule, emit } from "Results/result.ts";
            const rule = new Rule("x");
            emit({ rule });
            """;
        var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "App", "app.ts", [library.Module], ("app.ts", source));
        Assert.Null(compilation.Image);
        var error = Assert.Single(compilation.Diagnostics.Items, d => d.IsError);
        Assert.Equal("TS2345", error.ExternalCode);
        Assert.Contains("Argument of type '{ rule: Rule; }' is not assignable to parameter of type 'JsonValue'.", error.Message, StringComparison.Ordinal);
    }

    // spec: CMP-HIL-006(4)
    [Fact]
    public async Task ATypeErrorPrecedesTheLinkedTemplateCheck()
    {
        var library = await ResultLibraryAsync();
        const string template = """
            import { NamedRule, Rule } from "Results/result.ts";
            const rule = new Rule("x");
            const named = new NamedRule("y");
            console.log(`${rule}`, `${named}`);
            """;
        var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "App", "app.ts", [library.Module],
            ("app.ts", template + "\nconst count: number = \"unrelated\";"));
        Assert.Null(compilation.Image);
        Assert.Equal("TS2322", Assert.Single(compilation.Diagnostics.Items, d => d.IsError).ExternalCode);
        var plain = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "App", "app.ts", [library.Module], ("app.ts", template));
        Assert.Null(plain.Image);
        var refusals = plain.Diagnostics.Items.Where(d => d.IsError).ToArray();
        Assert.Equal(["`${rule}`", "`${named}`"], refusals.Select(d => template[d.Span.Start..d.Span.End]));
        Assert.All(refusals, refusal =>
        {
            Assert.Equal(DiagnosticRefusal.OutOfProfile, refusal.Refusal);
            Assert.StartsWith("Implicitly converting an object to text or a number is not in Caldril at level 3.", refusal.Message);
        });
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { NamedRule } from "Results/result.ts";
            console.log(`${new NamedRule("y").toString()}`);
            """)]);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("y\n", run.StandardOutput);
    }

    [Theory]
    [InlineData("rows.push(rec); emit(rows);", """[{"x":1}]""")]
    [InlineData("emit({ rec });", """{"rec":{"x":1}}""")]
    [InlineData("emit(rec);", """{"x":1}""")]
    [InlineData("emitUnion(rec); emit(rec);", """{"x":1}""")]
    public async Task LevelThreeCanReadANarrowDictionaryAsJson(string store, string expected)
    {
        var library = await ResultLibraryAsync();
        var source = """
            import { emit, emitUnion } from "Results/result.ts";
            const rec: Record<string, number> = { x: 1 };
            const rows: JsonValue[] = [];

            """ + store;
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", source)]);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal(expected + "\n", run.StandardOutput);
    }

    [Fact]
    public async Task NestedJsonKeepsTheOriginalDictionaryReadable()
    {
        var library = await ResultLibraryAsync();
        var source = """
            import { emit } from "Results/result.ts";
            const rec: Record<string, number> = { x: 1, y: 2 };
            emit({ rec, original: rec["x"] ?? null });
            """;
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", source)]);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("{\"rec\":{\"x\":1,\"y\":2},\"original\":1}\n", run.StandardOutput);
    }

    [Theory]
    [InlineData("[...ks].sort()", """["a","b"]""")]
    [InlineData("Array.from(new Set(ks))", """["b","a"]""")]
    [InlineData("Array.from(ks.values())", """["b","a"]""")]
    [InlineData("Array.from('ba')", """["b","a"]""")]
    [InlineData("Array.of(...ks).reverse()", """["a","b"]""")]
    [InlineData("ks.map(k => k + k)", """["bb","aa"]""")]
    [InlineData("ks.filter(k => k !== 'b')", """["a"]""")]
    [InlineData("ks.slice(1)", """["a"]""")]
    [InlineData("ks.concat(['c'])", """["b","a","c"]""")]
    [InlineData("[ks, ks].flat()", """["b","a","b","a"]""")]
    [InlineData("ks.flatMap(k => [k, k])", """["b","b","a","a"]""")]
    [InlineData("ks.toSorted()", """["a","b"]""")]
    [InlineData("ks.toReversed()", """["a","b"]""")]
    [InlineData("ks.toSpliced(1, 1, 'c')", """["b","c"]""")]
    [InlineData("ks.with(0, 'c')", """["c","a"]""")]
    [InlineData("'b,a'.split(',')", """["b","a"]""")]
    [InlineData("'b,a'.split(/,/)", """["b","a"]""")]
    [InlineData("Object.keys(rec)", """["b","a"]""")]
    [InlineData("Object.values(rec)", "[2,1]")]
    [InlineData("[...ks].fill('c').copyWithin(0, 1)", """["c","c"]""")]
    [InlineData("[...ks].copyWithin(0, 1)", """["a","a"]""")]
    [InlineData("Object.values(rec).sort((a, b) => a - b)", "[1,2]")]
    [InlineData("new Array<number>(2).fill(0)", "[0,0]")]
    [InlineData("ks.splice(0, 1)", """["b"]""")]
    public async Task FreshLibraryResultsWidenAtTheJsonDestination(string expression, string json)
    {
        var library = await ResultLibraryAsync();
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { emit, keys } from "Results/result.ts";
            const ks = keys();
            const rec: Record<string, number> = { b: 2, a: 1 };

            """ + $"emit({{ result: {expression} }});")]);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal($"{{\"result\":{json}}}\n", run.StandardOutput);
    }

    [Fact]
    public async Task FreshEntriesCanWidenTheOuterArray()
    {
        var library = await ResultLibraryAsync();
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { emit } from "Results/result.ts";
            const rec: Record<string, number> = { b: 2, a: 1 };
            const entries: ([string, number] | string)[] = Object.entries(rec);
            entries.push("extra");
            const first = entries[0];
            if (typeof first !== "string") emit([first[0], first[1], entries.length]);
            """)]);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("[\"b\",2,3]\n", run.StandardOutput);
    }

    [Theory]
    [InlineData("keys()", """["b","a"]""")]
    [InlineData("ks.sort()", """["a","b"]""")]
    [InlineData("ks.reverse()", """["a","b"]""")]
    [InlineData("ks.fill('c')", """["c","c"]""")]
    [InlineData("ks.copyWithin(0, 1)", """["a","a"]""")]
    [InlineData("local()", """["b","a"]""")]
    public async Task LevelThreeCanReadSharedArrayResultsAsJson(string expression, string expected)
    {
        var library = await ResultLibraryAsync();
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { emit, keys } from "Results/result.ts";
            const ks = keys();
            const local: typeof ks.slice = () => ks;

            """ + $"emit({{ result: {expression} }});")]);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal($"{{\"result\":{expected}}}\n", run.StandardOutput);
    }

    // Callback writes can determine runtime slots, but do
    // not establish a TypeScript element type for these later reads.
    [Fact]
    public async Task CallbackWritesCannotDischargeImplicitAnyArrayErrors()
    {
        const string source = """
            const rows = [];
            ["a", "bb"].forEach(id => rows.push({ id, n: id.length }));
            console.log(rows.length, rows[1].n);
            const parts = [];
            ["a"].forEach(function (id) { parts.unshift(id); });
            [0].forEach(i => { parts[i] = "b"; });
            console.log(parts.join(","));
            """;
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        var errors = compilation.Diagnostics.Items.Where(d => d.IsError).ToArray();
        Assert.Equal(["TS7034", "TS7005", "TS7034", "TS7005"], errors.Select(d => d.ExternalCode));
        Assert.Equal(["rows", "rows", "parts", "parts"], errors.Select(d => source.Substring(d.Span.Start, d.Span.Length)));
        Assert.All(errors, error => Assert.Equal(DiagnosticRefusal.None, error.Refusal));
    }

    [Fact]
    public async Task TypedEmptyArraysTakeWritesFromCallbacks()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const rows: { id: string; n: number }[] = [];
            ["a", "bb"].forEach(id => rows.push({ id, n: id.length }));
            console.log(rows.length, rows[1].n);
            const parts: string[] = [];
            ["a"].forEach(function (id) { parts.unshift(id); });
            [0].forEach(i => { parts[i] = "b"; });
            console.log(parts.join(","));
            """);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("2 2\nb\n", run.StandardOutput);
    }

    [Theory]
    [InlineData("""["a"].forEach(x => { rows.push(x); rows.push(x.length); });""", "2\n")]
    [InlineData("""function fill() { rows.push("a"); } fill();""", "1\n")]
    public async Task WritesOfSeveralTypesAndInANamedFunctionShareTheArray(string write, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, "const rows = [];\n" + write + "\nconsole.log(rows.length);");
        Assert.Equal((0, expected), (run.ExitCode, run.StandardOutput));
    }

    // spec: INTRINSIC-010(3)
    [Fact]
    public async Task FreshArraysAllocateAtTheirJsonDestination()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, Emit + """
            const xs: string[] = ["a", "b"];
            emit({ keys: xs.map(x => x + "!") });
            emit({ kept: xs.filter(x => x !== "a") });
            emit({ copy: xs.slice() });
            const v: JsonValue[] = xs.map(x => x.length);
            emit(v);
            const nums = [1, 2, 3];
            emit({ kept: nums.filter(n => n > 1), copy: nums.slice(-2, -1) });
            emit({ spread: [...nums] });
            emit([{ nested: nums.map(n => n * 2) }]);
            const rows = [{ id: "a", n: 1 }];
            emit({ rows: rows.map(r => ({ id: r.id, n: r.n })) });
            """);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("""
            {"keys":["a!","b!"]}
            {"kept":["b"]}
            {"copy":["a","b"]}
            [1,1]
            {"kept":[2,3],"copy":[2]}
            {"spread":[1,2,3]}
            [{"nested":[2,4,6]}]
            {"rows":[{"id":"a","n":1}]}
            """.ReplaceLineEndings("\n") + "\n", run.StandardOutput);
    }

    [Fact]
    public async Task FreshClassArraysKeepTheirElements()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Animal { constructor(public name: string) {} }
            class Dog extends Animal {}
            function names(a: Animal[]): string { return a.map(x => x.name).join(","); }
            const rex = new Dog("rex");
            const dogs: Dog[] = [rex];
            console.log(names(dogs.filter(d => d.name !== "")));
            const kept: Animal[] = dogs.filter(d => d.name !== "");
            const copied: Animal[] = dogs.slice();
            console.log(kept[0] === rex, copied[0] === rex);
            """);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("rex\ntrue true\n", run.StandardOutput);
    }

    [Theory]
    [InlineData("animals.map(identity)")]
    [InlineData("animals.filter(a => a.name !== \"\")")]
    [InlineData("animals.slice()")]
    public async Task FreshArraysCannotNarrowClassElements(string expression)
    {
        var compilation = await Toolchain.CompileAsync("""
            class Animal { constructor(public name: string) {} }
            class Dog extends Animal {}
            function identity(a: Animal): Animal { return a; }
            const animals: Animal[] = [new Animal("cat")];
            const dogs: Dog[] =
            """ + expression + ";");
        Assert.False(compilation.Succeeded);
        var error = Assert.Single(compilation.Diagnostics.Items, d => d.IsError);
        Assert.Equal(DiagnosticRefusal.OutOfProfile, error.Refusal);
        Assert.Contains("The source type is 'Animal", error.Message, StringComparison.Ordinal);
        Assert.Contains("and the destination is 'Dog", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("optional member", error.Message, StringComparison.Ordinal);
    }

    // spec: INTRINSIC-010(3)
    private const string StoredRow = Emit + """
        const row = { id: "a", n: 1 };
        const rows: { id: string; n: number }[] = [row];
        const out: JsonValue[] = [null];

        """;

    [Theory]
    [InlineData("emit(row);", "{\"id\":\"a\",\"n\":1}")]
    [InlineData("emit({ rows: [...rows] });", "{\"rows\":[{\"id\":\"a\",\"n\":1}]}")]
    [InlineData("console.log(JSON.stringify(out.concat(...[rows])));", "[null,{\"id\":\"a\",\"n\":1}]")]
    [InlineData("out.push(...rows); console.log(JSON.stringify(out));", "[null,{\"id\":\"a\",\"n\":1}]")]
    [InlineData("out.unshift(...rows); console.log(JSON.stringify(out));", "[{\"id\":\"a\",\"n\":1},null]")]
    [InlineData("function collect(...items: JsonValue[]): void { console.log(JSON.stringify(items)); } collect(...rows);", "[{\"id\":\"a\",\"n\":1}]")]
    [InlineData("function put<T extends JsonValue>(x: T): void { out.push(x); } put(row); console.log(JSON.stringify(out));", "[null,{\"id\":\"a\",\"n\":1}]")]
    public async Task AStoredRowCanBeReadOrCopied(string store, string expected)
    {
        var run = await Toolchain.RunLevel4Async(StoredRow + store);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    private const string Writable = "Giving one object two incompatible writable types";
    private const string Unverified = "Using an object whose members cannot be verified against the requested type";

    // spec: CMP-HIL-006(12)
    [Theory]
    [InlineData("const copied: JsonValue[] = [row];", Writable)]
    [InlineData("emit({ rows: rows.map(r => r) });", Unverified)]
    [InlineData("function identity<T>(x: T): T { return x; } emit({ rows: rows.map(identity) });", Unverified)]
    [InlineData("emit({ rows: rows.filter(r => r.n !== 0) });", Unverified)]
    [InlineData("emit({ rows: rows.slice() });", Unverified)]
    [InlineData("out.concat(rows);", Unverified)]
    [InlineData("Array.from<JsonValue>(rows);", Unverified)]
    [InlineData("Array.from<string, JsonValue>([\"a\"], () => row);", Writable)]
    [InlineData("Array.of<JsonValue>(row);", Writable)]
    [InlineData("out.flatMap<JsonValue>(() => row);", Writable)]
    [InlineData("out.push(row);", Writable)]
    [InlineData("out.unshift(row);", Writable)]
    [InlineData("out[0] = row;", Writable)]
    [InlineData("out[0] ??= row;", Writable)]
    [InlineData("[out[0] = null] = rows;", Writable)]
    [InlineData("out.fill(row);", Writable)]
    [InlineData("out.with(0, row);", Writable)]
    [InlineData("out.splice(0, 0, row);", Writable)]
    [InlineData("out.toSpliced(0, 0, row);", Writable)]
    [InlineData("out.push(row as JsonValue);", Writable)]
    [InlineData("const object: JsonObject = { row };", Writable)]
    [InlineData("const pairs: [string, { id: string; n: number }][] = [[\"r\", row]]; new Map<string, JsonValue>(pairs);", Unverified)]
    [InlineData("for ([out[0] = null] of [rows]) {}", Writable)]
    [InlineData("const box={row}; ({row:out[0]}=box);", Writable)]
    public async Task AStoredShapeCannotEnterAJsonElementSlot(string store, string form)
    {
        var compilation = await Toolchain.CompileAsync(StoredRow + store);
        Assert.Null(compilation.Image);
        Assert.Contains(compilation.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile &&
            d.Message.StartsWith($"{form} is not in Caldril at level 4.", StringComparison.Ordinal));
    }

    // spec: INTRINSIC-010(3)
    [Fact]
    public async Task JsonArrayWritesAcceptRepresentableElements()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, Emit + """
            const values: JsonValue[] = [null];
            values.push(1);
            values.unshift(...["a", "b"]);
            values[2] = true;
            emit(values.concat(Array.from<JsonValue>([2, 3])));
            emit(Array.from<number, JsonValue>([4], n => ({ n })));
            """);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("[\"a\",\"b\",true,1,2,3]\n[{\"n\":4}]\n", run.StandardOutput);
    }

    // spec: CMP-HIL-006(12). Check both the exclusion and the suggested separate copy.
    [Theory]
    [InlineData("const keys: string[] = [\"a\"]; ", "keys", "keys: [...keys]", "{\"keys\":[\"a\"]}")]
    [InlineData("const keys: string[] = [\"a\"]; ", "keys: keys", "keys: [...keys]", "{\"keys\":[\"a\"]}")]
    [InlineData("const rows = [{ id: \"a\", n: 1 }]; ", "rows", "rows: rows.map(r => ({ id: r.id, n: r.n }))", "{\"rows\":[{\"id\":\"a\",\"n\":1}]}")]
    public async Task ExistingArraysGetTheProfileRuleAndAnApplicableFix(string setup, string field, string copy, string expected)
    {
        var compilation = await Toolchain.CompileAsync(Emit + setup + $"emit({{ {field} }});");
        Assert.Null(compilation.Image);
        var refusal = Assert.Single(compilation.Diagnostics.Items, d => d.IsError);
        Assert.StartsWith($"{Writable} is not in Caldril at level 4.", refusal.Message, StringComparison.Ordinal);
        Assert.EndsWith("Expose a readonly view or copy the fields.", refusal.Message, StringComparison.Ordinal);
        Assert.Null(refusal.ExternalCode);
        Assert.Equal(DiagnosticRefusal.OutOfProfile, refusal.Refusal);
        var run = await Toolchain.RunLevel4Async(Emit + setup + $"emit({{ {copy} }});");
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task AReadonlyViewKeepsTheOriginalElements()
    {
        var run = await Toolchain.RunLevel4Async("""
            const xs: string[] = ["a"];
            const view: readonly JsonValue[] = xs;
            xs.push("b");
            console.log(view === xs, JSON.stringify(view));
            """);
        Assert.Equal((0, "true [\"a\",\"b\"]\n"), (run.ExitCode, run.StandardOutput));
    }
}
