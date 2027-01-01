using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private string[][]? sourceOrders;

    // spec: TS-PATTERN-004(4). The producer may be lowered later.
    // Use its written order as a candidate, then check the actual
    // layout at the spread just as for an existing literal.
    private void SourceOrder(Caldril.Shapes.View data, IrField[] wanted)
    {
        sourceOrders ??= AllOps.Where(p => p.Op.Kind == OpKind.Object &&
                p.Op.Parts.All(m => m.Kind == PartKind.Member && m.Name != null))
            .Select(p => p.Op.Parts.Select(m => m.Name!).ToArray()).ToArray();
        foreach (var order in sourceOrders)
        {
            if (order.Length != wanted.Length || !wanted.All(f => order.Contains(f.Name))) continue;
            var members = data.Ordered.ToDictionary(m => m.Key.Name, StringComparer.Ordinal);
            if (order.All(members.ContainsKey))
                Literal(new Caldril.Shapes.View(order.Select(name => members[name]).ToArray()));
            return;
        }
    }

    private sealed partial class FunctionLowering
    {
        // spec: TS-PATTERN-004(4). A view can hide extra keys. Use
        // the actual literal layout, and exclude copies whose order
        // or additional keys are kept in a side table.
        private IrExpression CopyFields(Op op, IrType expected)
        {
            if (op.Kind != OpKind.Object || owner.CopiesSymbols ||
                op.Parts.Any(p => p.Kind is not (PartKind.Member or PartKind.Spread)) ||
                op.Parts.Where(p => p.Kind == PartKind.Spread).ToArray() is not [var spread] ||
                spread.Value is not (Operand.Temp or Operand.Named) ||
                Value(spread.Value) is not IrExpression.Local source || source.Type.IsNullable ||
                source.Type.Kind is not (IrTypeKind.Shape or IrTypeKind.Class or IrTypeKind.Object))
                return CopyKeys(op, expected);

            var outer = body;
            body = [];
            var slow = CopyKeys(op, expected);
            var fallback = body;
            body = outer;
            var destination = CopyDestination(op, expected);
            if (DirectFields(op, slow.Type, source, out var test, destination.IsShape) is { } direct)
            {
                var other = new IrExpression.Sequence([.. fallback], slow);
                if (direct.Type == slow.Type) return Cond(test, direct, other);
                if (destination != expected) localValues.Add(op.Result!);
                return Cond(test, Fit(direct, destination), Fit(other, destination));
            }
            body.AddRange(fallback);
            return slow;
        }

        // spec: TS-ARRAY-018(1). A single push into a structural
        // array needs the element view and never the exact copy type.
        private IrType CopyDestination(Op op, IrType expected)
        {
            if (expected.Kind == IrTypeKind.Class && op.Result is { } result &&
                owner.StepsOf(function).Where(s => s.Uses.Contains(result)).ToArray() is
                    [{ Target: Target.Library { Name: "Array.push" }, Operands: [var array],
                        Parts: [{ Kind: PartKind.Item, Value: var value }] }] &&
                value == result && array != result && array.TypeOf.Shape != null &&
                TypeOf(array.TypeOf) is { IsArray: true } storage && storage.ElementType() is { IsShape: true } item)
                return item;
            return expected;
        }

        private IrExpression.InitializeObject? DirectFields(Op op, IrType result, IrExpression source, out IrExpression test, bool reorder)
        {
            test = False;
            if (result.Kind != IrTypeKind.Class || !owner.classes[result.Index].IsLiteral ||
                owner.literalKeys.ContainsKey(result.Index) || owner.openCopies.Contains(result.Index)) return null;
            var fields = owner.classes[result.Index].Fields;
            var count = fields.Length - (op.Parts.Count - 1);
            var start = op.Parts.TakeWhile(p => p.Kind != PartKind.Spread).Count();
            if (count <= 0 || fields.Any(f => f.AssignedFlag != null || f.Presence != null || f.Name == "__proto__"))
                return null;
            // Inherited members can be last in the declared view but
            // first in the source object. Give a structural result the
            // source's order. Both branches still satisfy the same view.
            var wanted = fields.Skip(start).Take(count).ToArray();
            if (reorder && op.Result!.Type.Shape?.Value.Arms.ToArray() is [Caldril.Shapes.View data])
                owner.SourceOrder(data, wanted);
            foreach (var id in owner.literals.OrderBy(id => owner.classes[id].Fields.SequenceEqual(wanted)).ToArray())
            {
                var from = owner.classes[id].Fields;
                if (from.Length != count || owner.spaceLayouts.ContainsKey(id) || owner.literalKeys.ContainsKey(id) ||
                    from.Any(f => !wanted.Contains(f))) continue;
                var layout = result;
                if (!from.SequenceEqual(wanted))
                {
                    if (!reorder || op.Result!.Type.Shape?.Value.Arms.ToArray() is not [Caldril.Shapes.View view]) continue;
                    var ordered = fields.Take(start).Concat(from).Concat(fields.Skip(start + count)).ToArray();
                    var members = view.Ordered.ToDictionary(m => m.Key.Name, StringComparer.Ordinal);
                    if (ordered.Any(f => !members.ContainsKey(f.Name))) continue;
                    layout = owner.Literal(new Caldril.Shapes.View(ordered.Select(f => members[f.Name]).ToArray()));
                    if (!owner.classes[layout.Index].Fields.SequenceEqual(ordered)) continue;
                }
                var raw = Fit(source, Any);
                var type = IrType.Of(id);
                var target = new IrExpression.Narrow(raw, type);
                if (from.Any(f => MayCall(target, f))) continue;
                List<IrFieldValue> values = [];
                foreach (var part in op.Parts)
                {
                    if (part.Kind == PartKind.Spread)
                    {
                        for (var i = 0; i < count; ++i)
                            values.Add(new(values.Count, new IrExpression.GetField(target, i, from[i].Type)));
                        continue;
                    }
                    var field = fields[values.Count];
                    if (field.Name != part.Name || part.Value is not (Operand.Temp or Operand.Constant))
                        return null;
                    var value = Value(part.Value);
                    if (value.Type != field.Type || part.Value is Operand.Temp && value is not IrExpression.Local) return null;
                    values.Add(new(values.Count, value));
                }
                var order = RuntimeLibrary.WeakEntry(owner.CopyOrders(), Fit(source, IrType.Object));
                test = And(new IrExpression.HasType(raw, type), new IrExpression.IsNull(order));
                return new IrExpression.InitializeObject(layout.Index, [.. values]);
            }
            return null;
        }
    }
}
