using System.Buffers.Binary;
using System.Collections.Immutable;
using Caldril.Modules;
using Caldril.Rmod;

namespace Caldril.Bytecode;

public readonly record struct CallFrameOperands(Register ArgumentBase, uint ArgumentCount);

public readonly record struct RegisterCallWindow(Register ArgumentBase, Register? Result)
{
    internal uint EncodedResult => Result?.Value ?? RmodV6Catalog.NoCallResult;
}

public sealed record AssembledBytecode(
    ImmutableArray<byte> Code,
    ImmutableArray<InstructionOffset> InstructionOffsets,
    ImmutableDictionary<LabelId, InstructionOffset> LabelOffsets)
{
    internal ImmutableArray<InstructionOffset> Boundaries { get; init; }

    public InstructionOffset OffsetOf(InstructionId instruction)
    {
        var offsets = Boundaries.IsDefault ? InstructionOffsets : Boundaries;
        if (instruction.Value >= (uint)offsets.Length)
            throw new ArgumentOutOfRangeException(nameof(instruction));
        return offsets[(int)instruction.Value];
    }

    public InstructionOffset OffsetOf(LabelId label) =>
        LabelOffsets.TryGetValue(label, out var offset)
            ? offset
            : throw new ArgumentOutOfRangeException(nameof(label));
}

public sealed class BytecodeAssembler
{
    private readonly record struct PendingInstruction(
        OpCode OpCode,
        long[] Operands,
        LabelId? BranchTarget = null);

    private readonly List<PendingInstruction> instructions = [];
    private readonly Dictionary<LabelId, int> labels = [];
    private readonly HashSet<LabelId> createdLabels = [];
    private uint nextLabel = 1;

    public int InstructionCount => instructions.Count;

    public (OpCode OpCode, ReadOnlyMemory<long> Operands, int? BranchTarget) ReadInstruction(int index)
    {
        var instruction = instructions[index];
        return (instruction.OpCode, instruction.Operands,
            instruction.BranchTarget is { } target ? labels[target] : null);
    }

    // The backend owns this assembler through final assembly. Once no sidecar
    // needs the original instructions, allocation can rewrite the operand
    // arrays in place. Add and AddBranch create a separate array per instruction.
    internal long[] OperandsForAllocation(int index) => instructions[index].Operands;

    // The index of the instruction a marked label precedes.
    public int InstructionIndexOf(LabelId label) => labels[label];

    // One for each emitted instruction, which keeps its identity and any branch label. The
    // default deletes it, and its identity still resolves to a byte boundary.
    public readonly record struct InstructionEdit(OpCode OpCode, long[]? Operands);

    public LabelId CreateLabel()
    {
        var value = nextLabel;
        nextLabel = checked(nextLabel + 1);
        var label = new LabelId(value);
        createdLabels.Add(label);
        return label;
    }

    public void MarkLabel(LabelId label)
    {
        if (!label.IsValid)
            throw new ArgumentException("A label must be valid.", nameof(label));
        if (!createdLabels.Contains(label))
            throw new ArgumentException($"Label {label.Value} was not created by this assembler.", nameof(label));
        if (!labels.TryAdd(label, instructions.Count))
            throw new InvalidOperationException($"Label {label.Value} is already marked.");
    }

    public InstructionId EmitI32Const(Register destination, int value) =>
        Add(OpCode.I32Const, destination.Value, value);

    public InstructionId EmitF64Const(Register destination, double value) =>
        Add(OpCode.F64Const, destination.Value, double.IsNaN(value) ? 0x7ff8000000000000L : BitConverter.DoubleToInt64Bits(value));

    public InstructionId EmitLoadField64(
        Register destination,
        Register receiver,
        ushort fieldIndex) =>
        Add(OpCode.LoadField64, destination.Value, receiver.Value, fieldIndex);

    public InstructionId EmitStoreField64(
        Register receiver,
        ushort fieldIndex,
        Register source) =>
        Add(OpCode.StoreField64, receiver.Value, fieldIndex, source.Value);

