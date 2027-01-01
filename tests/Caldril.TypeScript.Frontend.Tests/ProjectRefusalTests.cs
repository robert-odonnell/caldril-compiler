using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

// Check project diagnostics and the runtime behavior of imports with live bindings.
public sealed class ProjectRefusalTests
{
    private static async Task<Diagnostic> RefusedAsync(string? main, string message, string? code, string inFile, params (string Path, string Text)[] files)
    {
        var compilation = await Toolchain.CompileProjectAsync(main, files);
        Assert.Null(compilation.Image);
        var described = string.Join("\n", compilation.Diagnostics.Items.Select(static d => $"{d.ExternalCode} {d.Message}"));
        var found = compilation.Diagnostics.Items.FirstOrDefault(d => (d.Message.Contains(message, StringComparison.Ordinal) ||
            d.Notes.Any(note => note.Message.Contains(message, StringComparison.Ordinal))));
        Assert.True(found is not null, $"No diagnostic contains \"{message}\":\n{described}");
        Assert.Equal(code, found.ExternalCode);
        Assert.Equal(inFile, compilation.SourcePaths[found.Span.Source.Value - 1]);
        return found;
    }

    // spec: CMP-SOURCE-005(6), CMP-SOURCE-006(3,4). The project supplies
    // advice on the checker's diagnostic at the unresolved specifier.
    internal static void UnresolvedImport(TypeScriptCompilation compilation, string message, string file)
    {
        Assert.Null(compilation.Image);
        var checker = Assert.Single(compilation.Diagnostics.Items);
        Assert.Equal(DiagnosticCode.TypeCheckError, checker.Code);
        Assert.Equal("TS2307", checker.ExternalCode);
        Assert.Equal(file, compilation.SourcePaths[checker.Span.Source.Value - 1]);
        var advice = Assert.Single(checker.Notes);
        Assert.Equal(message, advice.Message);
        Assert.Equal(checker.Span, advice.Span);
    }

    internal static (string Path, string Text)[] ApplyFix(DiagnosticFix fix, (string Path, string Text)[] files)
    {
        var edited = files.ToArray();
        foreach (var edit in fix.Edits.OrderByDescending(static edit => edit.Span.Start)
                     .ThenByDescending(static edit => edit.Span.Length))
        {
            var index = edit.Span.Source.Value - 1;
            var (path, text) = edited[index];
            edited[index] = (path, text[..edit.Span.Start] + edit.Replacement + text[edit.Span.End..]);
        }
        return edited;
    }

    // spec: CMP-SOURCE-006(3). Verify the refusal at the original
    // import graph, then execute the compiler's proposed repair.
    internal static async Task<(string Path, string Text)[]> WithRequiredImportAsync(
        string rule, params (string Path, string Text)[] files)
    {
        var refused = await Toolchain.CompileProjectAsync("app.ts", files);
        Assert.Null(refused.Image);
        var diagnostic = Assert.Single(refused.Diagnostics.Items);
        Assert.Equal(DiagnosticRefusal.OutOfProfile, diagnostic.Refusal);
        Assert.Equal(rule, diagnostic.Rule);
        return ApplyFix(Assert.Single(diagnostic.Fixes), files);
    }

    private static async Task PrintsAsync(string expected, params (string Path, string Text)[] files)
    {
        var run = await Toolchain.CompileProjectAndRunAsync("app.ts", files);
        Assert.Equal((0, expected), (run.ExitCode, run.StandardOutput));
    }

    // spec: CMP-HIL-013(3,4), CMP-HIL-005(8). A direct uninitialized
    // read is refused at level 4. At level 3 the read must trap.
    private static async Task DirectEarlyReadAsync(string file, string name, params (string Path, string Text)[] files)
    {
        var refused = await Toolchain.CompileProjectAsync("app.ts", files);
        Assert.Null(refused.Image);
        var diagnostic = Assert.Single(refused.Diagnostics.Items);
        Assert.Equal(file, refused.SourcePaths[diagnostic.Span.Source.Value - 1]);
        Assert.Equal(DiagnosticRefusal.OutOfProfile, diagnostic.Refusal);
        Assert.StartsWith("Reading a binding or field before it is known to be initialized is not in Caldril at level 4.",
            diagnostic.Message, StringComparison.Ordinal);
        await EarlyReadAsync(file, name, files);
    }

