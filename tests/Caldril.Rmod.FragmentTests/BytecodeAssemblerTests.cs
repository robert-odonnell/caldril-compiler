using Caldril.Bytecode;
using Caldril.Modules;

namespace Caldril.Rmod.FragmentTests;

public sealed class BytecodeAssemblerTests
{
    // spec: CMP-EMIT-010(2)
    [Fact]
    public void Unsigned16BitOperandBoundaryIsExplicit()
    {
        var valid = new BytecodeAssembler();
        valid.EmitReturn(new Register(ushort.MaxValue));
        Assert.Equal(new byte[] { (byte)OpCode.Return, 255, 255 }, valid.Assemble().Code.ToArray());
        var invalid = new BytecodeAssembler();
        invalid.EmitReturn(new Register(65536));
        var error = Assert.Throws<NotSupportedException>(() => invalid.Assemble());
        Assert.Contains("16-bit operand 65536", error.Message, StringComparison.Ordinal);
    }

    // spec: OPCODE-002(1), RMOD-ENVELOPE-002(1)
    [Fact]
    public void RmodV6RuleInstructionOperandsAreLittleEndian()
    {
        var assembler = new BytecodeAssembler();
        var integer = assembler.EmitI32Const(new Register(2), -123);
        var boolean = assembler.EmitBoolConst(new Register(3), value: true);
        var returned = assembler.EmitReturn(new Register(2));

        var result = assembler.Assemble();

        byte[] expected =
        [
            (byte)OpCode.I32Const, 0x02, 0x00, 0x85, 0xff, 0xff, 0xff,
            (byte)OpCode.BoolConst, 0x03, 0x00, 0x01,
            (byte)OpCode.Return, 0x02, 0x00
        ];
        Assert.Equal(expected, result.Code.ToArray());
        Assert.Equal([0u, 7u, 11u], result.InstructionOffsets.Select(offset => offset.Value).ToArray());
        Assert.Equal(0u, result.OffsetOf(integer).Value);
        Assert.Equal(7u, result.OffsetOf(boolean).Value);
        Assert.Equal(11u, result.OffsetOf(returned).Value);
    }

    // spec: OPCODE-005(2)
    [Fact]
    public void RmodV6RuleRegisterOperandsMustFitTheEncodedWidth()
    {
        var assembler = new BytecodeAssembler();
        assembler.EmitReturn(new Register(ushort.MaxValue + 1u));

        Assert.Throws<NotSupportedException>(assembler.Assemble);
    }

    // spec: OPCODE-002(1)
    [Fact]
    public void TypedEmittersEncodeThePinnedVmOperands()
    {
        var assembler = new BytecodeAssembler();
        assembler.EmitStringConst(new Register(2), new ModuleStringId(3));
        assembler.EmitLoadLocal(new Register(3), new LocalSlot(4));
        assembler.EmitStoreLocal(new LocalSlot(4), new Register(3));
        assembler.EmitMove(new Register(5), new Register(3));
        assembler.EmitI32Add(new Register(6), new Register(2), new Register(3));
        assembler.EmitI32LessThan(new Register(7), new Register(6), new Register(3));
        assembler.EmitCall(
            new FunctionIndex(9),
            new CallFrameOperands(new Register(1), ArgumentCount: 2));
        assembler.EmitCallIntrinsic(
            IntrinsicId.StringByteLength,
            new CallFrameOperands(new Register(1), ArgumentCount: 1));

        var result = assembler.Assemble();

        byte[] expected =
        [
            (byte)OpCode.StringConst, 0x02, 0x00, 0x02, 0x00, 0x00, 0x00,
            (byte)OpCode.LoadLocal, 0x03, 0x00, 0x04, 0x00,
            (byte)OpCode.StoreLocal, 0x04, 0x00, 0x03, 0x00,
            (byte)OpCode.Move, 0x05, 0x00, 0x03, 0x00,
            (byte)OpCode.I32Add, 0x06, 0x00, 0x02, 0x00, 0x03, 0x00,
            (byte)OpCode.I32LessThan, 0x07, 0x00, 0x06, 0x00, 0x03, 0x00,
            (byte)OpCode.Call, 0x09, 0x00,
            (byte)OpCode.CallIntrinsic, 0x2D, 0x00, 0x01, 0x00
        ];
        Assert.Equal(expected, result.Code.ToArray());
        Assert.Equal(
            [0u, 7u, 12u, 17u, 22u, 29u, 36u, 39u],
            result.InstructionOffsets.Select(offset => offset.Value).ToArray());
    }

    // spec: VM-VER-010(1)
    [Fact]
    public void BranchDisplacementsAreRelativeToTheNextInstruction()
    {
        var assembler = new BytecodeAssembler();
        var start = assembler.CreateLabel();
        var end = assembler.CreateLabel();

        assembler.MarkLabel(start);
        assembler.EmitI32Const(new Register(0), 1);
        assembler.EmitBranchFalse(new Register(0), end);
        assembler.EmitBranch(start);
        assembler.MarkLabel(end);
        assembler.EmitReturn(new Register(0));

        var result = assembler.Assemble();

        byte[] expected =
        [
            (byte)OpCode.I32Const, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00,
            (byte)OpCode.BranchFalse, 0x00, 0x00, 0x05, 0x00, 0x00, 0x00,
            (byte)OpCode.Branch, 0xed, 0xff, 0xff, 0xff,
            (byte)OpCode.Return, 0x00, 0x00
        ];
        Assert.Equal(expected, result.Code.ToArray());
        Assert.Equal(
            [0u, 7u, 14u, 19u],
            result.InstructionOffsets.Select(offset => offset.Value).ToArray());
    }

