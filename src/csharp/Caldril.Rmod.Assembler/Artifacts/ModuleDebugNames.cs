namespace Caldril.Compiler.Driver;

/// <summary>
/// Where the names a debugger needs and the module does not carry are written: an <c>.rdbg</c>
/// sidecar beside it (CMP-DRIVER-005), whose text Caldril.Backend.Debug.IrDebugNames renders.
/// </summary>
public static class ModuleDebugNameWriter
{
    public const string FileExtension = ".rdbg";

    /// <summary>The path a module's sidecar takes.</summary>
    public static string SidecarPath(string modulePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modulePath);
        return Path.ChangeExtension(modulePath, FileExtension);
    }
}
