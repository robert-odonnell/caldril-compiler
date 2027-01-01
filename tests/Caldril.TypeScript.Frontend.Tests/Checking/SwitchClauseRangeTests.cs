using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

[Trait("Area", "FrontendRecipes")]
public sealed class SwitchClauseRangeTests
{
    private static Node Clause(Kind kind) => new(kind, 0, 0);

    private static FlowSwitchClauseData Range(int start, int end, params Kind[] clauses)
    {
        var statement = new Node(Kind.SwitchStatement, 0, 0)
        {
            BodySlot = new Node(Kind.CaseBlock, 0, 0) { ClausesList = [.. clauses.Select(Clause)] },
        };
        return new FlowSwitchClauseData(statement, start, end);
    }

    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(0, 1, false)]
    [InlineData(1, 2, true)]
    [InlineData(2, 3, false)]
    [InlineData(0, 3, true)]
    public void GroupedClausesUseTheSameOffsetsForNodesAndWitnesses(int start, int end, bool hasDefault)
    {
        var range = Range(start, end, Kind.CaseClause, Kind.DefaultClause, Kind.CaseClause);
        Assert.Equal(hasDefault, range.IncludesDefault());
        Assert.Equal(start == end, range.IsEmpty());
        var nodes = range.SelectRange(range.Clauses);
        var witnesses = range.SelectRange<int>([0, 1, 2]);
        Assert.Equal(Enumerable.Range(start, end - start), witnesses);
        Assert.Equal(witnesses.Select(i => range.Clauses[i]), nodes);
    }

    [Fact]
    public void AnEmptyRangeIsFallthroughEvenWithoutADefault()
    {
        Assert.True(Range(0, 0).IncludesDefault());
        Assert.False(Range(0, 1, Kind.CaseClause).IncludesDefault());
    }

    [Fact]
    public void MalformedSwitchesKeepTheFirstDefaultDuringRecovery()
    {
        var range = Range(1, 2, Kind.DefaultClause, Kind.DefaultClause);
        Assert.False(range.IncludesDefault());
    }
}
