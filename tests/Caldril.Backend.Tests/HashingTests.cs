using Caldril.Backend.Ir;
using static Caldril.Backend.Ir.IrCode;
using static Caldril.Backend.Tests.ArrayTests;

namespace Caldril.Backend.Tests;

// IrExpression.SameValueHash (Ir/Hashing.cs; phase-3/29-map-and-set.md): a hash that agrees with
// Binary Equal, which the runtime library's Map and Set index their keys by. The hash function
// itself is not part of the contract (INTRINSIC-CORE-009(5)), so these compare hashes, never print them.
public sealed class HashingTests
{
    // Values Equal finds equal hash alike: -0 and 0; strings by content, however they were made;
    // a number, boolean or string boxed in an Object carrier as the value itself. Every NaN hashes
    // alike, so a collection may take NaN as one key. A hash is an integer in the i32 range.
    // spec: INTRINSIC-CORE-009(2), INTRINSIC-CORE-009(3)
    [Fact]
    public async Task EqualValuesHashAlikeInEveryCarrier()
    {
        static IrExpression Same(IrExpression left, IrExpression right) =>
            Eq(new IrExpression.SameValueHash(left), new IrExpression.SameValueHash(right));

        var run = await RunMainAsync((std, main) =>
        {
            var hash = main.Local("hash", IrType.Number);
            return
            [
                PrintBoolean(std, Same(Num(0), Neg(Num(0)))),
                PrintBoolean(std, Same(Num(double.NaN), Div(Num(0), Num(0)))),
                PrintBoolean(std, Same(Text("ab"), Concat(Text("a"), Text("b")))),
                PrintBoolean(std, Same(new IrExpression.Inject(Num(1.5), IrType.Object), Num(1.5))),
                PrintBoolean(std, Same(new IrExpression.Inject(Neg(Num(0)), IrType.Object), new IrExpression.Inject(Num(0), IrType.Object))),
                PrintBoolean(std, Same(new IrExpression.Inject(True, IrType.Object), True)),
                PrintBoolean(std, Same(new IrExpression.Inject(Text("x"), IrType.Object), Concat(Text(""), Text("x")))),
                PrintBoolean(std, Same(new IrExpression.Null(IrType.Object.OrNull()), new IrExpression.Null(IrType.Object.OrNull()))),
                Set(hash, new IrExpression.SameValueHash(Text("any text"))),
                PrintBoolean(std, And(Eq(Trunc(Get(hash)), Get(hash)), And(Ge(Get(hash), Num(-2147483648)), Le(Get(hash), Num(2147483647))))),
            ];
        });

        AssertOutput(run, "true\ntrue\ntrue\ntrue\ntrue\ntrue\ntrue\ntrue\ntrue\n");
    }
}