    private static async Task EarlyReadAsync(string file, string name, (string Path, string Text)[] files)
    {
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [], files, expectedTrap: "NullDeref");
        Assert.Equal((1, ""), (run.ExitCode, run.StandardOutput));
        Assert.StartsWith($"trap NullDeref: {file}:", run.StandardError, StringComparison.Ordinal);
        Assert.Contains(name == "C" ? "FirstValue of class C" : $"'{name}' is read before its declaration has run",
            run.StandardError, StringComparison.Ordinal);
    }

    // ---- resolution against the manifest ------------------------------------------------

    [Fact]
    public async Task ASpecifierNamingNoListedFileIsRefusedListingTheFiles()
    {
        var compilation = await Toolchain.CompileProjectAsync("app.ts",
            ("app.ts", "import { a } from \"./missing.ts\";\nconsole.log(a);"),
            ("a.ts", "export const a = 1;"));
        UnresolvedImport(compilation, "The project lists the files app.ts, a.ts.", "app.ts");
    }

    // A directory path names only the directory's index.ts, never a file beside it.
    [Theory]
    [InlineData("'./lib/a/.'", "Cannot find module './lib/a/.'")]
    [InlineData("'./lib/a/'", "Cannot find module './lib/a/'")]
    [InlineData("'./lib/a.d.ts'", "A declaration file cannot be imported without 'import type'.", "TS2846")]
    public async Task ADirectoryOrDeclarationPathNamesNoSourceFile(string literal, string text, string code = "TS2307")
    {
        await RefusedAsync("app.ts", text, code, "app.ts",
            ("app.ts", $"import {{ a }} from {literal};\nconsole.log(a);"), ("lib/a.ts", "export const a = 1;"));
    }

    [Fact]
    public async Task ASpecifierLeavingTheProjectIsRefused()
    {
        await RefusedAsync("src/app.ts", "Cannot find module '../../a.ts'", "TS2307", "src/app.ts",
            ("src/app.ts", "import { a } from \"../../a.ts\";\nconsole.log(a);"),
            ("a.ts", "export const a = 1;"));
    }

    [Fact]
    public async Task ABareSpecifierNamingNoReferenceIsRefused()
    {
        await RefusedAsync("app.ts", "Cannot find module 'lodash'", "TS2307", "app.ts",
            ("app.ts", "import { a } from \"lodash\";\nconsole.log(a);"));
    }

    // spec: CMP-HIL-023(2,3). Two libraries importing the same file
    // expose the very namespace object the app imports directly.
    [Fact]
    public async Task ALibrarySharesItsImportedModuleObjectWithTheApp()
    {
        var units = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Units", [],
            ("length.ts", "export const metre = 1;"));
        var other = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Other", [units],
            ("other.ts", "import * as units from 'Units/length.ts'; export function copy(): object { return units; }"));
        var mirror = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Mirror", [units],
            ("mirror.ts", "import * as lengths from 'Units/length'; export function view(): object { return lengths; }"));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [mirror, units, other], [("app.ts", """
            import { copy } from "Other/other.ts";
            import { view } from "Mirror/mirror.ts";
            import * as units from "Units/length.ts";
            const alias = units;
            console.log(copy() === view(), copy() === alias, view() === units, alias.metre);
            """)]);
        Assert.Equal("true true true 1\n", run.StandardOutput);
    }

    [Fact]
    public async Task AProjectsOwnFilesAreImportedByRelativeSpecifiers()
    {
        var compilation = await Toolchain.CompileProjectAsync("app.ts",
            ("app.ts", "import { a } from \"project/a.ts\";\nconsole.log(a);"),
            ("a.ts", "export const a = 1;"));
        UnresolvedImport(compilation, "A project's own files are imported by relative specifiers, such as './a.ts'.", "app.ts");
    }

    [Fact]
    public async Task ASingleSourceCannotImportUnlistedSourceFiles()
    {
        var compilation = await Toolchain.CompileAsync("import { a } from \"./a.ts\";\nconsole.log(a);");
        Assert.Null(compilation.Image);
        UnresolvedImport(compilation, "The project lists the files program.ts.", "program.ts");
    }

    [Fact]
    public async Task ANameTheTargetDoesNotExportIsRefused()
    {
        await RefusedAsync("app.ts", "Module '\"a\"' declares 'hidden' locally, but it is not exported.", "TS2459", "app.ts",
            ("app.ts", "import { hidden } from \"./a.ts\";\nconsole.log(hidden);"),
            ("a.ts", "const hidden = 1;\nexport const shown = hidden;"));
    }

    // ---- import type (items 40 and 53). Core/module.ts has the imports without `type` ------

    [Fact]
    public async Task ATypeOnlyImportUsedAsAValueIsRefused()
    {
        await RefusedAsync("app.ts", "'f' cannot be used as a value because it was imported using 'import type'.", "TS1361", "app.ts",
            ("app.ts", "import type { f } from \"./a.ts\";\nf();"),
            ("a.ts", "export function f(): void {}"));
    }

    [Fact]
    public async Task ANamespaceKeepsItsPromiseExport()
    {
        await PrintsAsync("1\n",
            ("app.ts", "import * as m from './a.ts'; const value = m; console.log(await value.p);"),
            ("a.ts", "export const p = Promise.resolve(1);"));
    }

    [Theory]
    [InlineData("m", "value.N.x")]
    [InlineData("m.N", "value.x")]
    public async Task ImportedSourceNamespacesAreValues(string value, string read)
    {
        await PrintsAsync("1\n",
            ("app.ts", $"import * as m from './a.ts'; const value = {value}; console.log({read});"),
            ("a.ts", "export namespace N { export const x = 1; }"));
    }

    // spec: CMP-HIL-006(11)
    [Fact]
    public async Task QuotedModuleCannotAugmentValues()
    {
        await RefusedAsync("app.ts", "Adding members with 'declare module' is not in Caldril at level 4. Define and export the members in the module itself.", null, "app.ts",
            ("app.ts", "import './a.ts'; declare module './a.ts' { export const extra: number; }"),
            ("a.ts", "export const x = 1;"));
    }

    // spec: CMP-HIL-006(12)
    [Fact]
    public async Task NamespaceValueCannotBecomeAWritableView()
    {
        await RefusedAsync("app.ts", "readonly", null, "app.ts",
            ("app.ts", "import * as m from './a.ts'; function write(v: { n: number }): void { v.n = 3; } write(m);"),
            ("a.ts", "export let n = 1;"));
    }

    [Fact]
    public async Task NamespaceValueOmitsAnErasedReExport()
    {
        await PrintsAsync("1 false\n",
            ("app.ts", "import * as m from './hub.ts'; const value = m; console.log(value.other, 'n' in value);"),
            ("hub.ts", "export const other = 1; export type { n } from './a.ts';"),
            ("a.ts", "export const n = 1;"));
    }

    [Fact]
    public async Task ErasedNamespaceCannotExposeANestedModuleObject()
    {
        var refused = await RefusedAsync("app.ts", "'erased' cannot be used as a value because it was exported using 'export type'.", "TS1362", "app.ts",
            ("app.ts", "import { erased } from './hub.ts'; const value = erased.child;"),
            ("hub.ts", "export type * as erased from './middle.ts';"),
            ("middle.ts", "export * as child from './a.ts';"),
            ("a.ts", "export const n = 1;"));
        Assert.Equal(DiagnosticRefusal.None, refused.Refusal);
    }

    [Fact]
    public async Task AnImporterCannotAssignAnImport()
    {
        await RefusedAsync("app.ts", "Cannot assign to 'count' because it is an import.", "TS2632", "app.ts",
            ("app.ts", "import { count } from \"./a.ts\";\ncount = 2;"),
            ("a.ts", "export let count = 1;"));
    }

    [Fact]
    public async Task AnImporterCannotAssignAModuleObjectsMember()
    {
        await RefusedAsync("app.ts", "Cannot assign to 'count' because it is a read-only property.", "TS2540", "app.ts",
            ("app.ts", "import * as m from \"./a.ts\";\nm.count = 2;"),
            ("a.ts", "export let count = 1;"));
    }

    [Fact]
    public async Task TwoExportStarSourcesOfOneNameAreRefusedAtTheReExport()
    {
        await RefusedAsync("app.ts", "Module \"./a.ts\" has already exported a member named 'z'.", "TS2308", "hub.ts",
            ("app.ts", "import { w } from \"./hub.ts\";\nconsole.log(w);"),
            ("hub.ts", "export * from \"./a.ts\";\nexport * from \"./b.ts\";"),
            ("a.ts", "export const z = 1;\nexport const w = 0;"),
            ("b.ts", "export const z = 2;"));
    }

    [Fact]
    public async Task AFunctionReadsAModuleLevelLetWithoutAnInitializerOnceItIsAssigned()
    {
        var early = await TypeScriptProjects.RunAsync(TestLevel.Level3, [], [("app.ts", "let n: number;\nfunction f(): number { return n; }\nn = 1;\nconsole.log(f());")], "LetRead");
        Assert.True(early.ExitCode == 0, early.StandardError);
        Assert.Equal("1\n", early.StandardOutput.ReplaceLineEndings("\n"));
        early = await TypeScriptProjects.RunAsync(TestLevel.Level3, [], [("app.ts", "let n: number;\nfunction f(): number { return n; }\nconsole.log(f());\nn = 1;")], "LetReadEarly", expectedTrap: "NullDeref");
        Assert.Contains("'n' is read before it is assigned", early.StandardError);
    }

    // CMP-HIL-024. Entering through a.ts evaluates b.ts while a.ts is uninitialized.
    [Theory]
    [InlineData("export const x = 1;", "import { x } from \"./a.ts\";\nexport const y = x + 1;", "x")]
    [InlineData("export const x = 1;", "import { x } from \"./a.ts\";\nexport const y = { x };", "x")]
    [InlineData("export const x = 1;", "import * as a from \"./a.ts\";\nexport const y = a.x;", "x")]
    [InlineData("export default 1 + 1;", "import x from \"./a.ts\";\nexport const y = x;", "default")]
    [InlineData("export class C { static n: number[] = []; }", "import { C } from \"./a.ts\";\nexport const y = C.n;", "C")]
    [InlineData("export let x = 1;", "import { x } from \"./a.ts\";\nexport const y = [1].map(n => n);\nif (x > 0) { console.log(\"b\"); }", "x")]
    public async Task ATopLevelReadOfALaterFileOfTheCycleTraps(string a, string b, string name)
    {
        await DirectEarlyReadAsync("b.ts", name,
            ("app.ts", "import './a.ts';"),
            ("a.ts", "import './b.ts';\n" + a),
            ("b.ts", b));
    }

    [Fact]
    public async Task EnteringTheCycleAtTheReadingFileOrdersTheRead()
    {
        await PrintsAsync("2\n",
            ("app.ts", "import { y } from './b.ts'; import './a.ts'; console.log(y);"),
            ("a.ts", "import './b.ts'; export const x = 1;"),
            ("b.ts", "import { x } from './a.ts'; export const y = x + 1;"));
    }

    [Fact]
    public async Task ASiblingOnTheCycleConstructedLaterTrapsAtTheRead()
    {
        await DirectEarlyReadAsync("f.ts", "g",
            ("app.ts", "import './k.ts';"),
            ("k.ts", "import './f.ts';\nexport { g } from './g.ts';"),
            ("f.ts", "import { g } from './k.ts';\nexport const f = g;"),
            ("g.ts", "import './k.ts';\nexport const g = 1;"));
    }

    [Fact]
    public async Task AFileReadingItsOwnLaterBindingThroughItsNamespaceTraps()
    {
        await DirectEarlyReadAsync("a.ts", "x",
            ("app.ts", "import './a.ts';"), ("a.ts", "import * as self from './a.ts';\nconst early = self.x;\nexport const x = 1;"));
    }

    [Fact]
    public async Task AnImportCycleCannotOrderTwoEffects()
    {
        var refused = await RefusedAsync("app.ts", "both do something when they are loaded, and import each other", null, "b.ts",
            ("app.ts", "import './a.ts';"),
            ("a.ts", "import './b.ts';\nconsole.log('a');"),
            ("b.ts", "import './a.ts';\nconsole.log('b');"));
        Assert.Equal("effectful-files-in-cycle", refused.Rule);
        Assert.Empty(refused.Fixes);
        // Leave the cycle intact and request both effects from one file.
        await PrintsAsync("b\na\n",
            ("app.ts", "import './a.ts';"),
            ("a.ts", "import { log } from './b.ts'; log(); console.log('a');"),
            ("b.ts", "import './a.ts'; export function log(): void { console.log('b'); }"));
    }

    [Theory]
    [InlineData("{ k }", "k")]
    [InlineData("* as a", "a.k")]
    public async Task ACallThatReadsALaterConstantOfTheCycleTrapsOnlyWhenEarly(string names, string read)
    {
        (string, string)[] Files(string entry) => [
            ("app.ts", $"import './{entry}.ts';\nimport './other.ts';"),
            ("a.ts", "import './b.ts';\nexport const k = 1;"),
            ("b.ts", $"import {names} from './a.ts';\nfunction get(): number {{ return {read}; }}\nexport const y = get(); console.log(y);"),
            ("other.ts", "console.log('other');")];
        await EarlyReadAsync("b.ts", "k", await WithRequiredImportAsync("unordered-effectful-files", Files("a")));
        await PrintsAsync("1\nother\n", await WithRequiredImportAsync("unordered-effectful-files", Files("b")));
    }

    [Fact]
    public async Task TwoEffectfulFilesNeedAnImportBetweenThem()
    {
        var ordered = await WithRequiredImportAsync("unordered-effectful-files",
            ("app.ts", "import './log.ts';\nimport './audit.ts';\nconsole.log('main');"),
            ("log.ts", "console.log('log');"),
            ("audit.ts", "console.log('audit');"));
        await PrintsAsync("audit\nlog\nmain\n", ordered);
        await PrintsAsync("log\naudit\nmain\n",
            ("app.ts", "import './log.ts';\nimport './audit.ts';\nconsole.log('main');"),
            ("log.ts", "console.log('log');"),
            ("audit.ts", "import './log.ts'; console.log('audit');"));
    }

    [Fact]
    public async Task AnEffectfulFileTheProgramDoesNotReachNeedsAnImport()
    {
        var ordered = await WithRequiredImportAsync("unreached-effectful-file",
            ("app.ts", "console.log('main');"), ("dead.ts", "let n = 1;\nn = 2; console.log(n);"));
        await PrintsAsync("2\nmain\n", ordered);
    }

    [Fact]
    public async Task AnotherFileCanReadTheEntryBindingAfterInitialization()
    {
        await PrintsAsync("1\n",
            ("app.ts", "import { f } from './lib.ts';\nexport const k = 1;\nconsole.log(f());"),
            ("lib.ts", "import { k } from './app.ts';\nexport function f(): number { return k; }"));
    }

    [Fact]
    public async Task TopLevelAwaitDelaysTheImporter()
    {
        await PrintsAsync("1\n",
            ("app.ts", "import { v } from './a.ts';\nconsole.log(v);"),
            ("a.ts", "async function one(): Promise<number> { return 1; }\nexport const v = await one();"));
    }

    // ---- forms the profile leaves out ---------------------------------------------------------

    [Fact]
    public async Task ImportEqualsRequireIsRefused()
    {
        await RefusedAsync("app.ts", "Import assignment cannot be used when targeting ECMAScript modules.", "TS1202", "app.ts",
            ("app.ts", "import a = require(\"./a.ts\");\nconsole.log(1);"),
            ("a.ts", "export const a = 1;"));
    }

    [Fact]
    public async Task ExportEqualsIsRefused()
    {
        await RefusedAsync("app.ts", "Export assignment cannot be used when targeting ECMAScript modules.", "TS1203", "a.ts",
            ("app.ts", "console.log(1);"),
            ("a.ts", "const a = 1;\nexport = a;"));
    }

    [Fact]
    public async Task DynamicImportIsRefused()
    {
        await RefusedAsync("app.ts", "Dynamic import with `import()` is not in Caldril at level 4. Use a static import declaration.", null, "app.ts",
            ("app.ts", "async function load(): Promise<void> { await import(\"./a.ts\"); }\nawait load();"),
            ("a.ts", "export const a = 1;"));
    }

    [Fact]
    public async Task ImportEqualsOfAMissingNamespaceIsRefused()
    {
        await RefusedAsync("app.ts", "Cannot find namespace 'Foo'.", "TS2503", "app.ts",
            ("app.ts", "import m = Foo.Bar;\nconsole.log(1);"));
    }


    // spec: CMP-HIL-006(12)
    [Fact]
    public async Task NamespaceAliasCanStillBeRead()
    {
        await PrintsAsync("1 1\n",
            ("app.ts", "import * as m from './a.ts'; const alias=m; function read(v:{n:number}){return v.n} console.log(read(alias),m.n);"),
            ("a.ts", "export let n=1;"));
        await RefusedAsync("app.ts", "readonly", null, "app.ts",
            ("app.ts", "import * as m from './a.ts'; const alias=m; function write(v:{n:number}){v.n=2} write(alias);"),
            ("a.ts", "export let n=1;"));
    }
}
