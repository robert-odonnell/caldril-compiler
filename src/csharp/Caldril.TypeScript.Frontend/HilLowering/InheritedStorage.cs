using Caldril.Hil;
using Caldril.Shapes;
using BuiltinType = Caldril.TypeScript.Frontend.Hil.HilShapes.Builtin;
using Op = Caldril.Hil.Op;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: TS-LINK-015(1), TS-GENERIC-004(10). `class Rows<V> extends Box<V[]>` makes a list whose items are
    // open and keeps it in a member that Box knows only as T. A reader of Rows<number> gets that same list, so
    // both must have the same slots. Only the class in between says what T is.
    private void PlanInherited(Op op)
    {
        if (op.Operands is not [var source, ..] || source.TypeOf.Shape?.Value.Arms.ToArray() is not [View { ClassName: not null } receiver]) return;
        var member = op.Kind == OpKind.Call ? op.Target switch
        {
            Target.One { Function: { Kind: FunctionKind.Method, IsStatic: false } method } => method.Member,
            Target.OneOf choices => choices.Method,
            Target.Through through => through.Member,
            _ => null,
        } : op.Kind is OpKind.Read or OpKind.ReadAccessor or OpKind.Write or OpKind.WriteAccessor ? op.Name : null;
        if (member == null) return;
        foreach (var name in receiver.Lineage)
        {
            if (byName.GetValueOrDefault(name)?.Own?.Shape?.Value.Arms.ToArray() is not [View view] ||
                view.Ordered.FirstOrDefault(m => m.Key.Name == member) is not { } found) continue;
            if (op.Kind == OpKind.Call)
            {
                if (found.Type.Arms.ToArray() is not [Hil.HilShapes.Callable signature]) continue;
                if (op.Result?.Type.Shape?.Value is { } result) ShareContents(signature.Result, result);
                for (var i = 0; i < op.Parts.Count && i < signature.Parameters.Length && op.Parts[i].Kind == PartKind.Item; i++)
                    if (op.Parts[i].Value.TypeOf.Shape?.Value is { } argument) ShareContents(signature.Parameters[i], argument);
            }
            else if ((op.Kind is OpKind.Read or OpKind.ReadAccessor ? op.Result?.Type : op.Operands[^1].TypeOf)?.Shape?.Value is { } held)
                ShareContents(found.Type, held);
        }
    }

    // The slots of a container that generic code makes are open. Its other readers take the same ones.
    private void ShareContents(Ty open, Ty held)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        if (open == held || open.Arms.Where(Present).ToArray() is not [var formal] || held.Arms.Where(Present).ToArray() is not [var actual]) return;
        switch (formal, actual)
        {
            case (Sequence list, Sequence other):
                ShareItems(list, other);
                ShareContents(list.Item, other.Item);
                break;
            case (BuiltinType { Name: "Map" or "ReadonlyMap", Arguments: [var key, var value] },
                BuiltinType { Name: "Map" or "ReadonlyMap", Arguments: [var k, var v] }):
                OpenSlots(actual, (key == Ty.Unknown ? TableSlots.Key : 0) | (value == Ty.Unknown ? TableSlots.Value : 0));
                ShareContents(value, v);
                break;
            case (BuiltinType { Name: "Set" or "ReadonlySet", Arguments: [var item] },
                BuiltinType { Name: "Set" or "ReadonlySet", Arguments: [_] }) when item == Ty.Unknown:
                OpenSlots(actual, TableSlots.Key);
                break;
            case (View { Tail.Kind: TailKind.Dictionary, Facts.DictionaryBound: { } entry },
                View { Tail.Kind: TailKind.Dictionary, Facts.DictionaryBound: { } e }):
                if (entry == Ty.Unknown) OpenSlots(actual, TableSlots.Value);
                ShareContents(entry, e);
                break;
        }

        static bool Present(Ty type) => type != Ty.Undefined && type != Ty.Null && type != Ty.Never;
        void OpenSlots(Ty type, TableSlots slots)
        {
            if (slots != 0) (tableSlots ??= [])[type] = SharedEntry(type) | slots;
        }
    }
}
