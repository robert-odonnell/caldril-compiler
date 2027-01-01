namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class JSDocLinkUsageTests
{
    private static (int Code, string Text)[] Reports(string source)
    {
        var result = NativeProgramTests.Check(new { noLib = true, noUnusedLocals = true },
            ("/a.ts", "export interface A {}"), ("/b.ts", source));
        Assert.Empty(result.GetProperty("syntax").EnumerateArray());
        return result.GetProperty("diagnostics").EnumerateArray()
            .Where(row => row[0].GetString() == "/b.ts")
            .Select(row => (row[1].GetInt32(), source[row[2].GetInt32()..row[3].GetInt32()])).ToArray();
    }

    // conformance/jsdoc/jsdocLinkTag1, 3, 4, 5 and 9.
    [Theory]
    [InlineData("/** {@link A} */\nexport interface B {}")]
    [InlineData("/**\n * @param {number} a - see {@link A}\n */\nexport function foo(a: string) {}")]
    [InlineData("export enum Enum {\n  /**\n   * {@link A}\n   */\n  EnumValue,\n}")]
    [InlineData("/** {@linkcode A | docs} and {@link MISSING} */\nexport interface B {}")]
    [InlineData("/** {@linkplain A} */\nexport interface B {}")]
    public void LinksReadTypeOnlyImports(string declaration) =>
        Assert.Empty(Reports("import type { A } from './a';\n\n" + declaration));

    [Fact]
    public void QualifiedLinksPreferNamespacesOverParameters() =>
        Assert.Empty(Reports("""
            import * as a from "./a";

            /**
             * @param {number} a - see {@link a.A}
             */
            export function foo(a: string) {}
            """));

    [Theory]
    [InlineData("/** A is text. {@link Another | A} */")]
    [InlineData("/** {@linker A} */")]
    [InlineData("/** @example\n * ```ts\n * {@link A}\n * ```\n */")]
    [InlineData("/* {@link A} */\n// {@link A}\n/** An ordinary description. */")]
    public void OnlyLinksInDocumentationCount(string comments) =>
        Assert.Equal([(6196, "A")], Reports("import type { A } from './a';\n" + comments + "\nexport interface B {}"));
}
