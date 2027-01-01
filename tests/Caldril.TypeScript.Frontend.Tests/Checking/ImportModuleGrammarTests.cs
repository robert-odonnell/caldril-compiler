using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Library;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class ImportModuleGrammarTests
{
    private static (int Code, string Span)[] Reports(string text, string? module, string target = "ESNext",
        string path = "/main.ts", bool verbatim = false)
    {
        var result = NativeProgramTests.Check(new { noLib = true, module, target, verbatimModuleSyntax = verbatim },
            ("/lib.d.ts", "declare class Promise<T> {} interface ImportCallOptions {} interface AbstractModuleSource {}"),
            (path, text));
        Assert.Empty(result.GetProperty("syntax").EnumerateArray());
        return result.GetProperty("diagnostics").EnumerateArray()
            .Where(row => row[0].GetString() == path && row[1].GetInt32() is
                1009 or 1286 or 1295 or 1323 or 1324 or 1325 or 1450 or 2725 or 7036 or 18059 or 18060 or 18113 or 18114 or 18115)
            .Select(row => (row[1].GetInt32(), text[row[2].GetInt32()..row[3].GetInt32()])).ToArray();
    }

    // importCallExpressionNestedES2015, importCallExpressionNestedES20152.
    // Both calls and the invalid operand must still be checked.
    [Theory]
    [InlineData("ES2015", "ESNext")]
    [InlineData(null, "ES2018")]
    public void Es2015RejectsBothNestedCallsAndChecksTheirArguments(string? module, string target)
    {
        const string source = "async function f() { return import((await import(123)).default); }";
        Assert.Equal([(1323, "import((await import(123)).default)"), (1323, "import(123)"), (7036, "123")],
            Reports(source, module, target));
    }

    [Theory]
    [InlineData("CommonJS")]
    [InlineData("ES2020")]
    [InlineData("ES2022")]
    public void OptionsAndTrailingCommasHaveSeparateSpans(string module) =>
        Assert.Equal([(1324, "{}"), (1009, ",")],
            Reports("declare const path: string; import(path, {} /* comment */ , );", module));

    [Theory]
    [InlineData("Node16")]
    [InlineData("Node18")]
    [InlineData("Node20")]
    [InlineData("NodeNext")]
    [InlineData("ESNext")]
    [InlineData("Preserve")]
    public void ModernModulesPermitImportOptionsAndTrailingCommas(string module) =>
        Assert.Empty(Reports("const path: string = './dep.ts'; void import(path, {},);", module));

    [Fact]
    public void VerbatimCommonJsUsesTheSourceExtension()
    {
        const string source = "declare const path: string; import(path);";
        Assert.Equal([(1295, "import(path)")], Reports(source, "CommonJS", verbatim: true));
        Assert.Equal([(1286, "import(path)")], Reports(source, "CommonJS", path: "/main.cts", verbatim: true));
        Assert.Empty(Reports(source, "NodeNext", path: "/main.cts", verbatim: true));
    }

    [Fact]
    public void ImportPhasesHaveTheirOwnModuleChecks()
    {
        const string source = "declare const path: string; import.source(path); import.defer(path);";
        Assert.Equal([(18113, "import.source(path)"), (18060, "import.defer(path)")], Reports(source, "ES2015"));
        Assert.Equal([(18060, "import.defer(path)")], Reports(source, "NodeNext"));
        Assert.Empty(Reports(source, "ESNext"));
        Assert.Equal([(18114, "?.")], Reports("import.source?.('pkg');", "ESNext"));
    }

    // importSource6, importSource13 and importSource15. In NodeNext a
    // dynamic source import never becomes a CommonJS require call.
    [Fact]
    public void OnlyTheStaticSourceImportDependsOnTheFilesEmitFormat()
    {
        const string source = "import source a from './a.js'; const b = import.source('./a.js');";
        Assert.Equal([(18113, "source a"), (18113, "import.source('./a.js')")], Reports(source, "CommonJS"));
        Assert.Equal([(18115, "source a")], Reports(source, "NodeNext", path: "/main.cts"));
        Assert.Empty(Reports(source, "NodeNext", path: "/main.mts"));
        Assert.Empty(Reports(source, "Preserve"));
    }

    [Fact]
    public void DeferredNamespacesResolveEvenWhenTheSelectedModuleIsUnsupported()
    {
        const string source = "import defer * as ns from './a'; const value = ns.x;";
        var result = NativeProgramTests.Check(new { noLib = true, module = "CommonJS" },
            ("/a.ts", "export const x: number = 1;"), ("/main.ts", source));
        var error = Assert.Single(result.GetProperty("diagnostics").EnumerateArray(), row => row[0].GetString() == "/main.ts");
        Assert.Equal(18060, error[1].GetInt32());
        Assert.Equal("defer * as ns", source[error[2].GetInt32()..error[3].GetInt32()]);
        Assert.Contains(result.GetProperty("files")[1].GetProperty("facts").GetProperty("types").EnumerateArray(),
            row => row[1].GetInt32() == source.Length - 1 && row[3].GetString() == "number");
        Assert.Equal([(18059, "defer { x }")], Reports("import defer { x } from './a';", "CommonJS"));
    }

    // exportClassNameWithObjectCommonJS, exportDefaultClassNameWithObject,
    // nodeModulesGeneratedNameCollisions.
    [Theory]
    [InlineData("export class Object {}")]
    [InlineData("export default class Object {}")]
    [InlineData("export const C = class Object {};")]
    public void NonAmbientObjectClassUsesEachFilesEmitFormat(string source)
    {
        Assert.Equal([(2725, "Object")], Reports(source, "CommonJS", "ES2015"));
        Assert.Equal([(2725, "Object")], Reports(source, "NodeNext", path: "/main.cts"));
        Assert.Empty(Reports(source, "NodeNext", path: "/main.mts"));
        Assert.Empty(Reports(source, "ESNext"));
        Assert.Empty(Reports("export declare class Object {}", "CommonJS"));
    }

    [Fact]
    public async Task PublicAnalysisAcceptsOptionsAndCompilationStillRequiresStaticImports()
    {
        var file = new TypeScriptSourceFile("main.ts", "const path: string = './dep.ts'; void import(path, {},);");
        var options = new TypeScriptAnalysisOptions([new("lib.d.ts", ProfileLibrary.Text()),
            new("options.d.ts", "interface ImportCallOptions {}")]);
        var analysis = TypeScriptCompiler.Analyze([file], options);
        Assert.False(analysis.Diagnostics.HasErrors, string.Join("\n", analysis.Diagnostics.Items));
        var result = await Toolchain.CompileWithRuntimeAsync(new("project", [file], file.Path, []));
        Assert.Null(result.Image);
        Assert.DoesNotContain(result.Diagnostics.Items, d => d.ExternalCode is "TS1323" or "TS1324");
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile &&
            d.Message == "Dynamic import with `import()` is not in Caldril at level 4. Use a static import declaration.");
    }
}
