using System.Text.Json;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class DefaultExportSignatureTests
{
    private static JsonElement Check(string source, string? dependency = null)
    {
        var files = new List<(string, string)>();
        if (dependency is not null)
            files.Add(("/lib.ts", dependency));
        files.Add(("/main.ts", source));
        var result = NativeProgramTests.Check(new { noLib = true, module = "CommonJS", target = "ES2015",
            experimentalDecorators = true }, files.ToArray());
        Assert.Empty(result.GetProperty("syntax").EnumerateArray());
        var facts = result.GetProperty("files")[files.Count - 1].GetProperty("facts");
        Assert.Empty(facts.GetProperty("errors").EnumerateArray());
        return facts;
    }

    // esModuleInteropNamedDefaultImports.ts and defaultDeclarationEmitDefaultImport.ts
    [Fact]
    public void SignatureUsesTheDeclarationNameEvenWhenAnImportRenamesIt()
    {
        var facts = Check("""
            import Local, { default as Second, create } from "./lib";
            new Local();
            new Second();
            create();
            """, "export default class Example {} export declare function create(): Example;");
        Assert.Equal(["new (): Example", "new (): Example", "(): Example"],
            facts.GetProperty("signatures").EnumerateArray().Select(row => row[4].GetString()));
    }

    [Fact]
    public void TheQualifiedNameAtTheCallSiteStillUsesDefault()
    {
        var facts = Check("import * as mod from './lib'; const value = new mod.default();",
            "export default class Example {}");
        Assert.Equal("new (): Example", Assert.Single(facts.GetProperty("signatures").EnumerateArray())[4].GetString());
        Assert.Contains(facts.GetProperty("types").EnumerateArray(), row => row[3].GetString() == "mod.default");
    }

    // compiler/es5ExportDefaultFunctionDeclaration3.ts
    [Fact]
    public void RecursiveDefaultFunctionUsesItsNameInTypeQueries()
    {
        var facts = Check("export default function func(): typeof func { return func; } func();");
        Assert.Equal("(): () => typeof func", Assert.Single(facts.GetProperty("signatures").EnumerateArray())[4].GetString());
    }

    // conformance/es6/decorators/class/decoratorOnClass3.es6.ts
    [Fact]
    public void DecoratorTypeArgumentsAndInstantiatedSignatureUseTheSameClassName()
    {
        var facts = Check("declare function dec<T>(target: T): T; @dec export default class C {}");
        var decorator = Assert.Single(facts.GetProperty("signatures").EnumerateArray());
        Assert.Equal("(target: typeof C): typeof C", decorator[4].GetString());
        Assert.Equal("typeof C", Assert.Single(decorator[5].EnumerateArray()).GetString());
    }
}
