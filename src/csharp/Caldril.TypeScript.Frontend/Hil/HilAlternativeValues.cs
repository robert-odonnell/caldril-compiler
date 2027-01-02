using Caldril.Hil;
using Caldril.TypeScript.Frontend.Library;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilAlternatives
{
    // spec: CMP-HIL-006(23,24). Use the actual value before an 'any'
    // annotation only for a single local initialization. No call, mutable
    // binding, narrowing or asserted type supplies evidence here.
    private Operand Initial(Operand value) =>
        value is Operand.Named name && Private(name.Variable) && definitions.GetValueOrDefault(value) is
            { Kind: OpKind.Store, Operands: [Operand.Constant input], Relies: Relies.None, Detail: null }
            ? input : value;

    private void TryValue(Op op)
    {
        switch (op)
        {
            case { Kind: OpKind.New, Target: Target.Library { Name: "SharedArrayBuffer" }, Result: { } buffer,
                Relies: Relies.FixedGlobal, Parts: [{ Kind: PartKind.Item } size] }
                when Natural(size.Value, out _) && Bans.Refusals(op, level).Any() &&
                    uses.GetValueOrDefault(buffer) is [{ Kind: OpKind.Read, Name: "byteLength", Detail: null,
                        Relies: Relies.PlainMember, IsOpen: false } length]:
                // Only the byte length of this fresh fixed-size buffer is
                // observed. No identity or backing storage can escape.
                var ordinary = new Operand.Temp(buffer.Id, new("ArrayBuffer", Kinds.Object)
                    { Shape = new(() => new HilShapes.Builtin("ArrayBuffer", [])) });
                changes.Add(op, [new(OpKind.New) { Target = new Target.Library("ArrayBuffer"), Result = ordinary,
                    Parts = op.Parts, Relies = Relies.FixedGlobal, At = op.At }]);
                changes.Add(length, [new(OpKind.Read) { Name = length.Name, Result = length.Result, Operands = [ordinary],
                    Relies = length.Relies, At = length.At }]);
                break;

            case { Kind: OpKind.Call, Target: Target.Library { Name: "Atomics.load" }, Relies: Relies.FixedGlobal,
                    Parts: [{ Kind: PartKind.Item, Value: Operand.Temp view }, { Kind: PartKind.Item } position] }
                when Bans.Refusals(op, level).Any() && Direct(op) && uses[view].Count == 1 &&
                    definitions.GetValueOrDefault(view) is { Kind: OpKind.New, Target: Target.Library array,
                        Parts: [{ Kind: PartKind.Item } capacity], Relies: Relies.FixedGlobal } &&
                    Enum.TryParse<ByteViewKind>(array.Name, out var kind) && kind.IsTypedArray() &&
                    kind is not (ByteViewKind.Float32Array or ByteViewKind.Float64Array or ByteViewKind.Uint8ClampedArray) &&
                    Natural(capacity.Value, out var count) && Natural(position.Value, out var index) && index < count:
                // The constructor took a length, never a shared buffer. An
                // out-of-bounds atomic load throws, so require a proven hit.
                if (op.Held != null) changes.Add(definitions[op.Held], []);
                changes.Add(op, [new(OpKind.ReadAt) { Operands = [view, position.Value], Result = op.Result, At = op.At }]);
                break;

            case { Kind: OpKind.ReadAt, Operands: [var receiver, var key], Result.Type.Kinds: Kinds.Number,
                    Detail: null, IsOpen: false, Held: null, From: null }
                when (op.Relies & ~(Relies.InRange | Relies.KeyPresent | Relies.PlainMember)) == 0 &&
                    (op.Relies.HasFlag(Relies.InRange) && receiver.TypeOf.Only(Kinds.Array) && key.TypeOf.Only(Kinds.Number) ||
                     op.Relies.HasFlag(Relies.KeyPresent) && KnownKeys(key) is { } names && names.All(OwnName)) &&
                    Bans.Refusals(op, level).Any() && NumericUse(op.Result):
                var maybe = Temp(Optional(Number));
                var absent = Temp(TypeRef.Boolean);
                var nan = Temp(Number);
                changes.Add(op, [
                    new(OpKind.ReadAt) { Operands = op.Operands, Detail = HilBuilder.OrAbsent,
                        Relies = op.Relies & Relies.PlainMember, Result = maybe, At = op.At },
                    new(OpKind.Missing) { Operands = [maybe], Result = absent, At = op.At },
                    new(OpKind.If) { Operands = [absent], Result = op.Result, At = op.At, Regions = [
                        new("then", [new(OpKind.Global) { Name = "NaN", Relies = Relies.FixedGlobal, Result = nan, At = op.At },
                            Give(nan, op.At)]),
                        new("else", [Give(maybe, op.At)])] }]);
                break;

            case { Kind: OpKind.Claim, Relies: Relies.ClaimHolds, Operands: [var input], Result: { } result }
                when Bans.Refusals(op, level).Any(b => b.Name == "a value only said to be something simple") &&
                     Initial(input) is Operand.Constant constant:
                Dictionary<Op, Op[]> proposed = new() { [op] = [] };
                if (Observe(result, constant, proposed)) Commit(proposed);
                break;

            case { Kind: OpKind.LooselySame or OpKind.Binary, Operands: [var left, var right], Held: null,
                    Relies: Relies.None or Relies.Converts }
                when (op.Kind == OpKind.LooselySame || op.Detail == "converted") && Bans.Refusals(op, level).Any():
                ConvertOperands(op, Initial(left), Initial(right));
                break;
        }
    }

    private static Op Give(Operand input, Place at) => new(OpKind.Give) { Operands = [input], At = at };

    // Undefined becomes NaN precisely at a numeric operation. Do not
    // substitute it if a caller could observe the missing value itself.
    private bool NumericUse(Operand value)
    {
        while (uses.GetValueOrDefault(value) is [var use])
        {
            if (use is { Kind: OpKind.Binary, Detail: "number", IsOpen: false, Relies: Relies.None }) return true;
            if (use is not { Kind: OpKind.Store, Variable: { Kind: VariableKind.Const,
                IsCaptured: false, Changes: false } local, Detail: null, Relies: Relies.None } ||
                exposed.Contains(local)) return false;
            value = new Operand.Named(local);
        }
        return false;
    }

    private static Op Convert(string to, Operand input, Operand.Temp result, Place at) =>
        new(OpKind.Call) { Target = new Target.Library(to), Parts = [new(PartKind.Item, null, input)],
            Result = result, Relies = Relies.FixedGlobal, At = at };

    private void ConvertOperands(Op op, Operand a, Operand b)
    {
        var equality = op.Kind == OpKind.LooselySame;
        List<Op> steps = [];
        var left = a.TypeOf.Kinds;
        var right = b.TypeOf.Kinds;
        if (equality && !StrictEquality(left, right))
        {
            if (left == Kinds.Array && Scalar(right)) a = EmptyText(a);
            if (right == Kinds.Array && Scalar(left)) b = EmptyText(b);
            left = a.TypeOf.Kinds;
            right = b.TypeOf.Kinds;
            if (left is Kinds.Null or Kinds.Undefined || right is Kinds.Null or Kinds.Undefined)
            {
                // Neither null nor undefined loosely equals a scalar.
                if (left is Kinds.Null or Kinds.Undefined && right is Kinds.Null or Kinds.Undefined)
                    a = b = Operand.Undefined;
                else if (!Scalar(left) && !Scalar(right)) return;
            }
            else if (!Scalar(left) || !Scalar(right)) return;
            else if (left != right)
            {
                a = AsNumber(a);
                b = AsNumber(b);
            }
        }
        if (!equality)
        {
            if (op.Name == "+" || left == Kinds.String && right == Kinds.String &&
                op.Name is ">" or ">=" or "<" or "<=") return;
            if (!Numeric(a) || !Numeric(b)) return;
            a = AsNumber(a);
            b = AsNumber(b);
        }
        steps.Add(new(equality ? OpKind.Same : OpKind.Binary) { Name = equality ? op.Name + "=" : op.Name,
            Detail = equality ? null : "number", Operands = [a, b], Result = op.Result, At = op.At });
        changes.Add(op, [.. steps]);

        static bool Scalar(Kinds kind) => kind is Kinds.Boolean or Kinds.Number or Kinds.String;
        Operand EmptyText(Operand input) => definitions.GetValueOrDefault(input) is
            { Kind: OpKind.Array, Parts: [] } && uses[input].Count == 1 ? Key("") : input;

        bool Numeric(Operand input)
        {
            if (Scalar(input.TypeOf.Kinds)) return true;
            if (input is Operand.Named { Variable: { Kind: VariableKind.Const, Changes: false } local } &&
                !exposed.Contains(local) && uses[input].Count == 1 &&
                definitions.GetValueOrDefault(input) is { Kind: OpKind.Store, Operands: [var made] }) input = made;
            return definitions.GetValueOrDefault(input) is { Kind: OpKind.New, Target: Target.Library { Name: "Date" } }
                && uses[input].Count == 1;
        }

        Operand AsNumber(Operand value)
        {
            if (value.TypeOf.Kinds == Kinds.Number) return value;
            var number = Temp(Number);
            steps.Add(Scalar(value.TypeOf.Kinds) ? Convert("Number", value, number, op.At) :
                new(OpKind.Call) { Name = "getTime", Target = new Target.Library("Date.getTime"),
                    Operands = [value], Result = number, Relies = Relies.DeclaredMember, At = op.At });
            return number;
        }
    }
}
