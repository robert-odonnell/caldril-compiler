namespace Caldril.Core;

/// <summary>A deterministic input-resource limit, reported as a compiler diagnostic.</summary>
public sealed class ResourceLimitException(string message) : NotSupportedException(message)
{
    internal SourceSpan SourceSpan { get; init; } = SourceSpan.None;
}

internal static class TypeLimits
{
    internal const int ExpandedSize = 4096;
    internal const int Nesting = 128;
}
