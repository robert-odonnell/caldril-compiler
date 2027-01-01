namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class LocalAliasVisibilityTests
{
    private static (string[] Types, string[] Signatures) Print(string source)
    {
        var program = NativeProgramTests.Check(new { noLib = true, strict = true }, ("/main.ts", source));
        Assert.DoesNotContain(program.GetProperty("diagnostics").EnumerateArray(), row => row[0].GetString() == "/main.ts");
        var facts = program.GetProperty("files")[0].GetProperty("facts");
        Assert.Empty(facts.GetProperty("errors").EnumerateArray());
        return (facts.GetProperty("types").EnumerateArray().Select(row => row[3].GetString()!).ToArray(),
            facts.GetProperty("signatures").EnumerateArray().Select(row => row[4].GetString()!).ToArray());
    }

    // compiler/callsOnComplexSignatures.tsx
    [Fact]
    public void LocalUnionAliasesExpandInMethodAnnotationsAndInTheCallableUnion()
    {
        var (types, signatures) = Print("""
            function test() {
                type First = "foo" | "bar";
                type Second = "baz" | "bar";
                interface A { getValue(name: First): number }
                interface B { getValue(name: Second): string }
                function call(t: A | B) { return t.getValue("bar"); }
            }
            """);
        Assert.Contains("\"bar\" | \"foo\"", types);
        Assert.Contains("\"bar\" | \"baz\"", types);
        Assert.Contains("((name: \"bar\" | \"foo\") => number) | ((name: \"bar\" | \"baz\") => string)", types);
        Assert.Equal("(name: \"bar\"): string | number", Assert.Single(signatures));
    }

    [Fact]
    public void ASignatureWithoutAnEnclosingLocationCanStillUseTheLocalAlias()
    {
        var (types, signatures) = Print("""
            function test() {
                type Choice = "foo" | "bar";
                function allowed(name: Choice): Choice { return name; }
                return allowed("bar");
            }
            """);
        Assert.Contains("(name: \"bar\" | \"foo\") => \"bar\" | \"foo\"", types);
        Assert.Equal("(name: Choice): Choice", Assert.Single(signatures));
    }

    [Fact]
    public void FileAndNamespaceAliasesRemainUsable()
    {
        var (types, _) = Print("""
            export type Choice = "foo" | "bar";
            export function keep(name: Choice): Choice { return name; }
            export namespace Api {
                export type Option = "left" | "right";
                export function choose(name: Option): Option { return name; }
            }
            """);
        Assert.Contains("(name: Choice) => Choice", types);
        Assert.Contains("(name: Option) => Option", types);
    }
}
