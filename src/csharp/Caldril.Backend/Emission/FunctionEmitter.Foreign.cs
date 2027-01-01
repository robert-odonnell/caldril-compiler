using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Modules;
using Caldril.Rmod;

namespace Caldril.Backend.Emission;

// Members of linked modules' types, and the boundary conversions (Ir/Foreign.cs).
internal sealed partial class FunctionEmitter
{
    private readonly List<(InstructionId Instruction, IndirectCallDispatchKind Kind, ModuleTypeReference Dispatch, uint Slot, FunctionSignature Signature)> foreignCalls = [];

    // A virtual or interface call carries evidence of its dispatch type, slot and signature, as
    // the defining module's contract states them.
    private IEnumerable<IndirectCallEvidence> ForeignEvidence(AssembledBytecode assembled) =>
        foreignCalls.Select(call => new IndirectCallEvidence(assembled.OffsetOf(call.Instruction), call.Kind, call.Dispatch, call.Slot, call.Signature));

    private Register? EmitForeign(IrExpression expression) => expression switch
    {
        IrExpression.NewForeign @new => EmitNewForeign(@new),
        IrExpression.InitializeForeign initialize => EmitInitializeForeign(initialize),
        IrExpression.GetForeignField get => EmitGetForeignField(get),
        IrExpression.CheckedInt32 conversion => EmitCheckedInt32(conversion),
        IrExpression.Int32ToNumber widening => EmitInt32ToNumber(widening),
        IrExpression.Present present => EmitPresent(present),
        _ => throw new NotSupportedException($"The backend cannot lower {expression.GetType().Name}."),
    };

    // CALL_VIRT through the contract's slot, or CALL_IFACE on the raw receiver through the
    // interface's (a foreign class instance, or an interface value, which the VM
    // unwraps). The arguments, receiver first, are already staged.
    private void EmitForeignCall(IrCallee callee, RegisterCallWindow frame)
    {
        switch (callee)
        {
            case IrCallee.ForeignVirtual @virtual:
            {
                var receiver = context.Reference(@virtual.Receiver.NonNull());
                var signature = AppliedSignature(receiver, ModuleEmitterContext.SlotStorage(@virtual.Signature));
                // The slot can be a base's, at type arguments nothing else in this module names (`Box<number>` for a class below it).
                TypeTable.Intern(context.Builder, receiver);
                TypeTable.Intern(context.Builder, signature);
                foreignCalls.Add((code.EmitCallVirtualWindow(frame, @virtual.Slot), IndirectCallDispatchKind.Virtual, receiver, @virtual.Slot, signature));
                break;
            }
            case IrCallee.ForeignInterface @interface:
            {
                if (!context.ForeignType(@interface.Interface).IsInterface)
                    throw new NotSupportedException("An interface call must name a foreign interface.");
                var dispatch = context.Reference(@interface.Interface.NonNull());
                var signature = AppliedSignature(dispatch, @interface.Signature);
                TypeTable.Intern(context.Builder, signature);
                foreignCalls.Add((code.EmitCallInterfaceWindow(frame, @interface.Slot, rawReceiver: true), IndirectCallDispatchKind.Interface, dispatch,
                    @interface.Slot, signature));
                break;
            }
            default:
                throw new NotSupportedException($"The backend cannot call through {callee.GetType().Name}.");
        }
    }

    // Slot evidence names the signature at the receiver's arguments.
    private FunctionSignature AppliedSignature(ModuleTypeReference receiver, FunctionSignature signature) => receiver switch
    {
        ModuleTypeReference.Closed { Type.Identity: ModuleTypeIdentity.Constructed closed } => context.Substitute(signature,
            [.. closed.Arguments.Select(static argument => (ModuleTypeReference)new ModuleTypeReference.Closed(argument))]),
        ModuleTypeReference.Constructed open => context.Substitute(signature, open.Arguments),
        _ => signature,
    };

