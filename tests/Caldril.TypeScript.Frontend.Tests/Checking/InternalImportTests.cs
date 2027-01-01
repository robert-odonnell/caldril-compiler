using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class InternalImportTests
{
    // A separate profile refusal for import assignments
    // must never mask a TypeScript error in an unused internal alias.
    [Theory]
    [InlineData("var a; namespace M { export var x = 1; } import a = M;", 2440, "import a = M;")]
    [InlineData("namespace M { export const x=1; } namespace N { var M=1; import y = M; }", 2437, "M")]
    [InlineData("namespace M { export type X=number; } import any = M.X;", 2438, "any")]
    [InlineData("namespace M {} import a = M.nope;", 2694, "nope")]
    [InlineData("import a = NoSuch.X;", 2503, "NoSuch")]
    public async Task ImportBindingErrorsAreReportedBeforeProfileChecking(string source, int code, string expected)
    {
        var diagnostics = new DiagnosticBag();
        var parsed = ParsedSources.Parse([new("test.ts", source)], diagnostics);
        parsed.Bind();
        var types = ProfileFixture.Project(Assert.Single(parsed.Files));
        var error = Assert.Single(types.Errors, d => d.Code == code);
        Assert.Equal(expected, source[error.Pos..error.End]);
        var analysis = TypeScriptCompiler.Analyze([new("test.ts", source)]);
        var diagnostic = Assert.Single(analysis.Diagnostics.Items, d => d.ExternalCode == $"TS{code}");
        Assert.Equal((error.Pos, error.End), (diagnostic.Span.Start, diagnostic.Span.End));
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "project", "test.ts", [], ("test.ts", source));
        Assert.Null(result.Image);
        // A refusal at the same span can carry the checker detail as
        // a note under CMP-SOURCE-009(1).
        Assert.Contains(result.Diagnostics.Items, d => d.ExternalCode == $"TS{code}" ||
            d.Notes.Any(note => note.Message.StartsWith($"TS{code}:", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("namespace M { export const x=1; } import any = M.x;")]
    [InlineData("namespace M { export interface X {} } namespace N { const M=1; import y = M.X; }")]
    [InlineData("namespace M { export const x=1; } import y = M.x; type y = string;")]
    public async Task DistinctMeaningsRemainLegalTypeScript(string source)
    {
        var analysis = TypeScriptCompiler.Analyze([new("main.ts", source)]);
        Assert.Empty(analysis.Diagnostics.Items);
        var result = await Toolchain.CompileWithRuntimeAsync(new("project", [new("main.ts", source)], "main.ts", []));
        Assert.NotNull(result.Image);
        Assert.Empty(result.Diagnostics.Items);
        Assert.DoesNotContain(result.Diagnostics.Items, d => d.ExternalCode is "TS2437" or "TS2438" or "TS2440");
    }

    // Type checking applies even if an alias is unused or never emitted.
    [Theory]
    [InlineData("export class A {}", "import type * as a from './dep'; import X = a.A;", "TS1380", "a.A")]
    [InlineData("export class A {}", "import type * as a from './dep'; import X = a;", "TS1380", "a")]
    [InlineData("type A = {}; export type { A };", "import * as a from './dep'; import X = a.A;", "TS1379", "a.A")]
    public async Task AliasCannotPassThroughATypeOnlyDeclaration(string dependency, string source, string code, string expected)
    {
        TypeScriptSourceFile[] files = [new("main.ts", source), new("dep.ts", dependency)];
        var analysis = TypeScriptCompiler.Analyze([.. files]);
        var error = Assert.Single(analysis.Diagnostics.Items, d => d.ExternalCode == code);
        Assert.Equal(expected, source[error.Span.Start..error.Span.End]);
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "project", "main.ts", [],
            [.. files.Select(static file => (file.Path, file.Text))]);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.ExternalCode == code ||
            d.Notes.Any(note => note.Message.StartsWith($"{code}:", StringComparison.Ordinal)));
    }

    [Fact]
    public void OrdinaryNamespaceImportMayNameAType()
    {
        var analysis = TypeScriptCompiler.Analyze([
            new("main.ts", "import * as a from './dep'; import X = a.A;"),
            new("dep.ts", "export interface A {}")]);
        Assert.Empty(analysis.Diagnostics.Items);
    }
}
