using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;
using KeyKind = Caldril.Shapes.KeyKind;
using MemberKind = Caldril.Shapes.MemberKind;
using TailKind = Caldril.Shapes.TailKind;
using View = Caldril.Shapes.View;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // Object.groupBy is the one dictionary constructor with a null
    // prototype. Remember those results through aliases without rooting them.
    private int? grouped;
    private bool? groupsObjects;

    // spec: CMP-HIL-009(6,7). A selector with literal results gives an object type with one optional list for each.
    // The groups are a dictionary, and the members read its entries.
    private static View? GroupedView(Op op) =>
        op is { Target: Target.Library { Name: "Object.groupBy" }, Result: { } result } &&
        result.Type.Shape?.Value.Arms.ToArray() is [View { ClassName: null, Tail.Kind: not TailKind.Dictionary, Ordered.Length: > 0 } view] &&
        view.Ordered.All(m => m.Kind == MemberKind.Data && m.Key.Kind == KeyKind.Text) ? view : null;

    private IrExpression.GetField GroupedObjects() => WeakTable(ref grouped, "<>grouped");

    private sealed partial class FunctionLowering
    {
        // spec: TS-COLLECTION-002(3), TS-RECORD-004(1). Keep the
        // selector's map key or use a text dictionary for Object.groupBy.
        // The runtime saves the item before calling the selector.
        private IrExpression GroupBy(Op op, bool dictionary)
        {
            if (Arguments(op) is not [var items, var select] || !items.Type.IsArray || items.Type.IsNullable)
                throw new NotYetException("groupBy on a non-array iterable");
            var result = dictionary ? EntryStorage(op.Result!) : TypeOf(op.Result!.Type);
            var declared = result;
            if (dictionary && GroupedView(op) is { } view)
                result = owner.library.MapOf(IrType.String, owner.TypeOf(view.Ordered[0].Type).NonNull()).Type;
            if (owner.TableOf(result) is not { IsMap: true, IsWeak: false } groups ||
                !groups.Value.NonNull().IsArray || dictionary && groups.Key != IrType.String)
                throw new NotYetException("groupBy without a map or string dictionary of arrays");
            var key = dictionary && select.Type.Kind == IrTypeKind.Function
                ? owner.signatures[select.Type.Index].Result : groups.Key;
            if (dictionary && key != IrType.String && key != IrType.Number)
                throw new NotYetException("Object.groupBy with a selector other than string or number");
            var callback = ArrayCallback(select, [groups.Value.NonNull().ElementType(), IrType.Number], key);
            var call = owner.library.GroupBy(groups, items, callback, dictionary, (item, type) => Fit(item, type));
            if (!dictionary) return call;
            var held = Local("groups", result);
            body.Add(Set(held, call));
            body.Add(Do(RuntimeLibrary.WeakEntrySet(owner.GroupedObjects(), Fit(Get(held), IrType.Object), Fit(True, Any))));
            return declared == result ? Get(held) : Fit(Fit(Get(held), Any), declared);
        }

        // @caldril-difference TSD-026. A dictionary and a Map can have identical slots. Only a
        // dictionary gives its entries to the property lookup.
        private IrExpression.Let CollectionHasKey(RuntimeLibrary.Collection table, IrExpression map, IrExpression key, HashSet<string?>? requested = null)
        {
            var name = Local("key", IrType.String);
            var text = Get(name);
            var found = PrototypeKey(text, requested);
            void Include(params string[] names)
            {
                foreach (var member in names)
                    if (requested == null || requested.Contains(member)) found = Or(found, Eq(text, Text(member)));
            }
            Include("delete", "has");
            if (table.IsMap) Include("get", "set", "getOrInsert", "getOrInsertComputed");
            else Include("add");
            if (!table.IsWeak)
            {
                Include("size", "clear", "keys", "values", "entries", "forEach");
                if (!table.IsMap) Include("union", "intersection", "difference", "symmetricDifference",
                    "isSubsetOf", "isSupersetOf", "isDisjointFrom");
            }
            if (table.IsMap && !table.IsWeak && table.Key == IrType.String)
                found = Cond(RuntimeLibrary.IsDictionary(map), DictionaryHas(table, map, text, requested), found);
            return new IrExpression.Let(name, key, found);
        }

        // @caldril-difference TSD-052. The in operator also sees inherited names.
        private IrExpression.Let DictionaryHas(RuntimeLibrary.Collection table, IrExpression map, IrExpression key, HashSet<string?>? requested = null)
        {
            var name = Local("key", IrType.String);
            var own = owner.library.CollectionHas(table, map, Get(name));
            if (requested != null && !ObjectPrototype.Any(requested.Contains)) return new IrExpression.Let(name, key, own);
            var inherited = PrototypeKey(Get(name), requested);
            if (owner.groupsObjects ??= owner.AllOps.Any(pair => pair.Op.Target is Target.Library { Name: "Object.groupBy" }))
            {
                var grouped = RuntimeLibrary.WeakEntry(owner.GroupedObjects(), Fit(map, IrType.Object));
                inherited = And(inherited, new IrExpression.IsNull(grouped));
            }
            return new IrExpression.Let(name, key, Or(own, inherited));
        }
    }
}