    public InstructionId EmitLoadFieldWide(
        Register destination,
        Register receiver,
        ushort fieldIndex) =>
        Add(OpCode.LoadFieldWide, destination.Value, receiver.Value, fieldIndex);

    public InstructionId EmitStoreFieldWide(
        Register receiver,
        ushort fieldIndex,
        Register source) =>
        Add(OpCode.StoreFieldWide, receiver.Value, fieldIndex, source.Value);

    public InstructionId EmitBoolConst(Register destination, bool value) =>
        Add(OpCode.BoolConst, destination.Value, value ? 1 : 0);

    public InstructionId EmitStringConst(Register destination, uint stringIndex) =>
        Add(OpCode.StringConst, destination.Value, stringIndex);

    public InstructionId EmitStringConst(Register destination, ModuleStringId value)
    {
        if (!value.IsValid)
            throw new ArgumentException("A module string must be valid.", nameof(value));
        return EmitStringConst(destination, checked((uint)(value.Value - 1)));
    }

    public InstructionId EmitLoadLocal(Register destination, LocalSlot source) =>
        Add(OpCode.LoadLocal, destination.Value, source.Value);

    public InstructionId EmitStoreLocal(LocalSlot destination, Register source) =>
        Add(OpCode.StoreLocal, destination.Value, source.Value);

    public InstructionId EmitMove(Register destination, Register source) =>
        Add(OpCode.Move, destination.Value, source.Value);

    public InstructionId EmitArrayGet(Register destination, Register array, Register index, bool floatingIndex) =>
        Add(floatingIndex ? OpCode.ArrGetF64 : OpCode.ArrGetI32, destination.Value, array.Value, index.Value);

    public InstructionId EmitArraySet(Register array, Register index, Register value, bool floatingIndex) =>
        Add(floatingIndex ? OpCode.ArrSetF64 : OpCode.ArrSetI32, array.Value, index.Value, value.Value);

    public InstructionId EmitArrayLength(Register destination, Register array) =>
        Add(OpCode.ArrLenF64, destination.Value, array.Value);

    public InstructionId EmitI32Add(Register destination, Register left, Register right) =>
        EmitI32Binary(OpCode.I32Add, destination, left, right);

    public InstructionId EmitI32Test(Register destination, Register source, uint mask) =>
        Add(OpCode.I32Test, destination.Value, source.Value, mask);

    public InstructionId EmitI32And(Register destination, Register left, Register right) =>
        EmitI32Binary(OpCode.I32And, destination, left, right);

    public InstructionId EmitI32Or(Register destination, Register left, Register right) =>
        EmitI32Binary(OpCode.I32Or, destination, left, right);

    public InstructionId EmitI32Xor(Register destination, Register left, Register right) =>
        EmitI32Binary(OpCode.I32Xor, destination, left, right);

    public InstructionId EmitI32ShiftLeft(Register destination, Register value, Register count) =>
        EmitI32Binary(OpCode.I32ShiftLeft, destination, value, count);

    public InstructionId EmitI32ShiftRight(Register destination, Register value, Register count) =>
        EmitI32Binary(OpCode.I32ShiftRight, destination, value, count);

    public InstructionId EmitI32Equal(Register destination, Register left, Register right) =>
        EmitI32Binary(OpCode.I32Equal, destination, left, right);

    public InstructionId EmitI32NotEqual(Register destination, Register left, Register right) =>
        EmitI32Binary(OpCode.I32NotEqual, destination, left, right);

    public InstructionId EmitI32LessThan(Register destination, Register left, Register right) =>
        EmitI32Binary(OpCode.I32LessThan, destination, left, right);

    public InstructionId EmitUnary(OpCode opCode, Register destination, Register source)
    {
        if (opCode is not (
            OpCode.F64ToI32Wrap or OpCode.U32ToF64 or
            OpCode.BoolNot or OpCode.IsAbsent or OpCode.U8Wrap or
            OpCode.F64Negate or OpCode.I64ToF64 or OpCode.I32ToF64 or OpCode.F64ToI32))
            throw new ArgumentOutOfRangeException(nameof(opCode), opCode, "Opcode is not a unary value operation.");
        return Add(opCode, destination.Value, source.Value);
    }

