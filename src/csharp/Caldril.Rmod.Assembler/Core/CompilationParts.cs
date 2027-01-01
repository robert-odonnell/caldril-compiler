namespace Caldril.Core;

// Where the time of a compilation goes. Each part runs until the next one begins; "end" follows the last. Only a tool that
// measures listens, and a listener cannot change what is compiled.
public static class CompilationParts
{
    public static event Action<string>? Started;

    public static void Start(string part) => Started?.Invoke(part);
}
