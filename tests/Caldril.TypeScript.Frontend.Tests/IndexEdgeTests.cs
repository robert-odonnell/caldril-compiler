using System.Globalization;
using System.Text.Json;
using Caldril.Tools.IndexTool;

namespace Caldril.TypeScript.Frontend.Tests;

// The rows and fields that index-format.md adds in version 1.2: edge rows, and each
// reference's container and use.
public sealed class IndexEdgeTests
{
    // spec: index-format.md (TypeScript index 1.3), the header names version 1.3. A reader of
    // 1.1 that ignores unfamiliar fields and row kinds reads every 1.1 row and field unchanged,
    // and no edge row has the `key` a reference is selected by.
    [Fact]
    public void AOneOneReaderReadsALaterIndexAsItsOwn()
    {
        var rows = IndexOf(("main.ts", """
            export class Base { grow() { return 1; } }
            export class Box extends Base { size() { return this.grow(); } }
            new Box().size();
            """));
        var header = rows[0];
        Assert.Equal("caldril-typescript-index", header.GetProperty("format").GetString());
        Assert.Equal("1.3", header.GetProperty("version").GetString());
        Assert.Equal("1", header.GetProperty("version").GetString()!.Split('.')[0]);

        string[] oneOne = ["header", "file", "symbol", "reference", "type", "diagnostic"];
        Assert.All(rows.Where(row => !oneOne.Contains(Kind(row))), row => Assert.Equal("edge", Kind(row)));
        Assert.Contains(rows, row => Kind(row) == "edge");
        Assert.All(rows.Where(row => Kind(row) == "edge"), row => Assert.False(row.TryGetProperty("key", out _)));
        var references = rows.Where(row => Kind(row) == "reference").ToArray();
        Assert.NotEmpty(references);
        Assert.All(references, row => Assert.Equal(["kind", "key", "path", "start", "end", "write", "container", "use"],
            row.EnumerateObject().Select(field => field.Name)));
        Assert.All(rows.Where(row => Kind(row) == "symbol"), row => Assert.Equal(
            ["kind", "key", "name", "symbolKind", "qualifiedName", "exported", "declarations"],
            row.EnumerateObject().Select(field => field.Name)));
    }

    // spec: index-format.md (TypeScript index 1.2), edge rows: declares.
    [Fact]
    public void DeclaresJoinsEachDeclarationToItsContainer()
    {
        var rows = IndexOf(("main.ts", """
            export class Shape {
                constructor(public side: number) {}
                area(): number { const doubled = this.side * 2; return doubled; }
            }
            export namespace Units { export const metre = 1; }
            export function scale(factor: number) { return factor; }
            export function Point() {}
            Point.origin = 0;
            export const top = 1;
            """));
        var declares = Edges(rows, "declares");
        Assert.Contains(("Shape", "Shape.constructor.side"), declares);
        Assert.Contains(("Shape", "Shape.area"), declares);
        Assert.Contains(("Shape.area", "Shape.area.doubled"), declares);
        Assert.Contains(("Units", "Units.metre"), declares);
        Assert.Contains(("scale", "scale.factor"), declares);
        Assert.Contains(("Point", "Point.origin"), declares);
        Assert.DoesNotContain(declares, edge => edge.To is "Shape" or "top" or "scale");
        var area = Assert.Single(rows, row => Kind(row) == "edge" && To(row) == "Shape.area");
        Assert.Equal(Declaration(rows, "area"), Range(area));
    }