    // NEW_OBJ of the exact type, then the constructor on the new instance.
    private Register EmitNewForeign(IrExpression.NewForeign @new)
    {
        if (context.ForeignType(@new.Instance).IsInterface)
            throw new NotSupportedException("An interface is not constructed.");
        var instance = AllocateForeign(@new.Instance);
        if (@new.Constructor is null)
        {
            // An allocation without a constructor is only for a class.
            if (context.ForeignType(@new.Instance).Export.Descriptor.Kind != ExportedTypeKind.Class ||
                !@new.Arguments.IsEmpty)
                throw new NotSupportedException("Only a class may be allocated without a constructor.");
            return instance;
        }
        if (@new.Constructor is IrCallee.Imported imported)
        {
            EmitWindowCall(imported, @new.Arguments, IrType.Void, instance);
            return instance;
        }
        if (@new.Constructor is not IrCallee.ImportedGeneric generic)
            throw new NotSupportedException("A foreign constructor is an imported callable.");
        var arguments = @new.Arguments.Select(Value).ToArray();
        code.EmitMove(new Register(1), instance);
        for (var index = 0; index < arguments.Length; index++)
            code.EmitMove(new Register((uint)index + 2), arguments[index]);
        for (var index = arguments.Length - 1; index >= 0; index--)
            Release(arguments[index]);
        var frame = new CallFrameOperands(new Register(1), (uint)arguments.Length + 1);
        EmitGenericCall(generic, frame, @new.Arguments);
        return instance;
    }

    private Register AllocateForeign(IrType type)
    {
        var instance = NewObject(type, context.Reference(type));
        return instance;
    }

    private Register EmitInitializeForeign(IrExpression.InitializeForeign initialize)
    {
        var values = initialize.Values.Select(field => Value(field.Value)).ToArray();
        var instance = AllocateForeign(initialize.Instance);
        for (var index = 0; index < values.Length; index++)
        {
            var field = initialize.Values[index];
            StoreForeignField(instance, field.Slot, field.Wide, field.Value.Type, values[index]);
        }
        for (var index = values.Length - 1; index >= 0; index--)
            Release(values[index]);
        return instance;
    }

    private Register EmitGetForeignField(IrExpression.GetForeignField get)
    {
        RequireForeignInstance(get.Target.Type);
        var target = Value(get.Target);
        var value = Acquire(get.Type);
        if (get.Wide && get.Type.IsWide)
            code.EmitLoadField64(value, target, get.Slot);
        else if (get.Wide)
            code.EmitLoadFieldWide(value, target, get.Slot);
        else
            code.EmitLoadField(value, target, get.Slot);
        Release(target);
        return value;
    }

    private void EmitSetForeignField(IrStatement.SetForeignField set)
    {
        RequireForeignInstance(set.Target.Type);
        var target = Value(set.Target);
        var value = Value(set.Value);
        StoreForeignField(target, set.Slot, set.Wide, set.Value.Type, value);
        Release(value);
        Release(target);
    }

    private void StoreForeignField(Register target, ushort slot, bool wide, IrType type, Register value)
    {
        if (wide && type.IsWide)
            code.EmitStoreField64(target, slot, value);
        else if (wide)
            code.EmitStoreFieldWide(target, slot, value);
        else
            code.EmitStoreField(target, slot, value);
    }

    private void RequireForeignInstance(IrType type)
    {
        if (type.IsNullable || context.ForeignType(type).IsInterface)
            throw new NotSupportedException("A foreign field is read and written on a non-null class or record instance.");
    }

