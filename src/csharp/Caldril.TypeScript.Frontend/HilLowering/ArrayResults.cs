using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Hil;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: TS-ASSIGN-007(19). In rows.map(() => []) the inner
    // literal must be writable at the type of a row. The arrow
    // creates a separate array on every call.
    private readonly Dictionary<Function, TypeRef> emptyRows = [];

    // spec: TS-PATTERN-005(2). An erased row may still have
    // heterogeneous slots. A pattern checks each item separately.
    private readonly HashSet<Op> rowReads = [];

    private void PlanRowRead(Function scope, Op op)
    {
        if (op.Result is not { } row || StepsOf(scope).Where(s => s.Uses.Contains(row)).ToArray() is not
            [{ Target: Target.Library library, Operands: [var source],
               Parts: [{ Value: Operand.Code { Function: var callback } }, ..] } use] || source != row) return;
        var slot = library.Name switch
        {
            "Array.map" or "ReadonlyArray.map" => 0,
            "Array.reduce" or "ReadonlyArray.reduce" when use.Parts.Count == 2 => 1,
            _ => -1,
        };
        if (slot < 0 || callback.Parameters.Count <= slot || callback.Parameters.Count >= slot + 3 ||
            callback.Parameters.Any(p => p.IsRest)) return;
        var parameter = callback.Parameters[slot];
        if (parameter.IsCaptured || parameter.Changes || Defaults(parameter) ||
            StepsOf(callback).Where(step => step.Uses.Contains(new Operand.Named(parameter))).ToArray()
                is not [{ Kind: OpKind.Items }]) return;
        checkedInputs.Add(parameter);
        rowReads.Add(op);
    }

    private void PlanRows(Function scope, Op op)
    {
        if (op.Parts is [{ Value: Operand.Code { Function: { Kind: FunctionKind.Arrow, IsAsync: false,
                Body: [{ Kind: OpKind.Array, Parts.Count: 0, Result: { } row },
                    { Kind: OpKind.Return, Operands: [var returned] }] } make } }] &&
            row == returned && row.Type.Shape?.Value.Arms.ToArray() is [var type] && IsEmpty(type) &&
            StepsOf(scope).Where(s => s.Uses.Contains(op.Result!)).ToArray() is
                [{ Kind: OpKind.Store, Variable: { } rows }] &&
            rows.Type.Shape?.Value.Arms.ToArray() is [Caldril.Shapes.Sequence outer] &&
            outer.Item.Arms.ToArray() is [Caldril.Shapes.Sequence])
            emptyRows[make] = rows.Type;
    }

    private sealed partial class FunctionLowering
    {
        // spec: TS-ASSIGN-007(19). The callback never sees the new
        // array. Convert each returned item to its sole destination
        // when it is added, before there can be another alias.
        private IrType? MapDestination(Op op, IrType inferred)
        {
            var mapped = op.Result!;
            if (op.Parts is [{ Value: Operand.Code code }] && owner.emptyRows.TryGetValue(code.Function, out var rows))
                return TypeOf(rows);
            if (owner.StepsOf(function).Where(s => s.Uses.Contains(mapped)).ToArray() is not [var use])
                return null;
            // spec: TS-ASSIGN-007(19). A const used only for this
            // argument does not introduce a second consumer.
            if (inferred.ElementType().Kind == IrTypeKind.Class &&
                use is { Kind: OpKind.Store, Variable: { Kind: VariableKind.Const, IsCaptured: false } saved } &&
                !IsKept(saved) && !owner.forward.Contains(saved) && saved.Owner == function &&
                SingleArgument(saved) is { IsArray: true, IsNullable: false } list && list.ElementType().IsShape)
            {
                localValues.Add(mapped);
                return list;
            }
            var target = use switch
            {
                { Kind: OpKind.View, Result: { } view } => TypeOf(view.Type),
                { Kind: OpKind.Store, Variable: { } local } => BindingStorage(local),
                { Kind: OpKind.Return } when !function.IsGenerator => Returned,
                { Kind: OpKind.Give } when given.TryPeek(out var join) => join?.Type,
                { Kind: OpKind.Array } when inferred.ElementType().Kind == IrTypeKind.Class => MappedTupleSlot(mapped),
                _ => null
            };
            if (target is not { IsArray: true, IsNullable: false } array || array == inferred) return null;
            var item = array.ElementType();
            // spec: CMP-HIL-009(3). map writes each result into a fresh destination slot.
            return item.Kind == IrTypeKind.Object || item.IsShape && inferred.ElementType().Kind is IrTypeKind.Class or IrTypeKind.Shape
                ? array : null;
        }

        private IrType? SingleArgument(Variable binding)
        {
            var value = new Operand.Named(binding);
            if (owner.StepsOf(function).Where(s => s.Uses.Contains(value) ||
                s.Kind == OpKind.Load && s.Variable == binding).ToArray() is not
                [{ Target: Target.One { Function: var called } } use] ||
                use.Uses.Count(v => v == value) != 1 || use.Parts.Any(p => p.Kind != PartKind.Item)) return null;
            for (var i = 0; i < use.Parts.Count && i < called.Parameters.Count; i++)
            {
                if (called.Parameters[i].IsRest) break;
                if (use.Parts[i].Value == value) return owner.Parameter(called.Parameters[i]);
            }
            return null;
        }

        // spec: TS-PATTERN-005(2). The tuple erases each slot to a
        // value. Its array must already have the promised member type
        // when a caller unpacks that slot.
        private IrType? MappedTupleSlot(Operand.Temp mapped)
        {
            if (owner.StepsOf(function).Where(s => s.Uses.Contains(mapped)).ToArray() is not
                    [{ Kind: OpKind.Array, Result: { } tuple } literal] ||
                literal.Parts.Any(p => p.Kind != PartKind.Item) ||
                literal.Parts.Count(p => p.Value == mapped) != 1 ||
                owner.StepsOf(function).Where(s => s.Uses.Contains(tuple)).ToArray() is not [{ Kind: OpKind.Return }])
                return null;
            var result = function.Result.Shape?.Value;
            if (Async && result?.Arms.ToArray() is [HilShapes.Builtin { Name: "Promise", Arguments: [var item] }])
                result = item;
            if (HilShapes.FixedTuple(result) is not { } slots || slots.Length != literal.Parts.Count)
                return null;
            for (var i = 0; i < slots.Length; i++)
                if (literal.Parts[i].Value == mapped && owner.TypeOf(slots[i]) is { IsArray: true, IsNullable: false } array &&
                    array.ElementType().IsShape) return array;
            return null;
        }
    }
}
