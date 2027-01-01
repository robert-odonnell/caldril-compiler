using Caldril.Bytecode;

namespace Caldril.Rmod.FragmentTests;

public sealed class OpcodeBoundaryClauseConformanceTests
{
    // spec: OPCODE-005(1), OPCODE-005(2), OPCODE-005(5)
    [Theory]
    [InlineData(0u)]
    [InlineData(65535u)]
    public void EveryEncodableRegisterBoundaryIsIndependentOfRuntimeBudget(uint index)
    {
        var assembler = new BytecodeAssembler();
        assembler.EmitReturn(new Register(index));
        var bytes = assembler.Assemble().Code.ToArray();
        Assert.Equal((byte)OpCode.Return, bytes[0]);
        Assert.Equal((byte)index, bytes[1]);
        Assert.Equal((byte)(index >> 8), bytes[2]);
        var tooWide = new BytecodeAssembler();
        tooWide.EmitReturn(new Register(65536));
        Assert.Throws<NotSupportedException>(tooWide.Assemble);
    }
}