    public InstructionId EmitBinary(
        OpCode opCode,
        Register destination,
        Register left,
        Register right)
    {
        if (opCode is not (
            OpCode.I32ShiftRightUnsigned or
            OpCode.I32Add or OpCode.I32And or OpCode.I32Or or
            OpCode.I32Xor or OpCode.I32ShiftLeft or OpCode.I32ShiftRight or
            OpCode.I32Equal or OpCode.I32NotEqual or OpCode.StringEqual or
            OpCode.I32LessThan or OpCode.BoolAnd or OpCode.BoolOr or
            OpCode.F64Add or OpCode.F64Subtract or OpCode.F64Multiply or OpCode.F64Divide or OpCode.F64Remainder or OpCode.F64Equal or OpCode.F64NotEqual or OpCode.F64LessThan or OpCode.F64LessThanOrEqual or OpCode.F64GreaterThan or OpCode.F64GreaterThanOrEqual))
        {
            throw new ArgumentOutOfRangeException(nameof(opCode), opCode, "Opcode is not a binary value operation.");
        }
        return Add(opCode, destination.Value, left.Value, right.Value);
    }

    public InstructionId EmitLoadField(
        Register destination,
        Register receiver,
        ushort fieldIndex) =>
        Add(OpCode.LoadField, destination.Value, receiver.Value, fieldIndex);

    public InstructionId EmitStoreField(
        Register receiver,
        ushort fieldIndex,
        Register source) =>
        Add(OpCode.StoreField, receiver.Value, fieldIndex, source.Value);

    public InstructionId EmitBranch(LabelId target) =>
        AddBranch(OpCode.Branch, target, 0);

    public InstructionId EmitBranchTrue(Register condition, LabelId target) =>
        AddBranch(OpCode.BranchTrue, target, condition.Value, 0);

    // spec: OPCODE-010(1)
    public InstructionId EmitGuard(Register condition, uint site) =>
        Add(OpCode.Guard, condition.Value, site);

    public InstructionId EmitTryElem(Register destination, Register array, Register key, LabelId miss) =>
        AddBranch(OpCode.TryElem, miss, destination.Value, array.Value, key.Value, 0);

    public InstructionId EmitElemAt(Register destination, Register array, Register key, uint site) =>
        Add(OpCode.ElemAt, destination.Value, array.Value, key.Value, site);

    public InstructionId EmitSetOrAppend(Register array, Register key, Register value, uint site) =>
        Add(OpCode.SetOrAppend, array.Value, key.Value, value.Value, site);

    public InstructionId EmitTryUnit(Register destination, Register text, Register key, LabelId miss) =>
        AddBranch(OpCode.TryUnit, miss, destination.Value, text.Value, key.Value, 0);

    public InstructionId EmitUnitCode(Register destination, Register text, Register key) =>
        Add(OpCode.UnitCode, destination.Value, text.Value, key.Value);

    public InstructionId EmitBranchTable(Register index, uint count) =>
        Add(OpCode.BranchTable, index.Value, count);

    public InstructionId EmitBranchFalse(Register condition, LabelId target) =>
        AddBranch(OpCode.BranchFalse, target, condition.Value, 0);

    public InstructionId EmitCall(FunctionIndex function) => Add(OpCode.Call, function.Value);

    public InstructionId EmitCallWindow(FunctionIndex function, Register argumentBase, Register? result) =>
        Add(OpCode.CallWindow, function.Value, argumentBase.Value, result?.Value ?? RmodV6Catalog.NoCallResult);

    public InstructionId EmitCallImportWindow(ImportIndex import, Register argumentBase, Register? result) =>
        Add(OpCode.CallImportWindow, import.Value, argumentBase.Value, result?.Value ?? RmodV6Catalog.NoCallResult);

