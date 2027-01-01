using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Findings;

namespace Caldril.TypeScript.Frontend.Tests;

// A finding's structural identity (Findings/FindingIdentity.cs; the back-half design, section
// 2.7): it names the declarations around the finding and the path to its node, never a line or
// an ordinal of the finding, so it survives edits elsewhere and tells two findings apart.
public sealed class FindingIdentityTests
{
    private const string Program = """
        function area(width: number, height: number): number {
          const a = width * height;
          const b = width + height;
          return a * b + a * b;
        }

        class Shelf {
          put(item: string): void {
            const f = (x: number) => x + 1;
            const g = (y: number) => y + 2;
          }
        }

        function pick(x: number): number;
        function pick(x: string): string;
        function pick(x: number | string): number | string { return x; }
        """;

    private static SourceFile Parse(string text) =>
        ParsedSources.Parse([new TypeScriptSourceFile("main.ts", text)], new DiagnosticBag()).Files[0];

    private static FindingIdentity At(string text, string snippet, int occurrence = 0)
    {
        var start = -1;
        for (var i = 0; i <= occurrence; i++)
            start = text.IndexOf(snippet, start + 1, StringComparison.Ordinal);
        Assert.True(start >= 0, snippet);
        return FindingIdentity.Of(Parse(text), start, start + snippet.Length, "TS2322", "cause");
    }

    [Fact]
    public void TwoFindingsOfOneRuleInOneFunctionHaveTheirOwnIdentities()
    {
        var first = At(Program, "a * b");
        var second = At(Program, "a * b", occurrence: 1);
        Assert.Equal("FunctionDeclaration:area", first.Container);
        Assert.Equal(first.Container, second.Container);
        Assert.NotEqual(first.Anchor, second.Anchor);
    }

    [Fact]
    public void AnEditAboveOrInAnotherDeclarationLeavesTheIdentity()
    {
        var before = At(Program, "width + height");
        var edited = "function before(): void {\n  let z = 1;\n  z = z + 1;\n}\n\n" +
            Program.Replace("x + 1;", "x + 1 + 1 + 1;", StringComparison.Ordinal);
        Assert.Equal(before, At(edited, "width + height"));
        Assert.Equal(At(Program, "y + 2"), At(edited, "y + 2"));
    }

    [Fact]
    public void AnonymousFunctionsAreNamedByKindAndPositionAmongTheirKind()
    {
        Assert.Equal("ClassDeclaration:Shelf/MethodDeclaration:put/VariableDeclaration:f/ArrowFunction#0", At(Program, "x + 1").Container);
        Assert.Equal("ClassDeclaration:Shelf/MethodDeclaration:put/VariableDeclaration:g/ArrowFunction#0", At(Program, "y + 2").Container);
    }

    [Fact]
    public void OverloadsAreNamedByTheirPositionAmongTheSameName()
    {
        Assert.Equal("FunctionDeclaration:pick#0", At(Program, "x: number", occurrence: 1).Container);
        Assert.Equal("FunctionDeclaration:pick#2", At(Program, "return x").Container);
    }

    [Fact]
    public void AFindingAtAnotherNodeHasAnotherAnchor()
    {
        Assert.Equal("FunctionDeclaration:area/VariableDeclaration:b", At(Program, "width + height").Container);
        Assert.NotEqual(At(Program, "width + height").Anchor, At(Program, "width").Anchor);
        Assert.Equal(".", FindingIdentity.Of(Parse(Program), 0, Program.Length, "rule", "cause").Anchor);
    }
}
