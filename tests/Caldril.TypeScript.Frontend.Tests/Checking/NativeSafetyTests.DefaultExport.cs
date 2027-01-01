namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed partial class NativeSafetyTests
{
    // CheckedProgram's views share the bound files. The storage view's default
    // export value (profile §8.3) is its own: the library view still sees the
    // binder's alias, so an error TypeScript reports through that alias in an
    // importer is reported, with the exporting file's own.
    [Theory]
    [InlineData("export class C { x = 1; }\nexport type { C as T };", "import * as ns from './b.ts';\nexport default ns.T;",
        "import D from './a.ts';\nconsole.log(new D().x);", 1362, 2339)]
    [InlineData("export namespace N { export const v = 1; export interface I { a: number } }", "import { N } from './b.ts';\nexport default N.I;",
        "import D from './a.ts';\nconsole.log(D);", 2693, 2339)]
    public async Task DefaultExportValueLeavesTheAliasErrorsOfTheImporter(string b, string a, string main, int importer, int exporter)
    {
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "program", "main.ts", [], ("main.ts", main), ("a.ts", a), ("b.ts", b));
        Assert.Null(result.Image);
        var errors = result.Diagnostics.Items.Where(d => d.IsError).Select(d => d.ExternalCode).ToArray();
        Assert.Contains("TS" + importer, errors);
        Assert.Contains("TS" + exporter, errors);
        var analysis = TypeScriptCompiler.Analyze([new("main.ts", main), new("a.ts", a), new("b.ts", b)]);
        Assert.Contains(analysis.Diagnostics.Items, d => d.IsError && d.ExternalCode == "TS" + importer);
    }
}
