using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Modules;
using Caldril.Rmod;

namespace Caldril.Backend.Emission;

// Structural views (Ir/Shapes.cs). A member access is one CALL_IFACE on the
// raw receiver (flags 1): the VM takes the interface from the
// call's Interface evidence, finds the receiver class's itable for it, and
// traps TypeMismatch when the class does not list it, so a wrong conformance
// is a trap, never a confused read (VM-EXEC-015, VM-LAYOUT-008). Nothing is
// allocated and no second identity exists: identity (P-1) is the raw
// handle's everywhere. Phase A's transient interface box (MAKE_IFACE per
// access) is gone; the IR did not change.
internal sealed partial class FunctionEmitter
{
    private readonly List<(InstructionId Instruction, int Shape, IrShapeSlot Slot)> interfaceCalls = [];

    // Every CALL_IFACE carries its interface, slot and signature.
    private IEnumerable<IndirectCallEvidence> ShapeEvidence(AssembledBytecode assembled) =>
        interfaceCalls.Select(call => new IndirectCallEvidence(
            assembled.OffsetOf(call.Instruction),
            IndirectCallDispatchKind.Interface,
            context.ShapeInterfaceReference(call.Shape),
            (uint)call.Slot.Index,
            context.SlotSignature(call.Slot)));

    private Register? EmitShape(IrExpression expression) => expression switch
    {
        IrExpression.ToShape conversion => EmitToShape(conversion),
        IrExpression.ShapeGet get => EmitShapeDispatch(get.Target, get.Member, IrShapeSlotKind.Get, [], get.Type),
        IrExpression.ShapeCall call => EmitShapeDispatch(call.Target, call.Member, call.TestsPresence ? IrShapeSlotKind.Has : IrShapeSlotKind.Call, call.Arguments, call.Type),
        _ => throw new NotSupportedException($"The backend cannot lower {expression.GetType().Name}."),
    };

    private void EmitShapeSet(IrStatement.ShapeSet set) =>
        Release(EmitShapeDispatch(set.Target, set.Member, IrShapeSlotKind.Set, [set.Value], IrType.Void));

    // A conversion is a move of the handle, after the module's conformances
    // are checked to cover it.
    private Register EmitToShape(IrExpression.ToShape conversion)
    {
        if (conversion.Value.Type.IsShape && conversion.Target.IsShape && context.IsTestedView(conversion.Value.Type.Index, conversion.Target.Index))
            return Value(new IrExpression.Narrow(new IrExpression.Inject(conversion.Value, conversion.Value.Type.IsNullable ? IrType.Object.OrNull() : IrType.Object), conversion.Target));
        context.CheckShapeConversion(conversion.Value.Type, conversion.Target);
        var value = Value(conversion.Value);
        var target = Acquire(conversion.Target);
        code.EmitMove(target, value);
        Release(value);
        return target;
    }

    // The receiver, then the arguments, left to right; then the call on the
    // raw receiver.
    private Register? EmitShapeDispatch(IrExpression target, string member, IrShapeSlotKind kind, ImmutableArray<IrExpression> arguments, IrType result)
    {
        if (!target.Type.IsShape || target.Type.IsNullable)
            throw new NotSupportedException($"A {kind} of '{member}' needs a non-null shape receiver, not {target.Type}: narrow it first.");
        var shape = target.Type.Index;
        var slot = context.ShapeView(shape).Slot(member, kind);
        if (slot.Result != result)
            throw new NotSupportedException($"The {kind} slot of '{member}' yields {slot.Result}, not {result}.");
        if (!arguments.Select(static argument => argument.Type).SequenceEqual(slot.Parameters))
            throw new NotSupportedException($"The {kind} slot of '{member}' takes ({string.Join(", ", slot.Parameters)}): pass its carriers.");

        if (kind == IrShapeSlotKind.Get && context.ViewFields(shape, slot, out var closed) is { } layouts)
            return ReadViewField(target, shape, slot, layouts, closed);

        var frame = PrepareCallWindow([target, .. arguments], result);
        interfaceCalls.Add((code.EmitCallInterfaceWindow(frame, (uint)slot.Index, rawReceiver: true), shape, slot));
        return frame.Result;
    }

    // HasType(x, shape): whether x's class lists the shape's interface
    // (TYPE_TEST allocates nothing). It answers for classes compiled knowing
    // the shape (R8).
    private Register EmitShapeTest(IrExpression.HasType test)
    {
        var source = test.Value.Type;
        var value = Value(test.Value);
        if (!source.IsReference)
            return Known(value, false);
        var result = RuntimeTest(context.ShapeInterfaceReference(test.Member.Index), value);
        if (test.Member.IsNullable)
        {
            var isNull = TestNull(value);
            code.EmitBinary(OpCode.BoolOr, result, result, isNull);
            Release(isNull);
        }
        Release(value);
        return result;
    }

    // A successful cast to a shape returns the raw class handle (VM-LOAD-016).
    private Register EmitShapeNarrow(IrExpression.Narrow narrow)
    {
        var source = narrow.Value.Type;
        var target = narrow.Target;
        if (!source.IsReference)
            throw new NotSupportedException($"Narrow cannot narrow {source} to a shape.");
        var value = Value(narrow.Value);
        var sameKey = source.IsShape && context.ShapeView(source.Index).Key == context.ShapeView(target.Index).Key;
        Register result;
        if (sameKey)
        {
            if (!target.IsNullable)
                TrapIfNull(value, source, target, narrow.NullMessage);
            result = Acquire(target);
            code.EmitMove(result, value);
        }
        else
            result = CheckedCast(narrow, context.ShapeInterfaceReference(target.Index), value);
        Release(value);
        return result;
    }

    private static int WidestShape(IrExpression expression) => expression switch
    {
        IrExpression.ToShape conversion => WidestCall(conversion.Value),
        IrExpression.ShapeGet get => WidestCall(get.Target),
        IrExpression.ShapeCall call => call.Arguments.Append(call.Target).Select(WidestCall).Max(),
        _ => 0,
    };

    private static int WidestShapeSet(IrStatement.ShapeSet set) =>
        Math.Max(WidestCall(set.Target), WidestCall(set.Value));
}
