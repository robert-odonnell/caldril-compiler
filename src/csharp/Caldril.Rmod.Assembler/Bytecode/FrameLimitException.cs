namespace Caldril.Bytecode;

// spec: VM-LOAD-019(5)
public sealed class FrameLimitException(string function, int registers, int locals) : NotSupportedException(
    $"Function '{function}' needs {(long)registers + locals} frame slots ({registers} registers and {locals} locals). " +
    $"VM-LOAD-019(5) allows at most {FrameLimitException.MaximumSlots} registers plus locals.")
{
    public const int MaximumSlots = 2048;

    public static void Check(string function, int registers, int locals)
    {
        if ((long)registers + locals > MaximumSlots)
            throw new FrameLimitException(function, registers, locals);
    }
}
