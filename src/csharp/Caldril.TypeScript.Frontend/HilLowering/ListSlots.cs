using Caldril.Backend.Ir;
using Caldril.Shapes;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: CMP-HIL-009(3). A mutable alias discovered in a generated
    // call can require common storage too. Record the conflicting slots,
    // never convert an already published array or copy its contents.
    private HashSet<IrType>? sharedSlots;
    private HashSet<(IrType, IrType)>? comparedSlots;

    private void ShareSlots(IrType left, IrType right)
    {
        if (left.NonNull() == right.NonNull()) return;
        if (left.Kind == IrTypeKind.Constructed && right.Kind == IrTypeKind.Constructed)
            ShareTableSlots(left.NonNull(), right.NonNull());
        if (left.IsArray && right.IsArray)
        {
            var a = left.ElementType();
            var b = right.ElementType();
            if (a.IsArray && b.IsArray && a.IsNullable == b.IsNullable)
            {
                ShareSlots(a, b);
                return;
            }
            // spec: TS-COLLECTION-002(3). Erasing the items would leave
            // the two aliases reading one table through different slots.
            if (SameTable(a, b))
            {
                ShareTableSlots(a.NonNull(), b.NonNull());
                return;
            }
            recording?.Conflict(current.Op);
            sharedSlots ??= [];
            if (a != Any) sharedSlots.Add(a);
            if (b != Any) sharedSlots.Add(b);
        }
        if (left.Kind == IrTypeKind.Function && right.Kind == IrTypeKind.Function &&
            rest.Contains(left.Index) == rest.Contains(right.Index))
        {
            if (!(comparedSlots ??= []).Add((left, right))) return;
            recording?.Conflict(current.Op);
            var a = signatures[left.Index];
            var b = signatures[right.Index];
            for (int i = 0; i < Math.Min(a.Parameters.Length, b.Parameters.Length); i++)
                ShareSlots(a.Parameters[i], b.Parameters[i]);
            ShareSlots(a.Result, b.Result);
        }
    }

    // Slot ids and witnesses belong to one lowering. Only the source
    // types survive a new pass. Each pass must settle another slot.
    private bool ShareLists(HashSet<Ty> items)
    {
        if (sharedSlots == null) return false;
        var before = items.Count;
        foreach (var (type, held) in storage)
            if (held.IsArray && sharedSlots.Contains(held.ElementType()))
                foreach (var row in type.Arms.OfType<Sequence>())
                    if (!runtimeUnit.Project.IsRuntimeArray(row) && !Boxed(row)) items.Add(row.Item);
        // A choice between lists is held as any value, and has no slots of its own to compare.
        foreach (var type in storage.Where(held => !held.Value.IsArray && held.Key.Arms.OfType<Sequence>().Skip(1).Any()).Select(held => held.Key).ToArray())
            foreach (var row in type.Arms.OfType<Sequence>())
                if (!runtimeUnit.Project.IsRuntimeArray(row) && !Boxed(row) && TypeOf(row) is { IsArray: true } list && sharedSlots.Contains(list.ElementType()))
                    items.Add(row.Item);
        return items.Count != before;
    }
}
