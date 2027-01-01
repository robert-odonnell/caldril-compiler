using System.Text.Json;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class SyntheticDefaultTests
{
    // compiler/syntheticDefaultImportTypeInference.ts (TypeScript #65445).
    // Inferring the callback result must not instantiate every exported
    // function with an erased argument. That expands Provider<any> forever.
    [Theory]
    [InlineData("x")]
    [InlineData("./x")]
    public void SyntheticModuleDoesNotCaptureTypeParametersOfTheCallback(string specifier)
    {
        const string declarations = """
            type Callable = (...args: any[]) => any;
            type Result<R> = R extends Callable ? Provider<R> : Promise<R>;
            type Method<V> = V extends (...args: infer P) => infer R ? (...args: P) => Result<R> : Result<V>;
            type Provider<T> = T extends Callable ? Method<T> : unknown;
            export function stub<T extends Callable>(value: T): Provider<T>;
            """;
        var library = specifier == "x" ? "declare module 'x' { " + declarations + " }" : declarations;
        var source = $"const answer = import('{specifier}').then(m => 1);";
        var result = TypeScriptCompiler.Analyze([new("x.d.ts", library), new("main.ts", source)]);
        Assert.Empty(result.Diagnostics.Items);
        Assert.Equal("Promise<number>", result.TypeAt("main.ts", source.IndexOf("answer", StringComparison.Ordinal))?.Display);
    }

    [Fact]
    public void OrdinaryObjectTypesStillCaptureGenericParameters()
    {
        const string source = """
            function box<T>(value: T): { wrapped: T } { return { wrapped: value }; }
            const result = box<number>(1).wrapped;
            const wrong: string = result;
            """;
        var analysis = TypeScriptCompiler.Analyze([new("main.ts", source)]);
        Assert.Equal("number", analysis.TypeAt("main.ts", source.IndexOf("result", StringComparison.Ordinal))?.Display);
        Assert.Equal("TS2322", Assert.Single(analysis.Diagnostics.Items).ExternalCode);
    }

    [Theory]
    [InlineData("import stream from './stream';")]
    [InlineData("import { default as stream } from './stream';")]
    public void DeclarationDefaultsPreserveContextualParametersAndThis(string import)
    {
        const string definitions = """
            export interface Stream { emit(value: number): void }
            export function through(write: (this: Stream, data: number) => void): Stream;
            """;
        var source = import + " stream.through(function (data) { this.emit(data); });";
        var result = TypeScriptCompiler.Analyze([new("stream.d.ts", definitions), new("main.ts", source)]);
        Assert.Empty(result.Diagnostics.Items);
        Assert.Equal("number", result.TypeAt("main.ts", source.LastIndexOf("data", StringComparison.Ordinal))?.Display);
        Assert.Same(result.SymbolAt("stream.d.ts", definitions.IndexOf("emit", StringComparison.Ordinal)),
            result.SymbolAt("main.ts", source.IndexOf("emit", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("library.ts", "export const value = 1;", "./library")]
    [InlineData("library.d.ts", "export declare const __esModule: boolean;", "./library")]
    [InlineData("library.d.mts", "export declare const value: number;", "./library.mjs")]
    public void KnownEsmFilesStillRequireARealDefault(string path, string declaration, string specifier)
    {
        var result = TypeScriptCompiler.Analyze([
            new(path, declaration), new("main.mts", $"import missing from '{specifier}';")]);
        Assert.Contains(result.Diagnostics.Items, error => error.ExternalCode == "TS1192");
    }

    [Theory]
    [InlineData("module", "commonjs", true)]
    [InlineData("module", "module", false)]
    [InlineData("commonjs", "commonjs", false)]
    public void NodeImportsUseTheNearestPackageTypeOfBothFiles(string importer, string target, bool synthetic)
    {
        var input = JsonSerializer.SerializeToElement(new
        {
            options = new { module = "NodeNext" },
            libs = Array.Empty<string>(),
            packages = new Dictionary<string, string>
            {
                ["/package.json"] = JsonSerializer.Serialize(new { type = importer }),
                ["/sub/package.json"] = JsonSerializer.Serialize(new { type = target }),
            },
            files = new[]
            {
                new { path = "/sub/lib.ts", text = "export const value = 1;" },
                new { path = "/main.ts", text = "import api from './sub/lib.js'; api.value;" },
            },
        });
        var result = JsonSerializer.SerializeToElement(NativeProgram.Check(input));
        var diagnostics = result.GetProperty("diagnostics").EnumerateArray().Where(row => row[0].GetString() == "/main.ts");
        if (synthetic)
            Assert.Empty(diagnostics);
        else
            Assert.Contains(diagnostics, row => row[1].GetInt32() == 1192);
    }

    [Fact]
    public void ExplicitDefaultIsNotReplacedByTheModuleObject()
    {
        const string source = "import make from './lib'; const answer = make();";
        var result = TypeScriptCompiler.Analyze([
            new("lib.d.ts", "export default function make(): string;"),
            new("main.ts", source)]);
        Assert.Empty(result.Diagnostics.Items);
        Assert.Equal("string", result.TypeAt("main.ts", source.IndexOf("answer", StringComparison.Ordinal))?.Display);
    }

    [Fact]
    public void DynamicAndNamespaceImportsExposeTheAssignedFunctionThroughDefault()
    {
        const string source = """
            import * as api from "./lib";
            const first = api.default();
            async function load() {
                const mod = await import("./lib");
                const second = mod.default();
                return second;
            }
            """;
        var result = TypeScriptCompiler.Analyze([
            new("lib.d.ts", "declare function make(): number; export = make;"),
            new("main.ts", source)]);
        Assert.Empty(result.Diagnostics.Items);
        Assert.Equal("number", result.TypeAt("main.ts", source.IndexOf("first", StringComparison.Ordinal))?.Display);
        Assert.Equal("number", result.TypeAt("main.ts", source.IndexOf("second", StringComparison.Ordinal))?.Display);
    }

    [Fact]
    public void ShorthandAmbientReexportsKeepTheAmbientDeclarationAsAliasTarget()
    {
        var result = NativeProgramTests.Check(new { module = "CommonJS" },
            ("/types.d.ts", "declare module 'legacy';"),
            ("/barrel.ts", "export { x } from 'legacy';"),
            ("/user.ts", "import { x } from './barrel'; x(1);"));
        Assert.DoesNotContain(result.GetProperty("diagnostics").EnumerateArray(), error => error[0].GetString() != "");
        var facts = result.GetProperty("files")[2].GetProperty("facts");
        Assert.Contains(facts.GetProperty("symbols").EnumerateArray(), row =>
            row[3][0].GetString() == "x" && row[4][0].GetString() == "\"legacy\"" && row[4][1][0][0].GetString() == "/types.d.ts");
        Assert.Contains(facts.GetProperty("types").EnumerateArray(), row => row[3].GetString() == "any");
    }
}
