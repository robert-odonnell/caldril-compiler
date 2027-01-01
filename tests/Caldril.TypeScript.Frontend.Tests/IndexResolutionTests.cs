using System.Globalization;
using System.Text.Json;
using Caldril.Tools.IndexTool;

namespace Caldril.TypeScript.Frontend.Tests;

// CMP-DRIVER-008(7): `caldril-index index --project-root` resolves package names and aliases to the
// listed sources through the project's own package.json and tsconfig files.
public sealed class IndexResolutionTests
{
    private const string Module = "export const value = 1;";
    private const string Bundler = """{ "compilerOptions": { "module": "esnext", "moduleResolution": "bundler" } }""";

    private sealed record Indexed(JsonElement[] Rows, string Bytes)
    {
        // The path of the source that declares what the import named `value` stands for, or
        // null when the import is unresolved.
        internal string? Target(string importer)
        {
            var paths = Rows.Where(row => Text(row, "kind") == "reference" && Text(row, "path") == importer && Text(row, "use") == "import")
                .Select(static row => row.GetProperty("key")).Where(static key => Text(key, "kind") != "Alias")
                .Select(static key => Text(key, "path")).Distinct().ToArray();
            var missing = Rows.Any(row => Text(row, "kind") == "diagnostic" && Text(row, "path") == importer && Text(row, "code") == "TS2307");
            Assert.Equal(paths.Length == 0, missing);
            return paths.Length == 0 ? null : Assert.Single(paths);
        }

        internal string[] Configuration => [.. Rows[0].GetProperty("configuration").EnumerateArray().Select(static file => file.GetString()!)];

        // The diagnostics that name configuration files: they have no source.
        internal (string? Category, string Message)[] Problems => [.. Rows
            .Where(static row => Text(row, "kind") == "diagnostic" && row.GetProperty("path").ValueKind == JsonValueKind.Null)
            .Select(static row => (Text(row, "category"), Text(row, "message")!))];
    }

    private static string? Text(JsonElement row, string name) => row.GetProperty(name).GetString();

    private static string Importing(string specifier) => $"import {{ value }} from '{specifier}';\nexport const used = value;\n";

