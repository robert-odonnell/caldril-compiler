using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: TS-PATTERN-012(14), TS-PATTERN-012(23)
        // A spread contributes its actual number of arguments. Missing
        // positions start as undefined and the rest array belongs to the call.
        private IrExpression? SpreadArguments(Op op) => op.Parts.Any(p => p.Kind == PartKind.Spread)
            ? Gather(op, IrType.ArrayOf(Any)) : null;

        // spec: TS-PATTERN-012(14). A library entry with fixed inputs
        // can use a spread once its length and each position are checked.
        // spec: CMP-HIL-012(7)
        private IrExpression[] FixedArguments(Op op)
        {
            List<IrExpression> args = [];
            foreach (var part in op.Parts)
            {
                if (part.Kind == PartKind.Item) { args.Add(Value(part.Value)); continue; }
                if (part is not { Kind: PartKind.Spread, Positions: { } positions })
                    throw new NotYetException("a variable spread at a fixed call");
                var source = Value(part.Value);
                if (!source.Type.IsArray) source = Collect(source, IrType.ArrayOf(Any));
                var list = Local("spread", source.Type);
                body.Add(Set(list, source));
                body.Add(IrCode.If(Ne(Length(Get(list)), Num(positions.Count)),
                    new IrStatement.Trap(TrapCode.TypeMismatch, $"{here}: SameLength for spread")));
                for (var i = 0; i < positions.Count; ++i)
                    args.Add(Fit(At(Get(list), Num(i)), TypeOf(positions[i])));
            }
            return [.. args];
        }

        private static IrExpression Supplied(IrExpression pack, int i) =>
            Cond(Lt(Num(i), Length(pack)), At(pack, Num(i)), new IrExpression.Null(Any));

        // spec: CMP-HIL-012(6)
        private IrExpression[] Unpack(IrExpression pack, IReadOnlyList<IrType> parameters, bool rest, Func<int, bool>? readsOnly = null)
        {
            var count = parameters.Count - (rest ? 1 : 0);
            List<IrExpression> args = [];
            for (int i = 0; i < count; ++i)
                args.Add(Fit(Supplied(pack, i), parameters[i], parameters[i].IsArray && readsOnly?.Invoke(i) == true));
            if (rest)
            {
                var array = parameters[^1].NonNull();
                if (!array.IsArray) throw new NotYetException("a rest parameter without an array type");
                args.Add(Collect(count == 0 ? pack : owner.library.ArraySlice(pack, Num(count), Length(pack)), array,
                    array.ElementType().IsArray && readsOnly?.Invoke(count) == true));
            }
            return [.. args];
        }

        private IrExpression SpreadApply(IrExpression callee, IrExpression pack)
        {
            if (callee.Type.Kind != IrTypeKind.Function || callee.Type.IsNullable)
                throw new NotYetException("a spread without a function signature");
            var signature = owner.signatures[callee.Type.Index];
            return Apply(callee, Unpack(pack, signature.Parameters, owner.rest.Contains(callee.Type.Index)), spread: pack);
        }

        // spec: TS-ARRAY-003(14)
        // Omission of deleteCount removes the suffix. Explicit undefined
        // is zero. A call with no arguments removes nothing.
        private IrExpression SpreadSplice(Op op, IrExpression list, bool copy)
        {
            var items = Gather(op, IrType.ArrayOf(Any));
            var start = Supplied(items, 0);
            var count = Supplied(items, 1);
            var amount = Cond(Eq(Length(items), Num(1)), Length(list), Cond(Missing(count), Num(0), Fit(count, IrType.Number)));
            var tail = owner.library.ArraySlice(items, Num(2), Length(items));
            var position = Cond(Missing(start), Num(0), Fit(start, IrType.Number));
            var result = owner.library.ArraySplice(list, position, amount, Collect(tail, list.Type), copy);
            return copy ? result : MoveHoles("splice", list, result, position);
        }

        // spec: TS-LIBRARY-011(23)
        // Join the actual arguments. An empty spread contributes no space.
        private IrExpression SpreadLine(Op op)
        {
            var parts = Local("line", IrType.ArrayOf(IrType.String));
            body.Add(Set(parts, ArrayOf(IrType.String)));
            foreach (var part in op.Parts)
            {
                if (part.Kind == PartKind.Item)
                {
                    body.Add(Do(new IrExpression.ArrayAppend(Get(parts), ArrayOf(IrType.String, ShowArgument(part.Value)))));
                    continue;
                }
                var items = Value(part.Value);
                // spec: TS-LIBRARY-011(23). Spread the iterable into
                // arguments before displaying the individual values.
                if (!items.Type.IsArray) items = Collect(items, IrType.ArrayOf(Any));
                var at = Local("index", IrType.Number);
                body.Add(Set(at, Num(0)));
                var outer = body;
                body = [];
                var item = At(items, Get(at));
                var text = item.Type.Kind == IrTypeKind.Object ? ShowOpen(item, 0) :
                    item.Type.IsArray || item.Type.Kind == IrTypeKind.Class ? Display(item, 0) : ExplicitText(item, true);
                body.Add(Do(new IrExpression.ArrayAppend(Get(parts), ArrayOf(IrType.String, text))));
                outer.Add(new IrStatement.Loop(Lt(Get(at), Length(items)), [.. body], [Set(at, Add(Get(at), Num(1)))]));
                body = outer;
            }
            return owner.library.ArrayJoin(Get(parts), Text(" "));
        }

        // spec: TS-TEXT-005(2)
        private IrExpression SpreadPoints(Op op, bool units)
        {
            var items = Gather(op, IrType.ArrayOf(IrType.Number));
            var result = Local("text", IrType.String);
            var index = Local("offset", IrType.Number);
            body.Add(Set(result, Text("")));
            body.Add(Set(index, Num(0)));
            var outer = body;
            body = [];
            var n = At(items, Get(index));
            if (!units) RangeError(Not(And(And(Ge(n, Num(0)), Le(n, Num(0x10ffff))), Eq(n, Trunc(n)))), "Invalid code point");
            var next = units ? owner.library.UnitFromCharCode(n) : owner.library.UnitFromCodePoint(n);
            body.Add(Set(result, Concat(Get(result), next)));
            body.Add(Set(index, Add(Get(index), Num(1))));
            outer.Add(new IrStatement.Loop(Lt(Get(index), Length(items)), [.. body], []));
            body = outer;
            return Get(result);
        }
    }
}
