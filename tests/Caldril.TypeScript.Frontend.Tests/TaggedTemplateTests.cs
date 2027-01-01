using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Projects;
using Caldril.TypeScript.Runtime;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class TaggedTemplateTests
{
    // A stored tag receives the pieces and the unconverted substitution.
    [Fact]
    public async Task LocalCallableAtInitialization()
    {
        var result = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const tag = (s: readonly string[], n: number) => s[0] + (n + 1) + s[1];
            const label = tag`[${41}]`;
            console.log(label);
            """);
        Assert.Equal("", result.StandardError);
        Assert.Equal("[42]\n", result.StandardOutput);
    }

    // The imported parameter keeps the same strings-array representation.
    [Fact]
    public async Task ImportedTag()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Labels", [], ("labels.ts", """
            export function tag(s: TemplateStringsArray, v: string): string { return s.raw[0] + v; }
            """));
        var result = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { tag } from "Labels/labels.ts";
            console.log(tag`unit=${"mm"}`);
            """)]);
        Assert.Equal("", result.StandardError);
        Assert.Equal("unit=mm\n", result.StandardOutput);
    }

    // raw retains the escape spelling and the indexed pieces cook it.
    [Fact]
    public async Task RawAndCooked()
    {
        var result = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            function tag(s: TemplateStringsArray): string { return s[0] + "|" + s.raw[0]; }
            console.log(tag`\x41`);
            """);
        Assert.Equal("", result.StandardError);
        Assert.Equal("A|\\x41\n", result.StandardOutput);
    }

    // A site's strings array is one object, so a tag can cache by it, and another site's is another,
    // in a generic function too. Widening keeps its identity.
    [Fact]
    public async Task SiteIdentity()
    {
        var result = await Toolchain.CompileAndRunAsync("""
            function keep(s: TemplateStringsArray): TemplateStringsArray { return s; }
            function atSite() { return keep`one`; }
            const pieces = atSite();
            const array: readonly string[] = pieces;
            function erase<T>(x: T): unknown { return x; }
            const erased = erase(pieces);
            console.log(array === erased);
            console.log(pieces === atSite(), pieces.raw === atSite().raw, pieces === keep`one`);
            const seen = new Map<TemplateStringsArray, number>();
            function count(s: TemplateStringsArray): number { const n = (seen.get(s) ?? 0) + 1; seen.set(s, n); return n; }
            function count2<T>(s: TemplateStringsArray, x: T): number { return count(s); }
            function tagged<T>(x: T): number { return count2`v${x}`; }
            console.log(tagged(1), tagged("a"), tagged(true));
            """);
        Assert.Equal("", result.StandardError);
        Assert.Equal("true\ntrue true false\n1 2 3\n", result.StandardOutput);
    }

    // The substitution infers T just as a positional argument does.
    [Fact]
    public async Task GenericTag()
    {
        var result = await Toolchain.CompileAndRunAsync("""
            function value<T>(s: readonly string[], v: T): T { return v; }
            console.log(value`${21}` * 2);
            """);
        Assert.Equal("", result.StandardError);
        Assert.Equal("42\n", result.StandardOutput);
    }

    // Each cooked piece must be a string.
    [Fact]
    public async Task InvalidEscape()
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, """
            function tag(s: TemplateStringsArray) { return s[0]; }
            tag`\xZZ`;
            """);
        Assert.False(result.Succeeded);
        Assert.Null(result.Image);
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal(Caldril.Diagnostics.DiagnosticRefusal.NotBuiltYet, error.Refusal);
        Assert.Equal("Caldril cannot yet compile an undefined cooked template piece. Use a valid escape or escape the backslash in the template.", error.Message);
    }

    // Raw preserves escape spelling and uses profile text for substitutions.
    [Fact]
    public async Task RawLibraryTag()
    {
        var result = await Toolchain.CompileAndRunAsync("""
            console.log(String.raw`a\n${12}b`);
            """);
        Assert.Equal("", result.StandardError);
        Assert.Equal("a\\n12b\n", result.StandardOutput);
        var array = await Toolchain.RunLevel4Async("console.log(String.raw`${[1, 2]}`);");
        Assert.Equal((0, "1,2\n"), (array.ExitCode, array.StandardOutput));
    }

    // spec: CMP-HIL-003(1). Reading the source to build HIL leaves
    // the checked tree and the order of template substitutions intact.
    [Fact]
    public async Task CheckedTreeIsNotWritten()
    {
        const string source = """
            function tag(s: TemplateStringsArray, ...v: number[]): string { return s.raw.join("|") + v.length; }
            console.log(tag`a${1}b${2}c`, tag`none`, String.raw`x${tag`in`}`);
            """;
        var analysis = TypeScriptCompiler.Analyze([new("main.ts", source)]);
        var file = Assert.Single(analysis.ProjectFiles);
        var tree = Nodes(file);
        var before = tree.Select(Text).ToArray();
        var (program, compare) = Hil.HilCompiler.Build(analysis, "tags", Hil.HilCompiler.Ordinary, null, null,
            TestContext.Current.CancellationToken);
        compare();
        Assert.Empty(Caldril.Hil.Verifier.Check(program));
        Assert.Equal(tree, Nodes(file));
        Assert.Equal(before, tree.Select(Text));
        Assert.Equal(4, tree.Count(static node => node.Kind == Kind.TaggedTemplateExpression));
        await Toolchain.LowerAsync(source);

        static List<Node> Nodes(Node root) => [root, .. root.Children.SelectMany(Nodes)];
        static string Text(Node node) =>
            $"{node.Kind} {node.Pos}..{node.End} in {node.Parent?.Kind} {node.Parent?.Pos}, {node.ArgumentsList?.Count} arguments, template {node.TemplateSlotNode?.Kind}";
    }

    // The tag's substitutions run once each, left to right, before the tag, through nested tags
    // and across a generator's yields.
    [Fact]
    public async Task SubstitutionsRunOnceInOrder()
    {
        var result = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const log: string[] = [];
            function n(x: number): number { log.push("n" + x); return x; }
            function tag(s: TemplateStringsArray, ...v: (string | number)[]): string {
                log.push("tag" + v.length);
                let text = s[0];
                for (let i = 0; i < v.length; i++) text += "<" + v[i] + ">" + s[i + 1];
                return text;
            }
            console.log(tag`a${tag`b${n(1)}c`}d${n(2)}`, log.join(","));
            log.length = 0;
            function three(s: TemplateStringsArray, a: number, b: number, c: number): number { log.push("three"); return a * 100 + b * 10 + c; }
            function* steps(): Generator<number, number, number> { return three`a${n(1)}b${yield 7}c${n(3)}`; }
            const it = steps();
            it.next();
            console.log(it.next(4).value, log.join(","));
            """);
        Assert.Equal("", result.StandardError);
        Assert.Equal("a<b<1>c>d<2> n1,tag1,n2,tag2\n143 n1,n3,three\n", result.StandardOutput);
    }

    // A substitution is an argument, checked by its parameter and not converted to text.
    // Only a tag that writes text, String.raw, needs a text form.
    [Fact]
    public async Task SubstitutionIsAnArgument()
    {
        var result = await Toolchain.CompileAndRunAsync("""
            class K { v = 1; }
            function tag(s: TemplateStringsArray, k: K, m: Map<string, number>, u: unknown): number { return k.v + m.size; }
            const u: unknown = new K();
            console.log(tag`a${new K()}b${new Map([["a", 1]])}c${u}`);
            """);
        Assert.Equal("", result.StandardError);
        Assert.Equal("2\n", result.StandardOutput);
    }

    // A tag that builds an array builds it at the type its context gives, as the same
    // method called with parentheses does: the wider array has storage of its own.
    [Fact]
    public async Task FreshArrayFromATag()
    {
        var result = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const xs: string[] = ["a"];
            const wide: (string | number)[] = xs.concat`b`;
            wide.push(5);
            console.log(xs.length, wide.length, typeof wide[1], typeof wide[2]);
            """);
        Assert.Equal("", result.StandardError);
        Assert.Equal("1 3 string number\n", result.StandardOutput);
    }

    // A tag can assign what an earlier test proved, so the read after it is checked again.
    [Fact]
    public async Task ATagEndsALiteralProof()
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, """
            type S = { kind: "a"; x: number } | { kind: "b"; y: string };
            let s: S = { kind: "a", x: 1 };
            function flip(q: TemplateStringsArray): number { s = { kind: "b", y: "no" }; return 1; }
            function go(): void { if (s.kind === "a") { const c = flip`z`; console.log(c, s.x); } }
            go();
            """);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Message ==
            "Relying on a previous type check across a possible change is not in Caldril at level 2. Check the value again after the call.");
    }
}
