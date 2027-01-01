namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class ImportConflictTests
{
    private static (int Code, string Text)[] Conflicts(string dependency, string source)
    {
        var result = NativeProgramTests.Check(new { noLib = true, target = "ES2015", module = "CommonJS" },
            ("/dep.ts", dependency), ("/main.ts", source));
        Assert.Empty(result.GetProperty("syntax").EnumerateArray());
        return result.GetProperty("diagnostics").EnumerateArray()
            .Where(row => row[0].GetString() == "/main.ts" && row[1].GetInt32() is 2440 or 2484 or 2323)
            .Select(row => (row[1].GetInt32(), source[row[2].GetInt32()..row[3].GetInt32()])).ToArray();
    }

    // The declaration is the error site. That includes the entire renamed
    // specifier or default clause, but only the binding of a namespace import.
    [Theory]
    [InlineData("import { y as x } from './dep'; const x = 2;", "y as x")]
    [InlineData("import * as x from './dep'; export const x = 2;", "x")]
    [InlineData("import x, { y } from './dep'; const x = 2;", "x, { y }")]
    [InlineData("const x = 2; import x from './dep';", "x")]
    [InlineData("import x = require('./dep'); const x = 2;", "import x = require('./dep');")]
    [InlineData("namespace N { export const x=1; } import x=N.x; const x=2;", "import x=N.x;")]
    public void ImportConflictUsesUpstreamDeclarationSpan(string source, string expected) =>
        Assert.Equal([(2440, expected)], Conflicts("export const y = 1; export default function fn() {}", source));

    [Fact]
    public void MixedBindingsAreCheckedIndependently() =>
        Assert.Equal([(2440, "x"), (2440, "type Y")], Conflicts("export const x=1; export type Y = string;",
            "import {x, type Y} from './dep'; const x=2; type Y = number;"));

    [Fact]
    public void MissingGlobalTypesDoNotPoisonScriptAliasResolution()
    {
        const string source = "namespace N { export const x=1; } import x=N.x; const x=2;";
        var analysis = TypeScriptCompiler.Analyze([new("main.ts", source)], AnalysisFixtures.Scripts with { LibraryDeclarations = [] });
        var conflict = Assert.Single(analysis.Diagnostics.Items, d => d.ExternalCode == "TS2440");
        Assert.Equal("import x=N.x;", source[conflict.Span.Start..conflict.Span.End]);
    }

    [Fact]
    public void ReExportReportsBothDuplicateDeclarationsAndConflictingAlias() =>
        Assert.Equal([(2323, "y as x"), (2484, "y as x"), (2323, "x")],
            Conflicts("export const y = 1;", "export { y as x } from './dep'; export const x = 2;"));

    // CMP-SOURCE-009(1) keeps the duplicate-export detail at the same site.
    [Fact]
    public async Task ReExportConflictPreservesBothDuplicateExportSpans()
    {
        const string source = "const y=2; export { y as x }; export const x=3;";
        var result = await Toolchain.CompileWithRuntimeAsync(new("project", [new("main.ts", source)], "main.ts", []));
        Assert.Null(result.Image);
        var conflict = Assert.Single(result.Diagnostics.Items, d => d.ExternalCode == "TS2484");
        Assert.Equal((20, 26), (conflict.Span.Start, conflict.Span.End));
        Assert.Equal([(20, 26), (43, 44)], result.Diagnostics.Items.Where(d => d.ExternalCode == "TS2323" &&
            d.Message == "Cannot redeclare exported variable 'x'.").Select(d => (d.Span.Start, d.Span.End)));
    }

    [Fact]
    public async Task DuplicateExportKeepsBothNativeNameSpansAtCompilation()
    {
        const string source = "export type { Y as X } from './dep.ts'; export const X = 2;";
        var result = await Toolchain.CompileWithRuntimeAsync(new("project",
            [new("main.ts", source), new("dep.ts", "export interface Y {}")], "main.ts", []));
        Assert.Null(result.Image);
        Assert.Equal([(14, 20), (53, 54)], result.Diagnostics.Items.Where(d => d.ExternalCode == "TS2323")
            .Select(d => (d.Span.Start, d.Span.End)).ToArray());
    }

    [Theory]
    [InlineData("import { missing as x } from './dep'; const x = 1;")]
    [InlineData("import * as x from './dep'; interface x {}")]
    [InlineData("export type x = number; export const x = 2;")]
    [InlineData("export interface x {} export interface x {}")]
    [InlineData("export function x(): void; export function x() {}")]
    [InlineData("export namespace x { export const y = 1; } export namespace x { export const z = 2; }")]
    public void UnresolvedTargetsAndLegalMergesDoNotCreateConflicts(string source) =>
        Assert.Empty(Conflicts("export const y = 1;", source));

    // Positive controls for the checker regressions in safety-reductions.json.
    [Theory]
    [InlineData("export const x=1;", "import { x } from './dep.ts'; type x = number; export const y = x;")]
    [InlineData("export interface X {}", "import type { X } from './dep.ts'; const X = 1;")]
    [InlineData("export interface X {}", "import type { X as Y } from './dep.ts'; interface X {}")]
    [InlineData("export const y=1;", "export { y as x } from './dep.ts'; export const z = 2;")]
    public async Task DistinctMeaningsAndNamesStillCompile(string dependency, string source)
    {
        var result = await Toolchain.CompileWithRuntimeAsync(new("project",
            [new("main.ts", source), new("dep.ts", dependency)], "main.ts", []));
        Assert.False(result.Diagnostics.HasErrors, string.Join("\n", result.Diagnostics.Items));
        Assert.NotNull(result.Image);
    }
}