    // spec: VM-VER-010(1)
    [Fact]
    public void EnterFinallyResumeIsRelativeToTheNextInstruction()
    {
        var assembler = new BytecodeAssembler();
        var resume = assembler.CreateLabel();

        assembler.EmitEnterFinally(resume);
        assembler.EmitEndFinally();
        assembler.MarkLabel(resume);
        assembler.EmitReturn(new Register(0));

        var result = assembler.Assemble();

        Assert.Equal(
            [
                (byte)OpCode.EnterFinally, 0x01, 0x00, 0x00, 0x00,
                (byte)OpCode.EndFinally,
                (byte)OpCode.Return, 0x00, 0x00
            ],
            result.Code.ToArray());
    }

    // spec: VM-VER-010(1)
    [Fact]
    public void RethrowHandlerTargetIsRelativeToTheNextInstruction()
    {
        var assembler = new BytecodeAssembler();
        var handler = assembler.CreateLabel();

        assembler.MarkLabel(handler);
        assembler.EmitI32Const(new Register(0), 1);
        assembler.EmitRethrowHandler(handler);

        var result = assembler.Assemble();

        Assert.Equal(
            [
                (byte)OpCode.I32Const, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00,
                (byte)OpCode.RethrowHandler, 0xf4, 0xff, 0xff, 0xff
            ],
            result.Code.ToArray());
    }

    // spec: OPCODE-002(1)
    [Fact]
    public void InterfaceConversionUsesARegisterFormExactTypeWitness()
    {
        var assembler = new BytecodeAssembler();
        assembler.EmitMakeInterface(new Register(2), new Register(3), new Register(4));

        var result = assembler.Assemble();

        Assert.Equal(
            [(byte)OpCode.MakeInterface, 0x02, 0x00, 0x03, 0x00, 0x04, 0x00],
            result.Code.ToArray());
        Assert.Equal([0u], result.InstructionOffsets.Select(offset => offset.Value).ToArray());
    }

    [Fact]
    public void BranchTargetMustBeMarkedBeforeAssembly()
    {
        var assembler = new BytecodeAssembler();
        var target = assembler.CreateLabel();
        assembler.EmitBranch(target);

        var exception = Assert.Throws<InvalidOperationException>(assembler.Assemble);

        Assert.Contains($"Label {target.Value} is not marked", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void LabelCannotBeMarkedTwice()
    {
        var assembler = new BytecodeAssembler();
        var label = assembler.CreateLabel();
        assembler.MarkLabel(label);

        Assert.Throws<InvalidOperationException>(() => assembler.MarkLabel(label));
    }

    [Fact]
    public void LabelMustBelongToTheAssemblerThatUsesIt()
    {
        var owner = new BytecodeAssembler();
        var other = new BytecodeAssembler();
        var label = owner.CreateLabel();

        Assert.Throws<ArgumentException>(() => other.EmitBranch(label));
        Assert.Throws<ArgumentException>(() => other.EmitEnterFinally(label));
        Assert.Throws<ArgumentException>(() => other.EmitRethrowHandler(label));
        Assert.Throws<ArgumentException>(() => other.MarkLabel(label));
    }

    // spec: VM-EXEC-005, OPCODE-005(2)
    [Fact]
    public void CallFramesUseTheFixedVmArgumentWindow()
    {
        var assembler = new BytecodeAssembler();
        var wrongBase = new CallFrameOperands(new Register(0), ArgumentCount: 0);
        var tooManyArguments = new CallFrameOperands(
            new Register(1),
            ArgumentCount: ushort.MaxValue + 1u);

        Assert.Throws<ArgumentException>(() => assembler.EmitCall(new FunctionIndex(0), wrongBase));
        Assert.Throws<ArgumentException>(() => assembler.EmitCallTemplate(new InstantiationRequestId(1), wrongBase));
        Assert.Throws<NotSupportedException>(() => assembler.EmitCall(new FunctionIndex(0), tooManyArguments));
        Assert.Throws<NotSupportedException>(() => assembler.EmitCallTemplate(new InstantiationRequestId(1), tooManyArguments));
        Assert.Throws<NotSupportedException>(() => assembler.EmitCallIntrinsic(IntrinsicId.StringByteLength, tooManyArguments));
    }

    // spec: OPCODE-005(2)
    [Fact]
    public void TypedU16OperandsAreCheckedAtTheWireBoundary()
    {
        var localAssembler = new BytecodeAssembler();
        localAssembler.EmitLoadLocal(new Register(0), new LocalSlot(ushort.MaxValue + 1u));

        var functionAssembler = new BytecodeAssembler();
        functionAssembler.EmitCall(new FunctionIndex(ushort.MaxValue + 1u));

        Assert.Throws<NotSupportedException>(localAssembler.Assemble);
        Assert.Throws<NotSupportedException>(functionAssembler.Assemble);
    }
}
