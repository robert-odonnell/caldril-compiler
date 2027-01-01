using System.Globalization;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using Caldril.Rmod;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private readonly Dictionary<int, int> smallIntegers = [];

    // spec: INTRINSIC-011(2). These literals are exact in binary64.
    // A bigint is immutable. Keep the common small constants with
    // the module, so a loop need not allocate them on every turn.
    private IrExpression BigLiteral(string digits)
    {
        var text = digits[..^1].Replace("_", "", StringComparison.Ordinal);
        if (!ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ||
            value > 9_007_199_254_740_991)
            return RuntimeCall("bigint.ts", "parse", IrType.BigInt, [Text(text)]);
        var number = new IrExpression.Narrow(Intrinsic(IntrinsicId.BigIntFromF64, IrType.BigInt.OrNull(), Num(value)), IrType.BigInt);
        if (value > 16) return number;
        if (!smallIntegers.TryGetValue((int)value, out var slot))
            smallIntegers.Add((int)value, slot = InitialField("<>big" + value.ToString(CultureInfo.InvariantCulture), number));
        return new IrExpression.GetField(State, slot, IrType.BigInt);
    }

    private sealed partial class FunctionLowering
    {
        // spec: INTRINSIC-011(2)
        // Keep arbitrary precision throughout. Only an explicit Number requests rounding.
        private IrExpression Big(string name, params IrExpression[] args) =>
            owner.RuntimeCall("bigint.ts", name, IrType.BigInt, [.. args]);

        private IrExpression OpenNumber(IrExpression arg) =>
            Cond(Missing(arg), Num(double.NaN), Cond(Null(arg), Num(0),
            Cond(Is(arg, IrTypeOfKind.Number), new IrExpression.Narrow(arg, IrType.Number),
            Cond(Is(arg, IrTypeOfKind.Boolean), Cond(new IrExpression.Narrow(arg, IrType.Boolean), Num(1), Num(0)),
            Cond(Is(arg, IrTypeOfKind.BigInt), Intrinsic(IntrinsicId.BigIntToF64, IrType.Number, new IrExpression.Narrow(arg, IrType.BigInt)),
                owner.library.ParseFloat(new IrExpression.Narrow(arg, IrType.String), true))))));

        private IrExpression BigMethod(Op op, string name, IrExpression[] args)
        {
            if (name == "BigInt" && args is [var arg])
            {
                if (arg.Type == IrType.BigInt) return arg;
                if (arg.Type.Kind == IrTypeKind.Object) return OpenBig(arg);
                if (arg.Type == IrType.Boolean) return Big("fromNumber", Cond(arg, Num(1), Num(0)));
                if (arg.Type == IrType.Number)
                {
                    RangeError(Not(owner.library.IsInteger(arg)), "Invalid integer");
                    return Big("fromNumber", arg);
                }
                if (arg.Type == IrType.String) return Big("fromText", arg);
            }
            if (name is "BigInt.asUintN" or "BigInt.asIntN" && args is [var bits, var value] && bits.Type == IrType.Number)
                // spec: INTRINSIC-011(2). Convert the width with ToIndex first.
                return Big("narrow", ToIndex(bits), Fit(value, IrType.BigInt),
                    name == "BigInt.asIntN" ? True : False);
            if (name is "BigInt.toString" or "BigInt.valueOf")
            {
                var number = Fit(Receiver(op.Operands[0]), IrType.BigInt);
                if (name == "BigInt.valueOf") return number;
                var radix = args.Length == 0 ? Num(10) : Cond(Missing(args[0]), Num(10), Trunc(Fit(args[0], IrType.Number)));
                RangeError(Not(And(Ge(radix, Num(2)), Le(radix, Num(36)))), "Invalid radix");
                return owner.RuntimeCall("bigint.ts", "format", IrType.String, [number, radix]);
            }
            throw new NotYetException(name + " with these arguments");
        }

        private IrExpression BigBinary(string op, IrExpression left, IrExpression right)
        {
            if (op is "<" or "<=" or ">" or ">=")
            {
                var reverse = left.Type == IrType.Number;
                var (big, other) = reverse ? (right, left) : (left, right);
                var compare = other.Type == IrType.BigInt ? IntrinsicId.BigIntCompare : IntrinsicId.BigIntCompareNumber;
                if (compare == IntrinsicId.BigIntCompare)
                {
                    var exact = new IrExpression.Int32ToNumber(Intrinsic(compare, IrType.Int32, big, other));
                    return op switch
                    {
                        "<" => Lt(exact, Num(0)), "<=" => Le(exact, Num(0)),
                        ">" => Gt(exact, Num(0)), _ => Ge(exact, Num(0)),
                    };
                }
                var order = Local("order", IrType.Number);
                body.Add(Set(order, new IrExpression.Int32ToNumber(Intrinsic(compare, IrType.Int32, big, other))));
                var sign = reverse ? Neg(Get(order)) : Get(order);
                return And(Ne(Get(order), Num(2)), op switch
                {
                    "<" => Lt(sign, Num(0)), "<=" => Le(sign, Num(0)),
                    ">" => Gt(sign, Num(0)), _ => Ge(sign, Num(0)),
                });
            }
            if (left.Type != right.Type) throw new NotYetException("mixed bigint arithmetic");
            var code = op switch
            {
                "+" => 0, "-" => 1, "*" => 2, "/" => 3, "%" => 4, "**" => 5,
                "&" => 6, "|" => 7, "^" => 8, "<<" => 9, ">>" => 10,
                _ => throw new NotYetException("bigint " + op),
            };
            // spec: INTRINSIC-011(2). Keep both operands for the
            // exceptional path, including the original error message.
            // Neither operand can suspend here. The scratch values
            // belong to this expression, even in a generator.
            var enclosing = body;
            body = [];
            var a = Local("left", IrType.BigInt);
            var b = Local("right", IrType.BigInt);
            body.Add(Set(a, left));
            body.Add(Set(b, right));
            // spec: TS-BIGINT-001(2). The intrinsic checks result
            // width. A large shift count need not imply a large result.
            var result = Local("result", IrType.BigInt.OrNull());
            body.Add(Set(result, Intrinsic(IntrinsicId.BigIntBinary, result.Type, Get(a), Get(b), IrScalars.I32(code))));
            var outer = body;
            body = [];
            if (op is "/" or "%" or "**")
            {
                var order = new IrExpression.Int32ToNumber(Intrinsic(IntrinsicId.BigIntCompareNumber, IrType.Int32, Get(b), Num(0)));
                if (op == "**") RangeError(Lt(order, Num(0)), "A bigint exponent must not be negative.");
                else RangeError(Eq(order, Num(0)), "Division by zero.");
            }
            body.Add(Set(result, new IrExpression.Inject(Big("binary", Get(a), Get(b), Num(code)), result.Type)));
            outer.Add(new IrStatement.If(new IrExpression.IsNull(Get(result)), [.. body], []));
            body = enclosing;
            return new IrExpression.Sequence([.. outer], new IrExpression.Narrow(Get(result), IrType.BigInt));
        }

        private static IrExpression BigTruth(IrExpression value) =>
            Ne(new IrExpression.Int32ToNumber(Intrinsic(IntrinsicId.BigIntCompareNumber, IrType.Int32, value, Num(0))), Num(0));

        private static IrExpression BigText(IrExpression value, bool console) =>
            console ? Concat(RuntimeLibrary.TextOf(value), Text("n")) : RuntimeLibrary.TextOf(value);
    }
}
