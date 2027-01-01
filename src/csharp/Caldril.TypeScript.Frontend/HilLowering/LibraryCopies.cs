using Caldril.Backend.Ir;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: INTRINSIC-013(5). A comparison can run user code.
        // Sort the snapshot before writing any of the result back.
        private IrExpression SortedBytes(IrExpression view, Caldril.TypeScript.Frontend.Library.ByteViewKind kind,
            IrExpression[] args)
        {
            var output = Local("sorted", view.Type);
            var values = Local("items", IrType.ArrayOf(ByteItem(kind)));
            var at = Local("index", IrType.Number);
            body.Add(Set(output, view));
            body.Add(Set(values, ByteSnapshot(Get(output), kind)));
            var sorted = args is [var compare] ? owner.library.SortWithComparator(Get(values),
                ArrayCallback(compare, [ByteItem(kind), ByteItem(kind)], IrType.Number)) : owner.library.ArraySortNumeric(Get(values));
            body.Add(Do(sorted));
            body.Add(Set(at, Num(0)));
            body.Add(While(Lt(Get(at), Length(Get(values))),
                Do(ByteWrite(Get(output), kind, Get(at), At(Get(values), Get(at)))),
                Set(at, Add(Get(at), Num(1)))));
            return Get(output);
        }
    }
}
