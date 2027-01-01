namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class UmdDisplayTests
{
    private static string[] Types(bool exportAssignment, string use)
    {
        const string members = """
            export interface Point { x: number }
            export class Vector { x: number }
            export function create(): Vector;
            """;
        var library = "export as namespace Math2d;\n" + (exportAssignment
            ? "export = M2D; declare namespace M2D { " + members + " }"
            : members);
        const string augmentation = """
            import * as Math2d from 'math2d';
            declare module 'math2d' {
                interface Vector { reverse(): Math2d.Point }
            }
            """;
        var result = NativeProgramTests.Check(new { module = "commonjs", target = "es2015" },
            ("/node_modules/math2d/index.d.ts", library), ("/augment.d.ts", augmentation), ("/use.ts", use));
        Assert.Empty(result.GetProperty("syntax").EnumerateArray());
        Assert.DoesNotContain(result.GetProperty("diagnostics").EnumerateArray(), row => row[0].GetString() == "/use.ts");
        var facts = result.GetProperty("files")[2].GetProperty("facts");
        Assert.Empty(facts.GetProperty("errors").EnumerateArray());
        return facts.GetProperty("types").EnumerateArray().Select(row => row[3].GetString()!).ToArray();
    }

    // conformance/externalModules/umd-augmentation-{2,4}.ts
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ScriptsNameTheModuleAndItsMembersThroughTheUmdExport(bool exportAssignment)
    {
        var types = Types(exportAssignment, "const v = new Math2d.Vector(); const p = v.reverse();");
        Assert.Contains("typeof Math2d", types);
        Assert.Contains("typeof Math2d.Vector", types);
        Assert.Contains("Math2d.Vector", types);
        Assert.Contains("() => Math2d.Point", types);
        Assert.Contains("Math2d.Point", types);
    }

    // conformance/externalModules/umd-augmentation-{1,3}.ts
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ModulesUseTheImportButCanReuseAnUnshadowedWrittenAnnotation(bool exportAssignment)
    {
        const string use = "import * as m from 'math2d'; const v = new m.Vector(); const p = v.reverse();";
        var types = Types(exportAssignment, use);
        Assert.Contains("m.Vector", types);
        Assert.Contains("m.Point", types);
        Assert.Contains("() => Math2d.Point", types);

        var shadowed = Types(exportAssignment, "namespace Math2d { export interface Other {} } " + use);
        Assert.Contains("() => m.Point", shadowed);
    }

    [Fact]
    public void AModuleDoesNotGenerateAReferenceToTheUmdGlobal()
    {
        var types = Types(false, "import { create } from 'math2d'; const v = create();");
        Assert.Contains("import(\"math2d\").Vector", types);
    }
}
