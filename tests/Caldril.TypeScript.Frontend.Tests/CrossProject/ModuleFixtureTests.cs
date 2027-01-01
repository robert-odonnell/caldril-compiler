using System.Text.RegularExpressions;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Syntax;
using Caldril.TypeScript.Frontend.Tests.Binding;

namespace Caldril.TypeScript.Frontend.Tests.CrossProject;

// A separate project lane. Each executable has a named entry and a nonempty
// output oracle. No project contributes a record to UpstreamCorpus.Select.
public sealed partial class ModuleFixtureTests(ITestOutputHelper output)
{
    [GeneratedRegex(@"^//\s*@filename:\s*([\w.-]+\.ts)[ \t]*\r?\n", RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FileHeader();

    // The explicitly listed flat fixtures only. Keep the module texts byte
    // for byte after decoding, including line endings and trailing blanks.
    private static (string Path, string Text)[] Original(string fixture)
    {
        if (!UpstreamCorpus.IsAvailable)
            Assert.Skip(UpstreamCorpus.MissingMessage);
        var source = File.ReadAllText(Path.Combine(UpstreamCorpus.CasesPath, "compiler", fixture + ".ts"));
        var parts = FileHeader().Split(source);
        Assert.True(parts.Length >= 5);
        Assert.All(parts[0].Split('\n'), line => Assert.True(string.IsNullOrWhiteSpace(line) || line.StartsWith("//", StringComparison.Ordinal)));
        return [.. Enumerable.Range(0, parts.Length / 2).Select(i => (parts[2 * i + 1], parts[2 * i + 2]))];
    }

    // Check every static edge
    // including re-exports and type-only edges. An external scope must be
    // named explicitly. Do not infer an entry from file order.
    private static void CheckGraph(string entry, (string Path, string Text)[] files, string[] expected, params string[] external)
    {
        var byPath = files.ToDictionary(f => f.Path, f => f.Text, StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var edges = new List<string>();
        Visit(entry);
        Assert.Equal(byPath.Keys.Order(StringComparer.Ordinal), seen.Order(StringComparer.Ordinal));
        Assert.Equal(expected.Order(StringComparer.Ordinal), edges.Order(StringComparer.Ordinal));

        void Visit(string path)
        {
            if (!seen.Add(path))
                return;
            var source = byPath[path];
            var diagnostics = new DiagnosticBag();
            var syntax = SyntaxParser.Parse(new SourceId(1), source, diagnostics);
            Assert.NotNull(syntax);
            Assert.False(diagnostics.HasErrors);
            var file = AstBuilder.Build(path, source, syntax);
            foreach (var statement in file.Statements())
            {
                if (statement.Kind is not (Kind.ImportDeclaration or Kind.ExportDeclaration))
                    continue;
                if (statement.ModuleSpecifierSlot is not { } specifier)
                    continue;
                var target = specifier.Text;
                edges.Add(path + " -> " + target);
                if (target.StartsWith("./", StringComparison.Ordinal))
                    Visit(target[2..]);
                else
                    Assert.Contains(target, external);
            }
        }
    }

    private void CheckOutput(ToolRun run, string expected)
    {
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("", run.StandardError);
        Assert.Equal(expected, run.StandardOutput);
        output.WriteLine("Emitted and ran with expected output " + expected);
    }

    private void CheckRefusal(TypeScriptCompilation result, string reason, string? code)
    {
        Assert.Null(result.Image);
        var diagnostic = Assert.Single(result.Diagnostics.Items, d => d.IsError && d.ExternalCode == code &&
            d.Says(reason));
        output.WriteLine($"Refused {diagnostic.ExternalCode} {diagnostic.Message}");
    }

    // An independent driver
    // reaches all five original modules without rewriting any of them.
    [Fact]
    public async Task UnmodifiedDefaultExports()
    {
        (string Path, string Text)[] files = [.. Original("jsdocCommentDefaultExport"), ("app.ts", """
            import obj from "./exportDefaultObject.ts";
            import answer from "./exportDefaultFunction.ts";
            import Item from "./exportDefaultClass.ts";
            import literal from "./exportDefaultLiteral.ts";
            import empty from "./exportDefaultNull.ts";
            obj.fn();
            new Item().method();
            console.log(answer(), literal, empty === null);
            """)];
        CheckGraph("app.ts", files, ["app.ts -> ./exportDefaultObject.ts", "app.ts -> ./exportDefaultFunction.ts",
            "app.ts -> ./exportDefaultClass.ts", "app.ts -> ./exportDefaultLiteral.ts", "app.ts -> ./exportDefaultNull.ts"]);
        CheckOutput(await Toolchain.CompileProjectAndRunAsync("app.ts", files), "42 42 true\n");
    }

    // spec: CMP-SOURCE-006(3).
    [Theory]
    [InlineData("exportAssignNamedImport", "reexport.ts", "Export assignment cannot be used when targeting ECMAScript modules.")]
    public async Task UnmodifiedRefusals(string fixture, string entry, string reason)
    {
        var files = Original(fixture);
        Assert.Contains(files, f => f.Path == entry);
        CheckRefusal(await Toolchain.CompileProjectAsync(entry, files), reason, "TS1203");
    }

    // An extensionless specifier names the listed
    // '<path>.ts', so these modules compile as upstream wrote them.
    [Theory]
    [InlineData("declarationMapsMultifile", "index.ts")]
    [InlineData("commonjsSafeImport", "main.ts")]
    public async Task UnmodifiedExtensionlessImports(string fixture, string entry)
    {
        var files = Original(fixture);
        Assert.Contains(files, f => f.Path == entry);
        var result = await Toolchain.CompileProjectAsync(entry, files);
        Assert.True(result.Succeeded, string.Join("\n", result.Diagnostics.Items.Select(static d => d.Message)));
    }

    // Make just the explicit extension
    // edit, and observe the exported result rather than a silent exit.
    [Fact]
    public async Task AdaptedDeclarationMapsMultifile()
    {
        var modules = Original("declarationMapsMultifile");
        Assert.Equal(["a.ts", "index.ts"], modules.Select(m => m.Path));
        modules[1].Text = modules[1].Text.Replace("\"./a\"", "\"./a.ts\"", StringComparison.Ordinal);
        (string Path, string Text)[] files = [.. modules, ("app.ts", """
            import { x, c } from "./index.ts";
            console.log(x.b, c.doThing({a: 7}).b);
            """)];
        CheckGraph("app.ts", files, ["app.ts -> ./index.ts", "index.ts -> ./a.ts"]);
        CheckOutput(await Toolchain.CompileProjectAndRunAsync("app.ts", files), "12 7\n");
    }

    // The same provider
    // in one project and over a serialized HIL boundary. Two import paths
    // must share the object, the counter and one evaluation of the module.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LiveDiamond(bool independent)
    {
        const string provider = """
            const local = 3;
            console.log("init");
            export let count = local;
            export const token = { value: 7 };
            export function bump(): void { count++; }
            """;
        var target = independent ? "Counter/state.ts" : "./state.ts";
        (string Path, string Text)[] client = [
            ("app.ts", $$"""
                import { count, token } from "{{target}}";
                import { current, same, bump } from "./hub.ts";
                const local = 10;
                console.log(count, token === same, local);
                bump();
                console.log(count, current);
                """),
            ("hub.ts", $$"""export { count as current, token as same, bump } from "{{target}}";""")];
        string[] edges = ["app.ts -> " + target, "app.ts -> ./hub.ts", "hub.ts -> " + target];
        const string expected = "init\n3 true 10\n4 4\n";
        if (independent)
        {
            var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Counter", [], ("state.ts", provider));
            Assert.Contains(library.Module.Declarations, file => file.Path == "state.ts");
            CheckGraph("app.ts", client, edges, target);
            CheckOutput(await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], client, "IndependentDiamond"), expected);
        }
        else
        {
            (string Path, string Text)[] files = [.. client, ("state.ts", provider)];
            CheckGraph("app.ts", files, edges);
            CheckOutput(await Toolchain.CompileProjectAndRunAsync("app.ts", files, "LocalDiamond"), expected);
        }
    }

    // Type edges do not impose an
    // initialization cycle. Both modules have their own local binding.
    [Fact]
    public async Task TypeOnlyCycle()
    {
        (string Path, string Text)[] files = [
            ("a.ts", "import type { B } from './b.ts'; export interface A { x: number } const local = 3; export function add(b: B): number { return b.y + local; }"),
            ("app.ts", "import { add } from './a.ts'; import { make } from './b.ts'; console.log(add(make({ x: 1 })));"),
            ("b.ts", "import type { A } from './a.ts'; export interface B { y: number } const local = 5; export function make(a: A): B { return { y: a.x + local }; }")];
        CheckGraph("app.ts", files, ["app.ts -> ./a.ts", "app.ts -> ./b.ts", "a.ts -> ./b.ts", "b.ts -> ./a.ts"]);
        CheckOutput(await Toolchain.CompileProjectAndRunAsync("app.ts", files), "9\n");
    }

    [Theory]
    [InlineData("import { n } from './missing.ts';", "TS2307", "Cannot find module './missing.ts'")]
    [InlineData("import m = require('./dir/index.ts');", "TS1202", "Import assignment cannot be used when targeting ECMAScript modules.")]
    [InlineData("import * as m from './dir/index.ts'; m.n = 2;", "TS2540", "read-only property")]
    [InlineData("import { n } from './dir/index.ts'; n = 2;", "TS2632", "because it is an import")]
    public async Task RejectedClient(string client, string? code, string reason)
    {
        CheckRefusal(await Toolchain.CompileProjectAsync("app.ts", ("app.ts", client), ("dir/index.ts", "export let n = 1;")), reason, code);
    }

    // A declaration alone cannot
    // authorize a call when the object lacks the exported class.
    [Fact]
    public async Task MalformedProvider()
    {
        var provider = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Parts", [], ("part.ts",
            "export interface View { value: number; } export class Base implements View { value = 7; }"));
        var linked = await LibraryObjects.ChangeAsync(provider.Module,
            unit => Assert.True(unit.Definitions.Remove(("Parts/part.ts", "Base"))));
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "App", "app.ts", [linked],
            ("app.ts", "import { Base } from 'Parts/part.ts'; class Derived extends Base {} console.log(new Derived().value);"));
        CheckRefusal(result, "Base", null);
    }
}
