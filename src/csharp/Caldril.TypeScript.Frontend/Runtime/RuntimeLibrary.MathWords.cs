using Caldril.Backend.Ir;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Runtime;

// Math helpers that stay IR: the 32-bit word operations (imul, clz32) and rounding to
// binary16 and binary32 (fround, f16round). Their exact rules are in 03-profile.md section 6.
public sealed partial class RuntimeLibrary
{
    // Accept both signed and unsigned spellings of a word; -0 is the word 0. Keep every
    // intermediate exact, including imul's product split at the 16-bit limb.
    private IrExpression Word32(IrExpression value) =>
        Invoke("Math.word32", IrType.Number, [value], f =>
        {
            var x = f.Parameter("word", IrType.Number);
            return [
                If(Or(Ne(Get(x), Trunc(Get(x))), Or(Lt(Get(x), Num(-2147483648)), Gt(Get(x), Num(4294967295)))),
                    FailRange("Expected a 32-bit integer word")),
                Return(Cond(Lt(Get(x), Num(0)), Add(Get(x), Num(4294967296)), Add(Get(x), Num(0)))),
            ];
        });

    public IrExpression Imul(IrExpression left, IrExpression right) =>
        Invoke("Math.imul", IrType.Number, [left, right], f =>
        {
            var a = f.Parameter("left", IrType.Number);
            var b = f.Parameter("right", IrType.Number);
            var result = f.Local("product", IrType.Number);
            var limb = Num(65536);
            var lowA = Rem(Get(a), limb);
            var lowB = Rem(Get(b), limb);
            var cross = Add(Mul(Floor(Div(Get(a), limb)), lowB), Mul(Floor(Div(Get(b), limb)), lowA));
            return [
                Set(a, Word32(Get(a))), Set(b, Word32(Get(b))),
                Set(result, Rem(Add(Mul(lowA, lowB), Mul(Rem(cross, limb), limb)), Num(4294967296))),
                Return(Cond(Ge(Get(result), Num(2147483648)), Sub(Get(result), Num(4294967296)), Get(result))),
            ];
        });

    public IrExpression Clz32(IrExpression value) =>
        Invoke("Math.clz32", IrType.Number, [value], f =>
        {
            var x = f.Parameter("word", IrType.Number);
            var leading = f.Local("leading", IrType.Number);
            return [
                Set(x, Word32(Get(x))), Set(leading, Num(32)),
                While(Ge(Get(x), Num(1)), Set(leading, Sub(Get(leading), Num(1))), Set(x, Floor(Div(Get(x), Num(2))))),
                Return(Get(leading)),
            ];
        });

    // Round to binary16 or binary32, ties to even, then widen exactly. The
    // quantum doubles with the exponent above the subnormal range.
    public IrExpression RoundBinary(IrExpression value, bool half) =>
        Invoke(half ? "Math.f16round" : "Math.fround", IrType.Number, [value], f =>
        {
            var x = f.Parameter("x", IrType.Number);
            var mag = f.Local("magnitude", IrType.Number);
            var step = f.Local("quantum", IrType.Number);
            var integer = f.Local("integer", IrType.Number);
            var frac = f.Local("fraction", IrType.Number);
            var limit = Num(half ? 2048 : 16777216);
            return [
                If(Or(Not(IsFinite(Get(x))), Eq(Get(x), Num(0))), Return(Get(x))),
                Set(mag, Abs(Get(x))),
                If(Ge(Get(mag), Num(half ? 65520 : 3.4028235677973366e38)),
                    Return(Cond(Lt(Get(x), Num(0)), Num(double.NegativeInfinity), Num(double.PositiveInfinity)))),
                Set(step, Num(half ? 5.9604644775390625e-8 : 1.401298464324817e-45)),
                While(Ge(Get(mag), Mul(Get(step), limit)), Set(step, Mul(Get(step), Num(2)))),
                Set(mag, Div(Get(mag), Get(step))), Set(integer, Floor(Get(mag))), Set(frac, Sub(Get(mag), Get(integer))),
                If(Or(Gt(Get(frac), Num(0.5)), And(Eq(Get(frac), Num(0.5)), Ne(Rem(Get(integer), Num(2)), Num(0)))),
                    Set(integer, Add(Get(integer), Num(1)))),
                Set(mag, Mul(Get(integer), Get(step))),
                Return(Cond(Lt(Get(x), Num(0)), Neg(Get(mag)), Get(mag))),
            ];
        });
}