    // Writes every file, and gives the index those `listed`, or every TypeScript file. A blank
    // first source keeps the logical paths relative to the project root.
    private static Indexed Index((string Path, string Text)[] files, string[]? listed = null, params string[] options)
    {
        using var root = TestDirectories.Create("index-resolution");
        var project = Directory.CreateDirectory(Path.Combine(root.FullName, "project")).FullName;
        (string Path, string Text)[] all = [("blank.ts", "export {};"), .. files];
        foreach (var (path, text) in all)
        {
            var full = Path.GetFullPath(Path.Combine(project, path));
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, text);
        }
        var inputs = listed is null ? all.Select(static file => file.Path).Where(static path => path.EndsWith("ts", StringComparison.Ordinal) ||
            path.EndsWith(".tsx", StringComparison.Ordinal)) : ["blank.ts", .. listed];
        var output = Path.Combine(root.FullName, "index.jsonl");
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var exit = IndexToolApplication.Run(["index", .. inputs.Select(path => Path.Combine(project, path)), "--project-root", project,
            .. options, "--out", output], TextWriter.Null, error);
        Assert.True(exit == 0, error.ToString());
        return new([.. File.ReadLines(output).Select(static line => JsonSerializer.Deserialize<JsonElement>(line))], File.ReadAllText(output));
    }

    // One package in a workspace, imported from another directory of it.
    private static Indexed Package(string manifest, string specifier, params (string Path, string Text)[] files) => Index(
        [("package.json", """{ "workspaces": ["packages/*"] }"""), ("packages/lib/package.json", manifest),
            ("app/main.ts", Importing(specifier)), .. files]);

    // spec: CMP-DRIVER-008(7). `paths`: an exact key, the longest prefix, a suffix after the
    // `*`, targets in order, and a directory's index.
    [Theory]
    [InlineData("@lib", "src/lib/index.ts")]
    [InlineData("@lib/deep/one", "src/deep/one.ts")]
    [InlineData("@lib/other", "src/lib/other.ts")]
    [InlineData("parts/bolt.ts", "types/bolt.d.ts")]
    [InlineData("either/one", "src/deep/one.ts")]
    [InlineData("@lib/none", null)]
    public void PathsResolveAliases(string specifier, string? target)
    {
        var index = Index([
            ("tsconfig.json", """
                {
                    // Comments and trailing commas are allowed here.
                    "compilerOptions": { "paths": {
                        "@lib": ["./src/lib"],
                        "@lib/*": ["./src/lib/*"],
                        "@lib/deep/*": ["./src/deep/*"],
                        "parts/*.ts": ["./types/*.d.ts"],
                        "either/*": ["./src/lib/*", "./src/deep/*"],
                    } },
                }
                """),
            ("src/lib/index.ts", Module), ("src/lib/other.ts", Module), ("src/deep/one.ts", Module),
            ("types/bolt.d.ts", "export declare const value: number;"), ("main.ts", Importing(specifier))]);
        Assert.Equal(target, index.Target("main.ts"));
        Assert.Empty(index.Problems);
        Assert.Equal(["tsconfig.json"], index.Configuration);
    }

    // spec: CMP-DRIVER-008(7). `extends` is followed, each path belongs to the file that writes
    // it, a later setting replaces an earlier one, and ${configDir} is the extending file's.
    [Fact]
    public void ExtendedSettingsKeepTheirOwnDirectory()
    {
        var index = Index([
            ("base/one.json", """{ "compilerOptions": { "paths": { "alias": ["./wrong.ts"] } } }"""),
            ("base/two.json", """{ "compilerOptions": { "paths": { "alias": ["./shared.ts"], "own": ["${configDir}/own.ts"] } } }"""),
            ("app/tsconfig.json", """{ "extends": ["../base/one.json", "../base/two"] }"""),
            ("base/wrong.ts", Module), ("base/shared.ts", Module), ("app/own.ts", Module),
            ("app/a.ts", Importing("alias")), ("app/b.ts", Importing("own"))]);
        Assert.Equal("base/shared.ts", index.Target("app/a.ts"));
        Assert.Equal("app/own.ts", index.Target("app/b.ts"));
        Assert.Equal(["app/tsconfig.json", "base/one.json", "base/two.json"], index.Configuration);
        Assert.Empty(index.Problems);
    }

    // spec: CMP-DRIVER-008(7). `baseUrl` is where `paths` start and where a bare name is looked up.
    [Theory]
    [InlineData("alias", "src/lib.ts")]
    [InlineData("deep/one", "src/deep/one.ts")]
    public void BaseUrlResolvesBareNames(string specifier, string target)
    {
        var index = Index([
            ("tsconfig.json", """{ "compilerOptions": { "baseUrl": "src", "paths": { "alias": ["lib"] } } }"""),
            ("src/lib.ts", Module), ("src/deep/one.ts", Module), ("main.ts", Importing(specifier))]);
        Assert.Equal(target, index.Target("main.ts"));
    }

    // spec: CMP-DRIVER-008(7). The nearest tsconfig.json that selects a source governs it; one
    // that does not looks among its references, and then the directories around it follow.
    [Fact]
    public void EachSourceFollowsTheConfigurationThatSelectsIt()
    {
        static string Alias(string target, string rest) =>
            $$"""{ "compilerOptions": { "paths": { "alias": ["{{target}}"] } }, {{rest}} }""";
        var index = Index([
            ("tsconfig.json", Alias("./root.ts", "\"exclude\": [\"skipped\"]")),
            ("app/tsconfig.json", """{ "files": [], "references": [{ "path": "./tsconfig.lib.json" }] }"""),
            ("app/tsconfig.lib.json", Alias("./lib.ts", "\"include\": [\"src\"], \"exclude\": [\"src/**/*.spec.ts\"]")),
            ("root.ts", Module), ("app/lib.ts", Module),
            ("app/src/deep/a.ts", Importing("alias")), ("app/src/a.spec.ts", Importing("alias")), ("skipped/a.ts", Importing("alias"))]);
        Assert.Equal("app/lib.ts", index.Target("app/src/deep/a.ts"));
        Assert.Equal("root.ts", index.Target("app/src/a.spec.ts"));
        Assert.Null(index.Target("skipped/a.ts"));
    }

    // spec: CMP-DRIVER-008(7). `exports`: the main path, subpaths, the most specific pattern, a
    // withdrawn path, conditions in written order and the fallbacks of an array.
    [Theory]
    [InlineData("lib", "packages/lib/src/index.ts")]
    [InlineData("lib/service", "packages/lib/src/service.ts")]
    [InlineData("lib/features/one", "packages/lib/src/features/one.ts")]
    [InlineData("lib/features/internal/one", null)]
    [InlineData("lib/conditional", "packages/lib/src/service.ts")]
    [InlineData("lib/fallback", "packages/lib/src/service.ts")]
    [InlineData("lib/src/service", null)]
    public void ExportsResolveSubpaths(string specifier, string? target)
    {
        var index = Package("""
            {
                "name": "lib", "main": "./src/wrong.ts",
                "exports": {
                    ".": "./src/index.ts",
                    "./service": "./src/service.ts",
                    "./features/*": "./src/features/*.ts",
                    "./features/internal/*": null,
                    "./conditional": { "browser": "./src/wrong.ts", "import": { "default": "./src/service.ts" }, "default": "./src/wrong.ts" },
                    "./fallback": ["../outside.ts", "./src/service.ts"]
                }
            }
            """, specifier,
            ("packages/lib/src/index.ts", Module), ("packages/lib/src/service.ts", Module), ("packages/lib/src/wrong.ts", Module),
            ("packages/lib/src/features/one.ts", Module), ("packages/lib/src/features/internal/one.ts", Module));
        Assert.Equal(target, index.Target("app/main.ts"));
        Assert.Empty(index.Problems);
    }

    // spec: CMP-DRIVER-008(7). In Node's resolution the importing file's format chooses between
    // `import` and `require`, and `import()` and `import = require()` choose for themselves.
    [Fact]
    public void ImportAndRequireConditionsFollowTheImport()
    {
        var index = Package("""
            { "name": "lib", "exports": { "custom": "./custom.ts", "import": "./esm.ts", "require": "./cjs.ts" } }
            """, "lib",
            ("app/tsconfig.json", """{ "compilerOptions": { "module": "nodenext" } }"""),
            ("app/module.mts", Importing("lib")), ("app/common.cts", Importing("lib")),
            ("custom/tsconfig.json", """{ "compilerOptions": { "module": "esnext", "customConditions": ["custom"] } }"""),
            ("custom/main.ts", Importing("lib")), ("bundled/tsconfig.json", Bundler), ("bundled/main.ts", Importing("lib")),
            ("bundled/required.ts", "import lib = require('lib');\nexport const used = lib.value;\n"),
            ("packages/lib/custom.ts", Module), ("packages/lib/esm.ts", Module), ("packages/lib/cjs.ts", Module));
        Assert.Equal("packages/lib/cjs.ts", index.Target("app/main.ts"));
        Assert.Equal("packages/lib/esm.ts", index.Target("app/module.mts"));
        Assert.Equal("packages/lib/cjs.ts", index.Target("app/common.cts"));
        Assert.Equal("packages/lib/custom.ts", index.Target("custom/main.ts"));
        Assert.Equal("packages/lib/esm.ts", index.Target("bundled/main.ts"));
        Assert.Contains(index.Rows, static row => Text(row, "kind") == "reference" && Text(row, "path") == "bundled/required.ts" &&
            Text(row.GetProperty("key"), "path") == "packages/lib/cjs.ts" && Text(row, "use") == "read");
    }

    // spec: CMP-DRIVER-008(7). Without `exports`: `types`, then `main`, then the index file, and
    // a subpath as a path inside the package.
    [Theory]
    [InlineData("""{ "name": "lib", "types": "./src/types.ts", "main": "./src/main.js" }""", "lib", "packages/lib/src/types.ts")]
    [InlineData("""{ "name": "lib", "main": "./src/main.js" }""", "lib", "packages/lib/src/main.ts")]
    [InlineData("""{ "name": "lib" }""", "lib", "packages/lib/index.ts")]
    [InlineData("""{ "name": "lib" }""", "lib/src/main", "packages/lib/src/main.ts")]
    [InlineData("""{ "name": "@scope/lib" }""", "@scope/lib/src/main", "packages/lib/src/main.ts")]
    [InlineData("""{ "name": "lib" }""", "lib/src/none", null)]
    public void TypesAndMainResolveAPackageWithoutExports(string manifest, string specifier, string? target)
    {
        var index = Package(manifest, specifier, ("packages/lib/src/types.ts", Module), ("packages/lib/src/main.ts", Module),
            ("packages/lib/index.ts", Module));
        Assert.Equal(target, index.Target("app/main.ts"));
    }

    // spec: CMP-DRIVER-008(7). `workspaces` patterns decide the members, a `file:` dependency
    // names a directory, and a package imports itself by the name it exports.
    [Fact]
    public void DeclaredPackagesResolveByName()
    {
        const string exported = """, "exports": "./index.ts" }""";
        var index = Index([
            ("package.json", """{ "workspaces": { "packages": ["libs/**", "!libs/old"] } }"""),
            ("libs/deep/one/package.json", """{ "name": "one" """ + exported), ("libs/deep/one/index.ts", Module),
            ("libs/deep/one/self.ts", Importing("one")),
            ("libs/old/package.json", """{ "name": "old" """ + exported), ("libs/old/index.ts", Module),
            ("client/package.json", """{ "name": "client" """ + exported), ("client/index.ts", Module),
            ("app/package.json", """{ "dependencies": { "client": "file:../client", "one": "workspace:*", "two": "npm:one@1" } }"""),
            ("app/member.ts", Importing("one")), ("app/file.ts", Importing("client")), ("app/old.ts", Importing("old")),
            ("app/alias.ts", Importing("two")), ("stranger.ts", Importing("client"))]);
        Assert.Equal("libs/deep/one/index.ts", index.Target("app/member.ts"));
        Assert.Equal("libs/deep/one/index.ts", index.Target("libs/deep/one/self.ts"));
        Assert.Equal("client/index.ts", index.Target("app/file.ts"));
        Assert.Null(index.Target("app/old.ts"));
        Assert.Null(index.Target("app/alias.ts"));
        Assert.Null(index.Target("stranger.ts"));
    }

    // spec: CMP-DRIVER-008(7). A published path stands for the source its package's tsconfig
    // builds it from: `outDir` or `declarationDir` for `rootDir`, in a referenced project too, and
    // a composite project's own directory where it declares no `rootDir`.
    [Theory]
    [InlineData("""{ "compilerOptions": { "rootDir": "src", "outDir": "dist" } }""", "packages/lib/src/deep/index.tsx")]
    [InlineData("""{ "compilerOptions": { "rootDir": "src", "outDir": "js", "declarationDir": "dist" } }""", "packages/lib/src/deep/index.tsx")]
    [InlineData("""{ "compilerOptions": { "composite": true, "outDir": "dist" } }""", "packages/lib/deep/index.ts")]
    [InlineData("""{ "files": [], "references": [{ "path": "./tsconfig.build.json" }] }""", "packages/lib/src/deep/index.tsx")]
    [InlineData("""{ "compilerOptions": { "outDir": "dist" } }""", null)]
    [InlineData("""{ "compilerOptions": { "rootDir": "src" } }""", null)]
    public void PublishedOutputMapsToItsSource(string config, string? target)
    {
        // Without `rootDir` the source of an output depends on the whole program, and a folder
        // called `src` is no declaration.
        var index = Package("""{ "name": "lib", "exports": { ".": { "types": "./dist/deep/index.d.ts", "default": "./dist/deep/index.js" } } }""",
            "lib", ("packages/lib/tsconfig.json", config),
            ("packages/lib/tsconfig.build.json", """{ "compilerOptions": { "rootDir": "src", "outDir": "dist" } }"""),
            ("packages/lib/src/deep/index.tsx", Module), ("packages/lib/deep/index.ts", Module));
        Assert.Equal(target, index.Target("app/main.ts"));
    }

    // spec: CMP-DRIVER-008(7). The output's source wins over a build left on disk.
    [Fact]
    public void ABuiltOutputOnDiskDoesNotHideItsSource()
    {
        (string, string)[] files = [("package.json", """{ "workspaces": ["packages/*"] }"""),
            ("packages/lib/package.json", """{ "name": "lib", "types": "dist/index.d.ts" }"""),
            ("packages/lib/tsconfig.json", """{ "compilerOptions": { "rootDir": "src", "outDir": "dist" } }"""),
            ("packages/lib/src/index.ts", Module), ("main.ts", Importing("lib"))];
        string[] listed = ["packages/lib/src/index.ts", "main.ts"];
        var clean = Index(files, listed);
        Assert.Equal("packages/lib/src/index.ts", clean.Target("main.ts"));
        Assert.Equal(clean.Bytes, Index([.. files, ("packages/lib/dist/index.d.ts", "export declare const value: string;")], listed).Bytes);
    }

    // spec: CMP-DRIVER-008(7). Only listed sources are indexed. A specifier that names another
    // file of the project stays unresolved, even where a later candidate is listed.
    [Theory]
    [InlineData("alias")]
    [InlineData("lib")]
    public void AFileOutsideTheInputsStaysUnresolved(string specifier)
    {
        var index = Index([
            ("package.json", """{ "workspaces": ["packages/*"] }"""),
            ("tsconfig.json", """{ "compilerOptions": { "paths": { "alias": ["./unlisted.ts", "./listed.ts"] } } }"""),
            ("packages/lib/package.json", """{ "name": "lib", "exports": ["./unlisted.ts", "./listed.ts"] }"""),
            ("unlisted.ts", Module), ("listed.ts", Module), ("packages/lib/unlisted.ts", Module), ("packages/lib/listed.ts", Module),
            ("main.ts", Importing(specifier))], ["main.ts", "listed.ts", "packages/lib/listed.ts"]);
        Assert.Null(index.Target("main.ts"));
        Assert.DoesNotContain("unlisted", string.Concat(index.Rows.Where(static row => Text(row, "kind") is "file" or "symbol")), StringComparison.Ordinal);
    }

    // spec: CMP-DRIVER-008(7). Nothing in node_modules, nor outside the project root, is read.
    [Fact]
    public void InstalledPackagesAndFilesOutsideTheRootAreNotRead()
    {
        var index = Index([
            ("../outside.json", """{ "compilerOptions": { "paths": { "alias": ["./project/listed.ts"] } } }"""),
            ("node_modules/lib/package.json", """{ "name": "lib", "types": "../../listed.ts" }"""),
            ("package.json", """{ "dependencies": { "lib": "^1.0.0" } }"""), ("listed.ts", Module), ("main.ts", Importing("lib")),
            ("app/tsconfig.json", """{ "extends": "../../outside.json" }"""), ("app/main.ts", Importing("alias")),
            ("other/tsconfig.json", """{ "extends": "@vendor/config", "compilerOptions": { "paths": { "alias": ["../listed.ts"] } } }"""),
            ("other/main.ts", Importing("alias")),
            ("installed/tsconfig.json", """{ "compilerOptions": { "paths": { "alias": ["../node_modules/lib", "../listed.ts"] } } }"""),
            ("installed/main.ts", Importing("alias"))]);
        Assert.Null(index.Target("main.ts"));
        Assert.Null(index.Target("installed/main.ts"));
        Assert.Null(index.Target("app/main.ts"));
        Assert.Equal("listed.ts", index.Target("other/main.ts"));
        Assert.Equal(["app/tsconfig.json", "installed/tsconfig.json", "other/tsconfig.json", "package.json"], index.Configuration);
        Assert.Collection(index.Problems,
            problem => Assert.Equal(("error", "app/tsconfig.json: `extends` names '../../outside.json', which is not a file inside the project root."), problem),
            problem =>
            {
                Assert.Equal("warning", problem.Category);
                Assert.StartsWith("other/tsconfig.json: `extends` names '@vendor/config', which is not one of the project's own packages.", problem.Message, StringComparison.Ordinal);
            });
    }

    // spec: CMP-DRIVER-008(7). A name or an output that stands for several sources resolves to
    // none of them, and a diagnostic says why.
    [Fact]
    public void AmbiguousNamesAndOutputsStayUnresolved()
    {
        var index = Index([
            ("package.json", """{ "workspaces": ["packages/*"] }"""),
            ("packages/a/package.json", """{ "name": "twice" }"""), ("packages/a/index.ts", Module),
            ("packages/b/package.json", """{ "name": "twice" }"""), ("packages/b/index.ts", Module),
            ("packages/c/package.json", """{ "name": "merged", "types": "dist/index.d.ts" }"""),
            ("packages/c/tsconfig.json", """{ "files": [], "references": [{ "path": "one" }, { "path": "two" }] }"""),
            ("packages/c/one/tsconfig.json", """{ "compilerOptions": { "rootDir": ".", "outDir": "../dist" } }"""),
            ("packages/c/two/tsconfig.json", """{ "compilerOptions": { "rootDir": ".", "outDir": "../dist" } }"""),
            ("packages/c/one/index.ts", Module), ("packages/c/two/index.ts", Module),
            ("name.ts", Importing("twice")), ("output.ts", Importing("merged"))]);
        Assert.Null(index.Target("name.ts"));
        Assert.Null(index.Target("output.ts"));
        Assert.Equal(2, index.Problems.Length);
        Assert.StartsWith("package.json: Several workspace packages are named 'twice': packages/a, packages/b.", index.Problems[0].Message, StringComparison.Ordinal);
        Assert.StartsWith("packages/c/tsconfig.json: The output 'packages/c/dist/index.d.ts' has several sources", index.Problems[1].Message, StringComparison.Ordinal);
    }

    // spec: CMP-DRIVER-008(7). An unusable configuration is a diagnostic naming the file, which
    // the error cap never omits, and the sources it governs resolve nothing by a guess.
    [Theory]
    [InlineData("{ \"compilerOptions\": ", "This configuration file is not usable: ")]
    [InlineData("[]", "This configuration file is not usable: it does not hold a JSON object.")]
    [InlineData("""{ "compilerOptions": { "paths": { "alias": "./lib.ts" } } }""", "`compilerOptions.paths` must be an object of arrays of strings")]
    [InlineData("""{ "compilerOptions": { "baseUrl": 1 } }""", "`compilerOptions.baseUrl` must be a string.")]
    [InlineData("""{ "extends": "./tsconfig.json" }""", "`extends` leads back to this file.")]
    [InlineData("""{ "extends": "./missing.json" }""", "`extends` names './missing.json', which is not a file inside the project root.")]
    public void AMalformedTsconfigIsADiagnosticNamingIt(string config, string message)
    {
        var index = Index([
            ("package.json", """{ "workspaces": ["packages/*"] }"""),
            ("packages/lib/package.json", """{ "name": "lib" }"""), ("packages/lib/index.ts", Module),
            ("tsconfig.json", """{ "compilerOptions": { "paths": { "alias": ["./lib.ts"] } } }"""), ("lib.ts", Module),
            ("app/tsconfig.json", config), ("app/a.ts", Importing("alias")), ("app/b.ts", Importing("lib")), ("main.ts", Importing("alias"))],
            null, "--error-limit", "1");
        Assert.Contains(index.Problems, problem => problem.Category == "error" &&
            problem.Message.StartsWith("app/tsconfig.json: " + message, StringComparison.Ordinal));
        // The error cap leaves no room for the TS2307 of these imports; no reference is claimed.
        Assert.DoesNotContain(index.Rows, static row => Text(row, "kind") == "reference" && Text(row, "path")!.StartsWith("app/", StringComparison.Ordinal) &&
            !Text(row.GetProperty("key"), "path")!.StartsWith("app/", StringComparison.Ordinal));
        Assert.Equal("lib.ts", index.Target("main.ts"));
    }

    // spec: CMP-DRIVER-008(7). package.json is strict JSON.
    [Fact]
    public void AMalformedPackageJsonIsADiagnosticNamingIt()
    {
        var index = Package("""{ "name": "lib", /* no comments */ }""", "lib", ("packages/lib/index.ts", Module));
        Assert.Null(index.Target("app/main.ts"));
        var (category, message) = Assert.Single(index.Problems);
        Assert.Equal("error", category);
        Assert.StartsWith("packages/lib/package.json: This configuration file is not usable: ", message, StringComparison.Ordinal);
    }

    // spec: CMP-DRIVER-008(7). Without the option no configuration is read, and a package name or
    // alias stays unresolved.
    [Fact]
    public void WithoutAProjectRootNoConfigurationIsRead()
    {
        using var root = TestDirectories.Create("index-plain");
        File.WriteAllText(Path.Combine(root.FullName, "tsconfig.json"), "not a configuration");
        var main = Path.Combine(root.FullName, "main.ts");
        var output = Path.Combine(root.FullName, "index.jsonl");
        File.WriteAllText(main, Importing("alias"));
        Assert.Equal(0, IndexToolApplication.Run(["index", main, "--out", output], TextWriter.Null, TextWriter.Null));
        var rows = File.ReadLines(output).Select(static line => JsonSerializer.Deserialize<JsonElement>(line)).ToArray();
        Assert.Equal(JsonValueKind.Null, rows[0].GetProperty("configuration").ValueKind);
        Assert.Equal("TS2307", Text(Assert.Single(rows, static row => Text(row, "kind") == "diagnostic"), "code"));
    }

    // spec: CMP-DRIVER-008(7). The root is a directory that holds every source.
    [Fact]
    public void TheProjectRootHoldsEverySource()
    {
        using var root = TestDirectories.Create("index-root");
        var inside = Directory.CreateDirectory(Path.Combine(root.FullName, "inside")).FullName;
        var main = Path.Combine(root.FullName, "main.ts");
        File.WriteAllText(main, Module);
        var output = Path.Combine(root.FullName, "index.jsonl");
        foreach (var (directory, message) in new[] { (inside, "is outside the project root"), (main, "is not a directory") })
        {
            using var error = new StringWriter(CultureInfo.InvariantCulture);
            Assert.Equal(1, IndexToolApplication.Run(["index", main, "--project-root", directory, "--out", output], TextWriter.Null, error));
            Assert.Contains(message, error.ToString(), StringComparison.Ordinal);
            Assert.False(File.Exists(output));
        }
        Assert.Equal(2, IndexToolApplication.Run(["index", main, "--project-root", inside, "--project-root", inside, "--out", output],
            TextWriter.Null, TextWriter.Null));
    }
}
