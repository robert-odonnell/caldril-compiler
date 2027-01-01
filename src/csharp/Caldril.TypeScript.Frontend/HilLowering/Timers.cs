using Caldril.Backend.Ir;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: TS-TIMER-001(5), TS-TIMER-001(15)
        // Registration keeps the values. Apply makes the rest array anew
        // at each tick, even for a callback whose result is discarded.
        private IrExpression Timer(Op op, string name)
        {
            var spread = SpreadArguments(op);
            if (spread != null && op.Parts[0].Kind != PartKind.Item)
                throw new NotYetException("a timer callback from a spread");
            IrExpression[] args = spread == null ? Arguments(op) : [Value(op.Parts[0].Value), Supplied(spread, 1)];
            if (name is "clearTimeout" or "clearInterval")
                return owner.RuntimeCall("timers.ts", "clearTimer", IrType.Void, [TimerNumber(args, 0)]);
            if (args is not [{ Type.Kind: IrTypeKind.Function, Type.IsNullable: false }, ..])
                throw new NotYetException("a timer without a callable handler");
            var worker = spread == null
                ? Worker("<>timer", [], IrType.Void, [args[0], .. args.Skip(2)],
                    (code, held, _) => code.Apply(held[0], held[1..]))
                : Worker("<>timer", [], IrType.Void, [args[0], spread],
                    (code, held, _) => code.SpreadApply(held[0], owner.library.ArraySlice(held[1], Num(2), Length(held[1]))));
            var delay = TimerNumber(args, 1);
            // spec: TS-TIMER-001(9), TS-TIMER-001(11). The runtime
            // checks the original delay before scheduling the first wait.
            return owner.RuntimeCall("timers.ts", "startTimer", IrType.Number,
                [worker, delay, name == "setInterval" ? True : False]);
        }

        private IrExpression TimerNumber(IrExpression[] args, int at)
        {
            if (args.Length <= at) return Num(0);
            var value = args[at];
            if (value.Type == IrType.Number) return value;
            if (value.Type.Kind == IrTypeKind.Object || value is IrExpression.Null)
                return Cond(Missing(value), Num(0), Fit(value, IrType.Number));
            throw new NotYetException("a timer argument needing conversion");
        }
    }
}
