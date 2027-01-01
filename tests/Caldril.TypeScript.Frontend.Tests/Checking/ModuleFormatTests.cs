using System.Text.Json;
using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class ModuleFormatTests
{
    private static (int Code, string Span)[] Reports(string text, string? module, string target = "ESNext",
        string path = "/main.ts", bool noEmit = false)
    {
        var result = NativeProgramTests.Check(new { noLib = true, module, target, noEmit },
            ("/lib.ts", "export class Item {}"), (path, text));
        Assert.Empty(result.GetProperty("syntax").EnumerateArray());
        return result.GetProperty("diagnostics").EnumerateArray()
            .Where(row => row[0].GetString() == path && row[1].GetInt32() is 1202 or 1203 or 1216 or 1218 or 2441 or 2578)
            .Select(row => (row[1].GetInt32(), text[row[2].GetInt32()..row[3].GetInt32()])).ToArray();
    }

    // compiler/{collisionExportsRequireAndFunction,objectNameCollisionCommonJS}.ts
    [Fact]
    public void RuntimeNamesAreReservedOnlyAtModuleScope()
    {
        const string text = """
            export function exports() {}
            function require() {}
            let Object = 1;
            namespace nested { export function require() {} }
            class Box { exports() {} }
            """;
        Assert.Equal([(2441, "exports"), (2441, "require"), (2441, "Object")], Reports(text, "CommonJS"));
        Assert.Empty(Reports(text, "ESNext"));
        Assert.Empty(Reports("function require() {} const exports = 1;", "CommonJS"));
        Assert.Empty(Reports("export {}; declare const exports: number; namespace require { export type T = number; }", "CommonJS"));
        Assert.Empty(Reports("import type { Item as require } from './lib';", "CommonJS"));
        Assert.Equal([(2441, "require")], Reports("import { Item as require } from './lib';", "CommonJS"));
    }

    // conformance/node/nodeModulesGeneratedNameCollisions.ts
    [Theory]
    [InlineData("Node16")]
    [InlineData("Node18")]
    [InlineData("Node20")]
    [InlineData("NodeNext")]
    public void PackageScopeDeterminesEachFilesGeneratedNames(string module)
    {
        const string text = "function require() {} const exports = {}; export const __esModule = false;";
        var config = JsonSerializer.SerializeToElement(new
        {
            options = new { noLib = true, module, target = "ES2022" },
            libs = Array.Empty<string>(),
            packages = new Dictionary<string, string>
            {
                ["/package.json"] = """{"type":"module"}""",
                ["/sub/package.json"] = """{"type":"commonjs"}""",
            },
            files = new[] { new { path = "/app.ts", text }, new { path = "/sub/app.ts", text } },
        });
        var rows = JsonSerializer.SerializeToElement(NativeProgram.Check(config)).GetProperty("diagnostics").EnumerateArray()
            .Where(row => row[1].GetInt32() is 1216 or 2441).ToArray();
        Assert.All(rows, row => Assert.Equal("/sub/app.ts", row[0].GetString()));
        Assert.Equal([(2441, "require"), (2441, "exports"), (1216, "__esModule")],
            rows.Select(row => (row[1].GetInt32(), text[row[2].GetInt32()..row[3].GetInt32()])));
    }

    [Fact]
    public void NoEmitChecksDirectivesBeforeDroppingGeneratedNames()
    {
        const string text = """
            // @ts-expect-error
            export function require() {}
            const exports = 0;
            export const __esModule = true;
            """;
        Assert.Equal([(2441, "exports"), (1216, "__esModule")], Reports(text, "CommonJS"));
        Assert.Empty(Reports(text, "CommonJS", noEmit: true));
        Assert.Equal([(2578, "// @ts-expect-error")], Reports(text, "ESNext", noEmit: true));
    }

    // compiler/es6ImportEqualsDeclaration.ts, es6ImportEqualsExportModuleEs2015Error.ts
    [Theory]
    [InlineData(null)]
    [InlineData("ES2015")]
    [InlineData("ESNext")]
    public void EsModuleTargetsRejectRuntimeAssignmentsEvenWithoutEmit(string? module)
    {
        const string import = "import api = require('./lib');";
        Assert.Equal([(1202, import)], Reports(import, module, "ES2015", noEmit: true));
        Assert.Equal([(1203, "export = api;")], Reports("class api {} export = api;", module, "ES2015", noEmit: true));
        Assert.Empty(Reports("import type api = require('./lib');", module, "ES2015"));
        Assert.Empty(Reports("namespace A { export const x = 0; } import n = A.x;", module, "ES2015"));
        Assert.Empty(Reports("declare const api: number; export = api;", module, "ES2015", "/lib.d.ts"));
    }

    [Fact]
    public void ExportEqualsUsesTheImpliedFormatAndAmbientContext()
    {
        const string text = "declare const api: number; export = api;";
        Assert.Empty(Reports(text, "NodeNext", path: "/lib.cts"));
        Assert.Empty(Reports(text, "NodeNext", path: "/lib.d.cts"));
        Assert.Equal([(1203, "export = api;")], Reports(text, "NodeNext", path: "/lib.d.mts"));
        Assert.Equal([(1203, "export = api;")], Reports(text, "NodeNext", path: "/lib.mts"));
        Assert.Empty(Reports(text, "Preserve", path: "/lib.mts"));
        Assert.Equal([(1218, "export = api;")], Reports(text, "System"));
    }

    [Fact]
    public async Task OnlyExplicitPreserveSettingsAllowRuntimeAssignments()
    {
        var source = new TypeScriptSourceFile("lib.ts", "const x = 1; export = x;");
        var main = new TypeScriptSourceFile("app.ts", "import x = require('./lib.ts'); const value = x;");
        var defaults = TypeScriptCompiler.Analyze([source, main]);
        Assert.Contains(defaults.Diagnostics.Items, d => d.ExternalCode == "TS1203");
        Assert.Contains(defaults.Diagnostics.Items, d => d.ExternalCode == "TS1202");
        Assert.Empty(TypeScriptCompiler.Analyze([source, main], AnalysisFixtures.Preserve).Diagnostics.Items);
        Assert.Empty(TypeScriptCompiler.Analyze([
            new("source.cts", "export function require() {} export const __esModule = true;")]).Diagnostics.Items);
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "project", main.Path, [],
            (source.Path, source.Text), (main.Path, main.Text));
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.ExternalCode == "TS1203");
        Assert.Contains(result.Diagnostics.Items, d => d.ExternalCode == "TS1202");
    }
}
