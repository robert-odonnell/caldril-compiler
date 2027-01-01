using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Tests.Profiling;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class JsonStoreDiagnosticsTests
{
    // spec: CMP-HIL-007(2), CMP-SOURCE-009(1)
    // Copy edits and the notes for individual stores belong to the typed layout.
    private const string Emit = "function emit(v: JsonValue): void { console.log(JSON.stringify(v)); }\n";

    [Fact]
    public async Task UnannotatedMapBuildsNestedSpreadAtTheJsonDestination()
    {
        var compilation = await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, """
            class Card { constructor(readonly key: string) {} }
            function emit(v: JsonValue): void { console.log(JSON.stringify(v)); }
            const xs: Card[] = [new Card("a"), new Card("b")];
            const ks: string[] = ["k1", "k2"];
            emit({ rows: xs.map((c, i) => ({ id: c.key, n: i, tags: [...ks] })) });
            """);
        Assert.Empty(compilation.Diagnostics.Items);
        Assert.NotNull(compilation.Image);
        var run = await Toolchain.RunImageAsync(compilation.Image);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("{\"rows\":[{\"id\":\"a\",\"n\":0,\"tags\":[\"k1\",\"k2\"]},{\"id\":\"b\",\"n\":1,\"tags\":[\"k1\",\"k2\"]}]}\n",
            run.StandardOutput);
    }

    [Fact]
    public async Task EachMapReturnBuildsNestedLiteralsAndFreshCallsAtTheJsonDestination()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, Emit + """
            const xs: number[] = [1, 2];
            const ks: string[] = ["a", "b"];
            emit({ rows: xs.map((n) => ((({ parts: [{ tags: ((ks.slice())) }, { tags: ks.map(k => k + n) }] })))) });
            emit({ rows: xs.map(function (n) {
                if (n === 1) return ({ data: { keep: ks.filter(k => k === "a"), rows: [[n, n + 1]] } });
                return (({ data: { keep: ([...ks]), rows: [[n]] } }));
            }) });
            """);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("""
            {"rows":[{"parts":[{"tags":["a","b"]},{"tags":["a1","b1"]}]},{"parts":[{"tags":["a","b"]},{"tags":["a2","b2"]}]}]}
            {"rows":[{"data":{"keep":["a"],"rows":[[1,2]]}},{"data":{"keep":["a","b"],"rows":[[2]]}}]}
            """ + "\n", run.StandardOutput);
    }

    [Fact]
    public async Task AShapedMapDestinationAlsoReachesNestedFreshArrays()
    {
        const string source = """
            type Scalar = string | number;
            type Item = { id: string; nested: { tags: Scalar[] } };
            const xs: string[] = ["x"];
            const tags: string[] = ["a"];
            const values: Item[] = xs.map(id => ({ id, nested: { tags: [...tags] } }));
            console.log(values[0].nested.tags[0]);
            """;
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("a\n", run.StandardOutput);

        var existing = source.Replace("[...tags]", "tags", StringComparison.Ordinal);
        Assert.False((await Toolchain.CompileAsync(existing)).Succeeded);
    }

    [Fact]
    public async Task EachIncompatibleArrayGetsItsOwnSpanPathAndCopy()
    {
        const string source = Emit + """
            const ks: string[] = ["k1"];
            const ns: number[] = [1];
            emit({ a: { b: [1, 2], c: ks }, d: ns });
            """;
        var layout = await CompileDiagnostics.CheckAsync(source);
        Assert.Collection(layout.Items,
            d => AssertCopy(d, source, "ks", "a.c", "[...ks]"),
            d => AssertCopy(d, source, "ns", "d", "[...ns]"));

        var fixedSource = layout.Items.Reverse().Aggregate(source, (current, diagnostic) =>
        {
            var edit = diagnostic.Fixes[0].Edits[0];
            return current[..edit.Span.Start] + edit.Replacement + current[edit.Span.End..];
        });
        Assert.Empty((await Toolchain.CompileAsync(fixedSource)).Diagnostics.Items);
    }

    // A key that is not an identifier is written as a quoted string literal in the path.
    [Fact]
    public async Task APathQuotesKeysThatAreNotIdentifiers()
    {
        const string source = Emit + """
            const ks: string[] = ["k1"];
            emit({ "a-b": { "x\"y": ks } });
            """;
        var refusal = Assert.Single((await CompileDiagnostics.CheckAsync(source)).Items);
        AssertCopy(refusal, source, "ks", "[\"a-b\"][\"x\\\"y\"]", "[...ks]");
    }

    [Theory]
    [InlineData("emit({ rows: xs.map(n => ({ tags: (ks) })) });", "[...ks]")]
    [InlineData("emit({ rows: [{ ks }] });", "ks: [...ks]")]
    [InlineData("emit({ rows: xs.map(n => { return ({ ks }); }) });", "ks: [...ks]")]
    [InlineData("let value: JsonValue = null; value = { rows: [{ tags: ks }] };", "[...ks]")]
    public async Task ExistingArraysInsideLiteralsAndMapReturnsStayRefused(string call, string edit)
    {
        var source = Emit + "const xs = [1]; const ks: string[] = [\"a\"]; " + call;
        var path = call.Contains("tags:", StringComparison.Ordinal) ? "rows[].tags" : "rows[].ks";
        var refusal = Assert.Single((await CompileDiagnostics.CheckAsync(source)).Items);
        AssertCopy(refusal, source, "ks", path, edit);
        var copy = Assert.Single(refusal.Fixes, static fix => fix.Name == "copy").Edits.Single();
        var fixedSource = source[..copy.Span.Start] + copy.Replacement + source[copy.Span.End..];
        Assert.Empty((await Toolchain.CompileAsync(fixedSource)).Diagnostics.Items);
    }

    [Fact]
    public async Task ReadOnlyJsonUnionAcceptsASharedArray()
    {
        const string source = """
            class Node1 { constructor(readonly id: string) {} }
            class Evidence { constructor(readonly at: string) {} }
            function emit(v: Evidence | Node1 | JsonValue): void { console.log(v instanceof Node1 ? "node" : "other"); }
            const ks: string[] = ["k1"];
            emit(ks);
            """;
        // spec: CMP-HIL-006(12). The public consumer only reads its argument.
        Assert.Empty((await CompileDiagnostics.CheckAsync(source)).Items);
        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal((0, "other\n"), (run.ExitCode, run.StandardOutput));
        Assert.Empty((await Toolchain.CompileAsync(source.Replace("emit(ks)", "emit([...ks])", StringComparison.Ordinal))).Diagnostics.Items);
    }

    private const string MapText =
        "Converting a Map to text is not in Caldril at level 4. Format the entries explicitly and join their text.";
    private const string ImplicitText =
        "Implicitly converting an object to text or a number is not in Caldril at level 4. Read a field or call a conversion method explicitly.";

    [Theory]
    [InlineData("class Rule { constructor(readonly id: string) {} }\nconst rule = new Rule(\"R1\");\nconsole.log(`${rule}`);", "`${rule}`", ImplicitText)]
    [InlineData("const m = new Map<string, number>();\nconsole.log(`${m}`);", "m", MapText)]
    [InlineData("const value = new Set<string>(); console.log(`${value}`);", "`${value}`", ImplicitText)]
    [InlineData("const value = new Uint8Array(1); console.log(`${value}`);", "`${value}`", ImplicitText)]
    [InlineData("interface Rule { readonly id: string } const value: Rule = { id: \"x\" }; console.log(`${value}`);", "`${value}`", ImplicitText)]
    [InlineData("const value = { id: \"x\" }; console.log(`${value}`);", "`${value}`", ImplicitText)]
    [InlineData("const value = new Map<string, number>(); console.log(\"prefix\" + value);", "value", MapText)]
    [InlineData("interface Rule { readonly id: string } const value: Rule = { id: \"x\" }; console.log(\"prefix\" + value);", "\"prefix\" + value", ImplicitText)]
    [InlineData("const value = { id: \"x\" }; console.log(\"prefix\" + value);", "\"prefix\" + value", ImplicitText)]
    public async Task ConversionNamesTheOperationAndItsRemedy(string source, string expression, string message)
    {
        var refusal = AssertDiagnostic(source, expression, DiagnosticRefusal.OutOfProfile,
            Assert.Single((await Toolchain.CompileAsync(source)).Diagnostics.Items));
        Assert.Equal(message, refusal.Message);
        Assert.Empty(refusal.Fixes);
    }

    [Theory]
    [InlineData("class Rule { toString(): number { return 1; } } const value = new Rule(); console.log(`${value}`);", "1")]
    [InlineData("class Rule { toString(): string { return \"rule\"; } } const value = new Rule(); console.log(\"prefix\" + value);", "prefixrule")]
    [InlineData("const e = new Error('x'); console.log(`${e.toString()}`); console.log(`${/x/.toString()}`);", "Error: x\n/x/")]
    public async Task TheDeclaredConversionSuppliesTheText(string source, string expected)
    {
        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task JsonStoreNamesTheNarrowedPropertyValue()
    {
        const string source = """
            type A = { kind: "a"; x: number };
            type B = { kind: "b"; y: string };
            type Rule = A | B;
            function emit(v: JsonValue): void { console.log(JSON.stringify(v)); }
            const rule: Rule = { kind: "a", x: 1 };
            emit({ rule });
            """;
        // TypeScript accepts a type literal as a JsonObject: a profile refusal.
        var refusal = AssertDiagnostic(source, "rule", DiagnosticRefusal.OutOfProfile,
            Assert.Single((await CompileDiagnostics.CheckAsync(source)).Items));
        Assert.Contains("type 'A' cannot be stored as 'JsonValue' at 'rule'", Assert.Single(refusal.Notes).Message, StringComparison.Ordinal);
        Assert.Empty(refusal.Fixes);
    }

    [Theory]
    [InlineData("""
        interface A { readonly kind: "a"; readonly x: number }
        interface B { readonly kind: "b"; readonly y: string }
        type Rule = A | B;
        function f(rule: Rule): void { emit({ rule }); }
        f({ kind: "a", x: 1 });
        """, "{ rule }", "rule", "rule")]
    [InlineData("""
        class Rule { constructor(readonly id: string) {} }
        emit({ rule: new Rule("x") });
        """, "{ rule: new Rule(\"x\") }", "new Rule(\"x\")", "rule")]
    [InlineData("""
        class Rule { constructor(readonly id: string) {} }
        emit({ rows: [{ rule: new Rule("x") }] });
        """, "{ rows: [{ rule: new Rule(\"x\") }] }", "new Rule(\"x\")", "rows[].rule")]
    public async Task CheckerErrorKeepsTheInnermostJsonStoreNote(string body, string argument, string value, string path)
    {
        var source = Emit + body;
        AssertArgumentError(source, argument, Assert.Single((await Toolchain.CompileAsync(source)).Diagnostics.Items));
        var error = Assert.Single((await CompileDiagnostics.CheckAsync(source)).Items);
        AssertArgumentError(source, argument, error);
        AssertJsonStore(source, value, "Rule", path, error);
    }

    [Fact]
    public async Task ImportedJsonUnionKeepsOnlyTheArgumentErrorAndTheInvalidStore()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "JsonStoreLib", [], ("lib.ts", """
            export abstract class Node { readonly id: string = "node"; }
            export class Fragment extends Node {}
            export class Rule extends Fragment {}
            export class Relationship { readonly subject: string = "subject"; }
            export class Evidence { readonly source: string = "source"; }
            type ProfileJsonValue = JsonValue;
            export type { ProfileJsonValue as JsonValue };
            export function rules(): Rule[] { return [new Rule()]; }
            export function emit(value: ProfileJsonValue | Node | Relationship | Evidence): void {}
            """));
        const string source = """
            import { emit, rules as getRules } from "JsonStoreLib/lib.ts";
            const rules = getRules();
            emit({ rules });
            const rule = getRules()[0];
            emit({ rule });
            """;
        var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [library.Module], ("app.ts", source));
        Assert.Collection(compilation.Diagnostics.Items,
            diagnostic => AssertArgumentError(source, "{ rules }", diagnostic),
            diagnostic => AssertArgumentError(source, "{ rule }", diagnostic));

        var project = new TypeScriptProject("app", [new("app.ts", source)], "app.ts", [library.Module])
        {
            RuntimeLibrary = await Toolchain.RuntimeLibraryAsync(),
        };
        Assert.Collection(CompileDiagnostics.Check(project).Diagnostics.Items,
            error =>
            {
                AssertArgumentError(source, "{ rules }", error);
                AssertJsonStore(source, "rules", "Rule[]", "rules", error);
            },
            error =>
            {
                AssertArgumentError(source, "{ rule }", error);
                AssertJsonStore(source, "rule", "Rule", "rule", error);
            });
    }

    [Fact]
    public async Task InnermostJsonStoreWinsOverEnclosingDiscriminantDecomposition()
    {
        const string source = """
            type Leaf = { n: number };
            type A = { kind: "a"; payload: JsonValue };
            type B = { kind: "b"; payload: JsonValue };
            function take(value: A | B): void {}
            function put(kind: "a" | "b", leaf: Leaf): void {
                take({ kind, payload: { inner: [{ leaf }] } });
            }
            """;
        var refusal = AssertDiagnostic(source, "leaf", DiagnosticRefusal.OutOfProfile,
            Assert.Single((await CompileDiagnostics.CheckAsync(source)).Items));
        Assert.Contains("at 'payload.inner[].leaf'", Assert.Single(refusal.Notes).Message, StringComparison.Ordinal);
        Assert.Empty(refusal.Fixes);
    }

    [Theory]
    [InlineData("new Map<string, number>()")]
    [InlineData("new Set<number>()")]
    [InlineData("new Card()")]
    // TypeScript rejects these too (no index signature): its error, no refusal.
    public async Task NonJsonValuesAreStorageErrors(string expression)
    {
        var source = $"class Card {{ n = 1; }} const json: JsonValue = {{ items: [{expression}] }};";
        var error = Assert.Single((await CompileDiagnostics.CheckAsync(source)).Items);
        AssertDiagnostic(source, "json", DiagnosticRefusal.None, error);
        Assert.Equal("TS2322", error.ExternalCode);
        AssertStoreNote(source, expression, error);
    }

    [Fact]
    public async Task ClassInstanceAdviceUsesItsFields()
    {
        const string source = """
            class Rule { key = "rule"; }
            const rule = new Rule();
            const json: JsonValue = { rule };
            """;
        var error = Assert.Single((await CompileDiagnostics.CheckAsync(source)).Items);
        AssertDiagnostic(source, "json", DiagnosticRefusal.None, error);
        Assert.Equal("TS2322", error.ExternalCode);
        var message = AssertJsonStore(source, "rule", "Rule", "rule", error);
        Assert.Contains("A class instance is not JSON data.", message);
        Assert.Contains("{ key: rule.key }", message);
    }

    private static Diagnostic AssertDiagnostic(string source, string expression, DiagnosticRefusal kind, Diagnostic diagnostic)
    {
        Assert.Equal(source.LastIndexOf(expression, StringComparison.Ordinal), diagnostic.Span.Start);
        Assert.Equal(expression.Length, diagnostic.Span.Length);
        Assert.Equal(kind, diagnostic.Refusal);
        return diagnostic;
    }

    private static void AssertArgumentError(string source, string argument, Diagnostic diagnostic)
    {
        AssertDiagnostic(source, argument, DiagnosticRefusal.None, diagnostic);
        Assert.Equal("TS2345", diagnostic.ExternalCode);
    }

    // spec: CMP-SOURCE-009(1)
    private static string AssertStoreNote(string source, string expression, Diagnostic diagnostic)
    {
        Assert.Equal(DiagnosticCode.TypeCheckError, diagnostic.Code);
        Assert.Equal(DiagnosticRefusal.None, diagnostic.Refusal);
        Assert.Empty(diagnostic.Fixes);
        var note = Assert.Single(diagnostic.Notes, n => n.Message.Contains("cannot be stored as 'JsonValue'", StringComparison.Ordinal));
        Assert.Equal(source.LastIndexOf(expression, StringComparison.Ordinal), note.Span.Start);
        Assert.Equal(expression.Length, note.Span.Length);
        return note.Message;
    }

    private static string AssertJsonStore(string source, string expression, string type, string path, Diagnostic diagnostic)
    {
        var message = AssertStoreNote(source, expression, diagnostic);
        Assert.Contains($"A value of type '{type}' cannot be stored as 'JsonValue' at '{path}'.", message, StringComparison.Ordinal);
        return message;
    }

    private static void AssertCopy(Diagnostic refusal, string source, string expression, string path, string replacement)
    {
        Assert.Equal(DiagnosticRefusal.OutOfProfile, refusal.Refusal);
        var note = Assert.Single(refusal.Notes);
        Assert.StartsWith("A value of type '", note.Message, StringComparison.Ordinal);
        Assert.Contains($"at '{path}'", note.Message, StringComparison.Ordinal);
        Assert.Equal(source.LastIndexOf(expression, StringComparison.Ordinal), note.Span.Start);
        Assert.Equal(expression.Length, note.Span.Length);
        var edit = Assert.Single(Assert.Single(refusal.Fixes, static fix => fix.Name == "copy").Edits);
        Assert.Equal(note.Span, edit.Span);
        Assert.Equal(replacement, edit.Replacement);
    }
}