    // spec: index-format.md (TypeScript index 1.2), edge rows: extends and implements, resolved
    // through an import, and at the last name of a qualified base.
    [Fact]
    public void HeritageRecordsExtendsAndImplements()
    {
        var rows = IndexOf(("shapes.ts", """
            export interface Sized { size: number; }
            export namespace Kinds { export interface Named { name: string; } }
            export class Base {}
            """), ("main.ts", """
            import { Base as Parent, Sized, Kinds } from "./shapes";
            export class Box extends Parent implements Sized, Kinds.Named { size = 1; name = ""; }
            export interface Labelled extends Kinds.Named, Sized {}
            declare function mixin(base: unknown): new () => object;
            export class Mixed extends mixin(Parent) {}
            """));
        Assert.Equal([("Box", "Base"), ("Labelled", "Kinds.Named"), ("Labelled", "Sized")],
            Edges(rows, "extends").Order());
        Assert.Equal([("Box", "Kinds.Named"), ("Box", "Sized")], Edges(rows, "implements").Order());
        var named = Assert.Single(rows, row => Kind(row) == "edge" && EdgeKind(row) == "implements" && To(row) == "Kinds.Named");
        Assert.Equal("Named", rows.Text("main.ts", named));
    }

    // spec: index-format.md (TypeScript index 1.2), edge rows: calls, from the call's container
    // or the source itself, for calls, constructions, tagged templates, decorators, components
    // and super(...).
    [Fact]
    public void CallsJoinACallsContainerToItsCallee()
    {
        var rows = IndexOf(("main.tsx", """
            declare namespace JSX { interface IntrinsicElements { div: {}; } interface Element {} }
            function tag(strings: TemplateStringsArray): string { return strings[0]; }
            function track(target: unknown, context: ClassDecoratorContext) {}
            function View(props: {}): JSX.Element { return <div />; }
            class Base { constructor(public n: number) {} }
            @track
            class Box extends Base {
                constructor() { super(1); }
                render() { return [tag`x`, View({}), <View />]; }
            }
            const make = () => new Box();
            make().render();
            """), "--jsx", "preserve");
        var calls = Edges(rows, "calls");
        Assert.Contains(("Box", "Base"), calls);
        Assert.Contains(("Box", "track"), calls);
        Assert.Contains(("Box.render", "tag"), calls);
        Assert.Contains(("Box.render", "View"), calls);
        Assert.Contains(("make", "Box"), calls);
        Assert.Contains((null, "make"), calls);
        Assert.Contains((null, "Box.render"), calls);
        Assert.Equal(2, calls.Count(edge => edge == ("Box.render", "View")));
        Assert.DoesNotContain(calls, edge => edge.To.EndsWith("div", StringComparison.Ordinal));
        var superCall = Assert.Single(rows, row => Kind(row) == "edge" && EdgeKind(row) == "calls" && To(row) == "Base");
        Assert.Equal("super", rows.Text("main.tsx", superCall));
    }

    // spec: index-format.md (TypeScript index 1.2), use `call` and `construct`: a computed index
    // finds the callee and is not its name, so it is read and no edge ends at it.
    [Theory]
    [InlineData("fs[i]()", "fs, i")]
    [InlineData("(fs[i])()", "fs, i")]
    [InlineData("fs[(i)]()", "fs, i")]
    [InlineData("fs[i]!()", "fs, i")]
    [InlineData("fs[i]?.()", "fs, i")]
    [InlineData("fs?.[i]()", "fs, i")]
    [InlineData("new cs[i]()", "cs, i")]
    [InlineData("ts[i]`x`", "ts, i")]
    [InlineData("@(ds[i]) class D {}", "ds, i")]
    [InlineData("class D extends cs[i] { constructor() { super(); } }", "cs, i")]
    public void AComputedIndexIsReadAndNeverCalled(string use, string reads)
    {
        var rows = IndexOf(("main.ts", $$"""
            declare const fs: (() => void)[], ts: ((s: TemplateStringsArray) => void)[];
            declare const cs: (new () => object)[], ds: ((c: unknown, x: unknown) => void)[], i: number;
            {{use}};
            """));
        Assert.Equal(reads.Split(", "), rows.Where(row => Kind(row) == "reference" && Use(row) == "read")
            .Select(row => rows.Text("main.ts", row)));
        Assert.DoesNotContain(rows, row => Kind(row) == "reference" && Use(row) is "call" or "construct");
        Assert.Empty(Edges(rows, "calls"));
        Assert.Empty(Edges(rows, "extends"));
    }

