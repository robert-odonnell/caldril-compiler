using Caldril.Compiler.Driver;

namespace Caldril.Compiler.Tests.Driver;

public sealed class ModuleDebugNameTests
{
    // spec: CMP-DRIVER-005(1)
    [Fact]
    public void ASidecarPathReplacesTheModuleExtension()
    {
        Assert.Equal(
            Path.Combine("out", "app.rdbg"),
            ModuleDebugNameWriter.SidecarPath(Path.Combine("out", "app.rmod")));
    }
}
