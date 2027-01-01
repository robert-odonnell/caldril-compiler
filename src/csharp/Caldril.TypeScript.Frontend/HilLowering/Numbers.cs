using Caldril.Backend.Ir;
using Caldril.Rmod;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private int? radixDigits;

    private sealed partial class FunctionLowering
    {
        // spec: CMP-HIL-022(9). With no fraction count, use the
        // significant digits of the shortest decimal representation.
        private IrExpression.Sequence ShortExponential(IrExpression value)
        {
            var text = Local("decimal", IrType.String);
            var i = Local("index", IrType.Number);
            var digit = Local("digit", IrType.String);
            var count = Local("digits", IrType.Number);
            var places = Local("places", IrType.Number);
            var lib = owner.library;
            return new IrExpression.Sequence([
                Set(text, NumberText(lib.Abs(value))),
                Set(i, Num(0)), Set(count, Num(0)), Set(places, Num(0)),
                While(Lt(Get(i), TextOperation("length", Get(text))),
                    Set(digit, lib.UnitCharAt(Get(text), Get(i))),
                    IrCode.If(Eq(Get(digit), Text("e")), IrCode.Break),
                    IrCode.If(And(Ne(Get(digit), Text(".")), Or(Ne(Get(digit), Text("0")), Ne(Get(count), Num(0)))),
                        IrCode.If(Ne(Get(digit), Text("0")), Set(places, Get(count))),
                        Set(count, Add(Get(count), Num(1)))),
                    Set(i, Add(Get(i), Num(1)))),
            ], lib.FormatNumber("toExponential", value, Get(places)));
        }

        private IrExpression NumberDigits(IrExpression value, IrExpression argument)
        {
            var radix = Local("radix", IrType.Number);
            body.Add(Set(radix, Cond(Missing(argument), Num(10), Trunc(Fit(argument, IrType.Number)))));
            RangeError(Not(And(Ge(Get(radix), Num(2)), Le(Get(radix), Num(36)))), "Invalid radix");
            if (owner.radixDigits == null)
            {
                var index = owner.Reserve();
                owner.radixDigits = index;
                owner.functions[index] = new FunctionLowering(owner, function).RadixDigits();
            }
            return IrCode.Call(owner.radixDigits.Value, IrType.String, value, Get(radix));
        }

        // spec: TS-NUMBER-007(4). Work in half units of the least
        // subnormal. A power of two has a shorter interval on its left.
        private IrFunction RadixDigits()
        {
            var x = Get(Local("value", IrType.Number));
            var radix = Get(Local("radix", IrType.Number));
            var n = Local("significand", IrType.Number);
            var shift = Local("shift", IrType.Number);
            var baseValue = Local("base", IrType.BigInt);
            var scale = Local("scale", IrType.BigInt);
            var center = Local("center", IrType.BigInt);
            var left = Local("left", IrType.BigInt);
            var right = Local("right", IrType.BigInt);
            var even = Local("even", IrType.Boolean);
            var places = Local("places", IrType.Number);
            var q = Local("quotient", IrType.BigInt);
            var r = Local("remainder", IrType.BigInt);
            var d = Local("distance", IrType.BigInt);
            var text = Local("digits", IrType.String);
            var one = Local("unit", IrType.BigInt);
            var half = Num(4503599627370496);
            var zero = Num(0);
            var baseStep = Get(baseValue);
            var lib = owner.library;
            IrExpression Op(int code, IrExpression a, IrExpression b) => Big("binary", a, b, Num(code));
            static IrExpression Compare(IrExpression a, IrExpression b) =>
                new IrExpression.Int32ToNumber(Intrinsic(IntrinsicId.BigIntCompare, IrType.Int32, a, b));
            IrExpression Within(IrLocal step, IrLocal limit) =>
                Lt(Compare(Get(step), Get(limit)), Cond(Get(even), Num(1), zero));
            var leftFits = Within(r, left);
            var rightFits = Within(d, right);
            var order = Compare(Get(r), Get(d));
            var closer = Or(Gt(order, zero), And(Eq(order, zero), BigTruth(Op(6, Get(q), Get(one)))));
            var point = Sub(IrCode.ByteLength(Get(text)), Get(places));
            return new("<>radixDigits", IrFunctionKind.Free, null, 2, [.. locals], IrType.String,
            [
                IrCode.If(Or(Eq(radix, Num(10)), Or(Eq(x, zero), Ne(Sub(x, x), zero))), Return(NumberText(x))),
                // spec: TS-NUMBER-007(4). Inside the safe integer range
                // no other integer rounds to x. Use its exact digits.
                IrCode.If(And(Le(lib.Abs(x), Num(9007199254740991)), Eq(x, Trunc(x))),
                    Return(new IrExpression.Narrow(Intrinsic(IntrinsicId.BigIntFormat, IrType.String.OrNull(),
                        new IrExpression.Narrow(Intrinsic(IntrinsicId.BigIntFromF64, IrType.BigInt.OrNull(), x), IrType.BigInt),
                        radix), IrType.String))),
                // spec: CMP-HIL-022(8). For large integers the runtime
                // divides in binary64, retaining its trailing zero digits.
                IrCode.If(Eq(x, Trunc(x)), Return(lib.RadixText(x, radix))),
                Set(n, lib.Abs(x)), Set(shift, Num(1074)),
                While(Ge(Get(n), Num(9007199254740992)), Set(n, Div(Get(n), Num(2))), Set(shift, Add(Get(shift), Num(1)))),
                While(And(Lt(Get(n), half), Gt(Get(shift), zero)), Set(n, Mul(Get(n), Num(2))), Set(shift, Sub(Get(shift), Num(1)))),
                Set(one, Big("fromNumber", Num(1))), Set(baseValue, Big("fromNumber", radix)),
                Set(even, Eq(Trunc(Div(Get(n), Num(2))), Div(Get(n), Num(2)))),
                Set(right, Op(9, Get(one), Big("fromNumber", Get(shift)))),
                Set(left, Cond(And(Eq(Get(n), half), Gt(Get(shift), zero)), Op(10, Get(right), Get(one)), Get(right))),
                Set(center, Op(2, Get(right), Big("fromNumber", Mul(Get(n), Num(2))))),
                Set(scale, Op(9, Get(one), Big("fromNumber", Num(1075)))), Set(places, zero),
                While(Le(Compare(Op(2, Get(scale), baseStep), Get(center)), zero),
                    Set(scale, Op(2, Get(scale), baseStep)), Set(places, Sub(Get(places), Num(1)))),
                // At the first scale with a candidate, prefer the nearest,
                // breaking an exact tie in favour of an even last digit.
                While(True,
                    Set(q, Op(3, Get(center), Get(scale))), Set(r, Op(4, Get(center), Get(scale))),
                    Set(d, Op(1, Get(scale), Get(r))),
                    IrCode.If(Or(leftFits, rightFits),
                        IrCode.If(Or(Not(leftFits), And(rightFits, closer)), Set(q, Op(0, Get(q), Get(one)))),
                        Set(text, owner.RuntimeCall("bigint.ts", "format", IrType.String, [Get(q), radix])),
                        IrCode.If(Lt(Get(places), zero), Set(text, Concat(Get(text), lib.UnitRepeat(Text("0"), Neg(Get(places)))))),
                        IrCode.If(Gt(Get(places), zero),
                            IrCode.If(Le(point, zero), Set(text, Concat(lib.UnitRepeat(Text("0"), Sub(Num(1), point)), Get(text)))),
                            Set(text, Concat(Concat(lib.UnitSlice(Get(text), zero, point), Text(".")),
                                lib.UnitSlice(Get(text), point, IrCode.ByteLength(Get(text)))))),
                        Return(Cond(Lt(x, zero), Concat(Text("-"), Get(text)), Get(text)))),
                    Set(center, Op(2, Get(center), baseStep)), Set(left, Op(2, Get(left), baseStep)),
                    Set(right, Op(2, Get(right), baseStep)), Set(places, Add(Get(places), Num(1)))),
            ]);
        }
    }
}