    // spec: index-format.md (TypeScript index 1.2), use `call`: each form that names the callee.
    [Theory]
    [InlineData("o.run()")]
    [InlineData("o[\"run\"]()")]
    [InlineData("(o.run)()")]
    [InlineData("o?.run()")]
    [InlineData("o.run?.()")]
    [InlineData("o.run!()")]
    [InlineData("(o![\"run\"]!)()")]
    public void ANamedCalleeIsCalled(string call)
    {
        var rows = IndexOf(("main.ts", $"declare const o: {{ run(): void }}; {call};"));
        Assert.Equal([(null, "o.run")], Edges(rows, "calls"));
        Assert.Equal(["read", "call"], rows.Where(row => Kind(row) == "reference").Select(Use));
    }

    // spec: index-format.md (TypeScript index 1.2), references and keys: a use of a property of
    // a union refers to each property declared for it, and no use changes a declared key.
    [Fact]
    public void AUseOfAUnionPropertyRefersToEachDeclarationAndChangesNoKey()
    {
        const string union = "export type R = { ok: true } | { ok: false };";
        var alone = IndexOf(("main.ts", union));
        var used = IndexOf(("main.ts", union + " export const isOk = (r: R): boolean => r.ok;"));
        Assert.Equal([("R", "1"), ("R.ok", "1"), ("R.ok", "2")], DeclaredKeys(alone));
        Assert.Equal(DeclaredKeys(alone), DeclaredKeys(used).Where(key => key.Name.StartsWith('R')));
        AssertEverySymbolIsDeclared(used);
        var uses = used.Where(row => Kind(row) == "reference" && Name(row) == "R.ok").ToArray();
        Assert.Equal(["1", "2"], uses.Select(row => row.GetProperty("key").GetProperty("disambiguator").GetString()));
        Assert.All(uses, row => Assert.Equal("ok", used.Text("main.ts", row)));
        Assert.Single(uses.Select(Range).Distinct());
        // The name has one type, whatever number of symbols it stands for.
        Assert.Single(used, row => Kind(row) == "type" && Range(row) == Range(uses[0]));
    }

    // spec: index-format.md (TypeScript index 1.2), references: a use of a property the checker
    // made for a type refers to the declarations it stands for, and so does a call's edge.
    [Theory]
    [InlineData("A | B", "A.go, B.go")]
    [InlineData("A & B", "A.go, B.go")]
    [InlineData("{ [K in keyof A]: A[K] }", "A.go")]
    [InlineData("Pick<A | B, \"go\">", "A.go, B.go")]
    [InlineData("G<number>", "G.go")]
    [InlineData("G<number> | G<string>", "G.go")]
    public void AUseOfAMadePropertyRefersToItsDeclarations(string type, string expected)
    {
        var rows = IndexOf(("main.ts", $$"""
            interface A { go(): void }
            interface B { go(): void }
            interface G<T> { go(): T }
            declare const x: {{type}};
            x.go();
            """));
        var targets = expected.Split(", ");
        Assert.Equal(targets, rows.Where(row => Kind(row) == "reference" && Use(row) == "call").Select(Name));
        Assert.Equal(targets.Select(to => ((string?)null, to)), Edges(rows, "calls"));
        Assert.All(rows.Where(row => Kind(row) == "symbol" && Name(row).EndsWith("go", StringComparison.Ordinal)),
            row => Assert.NotEqual(0, row.GetProperty("declarations").GetArrayLength()));
    }

    // spec: index-format.md (TypeScript index 1.2), symbol rows: a parameter property declares a
    // property and a parameter, and the constructor's body refers to the parameter.
    [Fact]
    public void AParameterPropertyDeclaresAPropertyAndAParameter()
    {
        var rows = IndexOf(("main.ts", """
            function use(n: number): void {}
            class Q { constructor(readonly limit: number) { use(limit); } get(): number { return this.limit; } }
            """));
        AssertEverySymbolIsDeclared(rows);
        var limits = rows.Where(row => Kind(row) == "symbol" && Name(row) == "Q.constructor.limit").ToArray();
        Assert.Equal(["Parameter", "Property"], limits.Select(row => row.GetProperty("symbolKind").GetString()).Order());
        Assert.Single(limits.Select(row => Range(Assert.Single(row.GetProperty("declarations").EnumerateArray()))).Distinct());
        Assert.Equal(["Parameter", "Property"], rows.Where(row => Kind(row) == "reference" && Name(row) == "Q.constructor.limit")
            .Select(row => row.GetProperty("key").GetProperty("kind").GetString()));
    }

