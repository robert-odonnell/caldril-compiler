namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class VerbatimModuleTests
{
    private static (int Code, int Start, int End)[] Check(string source, bool isolatedModules, bool verbatimModuleSyntax,
        string module = "ESNext")
    {
        var result = NativeProgramTests.Check(new { noLib = true, target = "ES2015", module, isolatedModules,
                verbatimModuleSyntax, noEmit = true },
            ("/globals.d.ts", "declare const Date: number; declare const Event: number;"),
            ("/types.ts", "export interface Date {} export namespace Event { export type T = number; } export const value = 1;"),
            ("/main.ts", source));
        Assert.Empty(result.GetProperty("syntax").EnumerateArray());
        return result.GetProperty("diagnostics").EnumerateArray()
            .Where(row => row[0].GetString() == "/main.ts")
            .Select(row => (Code: row[1].GetInt32(), Start: row[2].GetInt32(), End: row[3].GetInt32()))
            .OrderBy(row => row.Start).ThenBy(row => row.Code).ToArray();
    }

    // isolatedModulesShadowGlobalTypeNotValue.ts. A single-file transpiler
    // must distinguish an imported type from the global used in value space.
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void GlobalUsesAndVerbatimImportsAreIndependent(bool isolatedModules, bool verbatimModuleSyntax)
    {
        const string bad = "import { Date, Event } from './types'; const n = Date + Event;";
        const string good = "import type { Date, Event } from './types'; import { value } from './types'; const n = Date + Event + value;";
        var expected = new List<(int, int, int)>();
        foreach (var (start, end) in new[] { (9, 13), (15, 20) })
        {
            if (verbatimModuleSyntax)
            {
                expected.Add((1295, start, end));
                expected.Add((1484, start, end));
            }
            if (isolatedModules)
                expected.Add((2866, start, end));
        }
        Assert.Equal(expected, Check(bad, isolatedModules, verbatimModuleSyntax, "CommonJS"));
        Assert.Equal(verbatimModuleSyntax ? [(1295, 53, 58)] : Array.Empty<(int, int, int)>(),
            Check(good, isolatedModules, verbatimModuleSyntax, "CommonJS"));
    }

    [Fact]
    public void TypeOnlyUsesDoNotConflictWithGlobals()
    {
        Assert.Empty(Check("import { Date } from './types'; type D = Date;", true, false));
        Assert.Empty(Check("import { type Date } from './types'; const n = Date;", true, true));
        Assert.Empty(Check("import type * as Types from './types'; type D = Types.Date;", true, true, "CommonJS"));
    }

    [Fact]
    public void TypeOnlyImportsAndExportsRespectSameFileElision()
    {
        Assert.Equal([(1484, 9, 18)], Check("import { Date as D } from './types';", false, true));
        Assert.Equal([(2865, 9, 13)], Check("import { Date } from './types'; const Date = 0;", true, false));
        Assert.Equal([(1205, 9, 13)], Check("export { Date } from './types';", true, false));
        Assert.Empty(Check("import type { Date } from './types'; export { Date };", true, false));
        Assert.Empty(Check("export type { Date } from './types';", true, true));
    }
}
