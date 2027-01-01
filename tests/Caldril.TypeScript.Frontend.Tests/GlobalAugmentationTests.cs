using Caldril.Backend.Links;
using Caldril.Modules;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Checking;

namespace Caldril.TypeScript.Frontend.Tests;

// spec: CMP-HIL-006(11). Check the TypeScript program first. Even a type-only
// augmentation in a module is a level exclusion once that program checks.
public sealed class GlobalAugmentationTests
{
    private static void AssertGlobal(TypeScriptCompilation result, string source, string path)
    {
        Assert.Null(result.Image);
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Null(error.ExternalCode);
        Assert.Equal(DiagnosticRefusal.OutOfProfile, error.Refusal);
        Assert.Equal("Adding declarations with 'declare global' is not in Caldril at level 4. Export the type or value from a file and import it where needed.", error.Message);
        Assert.Equal(path, result.SourcePaths[error.Span.Source.Value - 1]);
        var start = source.IndexOf("declare global", StringComparison.Ordinal);
        Assert.Equal(start, error.Span.Start);
        // The fixtures put each block on one line, with at most one nested declaration.
        var open = source.IndexOf('{', start);
        var end = source.IndexOf('}', open);
        if (source[open..end].LastIndexOf('{') > 0)
            end = source.IndexOf('}', end + 1);
        Assert.Equal(end + 1, error.Span.End);
    }

    [Fact]
    public async Task MergesAcrossModulesAndResolvesLexicalTypes()
    {
        var project = new TypeScriptProject("app", [
            new("main.ts", "const p: Point = { x: 3, y: 4 }; console.log(p.x + p.y);"),
            new("first.ts", "type Local = number; declare global { interface Point { x: Local } }"),
            new("second.ts", "declare global { type Coord = number; } declare global { interface Point { y: Coord } }")],
            "main.ts", []);
        Assert.Empty(TypeScriptCompiler.Analyze(project.Files).Diagnostics.Items);
        var result = await Toolchain.CompileWithRuntimeAsync(project);
        Assert.Null(result.Image);
        Assert.Equal(["first.ts", "second.ts", "second.ts"],
            result.Diagnostics.Items.Select(d => result.SourcePaths[d.Span.Source.Value - 1]));
        Assert.All(result.Diagnostics.Items, d => Assert.StartsWith("Adding declarations with 'declare global' is not in Caldril at level 4.", d.Message));
    }

    [Theory]
    [InlineData("export {}; declare global { interface X {} } console.log(1);")]
    [InlineData("export {}; declare global { type Size = number } function f() { type Size = string; const s: Size = 'local'; return s; } const n: Size = 7; console.log(f() + n);")]
    public async Task TypeOnlyGlobalBlocksAreRefused(string source)
    {
        Assert.Empty(TypeScriptCompiler.Analyze([new("program.ts", source)]).Diagnostics.Items);
        AssertGlobal(await Toolchain.CompileAsync(source), source, "program.ts");
    }

    [Fact]
    public async Task AForcedModuleCanAugmentGlobalsButAScriptCannot()
    {
        const string text = "declare global { interface X {} }";
        Assert.Empty(TypeScriptCompiler.Analyze([new("main.ts", text)]).Diagnostics.Items);
        AssertGlobal(await Toolchain.CompileAsync(text), text, "program.ts");
        var script = TypeScriptCompiler.Analyze([new("main.ts", text)],
            new TypeScriptAnalysisOptions(CompilerOptions: CompilerOptions.Profile with { ModuleDetection = "legacy" }));
        Assert.Contains(script.Diagnostics.Items, d => d.ExternalCode == "TS2669" && d.Span.Start == 8 && d.Span.End == 14);
    }

    [Theory]
    [InlineData("var ambient: number")]
    [InlineData("function ambient(): number")]
    [InlineData("class C {}")]
    [InlineData("namespace N { type T = number }")]
    public async Task GlobalValueDeclarationsAreRefused(string member)
    {
        var source = $"export {{}}; declare global {{ {member} }}";
        AssertGlobal(await Toolchain.CompileAsync(source), source, "program.ts");
    }

    [Fact]
    public async Task AugmentationCannotRedeclareABuiltin()
    {
        const string source = "export {}; declare global { interface Array<T> { extra: number } }";
        AssertGlobal(await Toolchain.CompileAsync(source), source, "program.ts");
    }

    [Theory]
    [InlineData("user.ts", "declare global { var console: Console; }")]
    [InlineData("user.ts", "declare global { var other: string, console: Console; }")]
    [InlineData("user.ts", "export {}; declare global { var console: Console; }")]
    public async Task AGlobalValueCollisionIsOneErrorInTheUsersFile(string path, string text)
    {
        var result = await Toolchain.CompileWithRuntimeAsync(new("project",
            [new("main.ts", "export const x = 1;"), new(path, text)], "main.ts", []));
        AssertGlobal(result, text, path);
    }

