using System.Text.Json;
using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class ImportSymbolResolutionTests
{
    [Fact]
    public void SourcePhaseSkipsModuleLookupWhileOrdinaryAndDeferredImportsResolve()
    {
        const string source = "import.source('./lib'); import('./lib'); import.defer('./lib');";
        var result = NativeProgramTests.Check(new { noLib = true, module = "ESNext", target = "ESNext" },
            ("/lib.ts", "export const value = 1;"), ("/main.ts", source),
            ("/globals.d.ts", "declare class Promise<T> {} interface AbstractModuleSource {}"));
        Assert.DoesNotContain(result.GetProperty("diagnostics").EnumerateArray(), d => d[0].GetString() != "");
        var facts = result.GetProperty("files")[1].GetProperty("facts");
        Assert.Empty(facts.GetProperty("errors").EnumerateArray());
        Assert.Contains(facts.GetProperty("types").EnumerateArray(), row =>
            row[0].GetInt32() == 0 && row[3].GetString() == "Promise<AbstractModuleSource>");
        var modules = facts.GetProperty("symbols").EnumerateArray()
            .Where(row => row[2].GetInt32() == (int)Kind.StringLiteral);
        Assert.Equal([source.IndexOf("import('", StringComparison.Ordinal) + "import(".Length,
            source.LastIndexOf("'./lib'", StringComparison.Ordinal)], modules.Select(row => row[0].GetInt32()));
        Assert.All(modules, row => Assert.Equal("/lib.ts", row[3][1][0][0].GetString()));
    }

    private static JsonElement ImportFromAssignedNamespace(string members)
    {
        var library = $$"""
            declare module "dep" {
                export function make(): number;
                export namespace make { {{members}} }
            }
            declare module "pkg" {
                import { make } from "dep";
                export = make;
            }
            """;
        return NativeProgramTests.Check(new { noLib = true, module = "CommonJS" },
            ("/lib.d.ts", library), ("/main.ts", "import call from 'pkg'; const n: number = call();"));
    }

    [Theory]
    [InlineData("const value: typeof make; export { value as default };", "value")]
    [InlineData("const token: number;", "make")]
    public void AssignedNamespaceUsesAnExplicitDefaultBeforeSynthesizingOne(string members, string target)
    {
        var result = ImportFromAssignedNamespace(members);
        Assert.DoesNotContain(result.GetProperty("diagnostics").EnumerateArray(), d => d[0].GetString() != "");
        var facts = result.GetProperty("files")[1].GetProperty("facts");
        var aliases = facts.GetProperty("symbols").EnumerateArray().Where(row => row[3][0].GetString() == "call");
        Assert.Equal([target, target], aliases.Select(row => row[4][0].GetString()));
    }

    [Fact]
    public void MarkerOnAssignedNamespacePreventsSyntheticDefault()
    {
        var result = ImportFromAssignedNamespace("const __esModule: true;");
        Assert.Contains(result.GetProperty("diagnostics").EnumerateArray(), d =>
            d[0].GetString() == "/main.ts" && d[1].GetInt32() == 1192);
    }

    [Fact]
    public void DefaultAndNamedImportsOfShorthandModuleShareTheAmbientTarget()
    {
        var result = NativeProgramTests.Check(new { noLib = true, module = "CommonJS" },
            ("/lib.d.ts", "declare module 'legacy';"), ("/main.ts", "import foo, { bar } from 'legacy';"));
        var facts = result.GetProperty("files")[1].GetProperty("facts");
        var aliases = facts.GetProperty("symbols").EnumerateArray().Where(row => row[4].ValueKind != JsonValueKind.Null);
        Assert.Equal(["foo", "bar"], aliases.Select(row => row[3][0].GetString()));
        Assert.All(aliases, row => Assert.Equal("\"legacy\"", row[4][0].GetString()));
    }
}
