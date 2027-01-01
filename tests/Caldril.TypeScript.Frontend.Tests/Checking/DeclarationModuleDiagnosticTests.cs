namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class DeclarationModuleDiagnosticTests
{
    // compiler/ambientExportDefaultErrors.ts
    [Theory]
    [InlineData("api.d.ts", "export default 2 + 2;", "2 + 2")]
    [InlineData("api.d.ts", "export = 2 + 2;", "2 + 2")]
    [InlineData("main.ts", "declare module 'pkg' { const x: number; export default typeof x; }", "typeof x")]
    [InlineData("main.ts", "declare module 'pkg' { const x: number; export = (x); }", "(x)")]
    public void AmbientAssignmentsRequireAnEntityName(string path, string text, string expression)
    {
        var analysis = TypeScriptCompiler.Analyze([new(path, text)]);
        var error = Assert.Single(analysis.Diagnostics.Items, d => d.ExternalCode == "TS2714");
        var start = text.IndexOf(expression, StringComparison.Ordinal);
        Assert.Equal((start, start + expression.Length), (error.Span.Start, error.Span.End));
    }

    [Theory]
    [InlineData("api.d.ts", "declare const x: number; export default x;")]
    [InlineData("api.d.ts", "declare namespace A { const x: number; } export = A.x;")]
    [InlineData("main.ts", "export default 2 + 2;")]
    [InlineData("main.ts", "export = 2 + 2;")]
    public void QualifiedNamesAndImplementationExpressionsRemainLegal(string path, string text)
    {
        var result = TypeScriptCompiler.Analyze([new(path, text)], AnalysisFixtures.Preserve);
        Assert.Empty(result.Diagnostics.Items);
    }

    // compiler/importDeclTypes.ts. Even a resolved declaration package must
    // be requested by the package name, independently of whether it emits JS.
    [Theory]
    [InlineData("import { Foo } from '@types/foo-bar';")]
    [InlineData("import type { Foo } from '@types/foo-bar';")]
    [InlineData("export type { Foo } from '@types/foo-bar';")]
    [InlineData("type Item = import('@types/foo-bar').Foo;")]
    [InlineData("const pending = import('@types/foo-bar');")]
    [InlineData("import '@types/foo-bar';")]
    public void DirectTypesImportReportsTheSpecifierAndKeepsResolving(string text)
    {
        var result = TypeScriptCompiler.Analyze([
            new("main.ts", text),
            new("node_modules/@types/foo-bar/index.d.ts", "export interface Foo { bar: string; }")
        ]);
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal("TS6137", error.ExternalCode);
        Assert.Equal("'@types/foo-bar'", text[error.Span.Start..error.Span.End]);
        Assert.Contains("'foo-bar' instead of '@types/foo-bar'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ADeclarationSuppliedByTypesIsLegalWhenRequestedByItsPublicName()
    {
        var result = TypeScriptCompiler.Analyze([
            new("main.ts", "import type { Foo } from 'foo-bar'; export const v: Foo = { bar: 'ok' };"),
            new("node_modules/@types/foo-bar/index.d.ts", "export interface Foo { bar: string; }")
        ]);
        Assert.Empty(result.Diagnostics.Items);
    }

    [Fact]
    public void IgnoringBareImportsDoesNotDisableNamedImportChecks()
    {
        const string source = "import '@types/pkg'; import type { Foo } from '@types/pkg';";
        var result = NativeProgramTests.Check(new { noLib = true, noUncheckedSideEffectImports = false },
            ("/app.ts", source), ("/node_modules/@types/pkg/index.d.ts", "export interface Foo {}"));
        var error = Assert.Single(result.GetProperty("diagnostics").EnumerateArray(), d => d[0].GetString() == "/app.ts");
        var start = source.LastIndexOf("'@types/pkg'", StringComparison.Ordinal);
        Assert.Equal((6137, start, start + "'@types/pkg'".Length),
            (error[1].GetInt32(), error[2].GetInt32(), error[3].GetInt32()));
    }

    [Fact]
    public void AugmentingADeclarationPackageAlsoChecksItsSpecifier()
    {
        const string text = "export {}; declare module '@types/pkg' { interface Foo {} }";
        var result = TypeScriptCompiler.Analyze([
            new("main.ts", text),
            new("node_modules/@types/pkg/index.d.ts", "export interface Foo {}")
        ]);
        var error = Assert.Single(result.Diagnostics.Items, d => d.ExternalCode == "TS6137");
        Assert.Equal("'@types/pkg'", text[error.Span.Start..error.Span.End]);
    }

    // Profile §1 rule 4. An unused declaration still refuses compilation.
    [Theory]
    [InlineData("declare module 'pkg' { export default 2 + 2; }", "TS2714", "2 + 2")]
    [InlineData("type Item = import('@types/foo-bar').Foo;", "TS6137", "'@types/foo-bar'")]
    public async Task TheCheckerErrorSurvivesCompilation(string text, string code, string span)
    {
        var source = new TypeScriptSourceFile("main.ts", text);
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "project", source.Path, [], (source.Path, source.Text));
        Assert.Null(result.Image);
        var error = Assert.Single(result.Diagnostics.Items, d => d.ExternalCode == code);
        Assert.Equal(span, text[error.Span.Start..error.Span.End]);
        Assert.DoesNotContain(result.Diagnostics.Items, d => d.Message.Contains("Internal error", StringComparison.Ordinal));
    }
}
