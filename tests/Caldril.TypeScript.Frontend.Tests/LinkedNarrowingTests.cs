namespace Caldril.TypeScript.Frontend.Tests;

public sealed class LinkedNarrowingTests
{
    private const string Library = """
        export class Node implements HasId { id = 1; }
        export class Rule extends Node { label = "rule"; }
        export function node(key: string): Node | null {
            if (key === "missing") return null;
            if (key === "base") return new Node();
            return new Rule();
        }
        export function nodes(): Node[] { return [new Node(), new Rule(), new Node()]; }
        export function isNumber(v: string | number): v is number { return true; }
        export interface HasId { readonly id: number }
        export const seen: HasId = new Node();
        """;

    private static async Task<(TypeScriptLibrary[] References, string Source)> ProgramAsync(bool linked, string body)
    {
        if (!linked)
            return ([], Library + "\n" + body);
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Tree", [], ("tree.ts", Library));
        var rule = body.Contains("instanceof Rule", StringComparison.Ordinal) ? "Rule" : "type Rule";
        return ([lib], $"import {{ type Node, {rule}, node, nodes, isNumber }} from 'Tree/tree.ts';\n" + body);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InstanceTestsAndLoops(bool linked)
    {
        var (references, source) = await ProgramAsync(linked, """
            const n = node("x");
            if (n instanceof Rule) console.log(n.label);
            for (const item of nodes()) if (item instanceof Rule) console.log(item.label);
            """);
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, references, [("app.ts", source)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("rule\nrule\n", run.StandardOutput);
    }

    // The library lists HasId for its class. The value may be absent, and stays so.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnAbsentInstanceEntersAView(bool linked)
    {
        var (references, source) = await ProgramAsync(linked, """
            function view(key: string): { readonly id: number } | null { return node(key); }
            console.log(view("base")?.id, view("missing") === null);
            """);
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, references, [("app.ts", source)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("1 true\n", run.StandardOutput);
    }

    [Theory]
    [InlineData(true, "node('x') as Rule")]
    [InlineData(false, "node('x') as Rule")]
    [InlineData(true, "n as Rule")]
    [InlineData(false, "n as Rule")]
    public async Task CheckedSubclass(bool linked, string assertion)
    {
        var (references, source) = await ProgramAsync(linked, $$"""
            const n = node("x");
            if (n !== null) console.log(({{assertion}}).label);
            """);
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, references, [("app.ts", source)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("rule\n", run.StandardOutput);
    }

    [Theory]
    [InlineData(true, "n => n instanceof Rule")]
    [InlineData(false, "n => n instanceof Rule")]
    [InlineData(true, "(n): n is Rule => n instanceof Rule")]
    [InlineData(false, "(n): n is Rule => n instanceof Rule")]
    [InlineData(true, "isRule")]
    [InlineData(false, "isRule")]
    public async Task SubclassFilter(bool linked, string predicate)
    {
        var (references, source) = await ProgramAsync(linked, $$"""
            function isRule(n: Node): n is Rule { return n instanceof Rule; }
            const input = nodes();
            const output = input.filter({{predicate}});
            console.log(output.length, output[0].label, output[0] === input[1]);
            """);
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, references, [("app.ts", source)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("1 rule true\n", run.StandardOutput);
    }

    [Theory]
    [InlineData(true, "node('base') as Rule")]
    [InlineData(false, "node('base') as Rule")]
    [InlineData(true, "node('missing') as Rule")]
    [InlineData(false, "node('missing') as Rule")]
    [InlineData(true, "nodes().filter((n): n is Rule => true)[0]")]
    [InlineData(false, "nodes().filter((n): n is Rule => true)[0]")]
    public async Task WrongSubclassTraps(bool linked, string expression)
    {
        var (references, source) = await ProgramAsync(linked, $"const value = {expression}; console.log('after');");
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, references, [("app.ts", source)], expectedTrap: "TypeMismatch");
        Assert.Contains("trap TypeMismatch", run.StandardError, StringComparison.Ordinal);
        Assert.Equal("", run.StandardOutput);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NullableSubclassFilter(bool linked)
    {
        var (references, source) = await ProgramAsync(linked, """
            const input: (Node | null)[] = [node("missing"), node("x"), node("base")];
            const output = input.filter(n => n instanceof Rule);
            console.log(output.length, output[0].label);
            """);
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, references, [("app.ts", source)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("1 rule\n", run.StandardOutput);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AssertionEvaluatesOnce(bool linked)
    {
        var (references, source) = await ProgramAsync(linked, """
            let calls = 0;
            function next(): Node | null { calls++; return node("x"); }
            const r = next() as Rule;
            console.log(r.label, calls);
            """);
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, references, [("app.ts", source)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("rule 1\n", run.StandardOutput);
    }

    // spec: CMP-HIL-007(2)
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnImpossibleFilterAsksThePredicate(bool linked)
    {
        var (references, source) = await ProgramAsync(linked, """
            const ks: string[] = ["x"];
            const impossible = ks.filter(k => isNumber(k));
            console.log(impossible.length);
            """);
        var project = new TypeScriptProject("app", [new("app.ts", source)], "app.ts",
            [.. references.Select(r => r.Module)]) { RuntimeLibrary = await Toolchain.RuntimeLibraryAsync() };
        var (_, diagnostics) = CompileDiagnostics.Check(project);
        Assert.Equal("Relying on a user-defined type predicate is not in Caldril at level 4. Use an inline typeof or discriminant check.",
            Assert.Single(diagnostics.Items).Message);
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, references, [("app.ts", source)]);
        Assert.Equal((0, "1\n"), (run.ExitCode, run.StandardOutput));
    }

    // spec: CMP-HIL-005(3), CMP-HIL-006(14)
    [Fact]
    public async Task ALocalFilterCountsTheActualMatchesWithoutReadingANarrowedElement()
    {
        const string source = Library + """
            const ks: string[] = ["x"];
            const impossible = ks.filter(k => isNumber(k));
            console.log(impossible.length);
            """;
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        Assert.Equal("Relying on a user-defined type predicate is not in Caldril at level 4. Use an inline typeof or discriminant check.",
            Assert.Single(result.Diagnostics.Items).Message);
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal((0, "1\n"), (run.ExitCode, run.StandardOutput));
    }

    // spec: CMP-HIL-014(1)
    [Fact]
    public async Task ALibraryReadsTheMethodOfAnImportersObjectAsAFunction()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Tasks", [], ("tasks.ts", """
            type Runs = { readonly run: () => string };
            export interface Work { run(): string }
            export function use(work: Work): string { const view: Runs = work; const held = view.run; return view.run() + held(); }
            export function all(work: Work[]): string { const views: readonly Runs[] = work; return views.map(view => view.run()).join(); }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { all, use, type Work } from "Tasks/tasks.ts";
            const own: Work = { run() { return "own"; } };
            class Job { run(): string { return "job"; } }
            console.log(use(own), use(new Job()), all([own, new Job()]));
            """)]);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("ownown jobjob own,job\n", run.StandardOutput);
    }

    // The view reads the method with its receiver. Level 4 keeps a method on its receiver.
    // spec: CMP-HIL-007(2)
    [Theory]
    [InlineData("export class Held<T> { constructor(readonly v: T) {} get(): T { return this.v; } }", "new Held(3)")]
    [InlineData("export class Held { get(): number { return 3; } }", "new Held()")]
    public async Task TheMethodOfALibrarysClassIsReadAsAFunction(string library, string made)
    {
        var linked = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Held", [], ("held.ts", library));
        var source = $$"""
            import { Held } from "Held/held.ts";
            const view: { readonly get: () => number } = {{made}}; console.log(view.get());
            """;
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [linked], [("app.ts", source)]);
        Assert.Equal((0, "3\n"), (run.ExitCode, run.StandardOutput));
        linked = await TypeScriptProjects.LibraryAsync(TestLevel.Level4, "Held", [], ("held.ts", library));
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "App", "app.ts", [linked.Module], ("app.ts", source));
        Assert.Null(result.Image);
        Assert.StartsWith("Taking a method that uses `this` off its receiver", Assert.Single(TypeScriptProjects.Messages(result)), StringComparison.Ordinal);
    }
}
