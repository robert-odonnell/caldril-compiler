using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class ProjectReferenceCheckingTests
{
    private static async Task CheckWithoutLinkingAsync(params TypeScriptSourceFile[] files)
    {
        var analysis = TypeScriptCompiler.Analyze([.. files]);
        Assert.Empty(analysis.Diagnostics.Items);

        var diagnostics = new DiagnosticBag();
        var parsed = ParsedSources.Parse([.. files], diagnostics);
        parsed.Bind();
        var types = ProfileFixture.Project(parsed.Files);
        Assert.DoesNotContain(types.Errors, error => error.Code is 2307 or 2882);

        // The project still needs a manifest reference. No module may be
        // emitted merely because the checker found a declaration.
        var result = await Toolchain.CompileWithRuntimeAsync(new("project", [.. files], files[0].Path, []));
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, static d => d.IsError);
    }

    // compiler/declarationEmitImportSpecifierWithTsExtensionRelativeImport.ts
    [Fact]
    public async Task PackageSubpathUsesExtensionSubstitution()
    {
        await CheckWithoutLinkingAsync(
            new("helper.ts", "import * as B from 'mylib/lib/Box.js'; const inner: string = B.box('hi').value;"),
            new("node_modules/mylib/lib/Box.d.ts", "export declare function box<T>(value: T): { value: T };"));
    }

    // compiler/importedAliasedConditionalTypeInstantiation.ts
    [Fact]
    public async Task ADependencyCanImportItsSuppliedSibling()
    {
        await CheckWithoutLinkingAsync(
            new("src/index.ts", "import { Result } from 'lambda-tester'; const value: Result = 1;"),
            new("src/node_modules/lambda-tester/index.d.ts", "import { Handler } from 'aws-lambda'; export type Result = Handler['result'];"),
            new("src/node_modules/aws-lambda/index.d.ts", "export interface Handler { result: number }"));
    }

    [Theory]
    [InlineData("@scope/api", "src/node_modules/@scope/api/index.d.ts")]
    [InlineData("@scope/api", "src/node_modules/@types/scope__api/index.d.ts")]
    [InlineData("api", "src/node_modules/api.ts")]
    public void NearestSuppliedPackageWins(string name, string path)
    {
        var text = $"import {{ value }} from '{name}'; const n: number = value;";
        var analysis = TypeScriptCompiler.Analyze([
            new("src/pages/view.ts", text),
            new($"node_modules/{name}/index.d.ts", "export declare const value: string;"),
            new(path, path.EndsWith(".d.ts", StringComparison.Ordinal) ? "export declare const value: number;" : "export const value = 1;"),
        ]);
        Assert.Empty(analysis.Diagnostics.Items);
        Assert.Equal(path, analysis.SymbolAt("src/pages/view.ts", text.LastIndexOf("value", StringComparison.Ordinal))?.Key.Path);
    }

    [Fact]
    public void AProjectFileOrAnUnrelatedPackageCannotAnswerABareImport()
    {
        var analysis = TypeScriptCompiler.Analyze([
            new("src/main.ts", "import { value } from 'api';"),
            new("api.ts", "export const value = 1;"),
            new("other/node_modules/api/index.ts", "export const value = 2;"),
        ]);
        Assert.Equal("TS2307", Assert.Single(analysis.Diagnostics.Items).ExternalCode);
    }

    [Theory]
    [InlineData("type X = import('./dep').Missing;", "TS2694")]
    [InlineData("import { X } from './dep'; const X = 2;", "TS2440")]
    [InlineData("export { Missing } from './dep.js';", "TS2305")]
    public async Task LanguageLookupCanFollowAReferenceThatCannotBeLinked(string source, string code)
    {
        TypeScriptSourceFile[] files = [new("main.ts", source), new("dep.ts", "export const X = 1;")];
        var analysis = TypeScriptCompiler.Analyze([.. files]);
        Assert.Contains(analysis.Diagnostics.Items, d => d.ExternalCode == code);
        var result = await Toolchain.CompileWithRuntimeAsync(new("project", [.. files], "main.ts", []));
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.ExternalCode == code);
    }

    // './dep' and './dep.js' name dep.ts during resolution.
    [Theory]
    [InlineData("import y = require('./dep');")]
    [InlineData("declare module './dep' { interface Extra {} }")]
    public async Task TypeScriptResolutionCannotAuthorizeAnImport(string source)
    {
        var result = await Toolchain.CompileWithRuntimeAsync(new("project",
            [new("main.ts", source), new("dep.ts", "export const X = 1;")], "main.ts", []));
        Assert.Null(result.Image);
        Assert.DoesNotContain(result.Diagnostics.Items, d => d.ExternalCode is "TS2664" or "TS2694");
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal != DiagnosticRefusal.None ||
            d.ExternalCode is "TS2307" or "TS1202" || !d.Fixes.IsEmpty);
    }
}
