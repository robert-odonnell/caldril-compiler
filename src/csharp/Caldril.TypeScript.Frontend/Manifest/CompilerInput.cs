namespace Caldril.Compiler.Driver;

public abstract record CompilerInput
{
    private CompilerInput()
    {
    }

    public sealed record SourceFile(string Path) : CompilerInput;

    public sealed record ProjectFile(string Path) : CompilerInput;
}
