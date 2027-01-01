namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class ImportAttributeDisplayTests
{
    private static string[] Types(string module, string target, string consumer, string source)
    {
        var program = NativeProgramTests.Check(new { module, target = "es2015" },
            ("/globals.d.ts", """
                interface Promise<T> { value: T }
                declare const Promise: any;
                interface ImportAttributes { [name: string]: string }
                interface ImportCallOptions { with?: ImportAttributes }
                """),
            (target, "export interface I {} export const value = 1;"),
            (consumer, source));
        Assert.Empty(program.GetProperty("syntax").EnumerateArray());
        Assert.DoesNotContain(program.GetProperty("diagnostics").EnumerateArray(), row => row[0].GetString() == consumer);
        var facts = program.GetProperty("files")[2].GetProperty("facts");
        Assert.Empty(facts.GetProperty("errors").EnumerateArray());
        return facts.GetProperty("types").EnumerateArray().Select(row => row[3].GetString()!).ToArray();
    }

    // conformance/importAttributes/importAttributes2.ts and importAssertion2.ts
    [Fact]
    public void NamespaceReexportsKeepAttributesLocalToEachDeclaration()
    {
        var types = Types("esnext", "/api.ts", "/main.ts", """
            export * as Json from './api' with { type: 'json' };
            export * as Other from './api' with { 'x-kind': 'dev', a: 'first' };
            export * as Plain from './api' with {};
            """);
        Assert.Contains("typeof import(\"./api\", { with: { type: \"json\" } })", types);
        Assert.Contains("typeof import(\"./api\", { with: { a: \"first\", \"x-kind\": \"dev\" } })", types);
        Assert.Contains("typeof import(\"./api\")", types);
    }

    // conformance/importAttributes/importAttributes3.ts and importAssertion3.ts
    [Theory]
    [InlineData("es2015")]
    [InlineData("esnext")]
    public void TypeOnlyReexportsKeepAttributes(string module)
    {
        var types = Types(module, "/api.ts", "/main.ts", "export type { I } from './api' with { type: 'json' };");
        Assert.Contains("import(\"./api\", { with: { type: \"json\" } }).I", types);
    }

    [Theory]
    [InlineData("/main.mts", "type: \"json\"")]
    [InlineData("/main.cts", "\"resolution-mode\": \"import\"")]
    public void DynamicImportChecksTheFileResolutionMode(string consumer, string attributes)
    {
        var types = Types("nodenext", "/api.mts", consumer, "const result = import('./api.mjs', { with: { type: 'json' } });");
        Assert.Contains("Promise<typeof import(\"./api.mjs\", { with: { " + attributes + " } })>", types);
    }

    // importAttributes1.ts and importAssertion1.ts. The file has no implied
    // mode, so the declaration cannot reuse the call's ESM resolution.
    [Fact]
    public void APlainScriptDoesNotBorrowTheDynamicImportMode()
    {
        var types = Types("esnext", "/api.ts", "/main.ts", "const result = import('./api', { with: { type: 'json' } });");
        Assert.Contains("Promise<typeof import(\"./api\")>", types);
        Assert.DoesNotContain(types, text => text.StartsWith("Promise<typeof import(\"./api\",", StringComparison.Ordinal));
    }
}
