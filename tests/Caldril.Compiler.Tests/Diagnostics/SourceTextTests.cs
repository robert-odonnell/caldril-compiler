using Caldril.Core;
using Caldril.Source;

namespace Caldril.Compiler.Tests.Diagnostics;

public sealed class SourceTextTests
{
    // spec: CMP-SOURCE-002(1)
    [Fact]
    public void EveryOffsetMapsToAOneBasedLineAndColumn()
    {
        var text = SourceText.From("ab\n\n😀c\n");
        LinePosition[] expected = [new(1, 1), new(1, 2), new(1, 3), new(2, 1), new(3, 1), new(3, 2), new(3, 3), new(3, 4), new(4, 1)];
        Assert.Equal(expected, Enumerable.Range(0, text.Length + 1).Select(text.GetLinePosition));
        Assert.Throws<ArgumentOutOfRangeException>(() => text.GetLinePosition(text.Length + 1));
    }

    // \r\n ends one line; \r, U+2028 and U+2029 each end one, as ECMAScript says.
    [Fact]
    public void EveryEcmaScriptLineTerminatorEndsALine() =>
        Assert.Equal([0, 3, 5, 7, 9], SourceText.ComputeLineStarts("a\r\nb\rc\u2028d\u2029e"));

    // spec: CMP-SOURCE-002(2), CMP-SOURCE-001(2)
    [Fact]
    public void ASpanIsAHalfOpenRangeOfOneSource()
    {
        var first = new SourceId(1);
        var span = SourceSpan.FromBounds(first, 3, 5);
        Assert.Equal(SourceSpan.FromBounds(first, 1, 5), SourceSpan.Join(SourceSpan.FromBounds(first, 1, 2), span));
        Assert.False(SourceSpan.None.IsValid);
        Assert.Equal(span, SourceSpan.Join(SourceSpan.None, span));
        Assert.Throws<ArgumentException>(() => SourceSpan.Join(span, SourceSpan.FromBounds(new SourceId(2), 0, 1)));
    }
}