    public InstructionId EmitCallAdapted(RegisterCallWindow call) =>
        Add(OpCode.CallAdapted, call.ArgumentBase.Value, call.EncodedResult);

    public InstructionId EmitCallClosureWindow(RegisterCallWindow call) =>
        Add(OpCode.CallClosureWindow, call.ArgumentBase.Value, call.EncodedResult);

    // `generic`: through generic slot `slot` (flags 1); the body carries a
    // BodyPatchSite.VirtualTemplate for it.
    public InstructionId EmitCallVirtualWindow(RegisterCallWindow call, uint slot, bool generic = false) =>
        Add(OpCode.CallVirtualWindow, call.ArgumentBase.Value, call.EncodedResult, generic ? 1 : 0, slot);

    // `rawReceiver` (flags 1): the receiver is the raw instance, or a box the VM
    // unwraps, and the interface is the one the call's Interface evidence names.
    public InstructionId EmitCallInterfaceWindow(RegisterCallWindow call, uint slot, bool rawReceiver = false) =>
        Add(OpCode.CallInterfaceWindow, call.ArgumentBase.Value, call.EncodedResult, rawReceiver ? 1 : 0, slot);

    public InstructionId EmitCall(FunctionIndex function, CallFrameOperands call)
    {
        ValidateCallFrame(call, nameof(call));
        return EmitCall(function);
    }

    public InstructionId EmitCallIntrinsic(IntrinsicId intrinsic, uint argumentCount) =>
        EmitCallIntrinsic(intrinsic, new CallFrameOperands(new Register(1), argumentCount));

    public InstructionId EmitCallIntrinsic(IntrinsicId intrinsic, CallFrameOperands call)
    {
        if (!IntrinsicCatalog.TryGet(intrinsic, out _))
            throw new ArgumentOutOfRangeException(nameof(intrinsic), intrinsic, "Unknown RMOD intrinsic.");
        ValidateCallFrame(call, nameof(call));
        return Add(OpCode.CallIntrinsic, (ushort)intrinsic, call.ArgumentCount);
    }

    public InstructionId EmitCallNative(ImportIndex import, CallFrameOperands call)
    {
        ValidateCallFrame(call, nameof(call));
        return Add(OpCode.CallNative, import.Value, call.ArgumentCount);
    }

    public InstructionId EmitIsolateSpawn() => Add(OpCode.IsolateSpawn);

    public InstructionId EmitReturn(Register source) => Add(OpCode.Return, source.Value);

    public InstructionId EmitThrow(ushort code) => Add(OpCode.Throw, code);

    // THROW of a catalogue code or an ERROR_CODES entry.
    public InstructionId EmitThrow(CodeOperand code) => Add(OpCode.Throw, code.Value);

    public InstructionId EmitRethrowHandler(LabelId catchHandler) =>
        AddBranch(OpCode.RethrowHandler, catchHandler, 0);

    public InstructionId EmitEnterFinally(LabelId resumeTarget) =>
        AddBranch(OpCode.EnterFinally, resumeTarget, 0);

    public InstructionId EmitEndFinally() => Add(OpCode.EndFinally);

    public InstructionId EmitTypeOperation(OpCode opCode, Register destination, Register source)
    {
        if (opCode is not (OpCode.TypeTest or OpCode.ArrayView or OpCode.Cast))
            throw new ArgumentOutOfRangeException(nameof(opCode));
        return Add(opCode, destination.Value, source.Value, uint.MaxValue);
    }

    public InstructionId EmitCastNonNull(Register destination, Register source, ModuleStringId message)
    {
        if (!message.IsValid)
            throw new ArgumentException("A null cast requires a message string.", nameof(message));
        return Add(OpCode.CastNonNull, destination.Value, source.Value, uint.MaxValue, (uint)(message.Value - 1));
    }

    public InstructionId EmitConstTid(Register destination) =>
        Add(OpCode.ConstTid, destination.Value, uint.MaxValue);

