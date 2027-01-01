namespace Caldril.Core;

public sealed class CompilerInvariantException : Exception
{
    public CompilerInvariantException(string message)
        : base(message)
    {
    }
}
