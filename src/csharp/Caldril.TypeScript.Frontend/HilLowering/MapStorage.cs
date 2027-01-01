using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.Shapes;
using BuiltinType = Caldril.TypeScript.Frontend.Hil.HilShapes.Builtin;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private readonly HashSet<Ty> openSets = [];
    private readonly HashSet<(Ty Key, Ty Value)> openKeys = [];
    private readonly HashSet<(Ty Key, Ty Value)> openValues = [];

    // spec: TS-LINK-015(1), TS-COLLECTION-002(3). A generic producer
    // and the caller must agree before either creates the map. Both
    // mutable and readonly names reach the very same table.
    // spec: CMP-HIL-009(8)
    private void ShareMap(TypeRef formal, TypeRef actual)
    {
        if (!actual.May(Kinds.Object) || !formal.May(Kinds.Object)) return;
        // spec: TS-COLLECTION-002(3). A set that crosses an erased
        // boundary keeps its slots and identity in both directions.
        if (formal.Shape?.Value.Arms.ToArray() is
            [BuiltinType { Name: "Set" or "ReadonlySet", Arguments: [var item] }] && item == Ty.Unknown &&
            actual.Shape?.Value.Arms.ToArray() is
            [BuiltinType { Name: "Set" or "ReadonlySet", Arguments: [var held] }])
        {
            openSets.Add(held);
            return;
        }
        if (formal.Shape?.Value is { } from && actual.Shape?.Value is { } to)
            ShareTable(from, to);
    }

    // spec: TS-COLLECTION-002(3). A generic result record may
    // contain a list of maps. Each map is still the one created
    // by the generic body, even after the caller reads it in a loop.
    private void ShareTableLists(TypeRef formal, TypeRef actual)
    {
        if (formal == actual ||
            formal.Shape?.Value.Arms.ToArray() is not [View { ClassName: null } source] ||
            actual.Shape?.Value.Arms.ToArray() is not [View { ClassName: null } target]) return;
        // spec: TS-GENERIC-007(2). A returned record keeps each
        // mutable list built by the generic body, including optional
        // members and writes made through the specialized record.
        foreach (var field in source.Ordered)
            if (field.Type.Arms.OfType<Sequence>().Any() &&
                target.Ordered.FirstOrDefault(m => m.Key == field.Key) is { } alias)
                ShareItems(field.Type, alias.Type);
        foreach (var field in source.Ordered)
            if (field.Type.Arms.ToArray() is [BuiltinType { Name: "Map" or "ReadonlyMap" }] &&
                target.Ordered.FirstOrDefault(m => m.Key == field.Key) is { } closed)
                ShareTable(field.Type, closed.Type);
            else if (field.Type.Arms.ToArray() is
                [BuiltinType { Name: "Set" or "ReadonlySet", Arguments: [var item] }] && item == Ty.Unknown &&
                target.Ordered.FirstOrDefault(m => m.Key == field.Key)?.Type.Arms.ToArray() is
                [BuiltinType { Name: "Set" or "ReadonlySet", Arguments: [var setItem] }])
                openSets.Add(setItem);
            else if (field.Type.Arms.ToArray() is [Sequence list] &&
                list.Item.Arms.ToArray() is [BuiltinType { Name: "Map" or "ReadonlyMap" }] &&
                target.Ordered.FirstOrDefault(m => m.Key == field.Key)?.Type.Arms.ToArray() is [Sequence held])
                ShareTable(list.Item, held.Item);
    }

    private void ShareTable(Ty from, Ty to)
    {
        if (from.Arms.ToArray() is not
                [BuiltinType { Name: "Map" or "ReadonlyMap", Arguments: [var key, var value] }] ||
            to.Arms.ToArray() is not
                [BuiltinType { Name: "Map" or "ReadonlyMap", Arguments: [var k, var v] }]) return;
        if (key == Ty.Unknown) openKeys.Add((k, v));
        if (value == Ty.Unknown) openValues.Add((k, v));
        // spec: TS-GENERIC-004(10). A mapped array remains mutable
        // through the caller even when its value parameter is erased.
        ShareItems(value, v);
    }

    // spec: TS-COLLECTION-002(3). A generic writer can receive
    // a map through an erased callback argument. Choose the writer's
    // value slots before creating any specialization of that map.
    private readonly HashSet<Ty> writerKeys = [];

    private IrType MapStorage(Ty key, Ty value, TableSlots shared) =>
        library.MapOf(shared.HasFlag(TableSlots.Key) || openKeys.Contains((key, value)) ? Any : TypeOf(key),
            shared.HasFlag(TableSlots.Value) || writerKeys.Contains(key) || openValues.Contains((key, value))
                ? Any : TypeOf(value)).Type;
}
