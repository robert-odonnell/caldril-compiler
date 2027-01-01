using System.Text.Json;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class JsonModuleTests
{
    private const string Document = """
        {
            "label": "🌲", "version": 1,
            "enabled": true, "nested": { "path": "src" }
        }
        """;

    private static (int Code, string Span)[] Reports(string path, string source, string module = "nodenext")
    {
        var result = NativeProgramTests.Check(new { module, resolveJsonModule = true },
            ("/globals.d.ts", "interface ImportAttributes { [name: string]: string }"),
            ("/data.json", Document), (path, source));
        Assert.Empty(result.GetProperty("syntax").EnumerateArray());
        var data = result.GetProperty("files")[1].GetProperty("facts");
        Assert.Empty(data.GetProperty("errors").EnumerateArray());
        // The leading whitespace, quotes and surrogate pair are all part
        // of the raw UTF-16 start and end positions.
        var version = Document.IndexOf("\"version\"", StringComparison.Ordinal);
        Assert.Contains(data.GetProperty("types").EnumerateArray(), row =>
            row[0].GetInt32() == version - 1 && row[1].GetInt32() == version + 9 && row[3].GetString() == "number");
        return result.GetProperty("diagnostics").EnumerateArray()
            .Where(row => row[0].GetString() == path)
            .Select(row => (row[1].GetInt32(), source[row[2].GetInt32()..row[3].GetInt32()])).ToArray();
    }

    [Fact]
    public void AnalyzeExposesWidenedJsonValuesWithoutCompiling()
    {
        const string source = "import data from './data.json'; export const version = data.version;";
        var result = TypeScriptCompiler.Analyze([new("data.json", Document), new("use.ts", source)]);
        Assert.Empty(result.Diagnostics.Items);
        Assert.Equal("number", result.TypeAt("use.ts", source.IndexOf("version", StringComparison.Ordinal))?.Display);
    }

    [Fact]
    public void JsonValuesAreAvailableForAnalysisOnly()
    {
        TypeScriptSourceFile[] files =
        [
            new("data.json", Document),
            new("use.ts", "import data from './data.json'; export const version = data.version;"),
        ];
        var result = TypeScriptCompiler.CompileProject(new("project", [.. files], "use.ts", []));
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.IsError);
    }

    [Fact]
    public void AnEmptyFileHasAnEmptyObjectType()
    {
        const string source = "import data from './empty.json'; data.unknown;";
        var result = TypeScriptCompiler.Analyze([new("empty.json", ""), new("use.ts", source)]);
        Assert.Equal("TS2339", Assert.Single(result.Diagnostics.Items).ExternalCode);
    }

    // conformance/node/nodeModulesJson.ts
    [Theory]
    [InlineData("node18")]
    [InlineData("node20")]
    [InlineData("nodenext")]
    public void EsModuleImportsRequireAttributesAndExposeOnlyTheDefault(string module)
    {
        const string text = """
            import config from './data.json';
            import type other from './data.json';
            import { version } from './data.json' with { type: 'json' };
            import * as ns from './data.json' with { type: 'json' };
            const v: number = config.version;
            const path: string = ns.default.nested.path;
            ns.enabled;
            """;
        Assert.Equal([(1543, "'./data.json'"), (1544, "version"), (2339, "enabled")], Reports("/use.mts", text, module));
    }

    [Fact]
    public void Node16AllowsAnImportWithoutAttributes() =>
        Assert.Empty(Reports("/use.mts", "import config from './data.json'; const x: number = config.version;", "node16"));

    [Fact]
    public void CommonJsReadsTheUnderlyingProperties()
    {
        const string text = """
            import config from './data.json';
            import { version } from './data.json';
            import * as ns from './data.json';
            const v: number = version;
            const path: string = config.nested.path;
            ns.default;
            """;
        Assert.Equal([(2339, "default")], Reports("/use.cts", text));
    }

    [Theory]
    [InlineData(false, 2732)]
    [InlineData(true, 2307)]
    public void AFailedLookupDistinguishesTheJsonOption(bool resolveJsonModule, int code)
    {
        var result = NativeProgramTests.Check(new { module = "nodenext", resolveJsonModule },
            ("/use.mts", "import missing from './missing.json';"));
        var error = Assert.Single(result.GetProperty("diagnostics").EnumerateArray(), row => row[0].GetString() == "/use.mts");
        Assert.Equal(code, error[1].GetInt32());
    }
}
