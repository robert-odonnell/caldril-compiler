using Caldril.Hil;
using Caldril.Shapes;
using Operand = Caldril.Hil.Operand;
using Op = Caldril.Hil.Op;
using Variable = Caldril.Hil.Variable;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: TS-ASYNC-014(2), CMP-HIL-009(3). A union, PromiseLike or resolver can erase
    // the task before Fit sees both payloads. The original list must survive adoption.
    private void PlanPromiseLists(TypeRef source, TypeRef destination)
    {
        if (!source.May(Kinds.Object) || !destination.May(Kinds.Object) || source == destination) return;
        foreach (var sent in Items(source))
            foreach (var received in Items(destination))
                if (sent != received)
                {
                    boxedItems.Add(sent);
                    boxedItems.Add(received);
                }

        static IEnumerable<Ty> Items(TypeRef type)
        {
            if (type.Shape?.Value is not { } shape) yield break;
            foreach (var arm in shape.Arms)
                if (arm is Hil.HilShapes.Builtin { Name: "Promise" or "PromiseLike", Arguments: [var result] })
                    foreach (var list in result.Arms.OfType<Sequence>())
                        yield return list.Item;
        }
    }

    // spec: TS-ASYNC-008(11). Promise.all keeps the arrays
    // delivered by its input tasks. Settle their common layout
    // before any of those tasks starts.
    private void PlanPromiseRows(Op op, TypeRef result)
    {
        if (op.Target is Target.Library { Name: "Promise.all" } &&
            op.Parts is [{ Kind: PartKind.Item, Value: var input }] &&
            input.TypeOf.Shape?.Value.Arms.ToArray() is [Sequence items] &&
            items.Item.Arms.ToArray() is [Hil.HilShapes.Builtin { Name: "Promise", Arguments: [var produced] }] &&
            produced.Arms.ToArray() is [Sequence sent] &&
            result.Shape?.Value.Arms.ToArray() is [Hil.HilShapes.Builtin { Name: "Promise", Arguments: [var outputs] }] &&
            outputs.Arms.ToArray() is [Sequence rows] &&
            rows.Item.Arms.ToArray() is [Sequence received] && sent.Item != received.Item)
        {
            boxedItems.Add(sent.Item);
            boxedItems.Add(received.Item);
        }
    }

    private static bool VisitsOpenItems(Op op) =>
        op is { Kind: OpKind.Call, Target: Target.Library, Operands: [var source, ..] } &&
        source.TypeOf.Shape?.Value.Arms.ToArray() is [Sequence { Item: var item }] && item == Ty.Unknown;

    // spec: TS-PATTERN-006(36). A structural method sees its
    // arguments through erased slots. Take a checked view in the
    // reader instead of requiring a mutable array at the call.
    private void PlanListCallbacks(IEnumerable<Op> literals)
    {
        foreach (var literal in literals)
        {
            if (literal.Result?.Type.Shape?.Value.Arms.ToArray() is not [View { Tail.Kind: TailKind.Exact } row]) continue;
            foreach (var part in literal.Parts)
                if (part is { Kind: PartKind.Member or PartKind.Method, Name: { } name, Value: Operand.Code { Function: { IsGenerator: false } handler } })
                    foreach (var p in handler.Parameters)
                        if (p.Type.Shape?.Value.Arms.ToArray() is [Sequence { Readonly: true }] && LocalReader(p))
                            handlerFields[(row, name)] = handler;
        }

        // spec: TS-ASSIGN-027(4). Generic sequences can supply
        // an array of chunks through the open element carrier.
        foreach (var (_, call) in AllOps)
            if (call is { Target: Target.Library { Name: "Array.map" or "ReadonlyArray.map" },
                    Operands: [var source], Parts: [{ Value: Operand.Code { Function: var visit } }, ..] } &&
                visit.Parameters is [var item, ..] && item.Type.Shape?.Value.Arms.ToArray() is [Sequence] &&
                source.TypeOf.Shape?.Value.Arms.ToArray() is [Sequence list] && Boxed(list))
                LocalReader(item);

        // spec: TS-ASSIGN-016(5). The same for a list that began empty and holds lists. A callback that changes the lists
        // needs them made with open slots.
        var changes = false;
        foreach (var (_, call) in AllOps)
            if (VisitsOpenItems(call))
                foreach (var part in call.Parts)
                    if (part.Value is Operand.Code { Function: var visitor })
                        foreach (var p in visitor.Parameters)
                            if (p.Type.Shape?.Value.Arms.ToArray() is [Sequence rows] && rows.Item != Ty.Unknown && !LocalReader(p))
                            {
                                boxedItems.Add(rows.Item);
                                changes = true;
                            }
        if (changes)
            foreach (var (_, call) in AllOps)
                if (call.Target is Target.Library { Name: "Array.push" or "Array.unshift" } && VisitsOpenItems(call))
                    foreach (var part in call.Parts)
                        if (part.Value.TypeOf.Shape?.Value.Arms.ToArray() is [Sequence made]) boxedItems.Add(made.Item);

        bool LocalReader(Variable p)
        {
            if (p.IsRest || p.Changes || p.IsCaptured || Defaults(p) || DefaultInput(p) ||
                !new FunctionLowering(this, p.Owner).ReadsItems(new Operand.Named(p))) return false;
            checkedInputs.Add(p);
            return true;
        }
    }
}
