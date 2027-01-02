using Caldril.Hil;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilAlternatives
{
    private const Kinds Scalars = Kinds.Boolean | Kinds.Number | Kinds.String;
    private readonly List<Op> looseComparisons = [];
    private static bool Scalar(Kinds kind) => kind is Kinds.Boolean or Kinds.Number or Kinds.String;

    // spec: CMP-HIL-006(24,41). Both operands have already run. Branch only
    // on the saved values. In particular "01" and "1" are unequal as strings
    // while both equal the number 1. Number(null) would also lose a distinction.
    private void LooseComparison(Op op, Operand a, Operand b)
    {
        if (op is not { Name: "==" or "!=", Result: { } result, IsOpen: false }) return;
        if (a.TypeOf.Kinds == Kinds.Array && Scalar(b.TypeOf.Kinds)) a = EmptyText(a);
        if (b.TypeOf.Kinds == Kinds.Array && Scalar(a.TypeOf.Kinds)) b = EmptyText(b);
        var left = a.TypeOf.Kinds;
        var right = b.TypeOf.Kinds;
        var x = left & ~Kinds.Absent;
        var y = right & ~Kinds.Absent;
        if (left == Kinds.None || right == Kinds.None) return;
        bool identity = StrictEquality(x, y) || x == Kinds.Symbol && y == Kinds.Symbol ||
            ((x | y) & ~Kinds.Held) == 0;
        bool cross = (left & Kinds.Null) != 0 && (right & Kinds.Undefined) != 0 ||
            (left & Kinds.Undefined) != 0 && (right & Kinds.Null) != 0;
        if (x == Kinds.None || y == Kinds.None)
            changes.Add(op, Absent(x == Kinds.None ? b : a, result));
        else if (identity && !cross)
            changes.Add(op, [Same(a, b, result)]);
        else if (identity || ((x | y) & ~Scalars) == 0)
            changes.Add(op, TestLeft(result));

        Operand EmptyText(Operand input) => definitions.GetValueOrDefault(input) is
            { Kind: OpKind.Array, Parts: [] } && uses[input].Count == 1 ? Key("") : input;

        Op Same(Operand first, Operand second, Operand.Temp dest) => new(OpKind.Same)
            { Name = op.Name + "=", Operands = [first, second], Result = dest, At = op.At };

        Op[] Absent(Operand value, Operand.Temp dest)
        {
            var test = op.Name == "==" ? dest : Temp(TypeRef.Boolean);
            var absent = new Op(OpKind.Absent) { Operands = [value], Result = test, At = op.At };
            return test == dest ? [absent] : [absent, new(OpKind.Unary)
                { Name = "!", Operands = [test], Result = dest, At = op.At }];
        }

        Op Choose(Operand test, Operand.Temp dest, Op[] yes, Op[] no) => new(OpKind.If)
        {
            Operands = [test], Result = dest, At = op.At,
            Regions = [new("then", [.. yes, Give(yes[^1].Result!, op.At)]),
                new("else", [.. no, Give(no[^1].Result!, op.At)])],
        };

        Op[] TestLeft(Operand.Temp dest)
        {
            if ((left & Kinds.Absent) == 0) return TestRight(dest);
            var test = Temp(TypeRef.Boolean);
            return [new(OpKind.Absent) { Operands = [a], Result = test, At = op.At },
                Choose(test, dest, Absent(b, Temp(TypeRef.Boolean)), TestRight(Temp(TypeRef.Boolean)))];
        }

        Op[] TestRight(Operand.Temp dest)
        {
            if (identity) return [Same(a, b, dest)];
            if ((right & Kinds.Absent) == 0) return Present(dest);
            var test = Temp(TypeRef.Boolean);
            return [new(OpKind.Absent) { Operands = [b], Result = test, At = op.At },
                Choose(test, dest, [Same(a, b, Temp(TypeRef.Boolean))], Present(Temp(TypeRef.Boolean)))];
        }

        Op[] Present(Operand.Temp dest)
        {
            if ((x & y & Kinds.String) == 0) return Numeric(dest);
            var first = Temp(TypeRef.Textual);
            var second = Temp(TypeRef.Textual);
            var match = Temp(TypeRef.Boolean);
            return [new(OpKind.TypeOf) { Operands = [a], Result = first, At = op.At },
                new(OpKind.TypeOf) { Operands = [b], Result = second, At = op.At },
                new(OpKind.Same) { Name = "===", Operands = [first, second], Result = match, At = op.At },
                Choose(match, dest, [Same(a, b, Temp(TypeRef.Boolean))], Numeric(Temp(TypeRef.Boolean)))];
        }

        Op[] Numeric(Operand.Temp dest)
        {
            List<Op> steps = [];
            var first = AsNumber(a);
            var second = AsNumber(b);
            steps.Add(Same(first, second, dest));
            return [.. steps];

            Operand AsNumber(Operand value)
            {
                if (value.TypeOf.Kinds == Kinds.Number) return value;
                var number = Temp(Number);
                steps.Add(Convert("Number", value, number, op.At));
                return number;
            }
        }
    }
}
