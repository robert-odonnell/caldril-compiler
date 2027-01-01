namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed partial class NativeSafetyTests
{
    // globalArrayAugmentationWithAmbientModuleReexportMerge1.ts.
    // An augmentation does not collect imports from inside its block.
    [Theory]
    [InlineData("export {};", true)]
    [InlineData("import 'foo';", false)]
    [InlineData("type X = typeof import('foo');", false)]
    public async Task AugmentationUsesResolutionsCollectedInTheSameFile(string header, bool missing)
    {
        var text = header + " declare module 'm' { export * from 'foo'; }";
        const string path = "pkg.d.ts";
        const string library = "node_modules/foo/index.d.ts";
        const string declaration = "export const x:number;";
        var start = text.LastIndexOf("'foo'", StringComparison.Ordinal);
        var main = new TypeScriptSourceFile("main.ts", "export {};");
        var patch = new TypeScriptSourceFile(path, text);
        var dependency = new TypeScriptSourceFile(library, declaration);

        // Project validation stops at the first declaration file. Exercise both orders.
        var patchFirst = await AnalyzeNonProjectFilesAsync(path, main, patch, dependency);
        var dependencyFirst = await AnalyzeNonProjectFilesAsync(library, main, dependency, patch);
        CheckResolution(patchFirst, 2);
        CheckResolution(dependencyFirst, 3);

        void CheckResolution(TypeScriptAnalysis analysis, int patchId) =>
            Assert.Equal(missing, analysis.Diagnostics.Items.Any(d => d.ExternalCode == "TS2307" &&
                d.Span.Source.Value == patchId && d.Span.Start == start && d.Span.End == start + 5));
    }
}
