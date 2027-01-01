using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Bytecode;

namespace Caldril.Backend.Emission;

internal sealed partial class FunctionEmitter
{
    // The argument tuple of each window call, in the order the calls are emitted.
    private readonly List<RegisterAllocation.CallWindow> callWindows = [];
    private readonly List<RegisterAllocation.LiteralCopy> literalCopies = [];

    private Register? EmitWindowCall(IrCallee callee, ImmutableArray<IrExpression> arguments,
        IrType resultType, Register? receiver = null)
    {
        // spec: VM-VAL-008(3)
        if (receiver is null && callee is IrCallee.Function direct && arguments is [var argument] &&
            ScalarPayload(argument) is { } scalar && resultType == scalar.Type &&
            UnionProjection.ReturnsPayload(program.Functions[direct.Index], scalar.Type))
            return Value(scalar);

        if (receiver is null && callee is IrCallee.Virtual methodRead && arguments is [var source] &&
            LeafRead(methodRead, source) is { } fieldRead) return Value(fieldRead);

        if (receiver is null && resultType == IrType.Number && callee is IrCallee.Function arithmetic &&
            arguments is [var left, var right] && NumericReturn(program.Functions[arithmetic.Index], left, right) is { } expression)
            return Value(expression);

        var frame = PrepareCallWindow(arguments, resultType, receiver,
            direct: callee is IrCallee.Function or IrCallee.Imported);
        switch (callee)
        {
            case IrCallee.Function local:
                code.EmitCallWindow(new FunctionIndex((uint)local.Index), frame.ArgumentBase, frame.Result);
                break;
            case IrCallee.Imported imported:
                code.EmitCallImportWindow(context.Import(imported), frame.ArgumentBase, frame.Result);
                break;
            case IrCallee.Virtual method:
                virtualCalls.Add((code.EmitCallVirtualWindow(frame, (uint)method.Slot), method.Class, method.Slot, method.Method));
                break;
            case IrCallee.ForeignVirtual or IrCallee.ForeignInterface:
                EmitForeignCall(callee, frame);
                break;
            case IrCallee.LocalInterface localInterface:
                EmitInterfaceCall(localInterface, frame);
                break;
            case IrCallee.GenericVirtual generic:
                EmitGenericVirtualCall(generic, frame, arguments);
                break;
            case IrCallee.GenericVirtualMethod genericMethod:
                EmitGenericVirtualMethodCall(genericMethod, frame, arguments);
                break;
            default:
                throw new NotSupportedException($"The backend cannot call through {callee.GetType().Name}.");
        }
        return frame.Result;
    }

    private RegisterCallWindow PrepareCallWindow(ImmutableArray<IrExpression> arguments, IrType resultType,
        Register? receiver = null, bool direct = false)
    {
        // Evaluate left to right. Each earlier value stays live across nested calls.
        var values = new Register[arguments.Length + (receiver.HasValue ? 1 : 0)];
        var count = 0;
        if (receiver is { } instance)
            values[count++] = instance;
        foreach (var argument in arguments)
            values[count++] = Value(argument);

        // Only a suffix of single-instruction literals may target the
        // reserved tuple directly. No intervening code can use those cells.
        var literals = 0;
        if (direct && !receiver.HasValue)
            while (literals < arguments.Length && arguments[^(literals + 1)] is
                IrExpression.Boolean or IrExpression.Number or IrExpression.ScalarConstant)
                literals++;

        var argumentBase = PackArguments(values, literals);
        callWindows.Add(new((int)argumentBase.Value, values.Length));
        for (var i = values.Length - 1; i >= (receiver.HasValue ? 1 : 0); i--)
            Release(values[i]);

        // A callee reads its inputs before returning, so its destination may
        // reuse an argument. A constructor's receiver remains live in its caller.
        Register? result = resultType == IrType.Void ? null : Acquire(resultType);
        return new RegisterCallWindow(argumentBase, result);
    }

    private Register PackArguments(Register[] values, int literals)
    {
        if (values.Length == 0)
            return new Register(0);

        // Use values in place where possible. Scattered values may use free
        // cells or extend the frame. Never copy over another live argument.
        var first = (int)values[0].Value - window;
        var start = first;
        if (!Fits(start))
        {
            var type = temporaries[first];
            start = free.TryGetValue(type, out var slots)
                ? slots.FirstOrDefault(Fits, temporaries.Count)
                : temporaries.Count;
        }
        var firstMove = code.InstructionCount;
        for (var i = 0; i < values.Length; i++)
        {
            var slot = start + i;
            var target = new Register((uint)(window + slot));
            if (target == values[i])
                continue;
            if (slot == temporaries.Count)
            {
                temporaries.Add(temporaries[(int)values[i].Value - window]);
                Release(target);
            }
            // spec: VM-VER-008(4), OPCODE-006(4). Record the preferred
            // destination only after reserving the original typed window.
            // Keep the same frame and temporary allocation in either case.
            if (i >= values.Length - literals)
                literalCopies.Add(new(firstMove - (values.Length - i), code.InstructionCount));
            code.EmitMove(target, values[i]);
        }
        return new Register((uint)(window + start));

        bool Fits(int candidate)
        {
            for (var i = 0; i < values.Length && candidate + i < temporaries.Count; i++)
            {
                var source = (int)values[i].Value - window;
                var slot = candidate + i;
                if (source == slot)
                    continue;
                var type = temporaries[source];
                if (temporaries[slot] != type || !free.TryGetValue(type, out var available) || !available.Contains(slot))
                    return false;
            }
            return true;
        }
    }
}
