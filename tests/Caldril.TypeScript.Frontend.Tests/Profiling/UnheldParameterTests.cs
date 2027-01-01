using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Projects;

namespace Caldril.TypeScript.Frontend.Tests.Profiling;

// The declaration writer and type translation must agree on which private
// annotations are the only evidence of an otherwise unused type parameter.
[Trait("Area", "FrontendRecipes")]
public sealed class UnheldParameterTests
{
    private static Node Class(string text)
    {
        var diagnostics = new DiagnosticBag();
        var parsed = ParsedSources.Parse([new("key.ts", text)], diagnostics);
        Assert.False(diagnostics.HasErrors);
        return Assert.Single(Assert.Single(parsed.Files).Statements());
    }

    [Theory]
    [InlineData("private readonly mark?: T;", true)]
    [InlineData("private mark?: { nested: T };", true)]
    [InlineData("private mark?: T; read() { return this.mark; }", false)]
    [InlineData("private mark?: T; read() { return this['mark']; }", false)]
    [InlineData("private mark?: T; value?: T;", false)]
    [InlineData("private mark: T | undefined = undefined;", false)]
    [InlineData("private static mark?: T;", false)]
    [InlineData("public mark?: T;", false)]
    [InlineData("private mark?: number;", false)]
    public void OnlyUnusedPrivateInstanceFieldsCanMarkAParameter(string members, bool expected)
    {
        var owner = Class("class Key<T> { " + members + " }");
        Assert.Equal(expected, UnheldParameters.IsMark(owner.Members()[0]));
    }

    [Fact]
    public void PositionsFollowEachDeclarationAcrossRepeatedQueries()
    {
        var first = Class("class Key<A, B> { private mark?: B; value?: A; }");
        var second = Class("class Key<A, B> { private mark?: A; value?: B; }");
        Assert.True(UnheldParameters.IsMark(first.Members()[0]));
        Assert.True(UnheldParameters.IsMark(second.Members()[0]));
    }
}
