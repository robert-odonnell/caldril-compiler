using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: TS-JSON-001(46), TS-ARRAY-001(8). The length is fixed
        // at entry. A prior visit may fill an index the reviver deleted.
        private IrExpression VisitPresent(Op op, IrExpression array, RuntimeLibrary.Callback callback, string method)
        {
            var list = Local("source", array.Type);
            var visitor = Local("callback", callback.Function.Type);
            var count = Local("length", IrType.Number);
            var index = Local("index", IrType.Number);
            var item = At(Get(list), Get(index));
            var call = Apply(Get(visitor), [item, Get(index), Get(list)]);
            var present = And(Lt(Get(index), Length(Get(list))), JsonPresent(Get(list), Get(index)));
            body.Add(Set(list, array));
            body.Add(Set(visitor, callback.Function));
            body.Add(Set(count, Length(Get(list))));
            body.Add(Set(index, Num(0)));
            var next = Set(index, Add(Get(index), Num(1)));
            if (method == "forEach")
            {
                body.Add(While(Lt(Get(index), Get(count)), IrCode.If(present, Do(call)), next));
                return new IrExpression.Null(Any);
            }

            if (method is "some" or "every")
            {
                var answer = Local("answer", IrType.Boolean);
                body.Add(Set(answer, method == "every" ? True : False));
                var more = method == "every" ? Get(answer) : Not(Get(answer));
                body.Add(While(And(more, Lt(Get(index), Get(count))), IrCode.If(present, Set(answer, call)), next));
                return Get(answer);
            }
            if (method == "filter")
            {
                // Save the value before the predicate can change the array.
                var type = TypeOf(op.Result!.Type);
                var kept = Local("kept", type);
                var before = Local("item", Any);
                body.Add(Set(kept, ArrayOf(type.ElementType())));
                var append = Do(new IrExpression.ArrayAppend(Get(kept),
                    ArrayOf(type.ElementType(), Fit(Get(before), type.ElementType()))));
                body.Add(While(Lt(Get(index), Get(count)),
                    IrCode.If(present, Set(before, item), IrCode.If(call, append)), next));
                return Get(kept);
            }

            // Even a callback returning a number can leave holes. Keep
            // boxed items so an absent read can still give undefined.
            var output = Local("mapped", IrType.ArrayOf(Any));
            body.Add(Set(output, ArrayOf(Any)));
            IrStatement Append(IrExpression value) => Do(new IrExpression.ArrayAppend(Get(output), ArrayOf(Any, value)));
            body.Add(While(Lt(Get(index), Get(count)),
                new IrStatement.If(present, [Append(BoxResult(call))],
                    [Append(new IrExpression.Null(Any)), .. MarkHole(Get(output), Get(index))]), next));
            localValues.Add(op.Result!);
            return Get(output);
        }
    }
}
