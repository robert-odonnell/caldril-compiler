using Caldril.Backend.Ir;
using Caldril.Shapes;
using BuiltinType = Caldril.TypeScript.Frontend.Hil.HilShapes.Builtin;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: TS-COLLECTION-002(3). Share only the entry slots
    // that differ. The weak and strong tables stay distinct.
    [Flags]
    private enum TableSlots { None = 0, Key = 1, Value = 2 }

    private Dictionary<IrType, TableSlots>? sharedTables;
    private Dictionary<Ty, TableSlots>? tableSlots;

    private void ShareTableSlots(IrType left, IrType right)
    {
        if (TableOf(left) is not { } a || TableOf(right) is not { } b || a.Class != b.Class) return;
        // An erased map entry can still hold a mutable list.
        if (a.Value.IsArray && b.Value.IsArray) ShareSlots(a.Value, b.Value);
        var slots = TableSlots.None;
        if (a.Key != b.Key) slots |= TableSlots.Key;
        // The inner table has slots of its own to share.
        if (SameTable(a.Value, b.Value)) ShareTableSlots(a.Value.NonNull(), b.Value.NonNull());
        else if (a.Value != b.Value) slots |= TableSlots.Value;
        if (slots == TableSlots.None) return;
        recording?.Conflict(current.Op);
        sharedTables ??= [];
        sharedTables[left] = sharedTables.GetValueOrDefault(left) | slots;
        sharedTables[right] = sharedTables.GetValueOrDefault(right) | slots;
    }

    private bool SameTable(IrType left, IrType right) => left.IsNullable == right.IsNullable &&
        TableOf(left.NonNull()) is { } a && TableOf(right.NonNull()) is { } b && a.Class == b.Class;

    private bool ShareTables(Dictionary<Ty, TableSlots> tables)
    {
        if (sharedTables == null) return false;
        bool changed = false;
        foreach (var (type, held) in storage)
        {
            if (held.Kind != IrTypeKind.Constructed || !sharedTables.TryGetValue(held.NonNull(), out var slots)) continue;
            foreach (var shape in type.Arms)
            {
                if (shape is not (View { Tail.Kind: TailKind.Dictionary } or
                    BuiltinType { Name: "Map" or "Set" or "ReadonlyMap" or "ReadonlySet" or "WeakMap" or "WeakSet" })) continue;
                var before = tables.GetValueOrDefault(shape);
                if ((before | slots) == before) continue;
                if (recording != null)
                {
                    if ((slots & ~before & TableSlots.Key) != 0) recording.Changes.Add("Table keys");
                    if ((slots & ~before & TableSlots.Value) != 0) recording.Changes.Add("Table values");
                }
                tables[shape] = before | slots;
                changed = true;
            }
        }
        return changed;
    }

    private IrType DictionaryType(View dictionary) =>
        library.MapOf(IrType.String, SharedEntry(dictionary).HasFlag(TableSlots.Value) || tableEntries.Contains(dictionary.Facts.DictionaryBound!)
            ? Any : TypeOf(dictionary.Facts.DictionaryBound!)).Type;

    private TableSlots SharedEntry(Ty type) => tableSlots?.GetValueOrDefault(type) ?? TableSlots.None;

    private IrType WeakKey(BuiltinType type, Ty key) =>
        SharedEntry(type).HasFlag(TableSlots.Key) ? IrType.Object : ContainerItem(TypeOf(key));
}
