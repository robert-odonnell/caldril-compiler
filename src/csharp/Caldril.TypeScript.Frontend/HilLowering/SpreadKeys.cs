using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: TS-PATTERN-004(4), TS-RECORD-004(27). A second spread
    // needs the first copy's insertion order, even for a plain record.
    private bool? hasCopies;
    private bool HasCopies => hasCopies ??= AllOps.Any(pair =>
        pair.Op.Target is Target.Library { Name: "Object.assign" or "globalThis.Object.assign" } ||
        pair.Op.Kind == OpKind.Rest || pair.Op.Kind == OpKind.Object &&
        pair.Op.Parts.Any(static p => p.Kind is PartKind.Spread or PartKind.Computed));

    private readonly HashSet<int> orderedCopies = [];
    private int? copyOrders;

    private IrExpression.GetField CopyOrders() => WeakTable(ref copyOrders, "<>copyOrders");

    private sealed partial class FunctionLowering
    {
        // The map holds the names and only the values outside the
        // layout. A named field can change after the copy.
        private void RememberOrder(IrExpression target, IrExpression map)
        {
            owner.orderedCopies.Add(target.Type.Index);
            body.Add(Do(RuntimeLibrary.WeakEntrySet(owner.CopyOrders(), Fit(target, IrType.Object), Fit(map, Any))));
        }

        // spec: TS-RECORD-004(27). The order belongs to the object,
        // so a write through an alias must update the same map.
        private void BeginOrder(IrExpression target, string[] names)
        {
            var lib = owner.library;
            var table = lib.MapOf(IrType.String, Any);
            var order = Local("order", table.Type);
            body.Add(Set(order, lib.CollectionNew(table, true)));
            foreach (var name in names)
                body.Add(Do(lib.MapSet(table, Get(order), Text(name), new IrExpression.Null(Any))));
            RememberOrder(target, Get(order));
        }

        private IEnumerable<IrStatement> InsertKey(IrExpression target, string name)
        {
            var lib = owner.library;
            var table = lib.MapOf(IrType.String, Any);
            var saved = Local("order", Any);
            var map = new IrExpression.Narrow(Get(saved), table.Type);
            var read = RuntimeLibrary.WeakEntry(owner.CopyOrders(), Fit(target, IrType.Object));
            // A spread installs its completed map after writing the fields.
            // Replacing an existing key leaves its position unchanged.
            yield return Set(saved, read);
            yield return IrCode.If(Not(new IrExpression.IsNull(Get(saved))),
                Do(lib.MapSet(table, map, Text(name), new IrExpression.Null(Any))));
        }

        // spec: TS-PATTERN-004(4). Return a fresh list, including
        // optional fields which have become present since construction.
        private void CopyOrder(int id, IrExpression target, List<IrStatement> steps,
            Func<IrExpression, IrExpression, IrStatement> use, IrStatement[]? otherwise = null)
        {
            if (!owner.classes[id].IsLiteral || !owner.HasCopies && !owner.orderedCopies.Contains(id)) return;
            var saved = Local("saved", Any);
            var names = Local("names", IrType.ArrayOf(IrType.String));
            var lib = owner.library;
            var table = lib.MapOf(IrType.String, Any);
            var map = new IrExpression.Narrow(Get(saved), table.Type);
            List<IrStatement> found = [Set(names, lib.CollectionKeys(table, map))];
            foreach (var (field, _) in owner.DataFields(id))
            {
                if (field.AssignedFlag is not { } flag) continue;
                var key = Text(field.Name);
                var present = new IrExpression.GetField(target, flag, IrType.Boolean);
                found.Add(IrCode.If(And(present, Not(lib.ArrayIncludes(Get(names), key, Num(0)))),
                    Do(new IrExpression.ArrayAppend(Get(names), ArrayOf(IrType.String, key)))));
            }
            found.Add(Set(names, Ordered(Get(names))));
            found.Add(use(Get(names), map));
            steps.Add(Set(saved, RuntimeLibrary.WeakEntry(owner.CopyOrders(), Fit(target, IrType.Object))));
            steps.Add(new IrStatement.If(Not(new IrExpression.IsNull(Get(saved))), [.. found], [.. otherwise ?? []]));
        }

        private void VisitFields(int id, IrExpression target, List<IrStatement> steps,
            List<(string Name, IrStatement Read)> fields, Func<IrExpression, IrExpression, IrStatement> extra)
        {
            if (!owner.orderedCopies.Contains(id))
            {
                steps.AddRange(fields.Select(f => f.Read));
                return;
            }
            var at = Local("index", IrType.Number);
            steps.Add(Set(at, Num(0)));
            CopyOrder(id, target, steps, (names, map) =>
            {
                var key = At(names, Get(at));
                var table = owner.library.MapOf(IrType.String, Any);
                var value = owner.library.MapGet(table, map, key, Presence.OrAbsent);
                IrStatement visit = extra(key, value);
                foreach (var (name, read) in fields)
                    visit = new IrStatement.If(Eq(key, Text(name)), [read], [visit]);
                return While(Lt(Get(at), Length(names)), visit, Set(at, Add(Get(at), Num(1))));
            }, [.. fields.Select(f => f.Read)]);
        }

        // spec: TS-PATTERN-006(31). A copied function can
        // implement a method. Read it afresh for each call.
        private IrExpression CopiedFunction(IrExpression target, string member)
        {
            var table = owner.library.MapOf(IrType.String, Any);
            var map = RuntimeLibrary.WeakEntry(owner.CopyOrders(), Fit(target, IrType.Object));
            return owner.library.MapGet(table, Fit(map, table.Type), Text(member), Presence.OrAbsent);
        }

        // spec: TS-ASSIGN-024(64). A witness for an open record must
        // check the current entry, including after writes through aliases.
        private void CopySlot(IrExpression target, IrShapeSlot slot, IrExpression[] args, bool optional)
        {
            var table = owner.library.MapOf(IrType.String, Any);
            var map = Local("properties", table.Type);
            var saved = RuntimeLibrary.WeakEntry(owner.CopyOrders(), Fit(target, IrType.Object));
            body.Add(Set(map, Fit(saved, table.Type)));
            var key = Text(slot.Member);
            if (!optional)
                body.Add(IrCode.If(Not(owner.library.CollectionHas(table, Get(map), key)),
                    new IrStatement.Trap(Caldril.Bytecode.TrapCode.TypeMismatch, $"{here}: KeyPresent for {slot.Member}")));
            if (slot.Kind == IrShapeSlotKind.Get)
                body.Add(Return(Fit(owner.library.MapGet(table, Get(map), key, Presence.OrAbsent), slot.Result)));
            else body.Add(Do(owner.library.MapSet(table, Get(map), key, Fit(args[0], Any))));
        }

        // spec: TS-ASSIGN-024(10). Only a key outside the layout
        // reaches this path. A read and a presence test are different.
        private void ExtraKey(int id, IrExpression target, IrExpression key, KeyAction action, IrExpression? input)
        {
            if (!owner.orderedCopies.Contains(id) && !(owner.HasCopies && owner.classes[id].IsLiteral)) return;
            var saved = Local("saved", Any);
            var lib = owner.library;
            var table = lib.MapOf(IrType.String, Any);
            var map = new IrExpression.Narrow(Get(saved), table.Type);
            var name = new IrExpression.Narrow(key, IrType.String);
            var present = lib.CollectionHas(table, map, name);
            IrStatement handle = action switch
            {
                KeyAction.Read => Return(lib.MapGet(table, map, name, Presence.OrAbsent)),
                KeyAction.Write => IrCode.If(owner.openCopies.Contains(id) ? True : present, Do(lib.MapSet(table, map, name, input!)), Return(True)),
                _ => IrCode.If(present, Return(True)),
            };
            body.Add(Set(saved, RuntimeLibrary.WeakEntry(owner.CopyOrders(), Fit(target, IrType.Object))));
            body.Add(IrCode.If(And(Is(key, IrTypeOfKind.String), Not(new IrExpression.IsNull(Get(saved)))), handle));
        }
    }
}
