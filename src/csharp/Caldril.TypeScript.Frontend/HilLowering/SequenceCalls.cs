using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: TS-OBJECT-002(12). A string and an array share method
        // names. Use the receiver tag after evaluating the arguments.
        private bool SequenceCall(Op op)
        {
            if (op is not { Target: Target.Library, Operands: [var source],
                Name: "slice" or "includes" or "indexOf" or "lastIndexOf" or "at" } ||
                !source.TypeOf.Only(Kinds.String | Kinds.Array | Kinds.Absent) ||
                !source.TypeOf.May(Kinds.Array) || !source.TypeOf.May(Kinds.String) ||
                source.TypeOf.Shape?.Value.Arms.OfType<Caldril.Shapes.Sequence>().ToArray() is not [var sequence])
                return false;
            var receiver = Fit(Receiver(source), Any);
            var args = Arguments(op);
            var text = TextOperation(op.Name, new IrExpression.Narrow(receiver, IrType.String), args);
            var list = Fit(receiver, IrType.ArrayOf(Any), readsOnly: true);
            var lib = owner.library;
            var end = Length(list);
            IrExpression Index(int at, IrExpression fallback) => OptionalArgument(args, at, fallback);
            IrExpression Item() => Fit(args[0], Any);
            // Keep each item check in this function. Its temporary is
            // local to the caller, and only the array arm may run it.
            IrExpression Slice()
            {
                var slice = lib.ArraySlice(list, Index(0, Num(0)), Index(1, end), list.Type, static v => v);
                var outer = body;
                body = [];
                var result = Collect(slice, owner.TypeOf(sequence));
                var steps = body;
                body = outer;
                return steps.Count == 0 ? result : new IrExpression.Sequence([.. steps], result);
            }

            var value = op.Name switch
            {
                "slice" => Slice(),
                "at" => lib.ArrayAt(list, Index(0, Num(0)), Presence.OrAbsent),
                "includes" => lib.ArrayIncludes(list, Item(), Index(1, Num(0))),
                "indexOf" => lib.ArrayIndexOf(list, Item(), Index(1, Num(0))),
                _ => lib.ArrayLastIndexOf(list, Item(), LastSearchStart(args, end)),
            };
            var type = text.Type == value.Type ? text.Type : Any;
            Gives(op, Cond(Is(receiver, IrTypeOfKind.String), Fit(text, type), Fit(value, type)));
            return true;
        }
    }
}
