namespace Caldril.Modules;

public static class ModuleReader
{
    public static ModuleImage Read(ReadOnlyMemory<byte> bytes)
    {
        try
        {
            var envelope = Caldril.Rmod.RmodV6EnvelopeDecoder.Decode(bytes.Span);
            return RmodV6ModuleDecoder.Decode(bytes, envelope);
        }
        catch (Caldril.Core.ResourceLimitException error)
        {
            throw new InvalidDataException(error.Message, error);
        }
        catch (InsufficientExecutionStackException)
        {
            throw new InvalidDataException("Module nesting exceeds the execution stack budget.");
        }
    }
}
