using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class ReferenceDirectiveTests
{
    [Theory]
    [InlineData("types", "missing", 2688)]
    [InlineData("path", "../absent.ts", 6053)]
    [InlineData("path", "./other/../main.ts", 1006)]
    [InlineData("path", "missing", 6231)]
    [InlineData("path", "missing.js", 6504)]
    [InlineData("path", "missing.xyz", 6054)]
    [InlineData("path", "//host/share/missing.d.ts", 5116)]
    [InlineData("path", @"\??\UNC\host\share\missing.d.ts", 5116)]
    public void DirectiveErrorsCoverOnlyTheValue(string key, string value, int code)
    {
        var text = $"// 🐟\r\n/// <reference preserve=\"true\" {key} = '{value}' />\nexport const x = 1;";
        var source = new TypeScriptSourceFile("src/main.ts", text);
        var analysis = TypeScriptCompiler.Analyze([source]);
        var diagnostic = Assert.Single(analysis.Diagnostics.Items);
        Assert.Equal($"TS{code}", diagnostic.ExternalCode);
        Assert.Equal(value, text[diagnostic.Span.Start..diagnostic.Span.End]);
        Assert.Equal(DiagnosticRefusal.None, diagnostic.Refusal);
    }

    [Fact]
    public void SuppliedDeclarationsRemainVisibleWithoutImportingMoreFiles()
    {
        var analysis = TypeScriptCompiler.Analyze([
            new("src/main.ts", """
                /// <reference path="../lib/global.d.ts" />
                /// <reference types="pkg" resolution-mode="import" />
                const result = globalValue + packageValue;
                """),
            new("lib/global.d.ts", "declare const globalValue: number;"),
            new("node_modules/@types/pkg/index.d.ts", "declare const packageValue: number;")
        ]);
        Assert.Empty(analysis.Diagnostics.Items);
    }

    [Fact]
    public void ReferencesAreOnlyLeadingSingleLineComments()
    {
        var result = TypeScriptCompiler.Analyze([new("main.ts", """
            /* /// <reference path="not-a-reference.ts" /> */
            //// <reference types="ignored" />
            const text = "/// <reference types='ignored' />";
            /// <reference path="late.ts" />
            """)]);
        Assert.Empty(result.Diagnostics.Items);
    }

    [Fact]
    public void NoResolveDisablesFileProcessingDiagnostics()
    {
        var result = NativeProgramTests.Check(new { noLib = true, noResolve = true },
            ("/main.ts", "/// <reference path='missing.ts' />\n/// <reference types='missing' />\nexport {};"));
        Assert.DoesNotContain(result.GetProperty("diagnostics").EnumerateArray(), d => d[0].GetString() == "/main.ts");
    }

    [Fact]
    public void EveryOccurrenceHasItsOwnRange()
    {
        const string text = """
            /// <reference types="pkg" resolution-mode="import" />
            /// <reference types="pkg" resolution-mode="require" />
            export {};
            """;
        var analysis = TypeScriptCompiler.Analyze([new("main.ts", text)]);
        Assert.Equal([text.IndexOf("pkg", StringComparison.Ordinal), text.LastIndexOf("pkg", StringComparison.Ordinal)],
            analysis.Diagnostics.Items.Where(d => d.ExternalCode == "TS2688").Select(d => d.Span.Start));
    }

    [Fact]
    public async Task AResolvedPathCompilesWithTheSuppliedSource()
    {
        var source = new TypeScriptSourceFile("main.ts", "/// <reference path='dep.ts' />\nexport const x = 1;");
        var dependency = new TypeScriptSourceFile("dep.ts", "export const y = 1;");
        var result = await Toolchain.CompileWithRuntimeAsync(new("project", [source, dependency], source.Path, []));
        Assert.NotNull(result.Image);
        Assert.Empty(result.Diagnostics.Items);
        Assert.DoesNotContain(result.Diagnostics.Items, d => d.ExternalCode == "TS6053");
    }
}
