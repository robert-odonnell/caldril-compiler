using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Rmod;

namespace Caldril.Backend.Emission;

// Array reads, writes and length use typed register operands. Allocation and bulk
// operations use the metered intrinsic ABI. Int32Operand preserves exact index
// checking for the intrinsics that take an i32 length or range.
internal sealed partial class FunctionEmitter
{
    // An i32 temporary: an entry point's exit code is the module's i32 slot.
    private static readonly IrType Int32 = IrType.ExitCode;

    private Register EmitArray(IrExpression.ArrayOperation operation, uint? site = null)
    {
        switch (operation)
        {
            case IrExpression.NewArray newArray:
            {
                RequireElement(newArray.ArrayType, newArray.Fill.Type, "a fill value");
                var length = Int32Operand(newArray.Length);
                var array = AllocateArray(newArray.ArrayType, length);
                // @array_new zero-fills: +0, false, byte 0.
                if (!IsZeroFill(newArray.Fill))
                {
                    var fill = ElementValue(newArray.ArrayType, newArray.Fill);
                    FillArray(array, length, fill);
                    Release(fill);
                }
                Release(length);
                return array;
            }
            case IrExpression.ArrayLiteral literal:
            {
                foreach (var element in literal.Elements)
                    RequireElement(literal.ArrayType, element.Type, "an element");
                var count = Acquire(Int32);
                code.EmitI32Const(count, literal.Elements.Length);
                var array = AllocateArray(literal.ArrayType, count);
                Release(count);
                for (var position = 0; position < literal.Elements.Length; position++)
                {
                    var value = ElementValue(literal.ArrayType, literal.Elements[position]);
                    var index = Acquire(Int32);
                    code.EmitI32Const(index, position);
                    code.EmitArraySet(array, index, value, floatingIndex: false);
                    Release(index);
                    Release(value);
                }
                return array;
            }
            // ARR_LEN_F64 is for a register of an array type. The intrinsic tests the value.
            case IrExpression.ArrayLength { Array.Type: { Kind: IrTypeKind.Object, IsNullable: false } } length:
            {
                var array = Value(length.Array);
                code.EmitMove(new Register(1), array);
                Release(array);
                code.EmitCallIntrinsic(IntrinsicId.ArrayLength, new CallFrameOperands(new Register(1), 1));
                return Int32Result();
            }
            case IrExpression.ArrayLength length:
            {
                var array = ArrayOperand(length.Array);
                var result = Acquire(IrType.Number);
                code.EmitArrayLength(result, array);
                Release(array);
                return result;
            }
            // spec: VM-LAYOUT-011(5). Preserve the actual handle.
            // The linked target supplies the read contract, including
            // when a type parameter specializes to a scalar.
            case IrExpression.ArrayView view:
            {
                var array = Value(view.Array);
                var viewed = Acquire(view.As);
                // ARRAY_VIEW checks live element storage. An absent nullable array has
                // none, so carry its original null or undefined handle across the view.
                if (view.As.IsNullable && view.Array.Type.IsNullable)
                {
                    var present = code.CreateLabel();
                    var done = code.CreateLabel();
                    var absent = TestNull(array);
                    code.EmitBranchFalse(absent, present);
                    Release(absent);
                    code.EmitMove(viewed, array);
                    code.EmitBranch(done);
                    code.MarkLabel(present);
                    EmitView();
                    code.MarkLabel(done);
                }
                else
                    EmitView();

                void EmitView() => typePatches.Add((code.EmitTypeOperation(OpCode.ArrayView, viewed, array), context.Reference(view.As)));
                Release(array);
                return viewed;
            }
            case IrExpression.ArrayGet get:
            {
                var array = ArrayOperand(get.Array);
                // The loop owns a specialized index until its exit.
                Register? counter = induction is { } active && get.Index is IrExpression.Local local &&
                    local.Source == active.Local ? active.Index : null;
                var (index, floating) = counter is { } i ? (i, false) : ArrayIndex(get.Index);
                var result = Acquire(get.Array.Type.IsByteArray ? Int32 : get.Type);
                if (site is { } check)
                    code.EmitElemAt(result, array, index, check);
                else
                    code.EmitArrayGet(result, array, index, floating);
                Release(array);
                if (counter is null)
                    Release(index);
                if (!get.Array.Type.IsByteArray)
                    return result;
                var number = Acquire(IrType.Number);
                code.EmitUnary(OpCode.I32ToF64, number, result);
                Release(result);
                return number;
            }
            // spec: VM-LAYOUT-011(2)
            case IrExpression.ArrayGetObject get:
            {
                var array = Value(get.Array);
                var index = Int32Operand(get.Index);
                code.EmitMove(new Register(1), array);
                code.EmitMove(new Register(2), index);
                Release(index);
                Release(array);
                code.EmitCallIntrinsic(IntrinsicId.ArrayGetObject, new CallFrameOperands(new Register(1), 2));
                return TakeResult(get.Type)!.Value;
            }
            case IrExpression.ArraySlice slice:
            {
                var array = ArrayOperand(slice.Array);
                var start = Int32Operand(slice.Start);
                var count = Int32Operand(slice.Count);
                code.EmitMove(new Register(1), array);
                code.EmitMove(new Register(2), start);
                code.EmitMove(new Register(3), count);
                Release(count);
                Release(start);
                Release(array);
                code.EmitCallIntrinsic(IntrinsicId.ArraySlice, new CallFrameOperands(new Register(1), 3));
                return TakeResult(slice.Type)!.Value;
            }
            case IrExpression.ArrayAppend append:
            {
                if (append.Values.Type != append.Target.Type)
                    throw new NotSupportedException($"Appending {Describe(append.Values.Type)} to {Describe(append.Target.Type)}: the arrays must be of one type.");
                var target = ArrayOperand(append.Target);
                var values = ArrayOperand(append.Values);
                code.EmitMove(new Register(1), target);
                code.EmitMove(new Register(2), values);
                Release(values);
                Release(target);
                code.EmitCallIntrinsic(IntrinsicId.ArrayAppend, new CallFrameOperands(new Register(1), 2));
                return Int32Result();
            }
            case IrExpression.ArrayTruncate truncate:
            {
                var target = ArrayOperand(truncate.Target);
                var length = Int32Operand(truncate.Length);
                code.EmitMove(new Register(1), target);
                code.EmitMove(new Register(2), length);
                Release(length);
                Release(target);
                code.EmitCallIntrinsic(IntrinsicId.ArrayTruncate, new CallFrameOperands(new Register(1), 2));
                return Int32Result();
            }
            default:
                throw new NotSupportedException($"The backend cannot lower {operation.GetType().Name}.");
        }
    }

