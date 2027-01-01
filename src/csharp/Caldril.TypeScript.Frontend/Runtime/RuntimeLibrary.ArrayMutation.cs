using Caldril.Backend.Ir;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Runtime;

public sealed partial class RuntimeLibrary
{
    private IrStatement[] CopyReceiver(IrLocal array, bool copy) => copy ? [Set(array, WholeCopy(array))] : [];

    // The receiver may be an array of a narrower element type, read at this one, whose slice would be one too.
    private IrExpression WholeCopy(IrLocal array, IrType? destination = null, Func<IrExpression, IrExpression>? store = null) =>
        store is not null ? ArraySlice(Get(array), Num(0), Length(Get(array)), destination, store) : array.Type.ElementType() is { IsReference: true } or { IsTypeParameter: true }
        ? ArrayWideCopy(Get(array)) : new IrExpression.ArraySlice(Get(array), Num(0), Length(Get(array)));

    public IrExpression ArrayReverse(IrExpression array, bool copy = false) =>
        Invoke(Name(copy ? "Array.toReversed" : "Array.reverse", array.Type), array.Type, [array], f =>
        {
            var a = f.Parameter("array", array.Type);
            var left = f.Local("left", IrType.Number);
            var right = f.Local("right", IrType.Number);
            var saved = f.Local("saved", array.Type.ElementType());
            return [
                .. CopyReceiver(a, copy),
                Set(left, Num(0)), Set(right, Sub(Length(Get(a)), Num(1))),
                While(Lt(Get(left), Get(right)),
                    Set(saved, IrCode.At(Get(a), Get(left))),
                    Store(Get(a), Get(left), IrCode.At(Get(a), Get(right))),
                    Store(Get(a), Get(right), Get(saved)),
                    Set(left, Add(Get(left), Num(1))), Set(right, Sub(Get(right), Num(1)))),
                Return(Get(a)),
            ];
        });

    // a.with(i, v). An index outside the array traps, as a[i] does: @caldril-difference TSD-046
    public IrExpression ArrayWith(IrExpression array, IrExpression index, IrExpression replacement,
        IrType? destination = null, Func<IrExpression, IrExpression>? store = null) =>
        Invoke(Name("Array.with", array.Type, destination ?? array.Type), destination ?? array.Type, [array, index, replacement], f =>
        {
            var a = f.Parameter("array", array.Type);
            var i = f.Parameter("index", IrType.Number);
            var value = f.Parameter("value", replacement.Type);
            var result = f.Local("result", destination ?? array.Type);
            return [Set(result, WholeCopy(a, destination, store)),
                If(Lt(Get(i), Num(0)), Set(i, Add(Get(i), Length(Get(result))))),
                Store(Get(result), Get(i), Get(value)), Return(Get(result))];
        });

    public IrExpression ArrayCopyWithin(IrExpression array, IrExpression target, IrExpression start, IrExpression end) =>
        Invoke(Name("Array.copyWithin", array.Type), array.Type, [array, target, start, end], f =>
        {
            var a = f.Parameter("array", array.Type);
            var to = f.Parameter("target", IrType.Number);
            var from = f.Parameter("start", IrType.Number);
            var stop = f.Parameter("end", IrType.Number);
            var n = f.Local("length", IrType.Number);
            var step = f.Local("step", IrType.Number);
            var count = f.Local("count", IrType.Number);
            return [
                Set(n, Length(Get(a))), .. Clamp(to, n), .. Clamp(from, n), .. Clamp(stop, n),
                Set(count, Sub(Get(stop), Get(from))),
                If(Gt(Get(count), Sub(Get(n), Get(to))), Set(count, Sub(Get(n), Get(to)))),
                Set(step, Num(1)),
                If(Gt(Get(to), Get(from)), Set(step, Num(-1)),
                    Set(to, Add(Get(to), Sub(Get(count), Num(1)))), Set(from, Add(Get(from), Sub(Get(count), Num(1))))),
                While(Gt(Get(count), Num(0)), Store(Get(a), Get(to), IrCode.At(Get(a), Get(from))),
                    Set(from, Add(Get(from), Get(step))), Set(to, Add(Get(to), Get(step))), Set(count, Sub(Get(count), Num(1)))),
                Return(Get(a)),
            ];
        });

    public IrExpression ArrayFill(IrExpression array, IrExpression value, IrExpression start, IrExpression end) =>
        Invoke(Name("Array.fill", array.Type), array.Type, [array, value, start, end], f =>
        {
            var a = f.Parameter("array", array.Type);
            var item = f.Parameter("value", array.Type.ElementType());
            var i = f.Parameter("start", IrType.Number);
            var stop = f.Parameter("end", IrType.Number);
            var n = f.Local("length", IrType.Number);
            return [
                Set(n, Length(Get(a))), .. Clamp(i, n), .. Clamp(stop, n),
                While(Lt(Get(i), Get(stop)), Store(Get(a), Get(i), Get(item)), Set(i, Add(Get(i), Num(1)))),
                Return(Get(a)),
            ];
        });

