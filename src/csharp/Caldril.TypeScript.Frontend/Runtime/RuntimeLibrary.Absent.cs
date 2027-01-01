using Caldril.Backend.Ir;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Runtime;

public sealed partial class RuntimeLibrary
{
    // a.at(index): counts from the end for a negative index; absent outside the array.
    public IrExpression ArrayAt(IrExpression array, IrExpression index, Presence presence)
    {
        var element = RequireArray(array.Type).ElementType();
        var result = presence.Carrier(element);
        return Invoke(Name("Array.at", array.Type), result, [array, index], f =>
        {
            var a = f.Parameter("a", array.Type);
            var k = f.Parameter("index", IrType.Number);
            var length = f.Local("length", IrType.Number);
            return
            [
                Set(k, ToIntegerOrInfinity(k)),
                Set(length, Length(Get(a))),
                If(Lt(Get(k), Num(0)), Set(k, Add(Get(k), Get(length)))),
                If(Or(Lt(Get(k), Num(0)), Ge(Get(k), Get(length))), Return(presence.Missing(result))),
                Return(Presence.Found(IrCode.At(Get(a), Get(k)), result)),
            ];
        });
    }

    // A value present in its absent-or carrier.
    private static IrExpression Present(IrExpression value, IrType carrier) =>
        value.Type == carrier ? value : new IrExpression.Inject(value, carrier);
}
