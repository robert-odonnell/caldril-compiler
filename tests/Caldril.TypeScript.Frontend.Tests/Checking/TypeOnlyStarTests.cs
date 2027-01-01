using System.Collections.Immutable;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class TypeOnlyStarTests
{
    // conformance/externalModules/typeOnly/exportNamespace{4,6,12}.ts.
    // Profile §1, rule 4. A named import retains the type-only declaration.
    // A runtime access through a module object cannot see that export.
    [Theory]
    [InlineData("export type * from './api.ts';")]
    [InlineData("export type { A } from './api.ts';")]
    public async Task TypeQueriesSeeTheDeclarationButValuesCannotUseIt(string facade)
    {
        const string source = """
            import { A } from './middle.ts';
            import * as ns from './middle.ts';
            type Constructor = typeof ns.A;
            type Instance = ns.A;
            new A();
            new ns.A();
            """;
        ImmutableArray<TypeScriptSourceFile> files = [
            new("api.ts", "export class A {}"), new("types.ts", facade),
            new("middle.ts", "export * from './types.ts';"), new("app.ts", source)];
        var analysis = TypeScriptCompiler.Analyze(files);
        var name = source.IndexOf("A()", StringComparison.Ordinal);
        var member = source.LastIndexOf('A');
        Assert.Equal([("TS1362", name, name + 1), ("TS2339", member, member + 1)],
            analysis.Diagnostics.Items.Select(d => (d.ExternalCode ?? "", d.Span.Start, d.Span.End)));

        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "project", "app.ts", [],
            [.. files.Select(static file => (file.Path, file.Text))]);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.ExternalCode == "TS1362" && d.Span.Start == name);
    }

    [Theory]
    [InlineData("import", "TS1362")]
    [InlineData("import type", "TS1361")]
    public void TheNearestTypeOnlyDeclarationWinsAfterRenaming(string clause, string expected)
    {
        var source = $"{clause} {{ X as Y }} from './middle.ts'; type Q = typeof Y; new Y();";
        var analysis = TypeScriptCompiler.Analyze([
            new("app.ts", source), new("middle.ts", "export { A as X } from './types.ts';"),
            new("types.ts", "export type * from './api.ts';"), new("api.ts", "export class A {}")]);
        var error = Assert.Single(analysis.Diagnostics.Items);
        Assert.Equal(expected, error.ExternalCode);
        Assert.Equal(source.LastIndexOf('Y'), error.Span.Start);
    }

    // conformance/externalModules/typeOnly/importEquals1.ts
    [Theory]
    [InlineData("import type", true)]
    [InlineData("import", false)]
    public void NamespaceImportsPreserveErasedExportAssignments(string clause, bool erased)
    {
        const string source = "import * as ns from './middle.ts'; new ns.A();";
        var analysis = TypeScriptCompiler.Analyze([
            new("api.ts", "export class A {}"),
            new("middle.ts", $"{clause} * as types from './api.ts'; export = types;"),
            new("app.ts", source)]);
        var uses = analysis.Diagnostics.Items.Where(d => d.ExternalCode == "TS1361");
        if (erased)
            Assert.Equal(source.LastIndexOf("ns", StringComparison.Ordinal), Assert.Single(uses).Span.Start);
        else
            Assert.Empty(uses);
    }

    // exportNamespace5.ts. Value overrides apply per name and per module.
    [Theory]
    [InlineData("export type * from './api.ts'; export * from './api.ts';")]
    [InlineData("export * from './api.ts'; export type * from './api.ts';")]
    public void AParallelValueStarKeepsTheRuntimeMembers(string facade)
    {
        var analysis = TypeScriptCompiler.Analyze([
            new("api.ts", "export class A {}"), new("types.ts", facade),
            new("app.ts", "import { A } from './types.ts'; import * as ns from './types.ts'; new A(); new ns.A();")]);
        Assert.Empty(analysis.Diagnostics.Items);
    }

    [Fact]
    public void AnExplicitExportOverridesOnlyItsOwnName()
    {
        const string source = "import { A, B as X } from './types.ts'; import { B } from './api.ts'; new A(); new B(); new X();";
        var analysis = TypeScriptCompiler.Analyze([
            new("api.ts", "export class A {} export class B {}"),
            new("types.ts", "export type * from './api.ts'; export { A } from './api.ts';"),
            new("app.ts", source)]);
        var error = Assert.Single(analysis.Diagnostics.Items);
        Assert.Equal("TS1362", error.ExternalCode);
        Assert.Equal(source.LastIndexOf('X'), error.Span.Start);
    }

    [Fact]
    public void AnImportAliasCannotUseATypeOnlyNamespace()
    {
        const string source = "import { N } from './types.ts'; import C = N.A;";
        var analysis = TypeScriptCompiler.Analyze([
            new("api.ts", "export namespace N { export class A {} }"),
            new("types.ts", "export type * from './api.ts';"), new("app.ts", source)]);
        var error = Assert.Single(analysis.Diagnostics.Items);
        Assert.Equal("TS1379", error.ExternalCode);
        Assert.Equal("N.A", source[error.Span.Start..error.Span.End]);
    }

    // importClause_namespaceImport.ts. A value exists for the complete
    // qualified name. A missing member still reports on its identifier.
    [Theory]
    [InlineData("ns.value", "TS2749", "ns.value")]
    [InlineData("ns.absent", "TS2694", "absent")]
    public void NamespaceValuesUsedAsTypesSuggestTypeof(string name, string code, string span)
    {
        var source = $"import type * as ns from './api.ts'; type T = {name};";
        var analysis = TypeScriptCompiler.Analyze([
            new("api.ts", "export const value = 1;"), new("app.ts", source)]);
        var error = Assert.Single(analysis.Diagnostics.Items);
        Assert.Equal(code, error.ExternalCode);
        Assert.Equal(span, source[error.Span.Start..error.Span.End]);
    }
}