    [Theory]
    [InlineData("declare const console: Console;")]
    [InlineData("export {}; declare const console: Console;")]
    public async Task ALocalDeclarationDoesNotRedeclareTheBuiltIn(string text)
    {
        var result = await Toolchain.CompileWithRuntimeAsync(new("project",
            [new("main.ts", "export const x = 1;"), new("locals.ts", text)], "main.ts", []));
        Assert.DoesNotContain(result.Diagnostics.Items, d => d.ExternalCode == "TS2451" ||
            d.Message.Contains("is a name of the library", StringComparison.Ordinal) ||
            d.Notes.Any(note => note.Message.StartsWith("TS2451:", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task LegalTypeScriptMergingStillGetsTheSpecificRefusal()
    {
        const string text = "export {}; declare global { interface Array<T> { extra: number } }";
        var analysis = TypeScriptCompiler.Analyze([new("user.ts", text)]);
        Assert.Empty(analysis.Diagnostics.Items);
        var result = await Toolchain.CompileWithRuntimeAsync(new("project", [new("user.ts", text)], "user.ts", []));
        AssertGlobal(result, text, "user.ts");
    }

    [Theory]
    [InlineData("interface Array<T> { extra(): number }", "items.extra()")]
    [InlineData("interface ReadonlyArray<T> { extra: number }", "0")]
    [InlineData("interface String { extra: number }", "text.extra")]
    [InlineData("interface Number { extra: number }", "(1).extra")]
    [InlineData("interface Map<K, V> { extra: V }", "map.extra")]
    [InlineData("interface Set<T> { extra: T }", "0")]
    [InlineData("interface Promise<T> { extra: T }", "0")]
    [InlineData("interface Error { extra: number }", "error.extra")]
    [InlineData("interface Math { extra: number }", "Math.extra")]
    [InlineData("interface Function { extra: number }", "0")]
    [InlineData("interface RegExp { extra: number }", "/a/.extra")]
    [InlineData("interface Date { extra: number }", "0")]
    [InlineData("interface SymbolConstructor { extra: number }", "0")]
    [InlineData("function extra(): number", "0")]
    [InlineData("const extra: number", "0")]
    [InlineData("class Extra { count: number }", "0")]
    public async Task ARefusedAugmentationIsTheOnlyError(string member, string use)
    {
        var text = $$"""
            export {};
            declare global { {{member}} }
            const items = [3, 1, 2].map((item) => item + 1).filter((item) => item > 1);
            const text = "a,b".split(",").join("-");
            const map = new Map<string, number>([["a", 1]]);
            const set = new Set([1, 2]);
            const error = new RangeError("no");
            const parts = /a(b)/.exec("ab");
            const day = new Date(0);
            async function later(): Promise<number> { return Math.max(...items) + set.size; }
            function* counted(): Generator<number> { yield* items; }
            for (const [key, value] of map) console.log(key, value, text.length);
            for (const item of counted()) console.log(item, error.message, parts === null, day.getTime());
            console.log(await later(), {{use}});
            """;
        AssertGlobal(await Toolchain.CompileAsync(text), text, "program.ts");
    }

    [Fact]
    public async Task ChecksMergedProperties()
    {
        var result = await Toolchain.CompileProjectAsync("main.ts",
            ("main.ts", "const p: Point = { x: 1 };"),
            ("first.ts", "declare global { interface Point { x: number } }"),
            ("second.ts", "declare global { interface Point { y: number } }"));
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.ExternalCode == "TS2741" && d.Message.Contains("Point"));
    }

    [Fact]
    public async Task RejectsConflictingInterfaceMembers()
    {
        var result = await Toolchain.CompileProjectAsync("main.ts",
            ("main.ts", "declare global { interface Point { x: number } }"),
            ("second.ts", "declare global { interface Point { x: string } }"));
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.ExternalCode == "TS2717");
    }

    // a library's declarations cannot introduce global augmentations, whether
    // or not the program uses what they declare.
    [Theory]
    [InlineData("declare global { function injected(): number }", "count")]
    [InlineData("declare global { function injected(): number }", "count + injected()")]
    [InlineData("declare global { interface Array<T> { injected: number } }", "count + [1].injected")]
    public async Task RefusesAugmentationInjectedIntoLinkedDeclarations(string injected, string use)
    {
        var library = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "Lib", null, [],
            ("lib.ts", "export const count = 2;"));
        Assert.True(library.Succeeded, TypeScriptProjects.Describe(library));
        var reference = await LibraryObjects.ChangeDeclarationAsync(library.Library!, "lib.ts", text => text + "\n" + injected);
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "App", "main.ts", [reference],
            ("main.ts", $"import {{ count }} from 'Lib/lib.ts'; console.log({use});"));
        Assert.Null(result.Image);
        Assert.Equal("A library cannot add to the global types, since an import of it would change other files. Export the type from the library, and import it.",
            Assert.Single(result.Diagnostics.Items).Message);
    }

    [Theory]
    [InlineData("data.id")]
    [InlineData("data.extra")]
    public async Task ALinkedLibraryCannotAugmentAModule(string use)
    {
        var library = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "Lib", null, [], ("lib.ts", "export interface Data { id: number } export const data: Data = { id: 1 };"), ("other.ts", "export const count = 2;"));
        Assert.True(library.Succeeded, TypeScriptProjects.Describe(library));
        var reference = await LibraryObjects.ChangeDeclarationAsync(library.Library!, "other.ts",
            text => text + "\ndeclare module './lib.ts' { interface Data { extra: string } }");
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "App", "main.ts", [reference],
            ("main.ts", $"import {{ data }} from 'Lib/lib.ts'; import {{ count }} from 'Lib/other.ts'; console.log(count, {use});"));
        Assert.Null(result.Image);
        if (use == "data.extra")
            Assert.Equal("TS2339", Assert.Single(result.Diagnostics.Items).ExternalCode);
        else
            Assert.Equal("A library cannot add to another module, since an import of it would change other files. Export the type from the library, and import it.",
                Assert.Single(result.Diagnostics.Items).Message);
    }

    [Fact]
    public async Task RefusesUnpublishedLibraryAugmentation()
    {
        const string text = "declare global { interface X {} }";
        AssertGlobal(await Toolchain.CompileProjectAsync(null, ("lib.ts", text)), text, "project/lib.ts");
    }
}