    private void EmitArraySet(IrStatement.ArraySet set, uint? appendSite = null)
    {
        RequireElement(set.Array.Type, set.Value.Type, "a stored value");
        var array = ArrayOperand(set.Array);
        var (index, floating) = ArrayIndex(set.Index);
        var value = ElementValue(set.Array.Type, set.Value);
        if (appendSite is { } site)
            code.EmitSetOrAppend(array, index, value, site);
        else
            code.EmitArraySet(array, index, value, floating);
        Release(value);
        Release(index);
        Release(array);
    }

    // @array_new(element witness, reference flag, length). The flag is what
    // makes the collector trace the elements (VM-LAYOUT-003(4)).
    private Register AllocateArray(IrType arrayType, Register length)
    {
        if (!arrayType.IsArray)
            throw new NotSupportedException($"{Describe(arrayType)} is not an array type.");
        var witness = Acquire(Witness);
        typePatches.Add((code.EmitConstTid(witness), context.ElementWitness(arrayType)));
        var holdsReferences = Acquire(IrType.Boolean);
        code.EmitBoolConst(holdsReferences, ModuleEmitterContext.ElementsAreReferences(arrayType));
        literalCopies.Add(new(code.InstructionCount - 2, code.InstructionCount));
        code.EmitMove(new Register(1), witness);
        code.EmitMove(new Register(2), holdsReferences);
        code.EmitMove(new Register(3), length);
        Release(holdsReferences);
        Release(witness);
        code.EmitCallIntrinsic(IntrinsicId.ArrayNew, new CallFrameOperands(new Register(1), 3));
        return TakeResult(arrayType)!.Value;
    }

    // for (i = 0; i < length; i++) array[i] = value;
    private void FillArray(Register array, Register length, Register value)
    {
        var index = Acquire(Int32);
        var one = Acquire(Int32);
        var more = Acquire(IrType.Boolean);
        code.EmitI32Const(index, 0);
        code.EmitI32Const(one, 1);
        var top = code.CreateLabel();
        var end = code.CreateLabel();
        code.MarkLabel(top);
        code.EmitI32LessThan(more, index, length);
        code.EmitBranchFalse(more, end);
        code.EmitArraySet(array, index, value, floatingIndex: false);
        code.EmitI32Add(index, index, one);
        code.EmitBranch(top);
        code.MarkLabel(end);
        Release(more);
        Release(one);
        Release(index);
    }

