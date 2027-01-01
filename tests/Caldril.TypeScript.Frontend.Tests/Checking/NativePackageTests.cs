using System.Text.Json;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class NativePackageTests
{
    private static readonly string[] RootDirs = ["c:/project", "c:/project/src", "c:/generated"];
    private static readonly string[] TypeRoots = ["c:/typings"];
    private static readonly string[] CustomConditions = ["custom"];
    private static readonly string[] ModuleSuffixes = [".ios", ".native", ""];

    [Theory]
    [InlineData("/app.ts", "", "/node_modules/pkg/entry.d.mts")]
    [InlineData("/app.mts", "", "/node_modules/pkg/entry.d.mts")]
    [InlineData("/app.cts", "", "/node_modules/pkg/entry.d.cts")]
    [InlineData("/app.cts", "with { 'resolution-mode': 'import' }", "/node_modules/pkg/entry.d.mts")]
    [InlineData("/app.mts", "with { 'resolution-mode': 'require' }", "/node_modules/pkg/entry.d.cts")]
    public void ConditionsUseImporterAndTypeOnlyOverrides(string path, string attributes, string expected)
    {
        const string manifest = """
            {
                "exports": {
                    "types@>=10000": "./unreachable.d.ts",
                    "import": { "types": "./entry.mjs" },
                    "require": ["./missing.js", "./entry.cjs"],
                    "default": "./fallback.js"
                }
            }
            """;
        var result = Check(path, $"import type {{ value as local }} from 'pkg' {attributes}; type T = typeof local;",
            new() { ["/package.json"] = """{"type":"module"}""", ["/node_modules/pkg/package.json"] = manifest },
            ["/node_modules/pkg/entry.d.mts", "/node_modules/pkg/entry.d.cts",
                "/node_modules/pkg/unreachable.d.ts", "/node_modules/pkg/fallback.d.ts"]);
        AssertAlias(result, "local", expected);
    }

    // conformance/node/nodeModulesImportAttributesModeDeclarationEmit{1,2}.ts
    [Theory]
    [InlineData("/app.cts", "import", "/node_modules/pkg/entry.d.cts")]
    [InlineData("/app.mts", "require", "/node_modules/pkg/entry.d.mts")]
    public void NamedTypeSpecifiersKeepTheImportersMode(string path, string mode, string expected)
    {
        const string manifest = """{"exports":{"import":"./entry.mjs","require":"./entry.cjs"}}""";
        var source = $$"""
            import { type value as local } from 'pkg' with { 'resolution-mode': '{{mode}}' };
            export { type value as exposed } from 'pkg' with { 'resolution-mode': '{{mode}}' };
            """;
        var result = Check(path, source, new() { ["/node_modules/pkg/package.json"] = manifest },
            ["/node_modules/pkg/entry.d.mts", "/node_modules/pkg/entry.d.cts"]);
        AssertAlias(result, "local", expected);
        AssertAlias(result, "exposed", expected);
    }

    [Fact]
    public void ImportsAndSelfNamesPreferMoreSpecificPatternsAndRespectNull()
    {
        const string manifest = """
            {
                "name": "@work/app",
                "imports": { "#/*": "./src/*", "#feature": "@work/app/features/a.js", "#loop": "#loop" },
                "exports": {
                    "./*": "./all/*",
                    "./features/*": "./fallback/*",
                    "./features/*.js": "./impl/*.mjs",
                    "./features/private.js": null
                }
            }
            """;
        const string text = """
            import { value as x } from "#/nested/x.js";
            import { value as y } from "#feature";
            import { value as z } from "@work/app/features/private.js";
            import { value as loop } from "#loop";
            """;
        var result = Check("/app/src/main.ts", text, new() { ["/app/package.json"] = manifest },
            ["/app/src/nested/x.ts", "/app/impl/a.mts", "/app/fallback/a.ts", "/app/all/features/a.ts", "/app/impl/private.mts"]);
        AssertAlias(result, "x", "/app/src/nested/x.ts");
        AssertAlias(result, "y", "/app/impl/a.mts");
        Assert.Equal([text.IndexOf("\"@work/app", StringComparison.Ordinal), text.IndexOf("\"#loop", StringComparison.Ordinal)],
            result.GetProperty("diagnostics").EnumerateArray().Where(row => row[1].GetInt32() == 2307).Select(row => row[2].GetInt32()));
    }

    [Theory]
    [InlineData("""{"types":"types.d.ts","main":"index.js"}""", "/repo/lib/types.d.ts")]
    [InlineData("""{"typings":"types.d.ts","types":"index.d.ts"}""", "/repo/lib/types.d.ts")]
    [InlineData("""{"main":"dist/main.js"}""", "/repo/lib/dist/main.d.ts")]
    [InlineData("""{"exports":{".":{"custom":"./types.d.ts","default":"./index.js"}}}""", "/repo/lib/types.d.ts")]
    [InlineData("""{"types":"index","typesVersions":{">=3.1.0-0":{"*":["compat/*"]}}}""", "/repo/lib/compat/index.d.ts")]
    public void SymlinksPreserveTheDeclarationPathAndPackageEntry(string manifest, string expected)
    {
        var result = Check("/repo/app/src/main.ts", "import { value as local } from '@work/lib';",
            new() { ["/repo/lib/package.json"] = manifest },
            ["/repo/lib/types.d.ts", "/repo/lib/index.d.ts", "/repo/lib/dist/main.d.ts", "/repo/lib/compat/index.d.ts"],
            new() { ["/repo/app/node_modules/@work/lib"] = "/repo/lib" });
        AssertAlias(result, "local", expected);
    }

    [Fact]
    public void NestedManifestScopedTypesAndArbitraryExtensionsResolveIndependently()
    {
        const string text = """
            import { value as x } from "pkg/sub";
            import { value as y } from "@work/lib/sub";
            import { value as z } from "./native.node";
            """;
        var result = Check("/main.cts", text, new() { ["/node_modules/pkg/sub/package.json"] = """{"types":"types.d.ts"}""" },
            ["/node_modules/pkg/sub/types.d.ts", "/node_modules/@types/work__lib/sub.d.ts", "/native.d.node.ts"]);
        AssertAlias(result, "x", "/node_modules/pkg/sub/types.d.ts");
        AssertAlias(result, "y", "/node_modules/@types/work__lib/sub.d.ts");
        AssertAlias(result, "z", "/native.d.node.ts");
    }

    [Fact]
    public void RootsUseLongestPrefixAndResolveDeclarationsAfterPackages()
    {
        const string text = """
            import { value as x } from "./generated.js";
            import { value as y } from "api";
            import { value as z } from "local";
            """;
        var options = new
        {
            rootDirs = RootDirs,
            typeRoots = TypeRoots,
        };
        var result = Check("c:/project/src/views/main.ts", text,
            new() { ["c:/typings/api/package.json"] = """{"types":"lib.d.ts"}""" },
            ["c:/generated/views/generated.ts", "c:/generated/src/views/generated.ts", "c:/typings/api/lib.d.ts",
                "c:/typings/local.d.ts", "c:/project/node_modules/local/index.ts"], options: options);
        AssertAlias(result, "x", "c:/generated/views/generated.ts");
        AssertAlias(result, "y", "c:/typings/api/lib.d.ts");
        AssertAlias(result, "z", "c:/project/node_modules/local/index.ts");
    }

    [Theory]
    [InlineData("1.0.0", true)]
    [InlineData("2.0.0", false)]
    public void PackageCopiesShareSubmodulesOnlyWithMatchingPeerVersions(string peerVersion, bool shared)
    {
        const string path = "/a/node_modules/p/sub.d.ts";
        var result = Check("/b/main.ts", "import { value as local } from 'p/sub';",
            new()
            {
                ["/a/node_modules/p/package.json"] = """{"name":"p","version":"1","peerDependencies":{"x":"*","y":"*"}}""",
                ["/b/node_modules/p/package.json"] = """{"name":"p","version":"1","peerDependencies":{"y":"*","x":"*"}}""",
                ["/a/node_modules/x/package.json"] = """{"version":"1.0.0"}""",
                ["/b/node_modules/x/package.json"] = JsonSerializer.Serialize(new { version = peerVersion }),
                ["/a/node_modules/y/package.json"] = """{"version":"3.0.0"}""",
                ["/b/node_modules/y/package.json"] = """{"version":"3.0.0"}""",
            }, [path]);
        if (shared)
            AssertAlias(result, "local", path);
        else
            Assert.Contains(result.GetProperty("diagnostics").EnumerateArray(), row => row[1].GetInt32() == 2307);
    }

    [Fact]
    public void SuffixesAreTriedInOrderBeforeTheWholeDeclarationExtension()
    {
        var result = Check("/main.ts", "import { value as local } from 'pkg';", [],
            ["/node_modules/pkg/index.d.ts", "/node_modules/pkg/index.native.d.ts", "/node_modules/pkg/index.ios.d.ts"],
            options: new { moduleSuffixes = ModuleSuffixes });
        AssertAlias(result, "local", "/node_modules/pkg/index.ios.d.ts");
    }

    [Theory]
    [InlineData("import { value } from 'pkg';", false, 0)]
    [InlineData("import { value } from 'pkg';", true, 7016)]
    [InlineData("import 'pkg';", true, 0)]
    [InlineData("export {}; declare module 'pkg' {}", false, 2665)]
    [InlineData("import 'absent';", false, 2882)]
    public void UntypedJavaScriptCanResolveWithoutEnteringTheProgram(string source, bool noImplicitAny, int code)
    {
        var result = Check("/main.ts", source, new() { ["/node_modules/pkg/package.json"] = """{"main":"impl.js"}""" },
            [], options: new { noImplicitAny }, uncheckedJs: ["/node_modules/pkg/impl.js"]);
        Assert.Single(result.GetProperty("files").EnumerateArray());
        var diagnostics = result.GetProperty("diagnostics").EnumerateArray().Where(row => row[0].GetString() == "/main.ts");
        if (code == 0)
            Assert.Empty(diagnostics);
        else
        {
            var error = Assert.Single(diagnostics);
            Assert.Equal(code, error[1].GetInt32());
            Assert.Equal(source.IndexOf('\'', StringComparison.Ordinal), error[2].GetInt32());
        }
    }

    [Fact]
    public void AncestorDeclarationsTakePrecedenceOverLocalUncheckedJavaScript()
    {
        var result = Check("/app/main.ts", "import { value as local } from 'pkg';", [],
            ["/node_modules/@types/pkg/index.d.ts"], uncheckedJs: ["/app/node_modules/pkg/index.js"]);
        AssertAlias(result, "local", "/node_modules/@types/pkg/index.d.ts");
    }

    private static JsonElement Check(string path, string text, Dictionary<string, string> packages, string[] declarations,
        Dictionary<string, string>? symlinks = null, object? options = null, string[]? uncheckedJs = null)
    {
        var input = JsonSerializer.SerializeToElement(new
        {
            options = options ?? new { module = "NodeNext", customConditions = CustomConditions, allowArbitraryExtensions = true },
            libs = Array.Empty<string>(),
            packages,
            symlinks,
            uncheckedJs,
            files = declarations.Select(p => new { path = p, text = "export declare const value: number;" }).Prepend(new { path, text }),
        });
        var result = JsonSerializer.SerializeToElement(NativeProgram.Check(input));
        Assert.Empty(result.GetProperty("syntax").EnumerateArray());
        return result;
    }

    private static void AssertAlias(JsonElement result, string name, string path)
    {
        var symbols = result.GetProperty("files")[0].GetProperty("facts").GetProperty("symbols");
        Assert.Contains(symbols.EnumerateArray(), row =>
            row[3][0].GetString() == name && row[4].ValueKind == JsonValueKind.Array && row[4][1][0][0].GetString() == path);
    }
}
