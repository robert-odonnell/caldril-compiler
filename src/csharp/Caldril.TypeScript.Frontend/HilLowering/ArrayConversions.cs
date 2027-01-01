using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using Caldril.Rmod;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: TS-ARRAY-015(3). Match arrays have extra properties. Only
        // expose their backing array for reads that cannot observe identity.
        internal bool ReadsItems(Operand source) => owner.Consumers(function, source)
            .All(op => ReadsEntries(op, source) || op.Operands is [var receiver, ..] && receiver == source &&
                (op.Kind == OpKind.ReadAt || op.Kind == OpKind.Read && op.Name == "length" || ReadsArrayMethod(op, source) ||
                    op is { Kind: OpKind.Items, Item: { } items } && owner.StepsOf(function)
                        .Where(step => step.Uses.Contains(items)).All(step => step.Kind == OpKind.ReadAt && step.Operands[0] == items)));

        // spec: TS-RECORD-003(3). Each pair is checked by the
        // reader. The new dictionary retains neither input array.
        private static bool ReadsEntries(Op op, Operand source) =>
            op is { Target: Target.Library { Name: "Object.fromEntries" }, Parts: [{ Kind: PartKind.Item, Value: var pairs }] } &&
            pairs == source;

        // spec: TS-ARRAY-015(7). A field going straight to an erased
        // parameter can keep the array supplied by the generic producer.
        // The callee has no element access without a further check.
        private bool ErasedParameter(Operand.Temp source)
        {
            if (owner.Consumers(function, source) is not
                [{ Target: Target.One { Function: var called } } use] ||
                use.Parts.Any(p => p.Kind != PartKind.Item) || use.Uses.Count(v => v == source) != 1) return false;
            for (int i = 0; i < use.Parts.Count && i < called.Parameters.Count; ++i)
            {
                var parameter = called.Parameters[i];
                if (parameter.IsRest) break;
                if (use.Parts[i].Value == source)
                    return (parameter.Type.Shape?.Value == Caldril.Shapes.Ty.Unknown || owner.listReaders.Contains(parameter)) &&
                        owner.Parameter(parameter) == Any;
            }
            return false;
        }

        // spec: TS-ARRAY-015(7). Passing a tested array to an erased
        // constructor slot keeps the actual handle. Its readers choose
        // a view later, and a writer must still prove the exact array.
        // spec: CMP-HIL-010(3)
        private bool ErasedArgument(Operand.Temp source)
        {
            foreach (var use in owner.Consumers(function, source))
            {
                if (ErasedUse(function, use, source)) continue;
                if (use is not { Kind: OpKind.New, Target: Target.OneOf target, Parts: [{ Kind: PartKind.Item } part] } ||
                    part.Value != source || use.Operands.Contains(source) ||
                    !owner.byName.TryGetValue(target.Method, out var type) ||
                    type.Functions.Find(f => f.Kind == FunctionKind.Constructor) is not { Parameters: [{ IsRest: false } parameter] } ||
                    owner.Parameter(parameter) != Any) return false;
            }
            return true;
        }

        private bool ErasedUse(Function scope, Op use, Operand source)
        {
            // spec: TS-ARRAY-015(4). Re-erasing a tested array needs
            // no claim about its slots. Check again at a typed use.
            if (use.Kind == OpKind.Store && use.Variable?.Type.Shape?.Value == Caldril.Shapes.Ty.Unknown ||
                use.Kind == OpKind.Return && scope.Result.Shape?.Value == Caldril.Shapes.Ty.Unknown ||
                use.Kind == OpKind.Array && use.Result?.Type.Shape?.Value.Arms.ToArray() is
                    [Caldril.Shapes.Sequence { Item: var t }] && t == Caldril.Shapes.Ty.Unknown &&
                    use.Parts.Where(p => p.Value == source).All(p => p.Kind == PartKind.Item) ||
                use is { Kind: OpKind.Write, Operands: [var receiver, var stored] } &&
                    stored == source && receiver != source &&
                    receiver.TypeOf.Shape?.Value.Arms.ToArray() is [Caldril.Shapes.View row] &&
                    row.Ordered.Any(m => m.Key.Name == use.Name && m.Type == Caldril.Shapes.Ty.Unknown))
                return true;
            if (use is { Kind: OpKind.Object, Result: { } literal } &&
                literal.Type.Shape?.Value.Arms.ToArray() is [Caldril.Shapes.View { Tail.Kind: Caldril.Shapes.TailKind.Exact } layout] &&
                use.Parts.Where(p => p.Value == source).All(p => p.Kind == PartKind.Member &&
                    layout.Ordered.Any(m => m.Key.Name == p.Name && (m.Type == Caldril.Shapes.Ty.Unknown ||
                        (owner.joinedRecords.Contains(layout) || owner.ItemView(layout)) && OpenArrayField(m))))) return true;
            return false;
        }

        // spec: TS-ARRAY-017(4). A callback may inspect the same
        // array. Follow that parameter just like a direct argument.
        private static bool ReadsArrayMethod(Op op, Operand source, Queue<(Function, Operand)>? readers = null)
        {
            if (op.Target is not Target.Library method || op.Operands is not [var receiver] || receiver != source ||
                op.Parts.Any(part => part.Value == source || part.Kind != PartKind.Item)) return false;
            var name = method.Name;
            if (name.StartsWith("ReadonlyArray.", StringComparison.Ordinal)) name = name[8..];
            if (name is "Array.keys" or "Array.values" or "Array.entries" or "Array.at" or "Array.join" or "Array.includes" or "Array.indexOf" or "Array.lastIndexOf" or
                "Array.slice" or "Array.concat" or "Array.toString" or "Array.with" or "Array.toSpliced" or
                "Array.toReversed" or "Array.toSorted" or "Array.flat") return true;
            var limit = name switch
            {
                "Array.reduce" or "Array.reduceRight" => 4,
                "Array.map" or "Array.flatMap" or "Array.some" or "Array.every" or "Array.forEach" or "Array.filter" or
                    "Array.find" or "Array.findIndex" or "Array.findLast" or "Array.findLastIndex" => 3,
                _ => 0,
            };
            if (limit == 0 || op.Parts is not [{ Value: var callback }, ..]) return false;
            if (callback is not Operand.Code { Function: var called })
                return callback.TypeOf.Shape?.Value.Arms.ToArray() is [Hil.HilShapes.Callable { Rest: false } signature] &&
                    signature.Parameters.Length < limit;
            if (called.Parameters.Any(p => p.IsRest)) return false;
            if (called.Parameters.Count < limit) return true;
            if (readers == null) return false;
            readers.Enqueue((called, new Operand.Named(called.Parameters[limit - 1])));
            return true;
        }

        // spec: CMP-HIL-010(2)
        private IrExpression.Let ArrayItemsView(IrExpression value, IrType place)
        {
            var saved = Local("array", Any);
            var item = Get(saved);
            var match = owner.RegexClass(true);
            var indices = owner.IndicesClass();
            var array = Cond(new IrExpression.HasType(item, match),
                Fit(Texts(new IrExpression.Narrow(item, match)), Any),
                Cond(new IrExpression.HasType(item, indices),
                    Fit(IndexPairs(new IrExpression.Narrow(item, indices)), Any),
                    Cond(Intrinsic(IntrinsicId.IsArray, IrType.Boolean, item), item,
                        new IrExpression.Trap(Any, TrapCode.TypeMismatch, $"{here}: expected an array"))));
            return new IrExpression.Let(saved, Fit(value, Any), new IrExpression.ArrayView(array, place));
        }
    }
}