    // spec: index-format.md (TypeScript index 1.2), symbol rows: a shorthand property declares a
    // property at the name that uses the variable. A destructuring assignment declares none.
    [Fact]
    public void AShorthandPropertyIsDeclaredWhereItsVariableIsUsed()
    {
        const string text = """
            function make() { const send = () => 1; return { send }; }
            make().send();
            let send; ({ send } = make());
            """;
        var rows = IndexOf(("main.ts", text));
        AssertEverySymbolIsDeclared(rows);
        var property = Assert.Single(rows, row => Kind(row) == "symbol" && row.GetProperty("symbolKind").GetString() == "Property");
        var declaration = Range(Assert.Single(property.GetProperty("declarations").EnumerateArray()));
        Assert.Equal(text.IndexOf("send }", StringComparison.Ordinal), declaration.Item1);
        Assert.Contains(rows, row => Kind(row) == "reference" && Range(row) == declaration &&
            row.GetProperty("key").GetProperty("kind").GetString() == "Variable");
        Assert.Contains((null, "make.send"), Edges(rows, "calls"));
        Assert.Contains(rows, row => Kind(row) == "edge" && EdgeKind(row) == "declares" && Range(row) == declaration);
    }

    // spec: index-format.md (TypeScript index 1.2), symbol rows and containers: a member with a
    // computed name is a symbol declared at its brackets and contains the uses in its body. Its
    // name is its key's literal value, or the key as written where that is a symbol or unknown.
    [Theory]
    [InlineData("const key = \"run\"; class C { [key](): void { hit(); } }", "C", "C.run", "[key]")]
    [InlineData("const key = Symbol(\"s\"); class C { [key](): void { hit(); } }", "C", "C.[key]", "[key]")]
    [InlineData("declare const key: string; class C { [key](): void { hit(); } }", "C", "C.[key]", "[key]")]
    [InlineData("class C { static [Symbol.iterator] = () => hit(); }", "C", "C.[Symbol.iterator]", "[Symbol.iterator]")]
    [InlineData("const key = \"run\"; const o = { [key]: () => hit() };", "o", "o.run", "[key]")]
    [InlineData("class C { [\"run\"](): void { hit(); } }", "C", "C.run", "\"run\"")]
    public void AComputedMemberIsASymbolAndContainsItsBody(string text, string owner, string member, string name)
    {
        var rows = IndexOf(("main.ts", "function hit(): void {} " + text));
        var symbol = Assert.Single(rows, row => Kind(row) == "symbol" && Name(row) == member);
        Assert.Single(symbol.GetProperty("declarations").EnumerateArray());
        Assert.Contains((owner, member), Edges(rows, "declares"));
        var declares = Assert.Single(rows, row => Kind(row) == "edge" && EdgeKind(row) == "declares" && To(row) == member);
        Assert.Equal(name, rows.Text("main.ts", declares));
        Assert.Contains((member, "hit"), Edges(rows, "calls"));
        Assert.DoesNotContain((owner, "hit"), Edges(rows, "calls"));
        Assert.DoesNotContain(rows, row => Kind(row) == "symbol" && Name(row).Contains("__", StringComparison.Ordinal));
    }

    // spec: index-format.md (TypeScript index 1.2), references: a use of a computed member's
    // name refers to its declaration.
    [Fact]
    public void AUseOfAComputedMemberRefersToItsDeclaration()
    {
        var rows = IndexOf(("main.ts", """
            const key = "run";
            class C { [key](): void {} }
            const o = { [key]: (): void => {} };
            new C().run(); o.run();
            """));
        AssertEverySymbolIsDeclared(rows);
        Assert.Equal([(null, "C"), (null, "C.run"), (null, "o.run")], Edges(rows, "calls"));
    }