    public InstructionId EmitConstTid(Register destination, uint typeIndex) =>
        Add(OpCode.ConstTid, destination.Value, typeIndex);

    public InstructionId EmitProviders(Register destination, uint tokenIndex) =>
        Add(OpCode.Providers, destination.Value, tokenIndex);

    public InstructionId EmitTaskStart(Register task, Register worker) =>
        Add(OpCode.TaskStart, task.Value, worker.Value);

    public InstructionId EmitTaskView(Register view, Register task) =>
        Add(OpCode.TaskView, view.Value, task.Value);

    public InstructionId EmitTaskId(Register result, Register task) =>
        Add(OpCode.TaskId, result.Value, task.Value);

    public InstructionId EmitAwait(Register task, bool turn) =>
        Add(OpCode.Await, task.Value, turn ? 1 : 0);

    public InstructionId EmitFiberPending(Register id, Register capability) =>
        Add(OpCode.FiberPending, id.Value, capability.Value);

    public InstructionId EmitFiberClaim(Register result, Register id, Register capability) =>
        Add(OpCode.FiberClaim, result.Value, id.Value, capability.Value);

    // VM-FIBER-006(5). The code operand resolves in the executing module.
    public InstructionId EmitFiberForwardFault(Register forwarded, Register id, Register capability, CodeOperand handled, bool claimed) =>
        Add(OpCode.FiberForwardFault, forwarded.Value, id.Value, capability.Value, (claimed ? 0x10000u : 0u) | handled.Value);

    public InstructionId EmitFiberSettle(Register id, Register capability, bool rejected) =>
        Add(rejected ? OpCode.FiberReject : OpCode.FiberFulfill, id.Value, capability.Value);

    public InstructionId EmitFiberReact(Register destination, Register source, Register closure) =>
        Add(OpCode.FiberReact, destination.Value, source.Value, closure.Value);

    public InstructionId EmitProviderCreate(Register destination, Register providers, Register index) =>
        Add(OpCode.ProviderCreate, destination.Value, providers.Value, index.Value);

    // The loader writes the exact type a ConstTid patch at this instruction names.
    public InstructionId EmitNewObject(Register destination) =>
        Add(OpCode.NewObject, destination.Value, uint.MaxValue);

    public InstructionId EmitMakeInterface(
        Register destination,
        Register value,
        Register exactType) =>
        Add(OpCode.MakeInterface, destination.Value, value.Value, exactType.Value);

    public InstructionId EmitCallTemplate(
        InstantiationRequestId request,
        CallFrameOperands call)
    {
        if (!request.IsValid)
            throw new ArgumentException("A template request must be valid.", nameof(request));
        ValidateCallFrame(call, nameof(call));
        return Add(OpCode.Call, ushort.MaxValue);
    }

    public AssembledBytecode Assemble() => Assemble(null);

