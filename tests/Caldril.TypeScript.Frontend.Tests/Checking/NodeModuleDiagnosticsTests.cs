using System.Text.Json;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class NodeModuleDiagnosticsTests
{
    private static (int Code, string Span)[] Reports(string path, string text, string module = "node18",
        string? moduleResolution = null)
    {
        var result = NativeProgramTests.Check(new { module, moduleResolution, target = "es2022", noEmit = true },
            ("/globals.d.ts", "interface ImportAttributes { [key: string]: string } interface Promise<T> {} declare const Promise: any;"),
            ("/esm.mts", "export interface I {} export const x = 1;"),
            ("/impl.ts", "export const y = 1;"),
            ("/dir/index.ts", "export const z = 1;"),
            (path, text));
        Assert.Empty(result.GetProperty("syntax").EnumerateArray());
        return result.GetProperty("diagnostics").EnumerateArray()
            .Where(row => row[0].GetString() == path)
            .Select(row => (row[1].GetInt32(), text[row[2].GetInt32()..row[3].GetInt32()])).ToArray();
    }

    // conformance/node/nodeModulesSynchronousCallErrors.ts
    [Theory]
    [InlineData("node16")]
    [InlineData("node18")]
    public void SynchronousImportsAreCheckedAfterResolvingTheTarget(string module)
    {
        const string text = """
            import { x } from './esm.mjs';
            import lib = require('./esm.mjs');
            import { y } from './impl.js';
            const later = import('./esm.mjs');
            const n: number = lib.x + x + y;
            """;
        Assert.Equal([(1479, "'./esm.mjs'"), (1471, "'./esm.mjs'")], Reports("/use.cts", text, module));
        Assert.Equal([(1471, "'./esm.mjs'")], Reports("/use.mts", text, module));
    }

    [Theory]
    [InlineData("node20")]
    [InlineData("nodenext")]
    public void NewerNodeVersionsAllowRequireOfAnEsModule(string module) =>
        Assert.Empty(Reports("/use.cts", "import { x } from './esm.mjs'; import lib = require('./esm.mjs');", module));

    // conformance/externalModules/typeOnly/typeOnlyESMImportFromCJS.ts
    [Theory]
    [InlineData("import")]
    [InlineData("require")]
    public void TypeOnlyImportsRequireAnExplicitMode(string mode)
    {
        var text = $$"""
            import type { I } from './esm.mjs';
            type A = typeof import('./esm.mjs');
            import type { I as Other } from './esm.mjs' with { 'resolution-mode': '{{mode}}' };
            type B = typeof import('./esm.mjs', { with: { 'resolution-mode': '{{mode}}' } });
            """;
        Assert.Equal([(1541, "'./esm.mjs'"), (1542, "'./esm.mjs'")], Reports("/use.cts", text));
    }

    // conformance/externalModules/moduleResolutionWithoutExtension{1,5,8}.ts
    [Fact]
    public void ExtensionSuggestionsRequireAnExactSiblingFile()
    {
        const string text = """
            import { x } from './esm';
            import { y } from './impl';
            import { z } from './dir';
            import './impl/';
            import {} from './missing';
            import {} from './missing.js';
            import {} from './';
            import {} from 'pkg';
            """;
        Assert.Equal([(2835, "'./esm'"), (2835, "'./impl'"), (2834, "'./dir'"), (2834, "'./impl/'"),
            (2834, "'./missing'"), (2307, "'./missing.js'"), (2307, "'./'"), (2307, "'pkg'")],
            Reports("/use.mts", text, "nodenext"));
    }

    [Fact]
    public void ImportModeIsPerUsage()
    {
        const string text = """
            import { y } from './impl';
            import dir = require('./dir');
            const pending = import('./impl');
            type A = typeof import('./impl', { with: { 'resolution-mode': 'import' } });
            type B = typeof import('./impl', { with: { 'resolution-mode': 'require' } });
            """;
        Assert.Equal([(2835, "'./impl'"), (2835, "'./impl'")], Reports("/use.cts", text));
        Assert.Empty(Reports("/use.mts", text, "preserve", "bundler"));
    }

    // conformance/node/nodeModulesDeclarationEmitWithPackageExports.ts,
    // nodeModulesDeclarationEmitWithPackageExportsNoOutDir.ts and
    // nodeModulesExportsDoubleAsterisk.ts.
    [Theory]
    [InlineData("/out", null, null, true)]
    [InlineData("/out", "/", null, false)]
    [InlineData("/out", null, "/tsconfig.json", false)]
    [InlineData(null, null, null, false)]
    public void OutputMappingNeedsAnUnambiguousRootForSelfImports(
        string? outDir, string? rootDir, string? configFilePath, bool ambiguous)
    {
        const string source = """
            import {} from 'self';
            import {} from '#main';
            import {} from 'dependency';
            import {} from 'dependency/a/*/b/*';
            """;
        var config = JsonSerializer.SerializeToElement(new
        {
            options = new { module = "nodenext", outDir, rootDir, configFilePath },
            libs = Array.Empty<string>(),
            packages = new Dictionary<string, string>
            {
                ["/package.json"] = """{"name":"self","exports":"./index.js","imports":{"#main":"./index.js"}}""",
                ["/node_modules/dependency/package.json"] = """{"exports":{".":"./lib.js","./a/*/b/*":"./lib.js"}}""",
            },
            files = new[]
            {
                new { path = "/index.ts", text = "export {};" },
                new { path = "/node_modules/dependency/lib.d.ts", text = "export {};" },
                new { path = "/use.mts", text = source },
            },
        });
        var result = JsonSerializer.SerializeToElement(NativeProgram.Check(config));
        Assert.Empty(result.GetProperty("syntax").EnumerateArray());
        var diagnostics = result.GetProperty("diagnostics").EnumerateArray().Where(row => row[0].GetString() == "/use.mts");
        string[] expected = ambiguous ? ["'self'", "'#main'", "'dependency/a/*/b/*'"] : ["'dependency/a/*/b/*'"];
        Assert.Equal(expected.Select(name => (2307, name)),
            diagnostics.Select(row => (row[1].GetInt32(), source[row[2].GetInt32()..row[3].GetInt32()])));
    }
}