    // The number as the i32 it holds exactly: F64_TO_I32, then back with I32_TO_F64, and the two
    // compared. A number that does not survive the round trip (a fraction, out of range, an
    // infinity or NaN), or a byte outside 0 to 255, traps IntegerOverflow, its message the
    // description followed by the number.
    private Register EmitCheckedInt32(IrExpression.CheckedInt32 conversion)
    {
        if (conversion.Value.Type != IrType.Number)
            throw new NotSupportedException($"A checked i32 conversion takes a Number, not {conversion.Value.Type}.");
        var number = Value(conversion.Value);
        var result = Acquire(IrType.Int32);
        code.EmitUnary(OpCode.F64ToI32, result, number);
        var back = Acquire(IrType.Number);
        code.EmitUnary(OpCode.I32ToF64, back, result);
        var exact = Acquire(IrType.Boolean);
        code.EmitBinary(OpCode.F64Equal, exact, back, number);
        Release(back);
        if (conversion.IsByte)
        {
            var bound = Acquire(IrType.Int32);
            var within = Acquire(IrType.Boolean);
            code.EmitI32Const(bound, -1);
            code.EmitBinary(OpCode.I32LessThan, within, bound, result);
            code.EmitBinary(OpCode.BoolAnd, exact, exact, within);
            code.EmitI32Const(bound, 256);
            code.EmitBinary(OpCode.I32LessThan, within, result, bound);
            code.EmitBinary(OpCode.BoolAnd, exact, exact, within);
            Release(within);
            Release(bound);
        }
        var done = code.CreateLabel();
        code.EmitBranchTrue(exact, done);
        Release(exact);
        // The trap's message: the description, then the number as the profile writes it.
        var prefix = Acquire(IrType.String);
        code.EmitStringConst(prefix, context.Builder.InternString(conversion.Description));
        code.EmitMove(new Register(1), number);
        code.EmitCallIntrinsic(IntrinsicId.SourceNumberToString, new CallFrameOperands(new Register(1), 1));
        code.EmitMove(new Register(2), new Register(0));
        code.EmitMove(new Register(1), prefix);
        code.EmitCallIntrinsic(IntrinsicId.StringConcat, new CallFrameOperands(new Register(1), 2));
        code.EmitMove(new Register(1), new Register(0));
        code.EmitCallIntrinsic(IntrinsicId.TrapSetMessage, new CallFrameOperands(new Register(1), 1));
        code.EmitI32Const(new Register(1), (int)TrapCode.IntegerOverflow);
        code.EmitCallIntrinsic(IntrinsicId.TrapRaise, new CallFrameOperands(new Register(1), 1));
        Release(prefix);
        code.MarkLabel(done);
        Release(number);
        if (!conversion.IsByte)
            return result;
        var octet = Acquire(IrType.U8);
        code.EmitUnary(OpCode.U8Wrap, octet, result);
        Release(result);
        return octet;
    }

    private Register EmitInt32ToNumber(IrExpression.Int32ToNumber widening)
    {
        if (widening.Value.Type != IrType.Int32 && widening.Value.Type != IrType.U8)
            throw new NotSupportedException($"Only an i32 or u8 widens to a Number, not {widening.Value.Type}.");
        var integer = Value(widening.Value);
        var number = Acquire(IrType.Number);
        code.EmitUnary(OpCode.I32ToF64, number, integer);
        Release(integer);
        return number;
    }

    // The value, unless it is the null handle: then a hard NullDeref with the description.
    private Register EmitPresent(IrExpression.Present present)
    {
        var source = present.Value.Type;
        if (!source.IsReference)
            throw new NotSupportedException($"Only a reference is checked present, not {source}.");
        var value = Value(present.Value);
        GuardPresent(value, present.Code, present.Description);
        if (source == present.Type)
            return value;
        var result = Acquire(present.Type);
        code.EmitMove(result, value);
        Release(value);
        return result;
    }

    // The widest call window each needs.
    private static int WidestForeign(IrExpression expression) => expression switch
    {
        IrExpression.NewForeign @new => Math.Max(@new.Constructor is IrCallee.ImportedGeneric ? @new.Arguments.Length + 1 : 0, @new.Arguments.Select(WidestCall).DefaultIfEmpty(0).Max()),
        IrExpression.InitializeForeign initialize => initialize.Values.Select(field => WidestCall(field.Value)).DefaultIfEmpty(0).Max(),
        IrExpression.GetForeignField get => WidestCall(get.Target),
        IrExpression.CheckedInt32 conversion => Math.Max(2, WidestCall(conversion.Value)),
        IrExpression.Int32ToNumber widening => WidestCall(widening.Value),
        IrExpression.Present present => Math.Max(1, WidestCall(present.Value)),
        _ => 0,
    };
}
