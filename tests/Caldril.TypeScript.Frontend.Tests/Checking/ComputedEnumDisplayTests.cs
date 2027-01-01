using System.Text.Json;
using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class ComputedEnumDisplayTests
{
    private static JsonElement Displays(params (string Path, string Text)[] sources)
    {
        var result = NativeProgramTests.Check(new { strict = true, target = "ESNext", module = "ESNext", noLib = true }, sources);
        Assert.Empty(result.GetProperty("syntax").EnumerateArray());
        var files = result.GetProperty("files");
        var facts = files[files.GetArrayLength() - 1].GetProperty("facts");
        Assert.Empty(facts.GetProperty("errors").EnumerateArray());
        return facts.GetProperty("types");
    }

    private static string[] Objects(params (string Path, string Text)[] sources) =>
        Displays(sources).EnumerateArray().Where(r => r[2].GetInt32() == (int)Kind.ObjectLiteralExpression)
            .Select(r => r[3].GetString()!).ToArray();

    // compiler/enumComputedPropertyDeclarationEmit.ts and objectLiteralEnumPropertyNames.ts.
    [Fact]
    public void VisibleEnumKeysPreserveMembersAndOrdinaryLiteralKeysStayLiteral()
    {
        var objects = Objects(("/main.ts", """
            export enum Labels { A = "a", B = "not-an-identifier" }
            export enum Nums { Zero = 0, Negative = -1 }
            export const labels = { [Labels.A]: Labels.A, [Labels.B]: Labels.B } as const;
            export const nums = { [Nums.Zero]: 1, [Nums.Negative]: 2 };
            const a = "a";
            const ordinary = { [a]: 1, [-1]: 2 };
            """));
        Assert.Equal([
            "{ readonly [Labels.A]: Labels.A; readonly [Labels.B]: Labels.B; }",
            "{ [Nums.Zero]: number; [Nums.Negative]: number; }",
            "{ a: number; [-1]: number; }"
        ], objects);
    }

    [Fact]
    public void APrivateEnumCanBeNamedInsideItsNamespace()
    {
        var objects = Objects(("/main.ts", """
            export namespace Box {
                enum Key { A = "a" }
                export const record = { [Key.A]: Key.A } as const;
            }
            """));
        Assert.Equal("{ readonly [Key.A]: Key; }", Assert.Single(objects));
    }

    // compiler/declarationEmitStringEnumUsedInNonlocalSpread.ts. Test
    // availability at the spread site separately from the property origin.
    [Theory]
    [InlineData("import { record } from './api';", "{ \"not-a-name\": number; }")]
    [InlineData("import { record, Key as Local } from './api';", "{ [Local.A]: number; }")]
    [InlineData("import * as ns from './api'; const record = ns.record;", "{ [ns.Key.A]: number; }")]
    public void ASpreadUsesOnlyEnumsVisibleAtTheDestination(string imports, string expected)
    {
        var objects = Objects(
            ("/api.ts", "export enum Key { A = 'not-a-name' } export const record = { [Key.A]: 1 };"),
            ("/use.ts", imports + " const copy = { ...record };"));
        Assert.Equal(expected, Assert.Single(objects));
    }

    // compiler/enumWithUnicodeEscape1.ts. An enum index is a synthesized
    // literal while the ordinary inferred string type preserves its text.
    [Fact]
    public void NonIdentifierEnumNamesUseEscapedUtf16Indexes()
    {
        var types = Displays(("/main.ts", """
            enum E { 'gold \u2730', 'face 😀' }
            const text = 'gold ✰';
            """)).EnumerateArray().Select(r => r[3].GetString()!).ToArray();
        Assert.Contains("(typeof E)[\"gold \\u2730\"]", types);
        Assert.Contains("(typeof E)[\"face \\uD83D\\uDE00\"]", types);
        Assert.Contains("\"gold ✰\"", types);
    }
}
