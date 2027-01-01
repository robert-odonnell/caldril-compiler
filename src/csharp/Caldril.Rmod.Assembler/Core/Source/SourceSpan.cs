namespace Caldril.Core;

public readonly record struct SourceSpan(SourceId Source, int Start, int Length)
{
    public static SourceSpan None => default;
    public int End => checked(Start + Length);
    public bool IsValid => Source.IsValid && Start >= 0 && Length >= 0;

    public static SourceSpan FromBounds(SourceId source, int start, int end)
    {
        if (!source.IsValid)
            throw new ArgumentException("A source span requires a valid source.", nameof(source));
        if (start < 0 || end < start)
            throw new ArgumentOutOfRangeException(nameof(start));
        return new SourceSpan(source, start, end - start);
    }

    public static SourceSpan Join(SourceSpan left, SourceSpan right)
    {
        if (!left.IsValid)
            return right;
        if (!right.IsValid)
            return left;
        if (left.Source != right.Source)
            throw new ArgumentException("Cannot join spans from different sources.");
        return FromBounds(left.Source, Math.Min(left.Start, right.Start), Math.Max(left.End, right.End));
    }
}

public readonly record struct LinePosition(int Line, int Column);
