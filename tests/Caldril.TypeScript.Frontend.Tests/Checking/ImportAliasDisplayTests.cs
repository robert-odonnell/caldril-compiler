using System.Text.Json;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class ImportAliasDisplayTests
{
    private static string?[] Types(JsonElement result, int index)
    {
        Assert.Empty(result.GetProperty("syntax").EnumerateArray());
        Assert.DoesNotContain(result.GetProperty("diagnostics").EnumerateArray(), d => d[0].GetString() != "");
        var facts = result.GetProperty("files")[index].GetProperty("facts");
        Assert.Empty(facts.GetProperty("errors").EnumerateArray());
        return facts.GetProperty("types").EnumerateArray().Select(row => row[3].GetString()).ToArray();
    }

    // declarationEmitImportSpecifierWithTsExtensionRelativeImport.ts. A
    // CommonJS namespace imported by an ES module has a synthetic wrapper.
    [Fact]
    public void AClonedNamespaceNamesItsExportsOnlyWhereTheAliasIsVisible()
    {
        const string api = """
            export interface Box<T> { readonly value: T }
            export declare function box<T>(value: T): Box<T>;
            """;
        const string helper = """
            import * as B from 'mylib/lib/Box.js';
            export const outer = B.box('hi');
            export namespace Scope {
                export namespace B { export interface Other {} }
                export const inner = outer;
            }
            """;
        var result = NativeProgramTests.Check(new { module = "NodeNext", strict = true },
            ("/node_modules/mylib/lib/Box.d.ts", api), ("/helper.mts", helper),
            ("/other.mts", "import { outer } from './helper.mjs'; export const out = outer;"));
        var types = Types(result, 1);
        Assert.Contains("B.Box<string>", types);
        Assert.Contains("<T>(value: T) => B.Box<T>", types);
        const string qualified = "import(\"mylib/lib/Box.js\").Box<string>";
        Assert.Equal(qualified, types[^1]);
        Assert.Equal(qualified, Types(result, 2)[^1]);
    }

    // declarationEmitNoInvalidCommentReuse1.ts. The type parameter erases
    // the alias at instantiation. A property annotation can still preserve
    // the written type, with its path relative to the file being displayed.
    [Theory]
    [InlineData("ES2015", "./id.js")]
    [InlineData("CommonJS", "./id")]
    public void CopiedImportTypePreservesTheAliasAndRebasesTheSpecifier(string module, string importPath)
    {
        const string declaration = """
            export declare const object: import("../id").Id<{
                foo: import("../id" /* declaration trivia */ ).Id<{}>;
            }>;
            """;
        var result = NativeProgramTests.Check(new { strict = true, target = "ES2015", module },
            ("/id.d.ts", "export type Id<T> = T;"), ("/defs/obj.d.ts", declaration),
            ("/consumer.ts", "import { object } from './defs/obj'; export const copy = object;"));
        Assert.Equal("{ foo: import(\"../id\").Id<{}>; }", Types(result, 1)[0]);
        var types = Types(result, 2);
        Assert.Equal($"{{ foo: import(\"{importPath}\").Id<{{}}>; }}", types[0]);
        Assert.Equal("{ foo: import(\"./id\").Id<{}>; }", types[^1]);
    }

    // declarationEmitNoInvalidCommentReuse2.ts. Enabling extension rewriting
    // also permits .ts imports. Only implementation files keep a TS ending.
    [Theory]
    [InlineData(true, false, "id.d.ts", "./id")]
    [InlineData(false, true, "id.d.ts", "./id")]
    [InlineData(false, true, "id.ts", "./id.ts")]
    public void TypeScriptEndingsRespectDeclarationFileTargets(
        bool rewriteRelativeImportExtensions, bool allowImportingTsExtensions, string target, string path)
    {
        var options = new { strict = true, module = "ES2015", rewriteRelativeImportExtensions, allowImportingTsExtensions };
        var result = NativeProgramTests.Check(options,
            ("/" + target, "export type Id<T> = T;"),
            ("/obj.d.ts", "export declare const object: { foo: import(\"./id.ts\").Id<{}> };"),
            ("/consumer.ts", "import { object } from './obj.ts'; export const copy = object;"));
        var expected = $"{{ foo: import(\"{path}\").Id<{{}}>; }}";
        var types = Types(result, 2);
        Assert.Equal(expected, types[0]);
        Assert.Equal(expected, types[^1]);
    }
}