    // spec: index-format.md (TypeScript index 1.2), edge rows: reexports, for named and star
    // re-exports and an exported import; a local export re-exports nothing.
    [Fact]
    public void ReExportsCoverNamedStarAndImportedExports()
    {
        var rows = IndexOf(("a.ts", """
            export const one = 1;
            export function two() { return 2; }
            export default class Three {}
            """), ("b.ts", """
            export const four = 4;
            """), ("index.ts", """
            export * from "./a";
            export { four as quatre } from "./b";
            import { one } from "./a";
            export { one as uno };
            const local = 5;
            export { local };
            export * from "./missing";
            """));
        var reExports = Edges(rows, "reexports");
        Assert.Equal([(null, "four"), (null, "one"), (null, "one"), (null, "two")], reExports.Order());
        var star = rows.Where(row => Kind(row) == "edge" && EdgeKind(row) == "reexports" && rows.Text("index.ts", row) == "\"./a\"");
        Assert.Equal(["one", "two"], star.Select(To).Order());
        var named = Assert.Single(rows, row => Kind(row) == "edge" && To(row) == "four");
        Assert.Equal("four", rows.Text("index.ts", named));
    }

    // spec: index-format.md (TypeScript index 1.2), a reference's container and use.
    [Fact]
    public void ReferencesCarryTheirContainerAndUse()
    {
        var rows = IndexOf(("lib.ts", """
            export class Model { value = 0; }
            export function load(): Model { return new Model(); }
            """), ("main.ts", """
            import { Model, load } from "./lib";
            export { load };
            let count = 0;
            export function run(model: Model = load()): typeof count {
                count += model.value;
                const fresh = new Model();
                return count;
            }
            export default run;
            """));
        var uses = rows.Where(row => Kind(row) == "reference" && Path(row) == "main.ts")
            .Select(row => (Name: rows.Text("main.ts", row), Use: row.GetProperty("use").GetString(),
                Container: row.GetProperty("container").ValueKind == JsonValueKind.Null ? null
                    : row.GetProperty("container").GetProperty("qualifiedName").GetString()))
            .ToArray();
        Assert.Equal([
            ("Model", "import", null), ("load", "import", null), ("load", "export", null),
            ("Model", "type", "run"), ("load", "call", "run"), ("count", "read", "run"),
            ("count", "write", "run"), ("model", "read", "run"), ("value", "read", "run"),
            ("Model", "construct", "run.fresh"), ("count", "read", "run"), ("run", "export", null),
        ], uses);
    }

    // spec: index-format.md (TypeScript index 1.2). A re-exported value beside a type of the same
    // name is one export: its symbol holds both declarations, and an import names both meanings.
    [Fact]
    public void AReExportBesideATypeOfTheSameNameKeepsBothMeanings()
    {
        var rows = IndexOf(
            ("oracle.ts", "export const Cat = { one(n: number): number { return n; } };"),
            ("index.ts", "export { Cat } from './oracle';\nexport type Cat = { readonly id: string };"),
            ("use.ts", "import { Cat } from './index';\nexport const n: number = Cat.one(1);\nexport const c: Cat = { id: 'x' };"));
        AssertEverySymbolIsDeclared(rows);
        var type = Assert.Single(rows, row => Kind(row) == "symbol" && Name(row) == "Cat" && row.GetProperty("symbolKind").GetString() == "TypeAlias");
        Assert.True(type.GetProperty("exported").GetBoolean());
        Assert.Equal([(9, 12), (44, 47)], type.GetProperty("declarations").EnumerateArray().Select(Range));
        var uses = rows.Where(row => Kind(row) == "reference" && Name(row) == "Cat")
            .Select(row => (Path(row), Range(row).Item1, row.GetProperty("key").GetProperty("path").GetString(), Use(row))).ToHashSet();
        Assert.Equal(
        [
            ("index.ts", 9, "oracle.ts", "export"),
            ("use.ts", 9, "index.ts", "import"),
            ("use.ts", 9, "oracle.ts", "import"),
            ("use.ts", 56, "oracle.ts", "read"),
            ("use.ts", 84, "index.ts", "type"),
        ], uses.OrderBy(use => use.Item1, StringComparer.Ordinal).ThenBy(use => use.Item2).ThenBy(use => use.Item3, StringComparer.Ordinal));
    }