    public IrExpression ArrayShift(IrExpression array, Presence presence)
    {
        var result = presence.Carrier(array.Type.ElementType());
        return Invoke(Name(presence.Miss == PresenceMiss.Trap ? "Array.shiftPresent" : "Array.shift", array.Type), result, [array], f =>
        {
            var a = f.Parameter("array", array.Type);
            var first = f.Local("first", array.Type.ElementType());
            var i = f.Local("index", IrType.Number);
            return [
                .. MissingWhen(Lt(Length(Get(a)), Num(1)), presence, result),
                Set(first, IrCode.At(Get(a), Num(0))),
                Set(i, Num(1)),
                While(Lt(Get(i), Length(Get(a))), Store(Get(a), Sub(Get(i), Num(1)), IrCode.At(Get(a), Get(i))), Set(i, Add(Get(i), Num(1)))),
                Do(new IrExpression.ArrayTruncate(Get(a), Sub(Get(i), Num(1)))),
                Return(Presence.Found(Get(first), result)),
            ];
        });
    }

    public IrExpression ArrayUnshift(IrExpression array, IrExpression items) =>
        Invoke(Name("Array.unshift", array.Type), IrType.Number, [array, items], f =>
        {
            var a = f.Parameter("array", array.Type);
            var prefix = f.Parameter("items", array.Type);
            return [Do(ArraySplice(Get(a), Num(0), Num(0), Get(prefix))), Return(Length(Get(a)))];
        });

    public IrExpression ArraySplice(IrExpression array, IrExpression start, IrExpression count, IrExpression items, bool copy = false,
        IrType? destination = null, Func<IrExpression, IrExpression>? store = null) =>
        Invoke(Name(copy ? "Array.toSpliced" : "Array.splice", array.Type, destination ?? array.Type),
            destination ?? array.Type, [array, start, count, items], f =>
        {
            var source = f.Parameter("array", array.Type);
            var from = f.Parameter("start", IrType.Number);
            var remove = f.Parameter("remove", IrType.Number);
            var insert = f.Parameter("items", items.Type);
            var a = copy ? f.Local("copy", destination ?? array.Type) : source;
            var n = f.Local("length", IrType.Number);
            var removed = f.Local("removed", destination ?? array.Type);
            var delta = f.Local("delta", IrType.Number);
            var i = f.Local("index", IrType.Number);
            var tail = Add(Get(from), Get(remove));
            return [
                .. copy ? new IrStatement[] { Set(a, WholeCopy(source, destination, store)) } : [],
                Set(n, Length(Get(a))), .. Clamp(from, n),
                Set(remove, ToIntegerOrInfinity(remove)),
                If(Lt(Get(remove), Num(0)), Set(remove, Num(0))),
                If(Gt(Get(remove), Sub(Get(n), Get(from))), Set(remove, Sub(Get(n), Get(from)))),
                Set(removed, copy ? Get(a) : store is null
                    ? new IrExpression.ArraySlice(Get(a), Get(from), Get(remove))
                    : ArraySlice(Get(a), Get(from), tail, destination, store)),
                Set(delta, Sub(Length(Get(insert)), Get(remove))),
                // Grow before moving the suffix. A failed allocation leaves the receiver intact.
                If(Gt(Get(delta), Num(0)),
                    Do(new IrExpression.ArrayAppend(Get(a), new IrExpression.ArraySlice(Get(insert), Num(0), Get(delta)))),
                    Set(i, Get(n)),
                    While(Gt(Get(i), tail), Set(i, Sub(Get(i), Num(1))),
                        Store(Get(a), Add(Get(i), Get(delta)), IrCode.At(Get(a), Get(i))))),
                If(Lt(Get(delta), Num(0)),
                    Set(i, tail),
                    While(Lt(Get(i), Get(n)), Store(Get(a), Add(Get(i), Get(delta)), IrCode.At(Get(a), Get(i))),
                        Set(i, Add(Get(i), Num(1)))),
                    Do(new IrExpression.ArrayTruncate(Get(a), Add(Get(n), Get(delta))))),
                Set(i, Num(0)),
                While(Lt(Get(i), Length(Get(insert))), Store(Get(a), Add(Get(from), Get(i)), IrCode.At(Get(insert), Get(i))),
                    Set(i, Add(Get(i), Num(1)))),
                Return(Get(removed)),
            ];
        });
}
