using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Modules;
using Caldril.Rmod;

namespace Caldril.Backend.Emission;

// The scalar kinds' constants, operations and conversions (Ir/Scalars.cs; CMP-IR-018), each one
// VM opcode of the operand's kind, and the array allocation with a declared reference flag
// (CMP-IR-019).
internal sealed partial class FunctionEmitter
{
    // CONST_TID patches that ask for an outer witness (@array_new's element witness,
    // `type_witness(0, T, outer)` in a contract).
    private readonly List<(InstructionId Instruction, ModuleTypeReference Type)> outerWitnessPatches = [];

    private Register? EmitScalar(IrExpression expression)
    {
        switch (expression)
        {
            case IrExpression.ScalarConstant constant:
            {
                var target = Acquire(constant.Type);
                code.EmitI32Const(target, constant.Value);
                return target;
            }
            // spec: OPCODE-010(8). Keep the comparison's span. The source
            // (including any checked field load) still evaluates exactly once.
            case IrExpression.ScalarBinary(IrScalarOperator.NotEqual,
                IrExpression.ScalarBinary(IrScalarOperator.BitwiseAnd, var word, IrExpression.ScalarConstant(_, var mask), _) bits,
                IrExpression.ScalarConstant(_, 0), _) when word.Type == IrType.I32:
            {
                Register source;
                using (EnterSpan(bits.Span))
                    source = Value(word);
                return EmitBitTest(source, mask);
            }
            case IrExpression.ScalarBinary binary:
            {
                var left = Value(binary.Left);
                var right = Value(binary.Right);
                var target = Acquire(binary.Type);
                var operands = binary.Left.Type;
                code.EmitBinary(ScalarOpcode(binary.Operator, operands), target, left, right);
                // u8 arithmetic runs on the zero-extended values; only these operators can leave
                // bits above the low byte.
                if (operands.Kind == IrTypeKind.U8 && binary.Operator is IrScalarOperator.Add or IrScalarOperator.ShiftLeft)
                    code.EmitUnary(OpCode.U8Wrap, target, target);
                Release(right);
                Release(left);
                return target;
            }
            case IrExpression.Convert convert:
            {
                var source = Value(convert.Value);
                var target = Acquire(convert.Target);
                if (ConversionOpcode(convert.Value.Type.Kind, convert.Target.Kind) is { } opcode)
                    code.EmitUnary(opcode, target, source);
                else
                    code.EmitMove(target, source);
                Release(source);
                return target;
            }
            case IrExpression.AllocateArray allocate:
            {
                // The length first, then the compiler-supplied operands, which have no effect.
                var length = Value(allocate.Length);
                var witness = Acquire(Witness);
                outerWitnessPatches.Add((code.EmitConstTid(witness), context.ElementWitness(allocate.ArrayType)));
                var flag = Acquire(IrType.Boolean);
                code.EmitBoolConst(flag, allocate.ElementsAreReferences);
                literalCopies.Add(new(code.InstructionCount - 2, code.InstructionCount));
                code.EmitMove(new Register(1), witness);
                code.EmitMove(new Register(2), flag);
                code.EmitMove(new Register(3), length);
                Release(flag);
                Release(witness);
                Release(length);
                code.EmitCallIntrinsic(IntrinsicId.ArrayNew, new CallFrameOperands(new Register(1), 3));
                return TakeResult(allocate.ArrayType);
            }
            default:
                throw new NotSupportedException($"The backend cannot lower {expression.GetType().Name}.");
        }
    }

    private IEnumerable<BodyPatchSite> OuterWitnessPatches(AssembledBytecode assembled)
    {
        foreach (var (_, type) in outerWitnessPatches)
            TypeTable.Intern(context.Builder, type);
        return outerWitnessPatches.Select(patch => (BodyPatchSite)new BodyPatchSite.ConstTid(
            new OperandLocation(assembled.OffsetOf(patch.Instruction), RmodV6Catalog.ConstTidTypeOperand.OperandOrdinal),
            patch.Type,
            RuntimeTypeIdPurpose.OuterWitness));
    }

    private static OpCode ScalarOpcode(IrScalarOperator op, IrType operands) => operands.Kind switch
    {
        IrTypeKind.Boolean => op switch
        {
            IrScalarOperator.BitwiseAnd => OpCode.BoolAnd,
            IrScalarOperator.BitwiseOr => OpCode.BoolOr,
            IrScalarOperator.BitwiseXor => OpCode.I32Xor,
            _ => throw new NotSupportedException($"Booleans have no scalar {op}."),
        },
        IrTypeKind.I32 or IrTypeKind.U8 => op switch
        {
            IrScalarOperator.Add => OpCode.I32Add,
            IrScalarOperator.ShiftLeft => OpCode.I32ShiftLeft,
            IrScalarOperator.ShiftRight => OpCode.I32ShiftRight,
            IrScalarOperator.BitwiseAnd => OpCode.I32And,
            IrScalarOperator.BitwiseOr => OpCode.I32Or,
            IrScalarOperator.BitwiseXor => OpCode.I32Xor,
            IrScalarOperator.Equal => OpCode.I32Equal,
            IrScalarOperator.NotEqual => OpCode.I32NotEqual,
            IrScalarOperator.Less => OpCode.I32LessThan,
            _ => throw new NotSupportedException($"i32 has no {op}."),
        },
        _ => throw new NotSupportedException($"No scalar {op} of {operands.Kind}."),
    };

    // The conversion opcode between two numeric kinds, or null when the bits already hold the
    // value: identity, and u8 widening to i32.
    private static OpCode? ConversionOpcode(IrTypeKind source, IrTypeKind target) => (source, target) switch
    {
        _ when source == target => null,
        (IrTypeKind.U8, IrTypeKind.I32) => null,
        (IrTypeKind.I32, IrTypeKind.U8) => OpCode.U8Wrap,
        (IrTypeKind.I32 or IrTypeKind.U8, IrTypeKind.Number) => OpCode.I32ToF64,
        (IrTypeKind.I64, IrTypeKind.Number) => OpCode.I64ToF64,
        (IrTypeKind.Number, IrTypeKind.I32) => OpCode.F64ToI32,
        _ => throw new NotSupportedException($"No numeric conversion from {source} to {target}."),
    };

    private static int WidestScalar(IrExpression expression) => expression switch
    {
        IrExpression.AllocateArray allocate => Math.Max(3, WidestCall(allocate.Length)),
        _ => IrExpression.ScalarOperands(expression).Select(WidestCall).DefaultIfEmpty(0).Max(),
    };
}
