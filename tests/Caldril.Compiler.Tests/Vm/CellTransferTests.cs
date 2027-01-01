

namespace Caldril.Compiler.Tests.Vm;

public sealed class CellTransferTests
{
    // Row share.cell-transfer-refused: a closure over a shared binding cannot be an isolate's entry, because
    // its cell would cross the isolate; the spawn traps InvalidTransfer.
    // spec: CMP-SHARE-007(4), VM-RELOC-008(2)
    [Fact]
    public async Task ACellCannotCrossAnIsolate()
    {
        var run = await VmProgram.RunAsync("isolate/gap-cell-transfer");
        Assert.Equal("1\n", run.StandardOutput);
        Assert.StartsWith("trap InvalidTransfer:", run.StandardError, StringComparison.Ordinal);
    }
}
