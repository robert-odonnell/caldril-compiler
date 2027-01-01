using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Checking;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

[Trait("Area", "FrontendRecipes")]
public sealed class IndexConstraintTests
{
    private static CheckerDiagnostic[] Conflicts(string source)
    {
        var options = new CompilerOptions { Strict = true, Target = "ESNext" };
        var diagnostics = new DiagnosticBag();
        var parsed = ParsedSources.Parse([new("indexes.ts", source)], diagnostics, options);
        Assert.False(diagnostics.HasErrors);
        parsed.Bind();
        var checker = new Checker(parsed.Files, options);
        return [.. checker.GetDiagnostics(Assert.Single(parsed.Files)).Where(d => d.Code is 2411 or 2413)];
    }

    // The same four ownership cases apply to a named property and a numeric index.
    [Theory]
    [InlineData("item: string", "item", 2411)]
    [InlineData("[n: number]: string", "[n: number]: string", 2413)]
    public void FirstTypeCombiningIncompatibleMembersOwnsTheConflict(string member, string memberSpan, int code)
    {
        const string index = "[s: string]: number";
        var left = $"interface Left {{ {member} }}";
        var right = $"interface Right {{ {index} }}";
        Check($"interface Both {{ {index}; {member} }}", memberSpan);
        Check($"{right} interface Both extends Right {{ {member} }}", memberSpan);
        Check($"{left} interface Both extends Left {{ {index} }}", index);
        Check($"{left} {right} interface Both extends Left, Right {{}}", "Both");
        Check($"{left} {right} interface Both extends Right, Left {{}}", "Both");

        void Check(string declaration, string span)
        {
            var source = declaration + " interface Derived extends Both {}";
            var error = Assert.Single(Conflicts(source));
            Assert.Equal(code, error.Code);
            Assert.Equal(span, source[error.Pos..error.End]);
            Assert.Equal(code == 2411 ? "item" : "number", error.MessageArgs[0]);
            Assert.Equal("string", error.MessageArgs[1]);
            Assert.Equal("string", error.MessageArgs[2]);
            Assert.Equal("number", error.MessageArgs[3]);
            Assert.Null(error.RelatedInformation);
        }
    }

    [Fact]
    public void InheritedComputedNameAddsItsDeclarationOnlyWhenReportedElsewhere()
    {
        const string source = "interface Base { ['item']: string } interface Derived extends Base { [k: string]: number }";
        var error = Assert.Single(Conflicts(source));
        Assert.Equal("[k: string]: number", source[error.Pos..error.End]);
        var note = Assert.Single(error.RelatedInformation!);
        Assert.Equal("['item']", source[note.Pos..note.End]);

        var local = Assert.Single(Conflicts("interface Local { ['item']: string; [k: string]: number }"));
        Assert.Null(local.RelatedInformation);
    }

    [Fact]
    public void PrivateNamesAndStaticMembersStayOutsideTheInstanceIndex()
    {
        const string source = "class C { [k: string]: number; #hidden = 'x'; static other = 'x'; visible = 'x' }";
        var error = Assert.Single(Conflicts(source));
        Assert.Equal("visible", source[error.Pos..error.End]);
    }

    [Fact]
    public void NumericPropertiesCheckEveryApplicableIndexInAdditionToSignatureCompatibility()
    {
        const string source = "interface I { [s: string]: number; [n: number]: string; 0: boolean }";
        var errors = Conflicts(source);
        Assert.Equal([2413, 2411, 2411], errors.Select(error => error.Code));
        Assert.Equal(["number", "string"], errors.Skip(1).Select(error => error.MessageArgs[2]).Order());
        Assert.Empty(Conflicts("interface I { [s: string]: number; [n: number]: 1; 0: 1 }"));
    }
}
