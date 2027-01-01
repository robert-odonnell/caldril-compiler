using System.Globalization;
using System.Text.Json;
using Caldril.Compiler.Driver;
using Caldril.Diagnostics;
using Caldril.Tools.IndexTool;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class IndexCommandTests
{
    [Fact]
    public async Task ProjectAndCommandReferencesIndexPublishedDeclarationsOnly()
    {
        using var root = TestDirectories.Create("index-objects");
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [],
            ("math.ts", "import { type Pair } from './sub.ts'; export function sum(p: Pair): number { return p.x + p.y; }"),
            ("sub.ts", "export interface Pair { x: number; y: number; }"));
        var file = Path.Combine(root.FullName, "Lib.rhil");
        File.Copy(library.Path, file);
        var manifest = Path.Combine(root.FullName, "app.rproj");
        var main = Path.Combine(root.FullName, "main.ts");
        File.WriteAllText(manifest, "module: App\nlanguage: typescript\nmain: main.ts\nfiles:\n  main.ts\nreferences:\n  Lib.rhil\n");
        File.WriteAllText(main, "import { sum } from 'Lib/math.js'; const value = sum({x: 2, y: 3});");

        var project = Index(root, "project.jsonl", manifest);
        var direct = Index(root, "direct.jsonl", main, "-r", file);
        Assert.Equal(File.ReadAllBytes(project), File.ReadAllBytes(direct));
        var rows = Read(project);
        Assert.DoesNotContain(rows, row => Kind(row, "diagnostic"));
        const string path = "@rhil/Lib/math.ts.d.ts";
        Assert.Equal(["caldril", path, "@rhil/Lib/sub.ts.d.ts"], rows[0].GetProperty("libraries").EnumerateArray().Select(item => item.GetString()));
        Assert.Contains(rows, row => Kind(row, "edge") && row.GetProperty("edgeKind").GetString() == "calls" &&
            row.GetProperty("to").GetProperty("path").GetString() == path);
        Assert.Contains(Read(Index(root, "without.jsonl", main)), row => Kind(row, "diagnostic"));
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        Assert.Equal(0, IndexToolApplication.Run(["declarations", file], output, TextWriter.Null));
        var declarations = JsonSerializer.Deserialize<JsonElement>(output.ToString());
        Assert.Equal(library.Name, declarations.GetProperty("module").GetString());
        Assert.Equal(library.Module.Digest, declarations.GetProperty("digest").GetString());
        var text = declarations.GetProperty("files")[0].GetProperty("text").GetString()!;
        Assert.Contains("declare function sum", text);
        Assert.DoesNotContain("return p.x", text);

        Assert.NotEqual(0, IndexToolApplication.Run(["index", manifest, "--out", file], TextWriter.Null, TextWriter.Null));
        Assert.Equal(File.ReadAllBytes(library.Path), File.ReadAllBytes(file));
        File.WriteAllBytes(file, [1, 2, 3]);
        Assert.NotEqual(0, IndexToolApplication.Run(["index", manifest, "--out", project], TextWriter.Null, TextWriter.Null));
        Assert.Equal(File.ReadAllBytes(direct), File.ReadAllBytes(project));
    }

    [Fact]
    public async Task RuntimeIndexExposesOnlyPublicImports()
    {
        using var root = TestDirectories.Create("index-runtime");
        var (_, path) = await Toolchain.RuntimeLibraryBuild.Value;
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        Assert.Equal(0, IndexToolApplication.Run(["declarations", path], output, TextWriter.Null));
        var rows = JsonSerializer.Deserialize<JsonElement>(output.ToString()).GetProperty("files");
        Assert.Equal(["args.ts", "clock.ts", "console.ts", "fs.ts", "utf8.ts"],
            rows.EnumerateArray().Select(file => file.GetProperty("path").GetString()).Order(StringComparer.Ordinal));
        var main = Path.Combine(root.FullName, "main.ts");
        File.WriteAllText(main, "import { nowMs } from 'caldril:clock'; const value = nowMs();");
        var index = Read(Index(root, "runtime.jsonl", main, "--reference", path));
        Assert.DoesNotContain(index, row => Kind(row, "diagnostic"));
        Assert.Equal("@rhil/Caldril.TypeScript.Runtime/clock.ts.d.ts", Symbol(index, "nowMs").GetProperty("key").GetProperty("path").GetString());
    }

    [Fact]
    public void ProjectIndexMatchesGoldenBytesOnBothRuns()
    {
        using var root = TestDirectories.Create("index-project");
        var fixture = Path.Combine(AppContext.BaseDirectory, "IndexFixture");
        var manifest = Path.Combine(fixture, "Sample.rproj");
        var first = Index(root, "first.jsonl", manifest);
        var second = Index(root, "second.jsonl", manifest);
        Assert.Equal(File.ReadAllBytes(Path.Combine(fixture, "expected.jsonl")), File.ReadAllBytes(first));
        Assert.Equal(File.ReadAllBytes(first), File.ReadAllBytes(second));

        var rows = Read(first);
        var card = Symbol(rows, "Card");
        var show = Symbol(rows, "show");
        Assert.Equal(2, card.GetProperty("declarations").GetArrayLength());
        Assert.Equal(3, show.GetProperty("declarations").GetArrayLength());
        Assert.Equal(2, rows.Count(row => Named(row, "text")));
        Assert.Contains(rows, row => Kind(row, "reference") && row.GetProperty("path").GetString() == "src/main.ts" &&
            Key(row) == Key(show));
        Assert.Contains(rows, row => Kind(row, "reference") && row.GetProperty("write").GetBoolean());
        Assert.Contains(rows, row => Kind(row, "diagnostic") && row.GetProperty("code").GetString() == "TS2322");
    }

    [Fact]
    public void IndexReportsConstEnumValueUsedInAQualifiedTypeQuery()
    {
        using var root = TestDirectories.Create("index-const-enum");
        var file = Path.Combine(root.FullName, "main.ts");
        File.WriteAllText(file, "const enum E { A } type T = typeof E.A;");
        var rows = Read(Index(root, "errors.jsonl", file));
        var error = Assert.Single(rows, row => Kind(row, "diagnostic"));
        Assert.Equal("TS2475", error.GetProperty("code").GetString());
        Assert.Equal("error", error.GetProperty("category").GetString());
        Assert.Equal("main.ts", error.GetProperty("path").GetString());
        Assert.Equal(35, error.GetProperty("start").GetInt32());
        Assert.Equal(36, error.GetProperty("end").GetInt32());
        Assert.Contains(rows, row => Named(row, "T"));

        File.WriteAllText(file, "const enum E { A } type T = (typeof E)['A'];");
        Assert.DoesNotContain(Read(Index(root, "valid.jsonl", file)), row => Kind(row, "diagnostic"));
    }

    [Fact]
    public void SymbolAndDeclarationKeysSurviveAnEditAboveTheOverloads()
    {
        using var root = TestDirectories.Create("index-edit");
        var path = Path.Combine(root.FullName, "model.ts");
        var source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "IndexFixture", "src", "model.ts"));
        const string insertion = "// unrelated\nexport const added = 0;\n";
        File.WriteAllText(path, source);
        var before = Read(Index(root, "before.jsonl", path));
        File.WriteAllText(path, insertion + source);
        var after = Read(Index(root, "after.jsonl", path));

        foreach (var name in new[] { "Card", "show" })
        {
            var first = Symbol(before, name);
            var second = Symbol(after, name);
            Assert.Equal(Key(first), Key(second));
            var original = first.GetProperty("declarations").EnumerateArray().ToArray();
            var changed = second.GetProperty("declarations").EnumerateArray().ToArray();
            Assert.Equal(original.Length, original.Select(Key).Distinct().Count());
            Assert.Equal(original.Select(Key), changed.Select(Key));
            Assert.Equal(original[0].GetProperty("start").GetInt32() + insertion.Length,
                changed[0].GetProperty("start").GetInt32());
        }
    }

    [Fact]
    public async Task ARefusedProgramStillIndexesWithoutProfileDiagnostics()
    {
        using var root = TestDirectories.Create("index-refused");
        const string source = "var value = 42; value;";
        var compiled = await CompileAsync(source);
        Assert.Null(compiled.Image);
        Assert.Contains(compiled.Diagnostics.Items, diagnostic => diagnostic.Refusal == DiagnosticRefusal.OutOfProfile);
        var path = Path.Combine(root.FullName, "main.ts");
        File.WriteAllText(path, source);
        var rows = Read(Index(root, "index.jsonl", path));
        var value = Symbol(rows, "value");
        Assert.Contains(rows, row => Kind(row, "reference") && Key(row) == Key(value));
        Assert.DoesNotContain(rows, row => Kind(row, "diagnostic"));
    }

    [Fact]
    public void IndexingCleanFilesCannotCompileOrEmitAModule()
    {
        using var root = TestDirectories.Create("index-only");
        var model = Path.Combine(root.FullName, "model.ts");
        var main = Path.Combine(root.FullName, "main.ts");
        File.WriteAllText(model, "export const value = 42;");
        File.WriteAllText(main, "import { value } from './model'; const result = value;");
        var before = CompilationDriftGuard.CompletedHere;
        var rows = Read(Index(root, "index.jsonl", main, model));
        Assert.Equal(before, CompilationDriftGuard.CompletedHere);
        Assert.DoesNotContain(rows, row => Kind(row, "diagnostic"));
        Assert.Contains(rows, row => Named(row, "result"));
        Assert.Empty(Directory.EnumerateFiles(root.FullName, "*.rmod", SearchOption.AllDirectories));
    }

    [Fact]
    public void ModuleFormatsIndexAsExplicitFilesOrAsAnalysisProjectSources()
    {
        using var root = TestDirectories.Create("index-formats");
        var main = Path.Combine(root.FullName, "entry.tsx");
        var first = Path.Combine(root.FullName, "first.mts");
        var second = Path.Combine(root.FullName, "second.cts");
        var manifest = Path.Combine(root.FullName, "Sample.rproj");
        const string text = "module: Sample\nlanguage: typescript\nfiles:\n  entry.tsx\n  first.mts\n  second.cts\n";
        File.WriteAllText(manifest, text);
        File.WriteAllText(main, """
            import { a } from './first.mjs';
            import { b } from './second.cjs';
            const total = a + b;
            declare function Total(props: { value: number }): unknown;
            const view = <Total value={total} />;
            """);
        File.WriteAllText(first, "export const a = 1;");
        File.WriteAllText(second, "export const b = 2;");
        var byProject = Index(root, "project.jsonl", manifest, "--jsx", "preserve");
        var byFiles = Index(root, "files.jsonl", main, first, second, "--jsx", "preserve");
        Assert.Equal(File.ReadAllBytes(byFiles), File.ReadAllBytes(byProject));
        var rows = Read(byFiles);
        Assert.DoesNotContain(rows, row => Kind(row, "diagnostic"));
        foreach (var name in new[] { "Total", "value", "total" })
        {
            var key = Key(Symbol(rows, name));
            Assert.Contains(rows, row => Kind(row, "reference") && Key(row) == key);
        }

        // The same manifest is still invalid for a regular build.
        var diagnostics = new DiagnosticBag();
        Assert.Null(ProjectManifestParser.Parse(manifest, text, diagnostics));
        Assert.True(diagnostics.HasErrors);
    }

    [Fact]
    public void ModuleDeclarationsCanBeSelectedAsAnalysisLibraries()
    {
        using var root = TestDirectories.Create("index-module-libraries");
        var source = Path.Combine(root.FullName, "main.ts");
        var library = Path.Combine(root.FullName, "shared.d.mts");
        var other = Path.Combine(root.FullName, "legacy.d.cts");
        File.WriteAllText(source, """
            import { current } from './shared.mjs';
            import { prior } from './legacy.cjs';
            const total: number = current + prior;
            """);
        File.WriteAllText(library, "export declare const current: number;");
        File.WriteAllText(other, "export declare const prior: number;");
        var rows = Read(Index(root, "output.jsonl", source, "--lib", library, "--lib", other));
        Assert.Equal(["shared.d.mts", "legacy.d.cts"], rows[0].GetProperty("libraries").EnumerateArray().Select(path => path.GetString()));
        foreach (var name in new[] { "current", "prior" })
        {
            var key = Key(Symbol(rows, name));
            Assert.Contains(rows, row => Kind(row, "reference") && Key(row) == key && row.GetProperty("path").GetString() == "main.ts");
        }
        Assert.DoesNotContain(rows, row => Kind(row, "diagnostic") && row.GetProperty("code").GetString() == "TS2307");
    }

    [Fact]
    public void ManifestDoesNotFollowImportsOrDeclarationsOnDisk()
    {
        using var root = TestDirectories.Create("index-inputs");
        var manifest = Path.Combine(root.FullName, "Sample.rproj");
        File.WriteAllText(manifest, "module: Sample\nlanguage: typescript\nmain: main.ts\nfiles:\n  main.ts\n");
        File.WriteAllText(Path.Combine(root.FullName, "extra.ts"), "export const unlisted = 1;");
        File.WriteAllText(Path.Combine(root.FullName, "extra.d.ts"), "declare const implicitGlobal: number;");
        File.WriteAllText(Path.Combine(root.FullName, "main.ts"), """
            /// <reference path="extra.d.ts" />
            import { unlisted } from "./extra";
            const result = unlisted + implicitGlobal;
            """);
        var rows = Read(Index(root, "index.jsonl", manifest));
        Assert.Single(rows, row => Kind(row, "file"));
        Assert.Contains(rows, row => Kind(row, "diagnostic") && row.GetProperty("code").GetString() == "TS2307");
        Assert.Contains(rows, row => Kind(row, "diagnostic") && row.GetProperty("code").GetString() == "TS2304");
    }

    [Fact]
    public void OutputUsesHalfOpenUtf16PositionsAfterTheBom()
    {
        using var root = TestDirectories.Create("index-positions");
        var path = Path.Combine(root.FullName, "main.ts");
        const string first = "// 🐟\r\n";
        const string text = first + "let value = 0;\u2028value++;";
        File.WriteAllText(path, text, new System.Text.UTF8Encoding(true));
        var rows = Read(Index(root, "index.jsonl", path));
        var file = Assert.Single(rows, row => Kind(row, "file"));
        Assert.Equal(text.Length, file.GetProperty("length").GetInt32());
        var start = text.LastIndexOf("value", StringComparison.Ordinal);
        Assert.Equal([0, first.Length, start], file.GetProperty("lineStarts").EnumerateArray().Select(n => n.GetInt32()));
        var reference = Assert.Single(rows, row => Kind(row, "reference"));
        Assert.Equal(start, reference.GetProperty("start").GetInt32());
        Assert.Equal(start + "value".Length, reference.GetProperty("end").GetInt32());
        Assert.True(reference.GetProperty("write").GetBoolean());
    }

    [Fact]
    public void CancellationLeavesTheExistingOutputIntact()
    {
        using var root = TestDirectories.Create("index-cancel");
        var path = Path.Combine(root.FullName, "main.ts");
        var output = Path.Combine(root.FullName, "index.jsonl");
        File.WriteAllText(path, "const n = 1;");
        File.WriteAllText(output, "previous index");
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var exit = IndexToolApplication.Run(["index", path, "--out", output], TextWriter.Null, error, new CancellationToken(true));
        Assert.Equal(1, exit);
        Assert.Equal("previous index", File.ReadAllText(output));
    }

    [Fact]
    public void UnexpectedFailuresAreReportedWithoutReplacingTheIndex()
    {
        using var root = TestDirectories.Create("index-failure");
        var manifest = Path.Combine(root.FullName, "broken.rproj");
        var output = Path.Combine(root.FullName, "index.jsonl");
        File.WriteAllText(manifest, "not a manifest");
        File.WriteAllText(output, "previous index");
        using var error = new FailingDiagnosticWriter();
        Assert.Equal(1, IndexToolApplication.Run(["index", manifest, "--out", output], TextWriter.Null, error));
        Assert.Contains("unexpected error while indexing", error.ToString(), StringComparison.Ordinal);
        Assert.Contains("diagnostic sink failed", error.ToString(), StringComparison.Ordinal);
        Assert.Equal("previous index", File.ReadAllText(output));
    }

    private sealed class FailingDiagnosticWriter() : StringWriter(CultureInfo.InvariantCulture)
    {
        private bool failed;

        public override void WriteLine(string? value)
        {
            if (!failed)
            {
                failed = true;
                throw new InvalidOperationException("diagnostic sink failed");
            }
            base.WriteLine(value);
        }
    }

    // spec: CMP-DRIVER-008(3), index-format.md (TypeScript index 1.1). A source that reaches a
    // limit, its own allocation budget or the parser's nesting limit, is refused with a
    // diagnostic at it; the others are indexed, and the exit status is 4. Nothing of the
    // refused sources appears beyond their file rows and those diagnostics.
    [Fact]
    public void ASourceAtALimitIsRefusedAndTheOthersAreIndexed()
    {
        using var root = TestDirectories.Create("index-limit");
        var kept = Path.Combine(root.FullName, "kept.ts");
        var deep = Path.Combine(root.FullName, "deep.ts");
        var large = Path.Combine(root.FullName, "large.ts");
        var output = Path.Combine(root.FullName, "index.jsonl");
        File.WriteAllText(kept, "export const kept = 1;");
        File.WriteAllText(deep, "const deep = " + string.Join(" + ", Enumerable.Repeat("1", 600)) + ";");
        File.WriteAllText(large, LargeSource());
        File.WriteAllText(output, "previous index");
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        Assert.Equal(4, IndexToolApplication.Run(["index", kept, deep, large, "--allocation-limit", "67108864", "--out", output],
            TextWriter.Null, error));
        Assert.Contains("deep.ts: The Bind stage cannot represent this program", error.ToString(), StringComparison.Ordinal);
        Assert.Contains("large.ts: This source was not analyzed: analyzing it allocated more than its budget of 67108864 bytes",
            error.ToString(), StringComparison.Ordinal);
        Assert.Contains("indexed 1 of 3 sources", error.ToString(), StringComparison.Ordinal);

        var rows = Read(output);
        Assert.Equal(["kept.ts", "deep.ts", "large.ts"], rows[0].GetProperty("sources").EnumerateArray().Select(path => path.GetString()));
        Assert.Equal(["kept.ts", "deep.ts", "large.ts"], rows.Where(row => Kind(row, "file")).Select(row => row.GetProperty("path").GetString()));
        Assert.Contains(rows, row => Named(row, "kept"));
        Assert.Equal([("deep.ts", "RILL0201"), ("large.ts", "RILL0203")], rows.Where(row => Kind(row, "diagnostic"))
            .Select(row => (row.GetProperty("path").GetString(), row.GetProperty("code").GetString())));
        Assert.DoesNotContain(rows, row => !Kind(row, "file") && !Kind(row, "diagnostic") && row.TryGetProperty("path", out var path) &&
            path.GetString() != "kept.ts");
        Assert.DoesNotContain(rows, row => Named(row, "v1"));
    }

    // spec: CMP-DRIVER-008(3). Only the caller's explicit option lifts the budget; usage errors
    // in it exit 2 and write nothing.
    [Fact]
    public void TheAllocationBudgetIsTheCallersToRaiseOrLift()
    {
        using var root = TestDirectories.Create("index-unlimited");
        var large = Path.Combine(root.FullName, "large.ts");
        File.WriteAllText(large, LargeSource());
        var rows = Read(Index(root, "unlimited.jsonl", large, "--allocation-limit", "unlimited"));
        Assert.Contains(rows, row => Named(row, "v1"));
        Assert.DoesNotContain(rows, row => Kind(row, "diagnostic"));
        string[][] usages = [["0"], ["-1"], ["1.5"], ["none"], ["1", "--allocation-limit", "2"]];
        foreach (var bad in usages)
        {
            var output = Path.Combine(root.FullName, "bad.jsonl");
            Assert.Equal(2, IndexToolApplication.Run(["index", large, "--allocation-limit", .. bad, "--out", output],
                TextWriter.Null, TextWriter.Null));
            Assert.False(File.Exists(output));
        }
    }

    // About 300 KB, so that analyzing it allocates far more than 64 MiB.
    private static string LargeSource() =>
        string.Concat(Enumerable.Range(1, 12000).Select(i => $"export const v{i} = \"{i}\" + {i};\n"));

    [Fact]
    public void TruncationIsRecordedAndTheIndexIncludesLaterFiles()
    {
        using var root = TestDirectories.Create("index-truncated");
        var first = Path.Combine(root.FullName, "first.ts");
        var last = Path.Combine(root.FullName, "last.ts");
        File.WriteAllText(first, "const x = ; const y = ;");
        File.WriteAllText(last, "const survives = 42;");
        var rows = Read(Index(root, "out.jsonl", first, last, "--error-limit", "1"));
        Assert.True(rows[0].GetProperty("truncated").GetBoolean());
        Assert.Single(rows, row => Kind(row, "diagnostic"));
        Assert.Contains(rows, row => Named(row, "survives"));
        Assert.Contains(rows, row => Kind(row, "type") && row.GetProperty("path").GetString() == "last.ts");
    }

    [Fact]
    public void IndexRetainsRelatedInformationAtItsOwnSpan()
    {
        using var root = TestDirectories.Create("index-notes");
        var path = Path.Combine(root.FullName, "main.ts");
        const string source = "const base = { x: 1 }; const copy = { x: 2, ...base };";
        File.WriteAllText(path, source);
        var rows = Read(Index(root, "notes.jsonl", path));
        var error = Assert.Single(rows, row => Kind(row, "diagnostic"));
        var note = Assert.Single(error.GetProperty("notes").EnumerateArray());
        Assert.Equal("main.ts", note.GetProperty("path").GetString());
        Assert.Equal("...base", source[note.GetProperty("start").GetInt32()..note.GetProperty("end").GetInt32()]);
        Assert.Equal("This spread always overwrites this property.", note.GetProperty("message").GetString());
    }

    [Fact]
    public void LibraryErrorsAndUnusedDeclarationsStayOutOfProjectRowsAndTheCap()
    {
        using var root = TestDirectories.Create("index-library");
        var library = Path.Combine(root.FullName, "a.d.ts");
        var main = Path.Combine(root.FullName, "z.ts");
        File.WriteAllText(library, Library.ProfileLibrary.Text() +
            "\ndeclare const unused: Missing; declare const used: string;");
        File.WriteAllText(main, "const n: number = used;");
        var rows = Read(Index(root, "out.jsonl", main, "--error-limit", "1", "--lib", library));
        Assert.False(rows[0].GetProperty("truncated").GetBoolean());
        Assert.Equal("TS2322", Assert.Single(rows, row => Kind(row, "diagnostic")).GetProperty("code").GetString());
        Assert.DoesNotContain(rows, row => Named(row, "unused"));
        Assert.Equal("a.d.ts", Symbol(rows, "used").GetProperty("key").GetProperty("path").GetString());
        Assert.All(rows.Where(row => row.TryGetProperty("path", out _)),
            row => Assert.Equal("z.ts", row.GetProperty("path").GetString()));
    }

    [Theory]
    [InlineData("--error-limit", "0")]
    [InlineData("--jsx", "unknown")]
    [InlineData("--module", "unknown")]
    [InlineData("--target", "unknown")]
    public void UnknownOrInvalidSettingsFailUsage(string option, string value)
    {
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        Assert.Equal(2, IndexToolApplication.Run(["index", "main.ts", option, value, "--out", "out"], TextWriter.Null, error));
    }

    [Fact]
    public async Task ExplicitLibrariesAreLocalToOneIndexRun()
    {
        using var root = TestDirectories.Create("index-libraries");
        var globals = Path.Combine(root.FullName, "globals.d.ts");
        var domain = Path.Combine(root.FullName, "domain.d.ts");
        var main = Path.Combine(root.FullName, "main.ts");
        const string source = "const total = ledger.count;";
        File.WriteAllText(main, source);
        File.WriteAllText(globals, """
            interface Array<T> { length: number; [n: number]: T; }
            interface Boolean {} interface Function {} interface CallableFunction extends Function {}
            interface NewableFunction extends Function {} interface IArguments {} interface Number {}
            interface Object {} interface RegExp {} interface String { length: number; }
            interface Ledger { count: number; }
            """);
        File.WriteAllText(domain, "declare const ledger: Ledger;");
        var before = await CompileAsync(source);
        Assert.Contains(before.Diagnostics.Items, error => error.Message.Contains("ledger", StringComparison.Ordinal));
        var custom = Read(Index(root, "custom.jsonl", main, "--lib", globals, "--lib", domain));
        Assert.Equal(["globals.d.ts", "domain.d.ts"], custom[0].GetProperty("libraries").EnumerateArray().Select(path => path.GetString()));
        Assert.DoesNotContain(custom, row => Kind(row, "diagnostic"));
        Assert.Contains(custom, row => Named(row, "ledger"));
        Assert.Contains(custom, row => Kind(row, "type") && row.GetProperty("display").GetString() == "number");
        var after = await CompileAsync(source);
        Assert.Equal(before.Diagnostics.Items.Select(error => error.Message), after.Diagnostics.Items.Select(error => error.Message));
        var defaults = Read(Index(root, "defaults.jsonl", main));
        Assert.Contains(defaults, row => Kind(row, "diagnostic") && row.GetProperty("code").GetString() == "TS2304");
    }

    private static async Task<TypeScriptCompilation> CompileAsync(string source) => await Toolchain.CompileWithRuntimeAsync(
        new TypeScriptProject("Sample", [new("main.ts", source)], "main.ts", []));

    private static string Index(TestDirectory root, string file, params string[] arguments)
    {
        var path = Path.Combine(root.FullName, file);
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var exit = IndexToolApplication.Run(["index", .. arguments, "--out", path], output, error);
        Assert.True(exit == 0, error.ToString());
        Assert.Empty(output.ToString());
        return path;
    }

    private static JsonElement[] Read(string path) =>
        [.. File.ReadLines(path).Select(line => JsonSerializer.Deserialize<JsonElement>(line))];

    private static bool Kind(JsonElement row, string kind) => row.GetProperty("kind").GetString() == kind;
    private static string Key(JsonElement row) => row.GetProperty("key").GetRawText();
    private static bool Named(JsonElement row, string name) => Kind(row, "symbol") && row.GetProperty("name").GetString() == name;
    private static JsonElement Symbol(JsonElement[] rows, string name) => Assert.Single(rows, row => Named(row, name));
}
