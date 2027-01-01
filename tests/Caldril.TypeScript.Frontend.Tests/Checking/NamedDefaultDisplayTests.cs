using System.Text.Json;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class NamedDefaultDisplayTests
{
    // compiler/reexportDefaultIsCallable.ts. The declarations have a local
    // class name, the re-export names the default and the consumer refers
    // to the constructor by its own binding.
    [Fact]
    public void NamedDefaultUsesItsLocalNameOnlyInItsDeclaringModule()
    {
        var result = NativeProgramTests.Check(new { module = "CommonJS", target = "ES2015", esModuleInterop = true },
            ("/schema.d.ts", "export default class Schema {}"),
            ("/reexporter.d.ts", "export { default } from './schema';"),
            ("/usage.ts", "import Base from './reexporter'; export default class Mine extends Base {}"));
        Assert.Empty(result.GetProperty("syntax").EnumerateArray());
        Assert.DoesNotContain(result.GetProperty("diagnostics").EnumerateArray(), row => row[0].GetString() != "");
        var files = result.GetProperty("files");
        Assert.Equal(["Schema"], Displays(files[0]));
        Assert.Equal(["typeof import(\"./schema\").default"], Displays(files[1]));
        Assert.Equal(["typeof Base", "Mine", "Base"], Displays(files[2]));
    }

    [Fact]
    public void AQualifiedDefaultStaysDefaultWhenTheLocalNameIsAlreadyInUse()
    {
        var result = NativeProgramTests.Check(new { module = "ESNext" },
            ("/schema.ts", "export default class Schema { value = 1; }"),
            ("/use.ts", "import * as Api from './schema'; class Schema {} const instance = new Api.default();"));
        var types = Displays(result.GetProperty("files")[1]);
        Assert.Contains("Api.default", types);
        Assert.DoesNotContain("Api.Schema", types);
    }

    // The valid declaration side of conflictingDeclarationsImportFromNamespace{1,2}.
    [Theory]
    [InlineData("@types/sample", "sample")]
    [InlineData("@types/vendor__sample", "@vendor/sample")]
    public void NamespaceMembersUseThePackageNameFromTheirOwnEntry(string folder, string name)
    {
        const string source = """
            export = api;
            export as namespace api;
            declare const api: api.Item;
            declare namespace api { interface Item { id: number } }
            """;
        var result = NativeProgramTests.Check(new { module = "CommonJS", strict = true },
            ($"/node_modules/{folder}/index.d.ts", source));
        var types = Displays(result.GetProperty("files")[0]);
        Assert.Contains($"import(\"{name}\").Item", types);
        Assert.DoesNotContain("import(\".\").Item", types);
    }

    [Fact]
    public void TheNearestNamespaceExportPrecedesAnOuterImport()
    {
        var result = NativeProgramTests.Check(new { module = "CommonJS" },
            ("/lib.ts", "export namespace m { export function f() {} }"),
            ("/app.ts", "import r = require('./lib'); namespace Inner { export import C = r; C.m.f(); }"));
        var types = Displays(result.GetProperty("files")[1]);
        Assert.Contains("typeof C.m", types);
        Assert.DoesNotContain("typeof r.m", types);
    }

    [Fact]
    public void ALocalNamespaceMemberPrecedesAnExportedAliasOfThatMember()
    {
        var result = NativeProgramTests.Check(new { module = "ESNext" },
            ("/a.ts", "export interface A { a: number }"),
            ("/b.ts", "import * as ns from './a'; export import A = ns.A;"));
        Assert.Equal("ns.A", Displays(result.GetProperty("files")[1])[^1]);
    }

    // jsxNamespaceImplicitImportJSXNamespace.tsx
    [Fact]
    public void ALocalNamedNamespaceImportPrecedesAnExportedQualifier()
    {
        var result = NativeProgramTests.Check(new { module = "CommonJS" },
            ("/lib.d.ts", "export namespace Internal { interface Attributes<T> { value: T } }"),
            ("/api.d.ts", "import { Internal } from './lib'; export function render(props: Internal.Attributes<number>): void; export import Public = Internal;"));
        var types = Displays(result.GetProperty("files")[1]);
        Assert.Contains("Internal.Attributes<number>", types);
        Assert.DoesNotContain("Public.Attributes<number>", types);
    }

    private static string[] Displays(JsonElement file)
    {
        var facts = file.GetProperty("facts");
        Assert.Empty(facts.GetProperty("errors").EnumerateArray());
        return facts.GetProperty("types").EnumerateArray().Select(row => row[3].GetString()!).ToArray();
    }
}