    // Literal indices fit the i32 form, including the invalid-index sentinel.
    // A computed number reaches the VM unchanged, for one exact bounds check.
    private (Register Index, bool Floating) ArrayIndex(IrExpression operand) =>
        operand is IrExpression.Number ? (Int32Operand(operand), false) : (Value(operand), true);

    // The value to store in an element: a byte array takes the i32 whose low
    // byte the VM keeps (VM-LAYOUT-003(3)).
    private Register ElementValue(IrType arrayType, IrExpression value)
    {
        var register = Value(value);
        if (!arrayType.IsByteArray)
            return register;
        var integer = Acquire(Int32);
        code.EmitUnary(OpCode.F64ToI32, integer, register);
        Release(register);
        return integer;
    }

    private Register ArrayOperand(IrExpression array)
    {
        if (!array.Type.IsArray)
            throw new NotSupportedException($"An array operation was given {Describe(array.Type)}.");
        return Value(array);
    }

    private static void RequireElement(IrType arrayType, IrType value, string role)
    {
        if (!arrayType.IsArray)
            throw new NotSupportedException($"{Describe(arrayType)} is not an array type.");
        if (value != arrayType.ElementType())
            throw new NotSupportedException($"An array of {Describe(arrayType.ElementType())} cannot take {role} of {Describe(value)}.");
    }

    private static bool IsZeroFill(IrExpression fill) =>
        fill is IrExpression.Number { Value: var number } && number == 0 && !double.IsNegative(number) ||
        fill is IrExpression.Boolean { Value: false };

    // A Number operand as the exact i32 it holds, or -1 when it holds none.
    private Register Int32Operand(IrExpression operand)
    {
        if (operand.Type != IrType.Number)
            throw new NotSupportedException($"An index, length or count must be a Number, not {Describe(operand.Type)}.");
        var result = Acquire(Int32);
        if (operand is IrExpression.Number { Value: var constant })
        {
            code.EmitI32Const(result, double.IsInteger(constant) && constant is >= int.MinValue and <= int.MaxValue ? (int)constant : -1);
            return result;
        }
        var number = Value(operand);
        code.EmitUnary(OpCode.F64ToI32, result, number);
        var back = Acquire(IrType.Number);
        code.EmitUnary(OpCode.I32ToF64, back, result);
        var exact = Acquire(IrType.Boolean);
        code.EmitBinary(OpCode.F64Equal, exact, back, number);
        var done = code.CreateLabel();
        code.EmitBranchTrue(exact, done);
        code.EmitI32Const(result, -1);
        code.MarkLabel(done);
        Release(exact);
        Release(back);
        Release(number);
        return result;
    }

    // An intrinsic's i32 result in r0, as a Number.
    private Register Int32Result()
    {
        var integer = Acquire(Int32);
        code.EmitMove(integer, new Register(0));
        var number = Acquire(IrType.Number);
        code.EmitUnary(OpCode.I32ToF64, number, integer);
        Release(integer);
        return number;
    }

    // A type as an error message names it.
    private static string Describe(IrType type) => type.Kind switch
    {
        IrTypeKind.Array when type.IsByteArray => "byte[]",
        IrTypeKind.Array => Describe(type.ElementType()) + "[]",
        IrTypeKind.Class => $"class {type.Index}",
        IrTypeKind.Function => $"function type {type.Index}",
        _ => type.Kind.ToString(),
    };

    private static int ArrayWindow(IrExpression.ArrayOperation operation) => operation switch
    {
        IrExpression.ArrayLength { Array.Type.IsArray: false } => 1,
        IrExpression.ArrayLength or IrExpression.ArrayGet or IrExpression.ArrayView { As.IsTypeParameter: false } => 0,
        IrExpression.ArrayGetObject or IrExpression.ArrayAppend or IrExpression.ArrayTruncate => 2,
        _ => 3,
    };

    private static int WidestArraySet(IrStatement.ArraySet set) =>
        new[] { WidestCall(set.Array), WidestCall(set.Index), WidestCall(set.Value) }.Max();
}
