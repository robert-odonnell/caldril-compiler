using Caldril.Backend.Ir;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Runtime;

public sealed partial class RuntimeLibrary
{
    // @caldril-difference TSD-045. Only defined elements reach the comparator.
    // spec: INTRINSIC-013(5). A comparison can observe the
    // order of calls, throw, or change the original array. Work on a
    // snapshot until all the comparisons have finished.
    public IrExpression SortWithComparator(IrExpression array, Callback compare, bool copy = false)
    {
        var type = RequireArray(array.Type);
        var key = Name(copy ? "Array.toSorted" : "Array.sort", type, compare.Function.Type);
        return Invoke(key, type, [array, compare.Function], f =>
        {
            var input = f.Parameter("source", type);
            var source = Get(input);
            var callback = Get(f.Parameter("compare", compare.Function.Type));
            var values = f.Local("values", type);
            var i = f.Local("index", IrType.Number);
            var items = Get(values);
            var item = IrCode.At(items, Get(i));
            IrStatement[] sort =
            [
                // spec: TS-ARRAY-018(2). A writable copy of a read view
                // needs its own slots before the merge can reorder them.
                Set(values, copy ? WholeCopy(input) : new IrExpression.ArraySlice(source, Num(0), Length(source))),
                Do(Merge(items, new IrExpression.ArraySlice(items, Num(0), Length(items)), callback, Num(0), Length(items))),
            ];
            if (copy) return [.. sort, Return(items)];
            return [.. sort, Set(i, Num(0)),
                While(Lt(Get(i), Length(items)),
                    IfElse(Lt(Get(i), Length(source)), [Store(source, Get(i), item)],
                        [Do(new IrExpression.ArrayAppend(source, ArrayOf(type.ElementType(), item)))]),
                    Set(i, Add(Get(i), Num(1)))),
                Return(source)];
        });

        // Visit the left half first, then the right, as in the interpreter.
        // Both halves share one scratch array. A tie keeps the earlier item.
        IrExpression Merge(params IrExpression[] args) => Invoke(key + ".merge", IrType.Void, args, f =>
        {
            var values = Get(f.Parameter("values", type));
            var scratch = Get(f.Parameter("scratch", type));
            var callback = f.Parameter("compare", compare.Function.Type);
            var start = Get(f.Parameter("start", IrType.Number));
            var end = Get(f.Parameter("end", IrType.Number));
            var mid = f.Local("middle", IrType.Number);
            var left = f.Local("left", IrType.Number);
            var right = f.Local("right", IrType.Number);
            var i = f.Local("index", IrType.Number);
            var a = IrCode.At(values, Get(left));
            var b = IrCode.At(values, Get(right));
            IrExpression after = Gt(CallBack(callback, compare, a, b), Num(0));
            if (type.ElementType().IsNullable)
                after = And(Not(new IrExpression.IsAbsence(b, IrAbsence.Undefined)),
                    Or(new IrExpression.IsAbsence(a, IrAbsence.Undefined), after));
            static IrStatement Next(IrLocal at) => Set(at, Add(Get(at), Num(1)));
            return [
                If(Lt(Sub(end, start), Num(2)), new IrStatement.Return(null)),
                Set(mid, Add(start, Trunc(Div(Sub(end, start), Num(2))))),
                Do(Merge(values, scratch, Get(callback), start, Get(mid))),
                Do(Merge(values, scratch, Get(callback), Get(mid), end)),
                Set(left, start), Set(right, Get(mid)), Set(i, start),
                While(Lt(Get(i), end),
                    IfElse(Or(Eq(Get(left), Get(mid)), And(Lt(Get(right), end), after)),
                        [Store(scratch, Get(i), b), Next(right)], [Store(scratch, Get(i), a), Next(left)]),
                    Next(i)),
                Set(i, start),
                While(Lt(Get(i), end), Store(values, Get(i), IrCode.At(scratch, Get(i))), Next(i)),
                new IrStatement.Return(null)];
        });
    }
}