    private sealed class Indexed(JsonElement[] rows, Dictionary<string, string> texts) : List<JsonElement>(rows)
    {
        internal string Text(string path, JsonElement row)
        {
            Assert.Equal(path, Path(row));
            var (start, end) = Range(row);
            return texts[path][start..end];
        }
    }

    private static Indexed IndexOf((string Path, string Text)[] files, params string[] options)
    {
        using var root = TestDirectories.Create("index-edges");
        foreach (var (path, text) in files)
            File.WriteAllText(System.IO.Path.Combine(root.FullName, path), text);
        var output = System.IO.Path.Combine(root.FullName, "index.jsonl");
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var exit = IndexToolApplication.Run(["index", .. files.Select(file => System.IO.Path.Combine(root.FullName, file.Path)),
            .. options, "--out", output], TextWriter.Null, error);
        Assert.True(exit == 0, error.ToString());
        return new([.. File.ReadLines(output).Select(line => JsonSerializer.Deserialize<JsonElement>(line))],
            files.ToDictionary(file => file.Path, file => file.Text));
    }

    private static Indexed IndexOf((string Path, string Text) file, params string[] options) => IndexOf([file], options);
    private static Indexed IndexOf((string Path, string Text) first, (string Path, string Text) second) => IndexOf([first, second]);
    private static Indexed IndexOf((string Path, string Text) first, (string Path, string Text) second,
        (string Path, string Text) third) => IndexOf([first, second, third]);

    private static string Kind(JsonElement row) => row.GetProperty("kind").GetString()!;
    private static string EdgeKind(JsonElement row) => row.GetProperty("edgeKind").GetString()!;
    private static string Name(JsonElement row) => row.GetProperty("key").GetProperty("qualifiedName").GetString()!;
    private static string Use(JsonElement row) => row.GetProperty("use").GetString()!;
    private static string Path(JsonElement row) => row.GetProperty("path").GetString()!;
    private static string To(JsonElement row) => row.GetProperty("to").GetProperty("qualifiedName").GetString()!;
    private static (int, int) Range(JsonElement row) => (row.GetProperty("start").GetInt32(), row.GetProperty("end").GetInt32());

    private static (int, int) Declaration(IEnumerable<JsonElement> rows, string name)
    {
        var declaration = Assert.Single(Assert.Single(rows, row => Kind(row) == "symbol" && row.GetProperty("name").GetString() == name)
            .GetProperty("declarations").EnumerateArray());
        return Range(declaration);
    }

    private static (string Name, string Ordinal)[] DeclaredKeys(IEnumerable<JsonElement> rows) =>
        [.. rows.Where(row => Kind(row) == "symbol" && row.GetProperty("declarations").GetArrayLength() != 0)
            .Select(row => (Name(row), row.GetProperty("key").GetProperty("disambiguator").GetString()!))];

    private static void AssertEverySymbolIsDeclared(IEnumerable<JsonElement> rows) =>
        Assert.DoesNotContain(rows, row => Kind(row) == "symbol" && row.GetProperty("declarations").GetArrayLength() == 0);

    private static (string? From, string To)[] Edges(IEnumerable<JsonElement> rows, string kind) =>
        [.. rows.Where(row => Kind(row) == "edge" && EdgeKind(row) == kind).Select(row => (
            row.GetProperty("from").ValueKind == JsonValueKind.Null ? null : row.GetProperty("from").GetProperty("qualifiedName").GetString(),
            To(row)))];
}
