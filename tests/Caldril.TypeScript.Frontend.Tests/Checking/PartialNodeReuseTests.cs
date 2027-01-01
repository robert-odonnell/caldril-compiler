namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class PartialNodeReuseTests
{
    private static void CheckSignature(string source, string consumer, string expected)
    {
        var result = NativeProgramTests.Check(new { strict = true, target = "es2020", module = "commonjs" },
            ("/a.ts", source), ("/b.ts", consumer));
        Assert.Empty(result.GetProperty("syntax").EnumerateArray());
        Assert.DoesNotContain(result.GetProperty("diagnostics").EnumerateArray(), row => row[0].GetString() != "");
        var facts = result.GetProperty("files")[1].GetProperty("facts");
        Assert.Empty(facts.GetProperty("errors").EnumerateArray());
        var signatures = facts.GetProperty("types").EnumerateArray()
            .Select(row => row[3].GetString()).Where(text => text?.StartsWith("(p1:", StringComparison.Ordinal) == true);
        Assert.Equal(Enumerable.Repeat(expected, 3), signatures);
    }

    // declarationEmitPartialNodeReuseTypeOf.ts. A private constant has
    // no usable spelling in the client. The other two keep their queries.
    [Theory]
    [InlineData("import { o, nImported } from './a'; export const g = o;", "nImported", "import(\"./a\").nNotImported")]
    [InlineData("import * as a from './a'; export const g = a.o;", "a.nImported", "a.nNotImported")]
    public void TypeQueriesUseVisibleValueNames(string consumer, string first, string second)
    {
        const string source = """
            export const nImported = "nImported";
            export const nNotImported = "nNotImported";
            const nPrivate = "private";
            export const o = (p1: typeof nImported, p2: typeof nNotImported, p3: typeof nPrivate) =>
                null! as { foo: typeof nImported, bar: typeof nPrivate, baz: typeof nNotImported };
            """;
        CheckSignature(source, consumer,
            $"(p1: typeof {first}, p2: typeof {second}, p3: \"private\") => {{ foo: typeof {first}; bar: \"private\"; baz: typeof {second}; }}");
    }

    // declarationEmitPartialNodeReuseTypeReferences.ts. The two exported
    // aliases share their final identifier but have different containers.
    [Theory]
    [InlineData("import { o, SpecialString } from './a'; export const g = o;", "SpecialString", "import(\"./a\").N.SpecialString")]
    [InlineData("import * as a from './a'; export const g = a.o;", "a.SpecialString", "a.N.SpecialString")]
    public void QualifiedTypeReferencesKeepTheirNamespace(string consumer, string top, string nested)
    {
        const string source = """
            export type SpecialString = string;
            type PrivateSpecialString = string;
            export namespace N { export type SpecialString = string; }
            export const o = (p1: SpecialString, p2: PrivateSpecialString, p3: N.SpecialString) =>
                null! as { foo: SpecialString, bar: PrivateSpecialString, baz: N.SpecialString };
            """;
        CheckSignature(source, consumer,
            $"(p1: {top}, p2: string, p3: {nested}) => {{ foo: {top}; bar: string; baz: {nested}; }}");
    }
}
