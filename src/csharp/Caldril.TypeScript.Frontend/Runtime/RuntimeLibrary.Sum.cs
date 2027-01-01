using Caldril.Backend.Ir;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Runtime;

public sealed partial class RuntimeLibrary
{
    private const double SumRadix = 16777216; // 2^24

    // Add the magnitude in units of 2^-1074. A binary64 input needs at most
    // 2098 bits. Even int.MaxValue inputs fit in 89 base-2^24 limbs.
    private IrExpression AccumulateMagnitude(IrExpression magnitude, IrExpression accumulator) =>
        Invoke("Math.accumulateMagnitude", IrType.Void, [magnitude, accumulator], f =>
        {
            var x = f.Parameter("magnitude", IrType.Number);
            var words = f.Parameter("words", accumulator.Type);
            var bit = f.Local("bitOffset", IrType.Number);
            var index = f.Local("wordIndex", IrType.Number);
            var shift = f.Local("multiplier", IrType.Number);
            var carry = f.Local("carry", IrType.Number);
            var sum = f.Local("sum", IrType.Number);
            var radix = Num(SumRadix);
            return [
                Set(bit, Num(1074)),
                While(Gt(Get(x), Num(9007199254740992)), Set(x, Div(Get(x), Num(2))), Set(bit, Add(Get(bit), Num(1)))),
                While(Ne(Get(x), Floor(Get(x))), Set(x, Mul(Get(x), Num(2))), Set(bit, Sub(Get(bit), Num(1)))),
                Set(index, Floor(Div(Get(bit), Num(24)))), Set(bit, Rem(Get(bit), Num(24))), Set(shift, Num(1)),
                While(Gt(Get(bit), Num(0)), Set(shift, Mul(Get(shift), Num(2))), Set(bit, Sub(Get(bit), Num(1)))),
                Set(carry, Num(0)),
                While(Or(Gt(Get(x), Num(0)), Gt(Get(carry), Num(0))),
                    Set(sum, Add(Add(IrCode.At(Get(words), Get(index)), Get(carry)), Mul(Rem(Get(x), radix), Get(shift)))),
                    Store(Get(words), Get(index), Rem(Get(sum), radix)), Set(carry, Floor(Div(Get(sum), radix))),
                    Set(index, Add(Get(index), Num(1))), Set(x, Floor(Div(Get(x), radix)))),
            ];
        });

    public IrExpression SumPrecise(IrExpression values) =>
        Invoke("Math.sumPrecise", IrType.Number, [values], f =>
        {
            var input = f.Parameter("values", values.Type);
            var positive = f.Local("positive", values.Type);
            var negative = f.Local("negative", values.Type);
            var i = f.Local("index", IrType.Number);
            var x = f.Local("value", IrType.Number);
            var negativeZero = f.Local("allNegativeZero", IrType.Boolean);
            var plusInf = f.Local("positiveInfinity", IrType.Boolean);
            var minusInf = f.Local("negativeInfinity", IrType.Boolean);
            var sign = f.Local("sign", IrType.Number);
            var word = f.Local("word", IrType.Number);
            var borrow = f.Local("borrow", IrType.Number);
            var mask = f.Local("mask", IrType.Number);
            var kept = f.Local("significand", IrType.Number);
            var count = f.Local("significantBits", IrType.Number);
            var unit = f.Local("unit", IrType.Number);
            var guard = f.Local("guardBit", IrType.Boolean);
            var sticky = f.Local("stickyBits", IrType.Boolean);
            var bit = f.Local("bit", IrType.Boolean);
            var pos = IrCode.At(Get(positive), Get(i));
            var neg = IrCode.At(Get(negative), Get(i));
            return [
                Set(positive, new IrExpression.NewArray(values.Type, Num(89), Num(0))),
                Set(negative, new IrExpression.NewArray(values.Type, Num(89), Num(0))),
                Set(negativeZero, True), Set(plusInf, False), Set(minusInf, False), Set(i, Num(0)),
                While(Lt(Get(i), Length(Get(input))),
                    Set(x, IrCode.At(Get(input), Get(i))), Set(i, Add(Get(i), Num(1))),
                    If(IsNaN(Get(x)), Return(Get(x))),
                    IfElse(Eq(Get(x), Num(0)), [If(Gt(Div(Num(1), Get(x)), Num(0)), Set(negativeZero, False))],
                        [Set(negativeZero, False),
                         IfElse(IsFinite(Get(x)), [Do(AccumulateMagnitude(Abs(Get(x)), Cond(Gt(Get(x), Num(0)), Get(positive), Get(negative))))],
                             [IfElse(Gt(Get(x), Num(0)), [Set(plusInf, True)], [Set(minusInf, True)])])])),
                If(Get(plusInf), Return(Cond(Get(minusInf), Num(double.NaN), Num(double.PositiveInfinity)))),
                If(Get(minusInf), Return(Num(double.NegativeInfinity))),
                Set(i, Num(88)),
                While(And(Ge(Get(i), Num(0)), Eq(pos, neg)), Set(i, Sub(Get(i), Num(1)))),
                If(Lt(Get(i), Num(0)), Return(Cond(Get(negativeZero), Num(-0.0), Num(0)))),
                Set(sign, Cond(Gt(pos, neg), Num(1), Num(-1))),
                Set(i, Num(0)), Set(borrow, Num(0)),
                While(Lt(Get(i), Num(89)),
                    Set(word, Sub(Mul(Get(sign), Sub(pos, neg)), Get(borrow))),
                    Set(borrow, Cond(Lt(Get(word), Num(0)), Num(1), Num(0))),
                    Store(Get(positive), Get(i), Add(Get(word), Mul(Get(borrow), Num(SumRadix)))),
                    Set(i, Add(Get(i), Num(1)))),
                // Read the leading 53 bits plus a guard and sticky bit. Each
                // discarded bit doubles the quantum. Subnormals remain exact.
                Set(i, Num(88)), Set(kept, Num(0)), Set(count, Num(0)), Set(unit, Num(double.Epsilon)),
                Set(guard, False), Set(sticky, False),
                While(Ge(Get(i), Num(0)),
                    Set(word, pos), Set(i, Sub(Get(i), Num(1))), Set(mask, Num(SumRadix / 2)),
                    While(Ge(Get(mask), Num(1)),
                        Set(bit, Ge(Get(word), Get(mask))),
                        If(Get(bit), Set(word, Sub(Get(word), Get(mask)))),
                        Set(mask, Div(Get(mask), Num(2))),
                        If(Or(Get(bit), Gt(Get(count), Num(0))),
                            Set(count, Add(Get(count), Num(1))),
                            IfElse(Le(Get(count), Num(53)), [Set(kept, Add(Mul(Get(kept), Num(2)), Cond(Get(bit), Num(1), Num(0))))],
                                [Set(unit, Mul(Get(unit), Num(2))),
                                 IfElse(Eq(Get(count), Num(54)), [Set(guard, Get(bit))], [Set(sticky, Or(Get(sticky), Get(bit)))])])))),
                If(And(Get(guard), Or(Get(sticky), Ne(Rem(Get(kept), Num(2)), Num(0)))), Set(kept, Add(Get(kept), Num(1)))),
                Return(Mul(Get(sign), Mul(Get(kept), Get(unit)))),
            ];
        });
}