    public AssembledBytecode Assemble(InstructionEdit[]? edits)
    {
        if (edits is not null && edits.Length != instructions.Count)
            throw new ArgumentException("The edits must cover every instruction.", nameof(edits));
        var offsets = ImmutableArray.CreateBuilder<InstructionOffset>(instructions.Count);
        var byteOffsets = new long[instructions.Count + 1];
        long byteOffset = 0;

        for (var index = 0; index < instructions.Count; index++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            byteOffsets[index] = byteOffset;
            if (Effective(index) is not { } instruction)
                continue;
            offsets.Add(new InstructionOffset(checked((uint)byteOffset)));
            byteOffset = checked(byteOffset + EncodedSize(instruction.OpCode));
        }

        byteOffsets[instructions.Count] = byteOffset;
        _ = checked((uint)byteOffset);

        var code = new List<byte>((int)Math.Min(byteOffset, int.MaxValue));
        for (var index = 0; index < instructions.Count; index++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            if (Effective(index) is { } instruction)
                Encode(ResolveBranch(instruction, index, byteOffsets), code);
        }

        PendingInstruction? Effective(int index) => edits is null ? instructions[index] :
            edits[index].Operands is { } operands ? instructions[index] with { OpCode = edits[index].OpCode, Operands = operands } : null;

        var labelOffsets = ImmutableDictionary.CreateBuilder<LabelId, InstructionOffset>();
        foreach (var pair in labels)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            labelOffsets.Add(
                pair.Key,
                new InstructionOffset(checked((uint)byteOffsets[pair.Value])));
        }
        return new AssembledBytecode(
            [.. code],
            offsets.DrainToImmutable(),
            labelOffsets.ToImmutable())
        {
            Boundaries = edits is null ? default :
                [.. byteOffsets.Take(instructions.Count).Select(static offset => new InstructionOffset((uint)offset))]
        };
    }

    private InstructionId Add(OpCode opCode, params long[] operands)
    {
        var descriptor = RmodV6Catalog.Describe(opCode);
        if (operands.Length != descriptor.Operands.Count)
            throw new ArgumentException($"{descriptor.Mnemonic} expects {descriptor.Operands.Count} operands.");
        var id = new InstructionId((uint)instructions.Count);
        instructions.Add(new PendingInstruction(opCode, operands));
        return id;
    }

    private InstructionId AddBranch(OpCode opCode, LabelId target, params long[] operands)
    {
        ValidateLabel(target, nameof(target));
        var descriptor = RmodV6Catalog.Describe(opCode);
        if (operands.Length != descriptor.Operands.Count)
            throw new ArgumentException($"{descriptor.Mnemonic} expects {descriptor.Operands.Count} operands.");
        if (descriptor.Operands.Count(role => role == OperandRole.BranchDisplacement) != 1)
            throw new InvalidOperationException($"{descriptor.Mnemonic} does not declare one branch displacement.");

        var id = new InstructionId((uint)instructions.Count);
        instructions.Add(new PendingInstruction(opCode, operands, target));
        return id;
    }

    private InstructionId EmitI32Binary(
        OpCode opCode,
        Register destination,
        Register left,
        Register right) =>
        Add(opCode, destination.Value, left.Value, right.Value);

    private PendingInstruction ResolveBranch(
        PendingInstruction instruction,
        int instructionIndex,
        long[] byteOffsets)
    {
        if (instruction.BranchTarget is not { } target)
            return instruction;
        if (!labels.TryGetValue(target, out var targetInstruction))
            throw new InvalidOperationException($"Label {target.Value} is not marked.");

        var descriptor = RmodV6Catalog.Describe(instruction.OpCode);
        var branchOperand = -1;
        for (var index = 0; index < descriptor.Operands.Count; index++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            if (descriptor.Operands[index] == OperandRole.BranchDisplacement)
            {
                branchOperand = index;
                break;
            }
        }

        if (branchOperand < 0)
            throw new InvalidOperationException($"{descriptor.Mnemonic} has no branch displacement operand.");

        var operands = (long[])instruction.Operands.Clone();
        var nextInstructionOffset = byteOffsets[instructionIndex + 1];
        var targetOffset = byteOffsets[targetInstruction];
        operands[branchOperand] = checked(targetOffset - nextInstructionOffset);
        return instruction with { Operands = operands };
    }

    private void ValidateLabel(LabelId label, string parameterName)
    {
        if (!label.IsValid)
            throw new ArgumentException("A label must be valid.", parameterName);
        if (!createdLabels.Contains(label))
            throw new ArgumentException($"Label {label.Value} was not created by this assembler.", parameterName);
    }

    private static void ValidateCallFrame(CallFrameOperands call, string parameterName)
    {
        if (call.ArgumentBase.Value != 1)
        {
            throw new ArgumentException(
                "The fixed RMOD call argument window must begin at register 1.",
                parameterName);
        }

        _ = RequireU16(call.ArgumentCount);
    }

    private static int EncodedSize(OpCode opCode) => RmodV6Catalog.Describe(opCode).Layout switch
    {
        OperandLayout.None => 1,
        OperandLayout.U16 => 3,
        OperandLayout.U16U16 => 5,
        OperandLayout.U16U16U16 => 7,
        OperandLayout.U16I32 => 7,
        OperandLayout.U16U8 => 4,
        OperandLayout.U16U32 => 7,
        OperandLayout.I32 => 5,
        OperandLayout.U16U16U32 => 9,
        OperandLayout.U16U16U32U32 => 13,
        OperandLayout.U16U16U16U32 => 11,
        OperandLayout.U16I64 => 11,
        _ => throw new InvalidOperationException("Unknown RMOD operand layout.")
    };

    private static void Encode(PendingInstruction instruction, List<byte> code)
    {
        code.Add((byte)instruction.OpCode);
        var descriptor = RmodV6Catalog.Describe(instruction.OpCode);
        switch (descriptor.Layout)
        {
            case OperandLayout.None:
                break;
            case OperandLayout.U16:
                WriteU16(code, instruction.Operands[0]);
                break;
            case OperandLayout.U16U16:
                WriteU16(code, instruction.Operands[0]);
                WriteU16(code, instruction.Operands[1]);
                break;
            case OperandLayout.U16U16U16:
                WriteU16(code, instruction.Operands[0]);
                WriteU16(code, instruction.Operands[1]);
                WriteU16(code, instruction.Operands[2]);
                break;
            case OperandLayout.U16I32:
                WriteU16(code, instruction.Operands[0]);
                WriteI32(code, instruction.Operands[1]);
                break;
            case OperandLayout.U16U8:
                WriteU16(code, instruction.Operands[0]);
                code.Add(checked((byte)instruction.Operands[1]));
                break;
            case OperandLayout.U16U32:
                WriteU16(code, instruction.Operands[0]);
                WriteU32(code, instruction.Operands[1]);
                break;
            case OperandLayout.I32:
                WriteI32(code, instruction.Operands[0]);
                break;
            case OperandLayout.U16U16U32:
            case OperandLayout.U16U16U32U32:
                WriteU16(code, instruction.Operands[0]);
                WriteU16(code, instruction.Operands[1]);
                WriteU32(code, instruction.Operands[2]);
                if (descriptor.Layout == OperandLayout.U16U16U32U32)
                    WriteU32(code, instruction.Operands[3]);
                break;
            case OperandLayout.U16U16U16U32:
                WriteU16(code, instruction.Operands[0]);
                WriteU16(code, instruction.Operands[1]);
                WriteU16(code, instruction.Operands[2]);
                if (descriptor.Operands[3] == OperandRole.BranchDisplacement)
                    WriteI32(code, instruction.Operands[3]);
                else
                    WriteU32(code, instruction.Operands[3]);
                break;
            case OperandLayout.U16I64:
                WriteU16(code, instruction.Operands[0]);
                WriteI64(code, instruction.Operands[1]);
                break;
            default:
                throw new InvalidOperationException("Unknown RMOD operand layout.");
        }
    }

    private static void WriteI64(List<byte> code, long value)
    {
        Span<byte> buffer = stackalloc byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(buffer, value);
        code.AddRange(buffer);
    }

    public static ushort RequireU16(long value)
    {
        if (value < 0 || value > ushort.MaxValue)
            throw new NotSupportedException(
                $"RMOD 16-bit operand {value} exceeds the unsigned 16-bit range (0..65535). Reduce the function's temporaries, locals, arguments or aggregate size.");
        return (ushort)value;
    }

    private static void WriteU16(List<byte> code, long value)
    {
        Span<byte> buffer = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(buffer, RequireU16(value));
        code.AddRange(buffer);
    }

    private static void WriteU32(List<byte> code, long value)
    {
        Span<byte> buffer = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(buffer, checked((uint)value));
        code.AddRange(buffer);
    }

    private static void WriteI32(List<byte> code, long value)
    {
        Span<byte> buffer = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(buffer, checked((int)value));
        code.AddRange(buffer);
    }
}
