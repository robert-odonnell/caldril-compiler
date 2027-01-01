using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using Caldril.Shapes;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

// JSON.parse makes dictionaries, whatever the text says. A type predicate over an
// open value can find that one of them is a declared type. The dictionary
// then stands behind the view of that type: each member is its entry.
public sealed partial class ProgramLowering
{
    private readonly HashSet<View> tableViews = [];
    private readonly HashSet<string> testedKeys = new(StringComparer.Ordinal);
    private readonly Dictionary<TableAccess, int> tableAccess = [];
    private bool hasMappedTables;
    private int? tableClass;

    private enum TableAccess { IsDictionary, Has, Read, Write }
    private readonly HashSet<Ty> tableEntries = [];
    private readonly HashSet<View> seenDictionaries = [];
    private readonly HashSet<Ty> tableItems = [];
    private readonly Dictionary<Ty, int> itemTests = [];
    private readonly List<IrFunction> templates = [];

    // spec: CMP-HIL-005(3), CMP-HIL-009(1). A parsed list has open slots, so
    // that a list in the predicate's type has to be planned with them too.
    private void PlanPredicates()
    {
        foreach (var function in program.Functions)
            if (function.Result.Shape?.Value is Hil.HilShapes.Predicate declared && !runtimeFunctions.Contains(function) &&
                (uint)declared.Position < (uint)function.Parameters.Count && MayBeTable(function.Parameters[declared.Position].Type))
                AdmitTable(declared.Target);
        foreach (var (_, op) in AllOps)
            if (op.Result?.Type.Shape?.Value is Hil.HilShapes.Predicate asked && (uint)asked.Position < (uint)op.Parts.Count &&
                MayBeTable(op.Parts[asked.Position].Value.TypeOf))
                AdmitTable(asked.Target);
    }

    private static bool MayBeTable(TypeRef type) => type.Kinds.HasFlag(Kinds.Any) ||
        type.Shape?.Value.Arms.Any(t => t == Ty.Unknown || t == Ty.Object || t is View { Tail.Kind: TailKind.Dictionary }) == true;

    private void AdmitTable(Ty type)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        foreach (var arm in type.Arms)
            if (arm is Sequence list && list.Item != Ty.Unknown && tableItems.Add(list.Item))
            {
                boxedItems.Add(list.Item);
                AdmitTable(list.Item);
            }
            else if (arm is View { ClassName: null, Tail.Kind: TailKind.Dictionary } dictionary)
            {
                // DictionaryBound constructs a union on each read. Visit the
                // dictionary itself once, even when its entries lead back to it.
                if (seenDictionaries.Add(dictionary) && dictionary.Facts.DictionaryBound is { } entry &&
                    entry != Ty.Unknown && tableEntries.Add(entry)) AdmitTable(entry);
            }
            else if (arm is View { ClassName: null, Tail.Kind: not TailKind.Dictionary, Ordered.Length: > 0 } view && view.Lineage.Length == 0 &&
                view.Ordered.All(m => m.Key.Kind == KeyKind.Text && m.Kind is MemberKind.Data or MemberKind.Method) && tableViews.Add(view))
                foreach (var member in view.Ordered) AdmitTable(member.Type);
    }

    // A dictionary can stand behind a view where a predicate has admitted one that has the members, or an `in`
    // test has found them, and where a class keeps a mapped type of its type parameter in one.
    // spec: CMP-HIL-011(2)
    private bool AdmitsTable(IrShape shape) =>
        tableViews.Any(view => shape.Members.All(member => member.IsOptional || view.Ordered.Any(m => m.Key.Name == member.Name))) ||
        shape.Members.All(static member => member.Kind == IrShapeMemberKind.Property && member.SymbolKey == null && member.WellKnownKey == null) &&
            (hasMappedTables || shape.Members.Any(static member => !member.IsOptional) &&
                shape.Members.All(member => member.IsOptional || testedKeys.Contains(member.Name)));

    // spec: CMP-HIL-011(2)
    private void ConformTables(Action<int, int, Place> conform)
    {
        if (tableViews.Count == 0 && testedKeys.Count == 0 && !hasMappedTables) return;
        foreach (var view in tableViews)
            if (viewIds.TryGetValue(view, out var id) && views[id] != null) Conform(id);
        foreach (var id in projected.ToArray())
            if (AdmitsTable(views[id])) Conform(id);

        void Conform(int id)
        {
            var table = tableClass ??= library.MapOf(IrType.String, Any).Class;
            if (witnessed.Add((table, id))) conform(table, id, current.At);
        }
    }

    // The kinds of dictionary are known once everything else is made.
    private void TableEntries()
    {
        foreach (var (access, id) in tableAccess)
            functions[id] = new FunctionLowering(this, program.Modules[0].Start).TableEntry(access);
    }

    // The table is generic and its view is not. The slot passes the table
    // on as it is to a function that asks for the one kind that can answer.
    private int TableTemplate(string name, IrFunction made)
    {
        var body = functions.Count;
        functions.Add(made);
        var table = library.MapOf(IrType.String, Any).Class;
        var self = new IrLocal(0, "this", ConstructType(table, [IrType.ClassParameter(0), IrType.ClassParameter(1)]));
        var arguments = made.Locals.Skip(1).Take(made.ParameterCount - 1).Select((local, at) => new IrLocal(at + 1, local.Name, local.Type)).ToArray();
        var call = Call(body, made.ReturnType, [new IrExpression.Inject(Get(self), Any), .. arguments.Select(Get)]);
        templates.Add(new(name, IrFunctionKind.Method, table, arguments.Length, [self, .. arguments], made.ReturnType,
            made.ReturnType == IrType.Void ? [Do(call)] : [Return(call)]));
        return templates.Count - 1;
    }

    private void CompleteTableTest(View view, int id)
    {
        if (!tableViews.Contains(view)) return;
        var table = library.MapOf(IrType.String, Any).Class;
        AttachEntry(table, id, TableTemplate(views[id].DebugName, new FunctionLowering(this, program.Modules[0].Start).TestTable(view, views[id].DebugName)));
    }

    private sealed partial class FunctionLowering
    {
        private IrExpression EntryOf(TableAccess access, IrExpression source, string? name = null, IrExpression? value = null)
        {
            if (!owner.tableAccess.TryGetValue(access, out var made)) owner.tableAccess.Add(access, made = owner.Reserve());
            IrExpression[] arguments = [Fit(source, Any), .. name == null ? Array.Empty<IrExpression>() : [Text(name)], .. value == null ? Array.Empty<IrExpression>() : [Fit(value, Any)]];
            return IrCode.Call(made, access == TableAccess.Read ? Any : IrType.Boolean, arguments);
        }

        // spec: CMP-HIL-015(3). A Map has the storage of a dictionary and no entry that is a property.
        internal IrFunction TableEntry(TableAccess access)
        {
            var source = Get(Local("source", Any));
            var key = access == TableAccess.IsDictionary ? null : Get(Local("name", IrType.String));
            var input = access == TableAccess.Write ? Get(Local("value", Any)) : null;
            var count = locals.Count;
            for (int i = 0; i < owner.applications.Count; ++i)
            {
                var type = IrType.ConstructedOf(i);
                if (owner.ContainsParameter(type) || owner.TableOf(type) is not { IsMap: true, IsWeak: false } table || table.Key != IrType.String) continue;
                var map = new IrExpression.Narrow(source, type);
                IrStatement[] found = access switch
                {
                    TableAccess.IsDictionary => [Return(True)],
                    TableAccess.Has => [Return(owner.library.CollectionHas(table, map, key!))],
                    TableAccess.Read => [Return(Fit(owner.library.MapGet(table, map, key!, Presence.OrAbsent), Any))],
                    _ => [Do(owner.library.MapSet(table, map, key!, Fit(input!, table.Value))), Return(True)],
                };
                body.Add(IrCode.If(new IrExpression.HasType(source, type), IrCode.If(RuntimeLibrary.IsDictionary(map), found)));
            }
            var result = access == TableAccess.Read ? Any : IrType.Boolean;
            body.Add(Return(access == TableAccess.Read ? new IrExpression.Null(Any) : False));
            return new("<>dictionary" + access, IrFunctionKind.Free, null, count, [.. locals], result, [.. body]);
        }

        internal int TableSlot(int view, IrShapeSlot slot, Place site)
        {
            here = site;
            var name = $"<>entry{view}.{slot.Index}";
            var source = Get(Local("source", Any));
            var args = slot.Parameters.Select((t, i) => Get(Local("arg" + i, t))).ToArray();
            var member = owner.views[view].Member(slot.Member)!;
            if (slot.Kind == IrShapeSlotKind.Has) body.Add(Return(EntryOf(TableAccess.Has, source, slot.Member)));
            else
            {
                if (!member.IsOptional || slot.Kind == IrShapeSlotKind.Call)
                    body.Add(IrCode.If(Not(EntryOf(TableAccess.Has, source, slot.Member)), new IrStatement.Trap(TrapCode.TypeMismatch, $"{here}: KeyPresent for {slot.Member}")));
                if (slot.Kind == IrShapeSlotKind.Set)
                    body.Add(IrCode.If(Not(EntryOf(TableAccess.Write, source, slot.Member, args[0])),
                        new IrStatement.Trap(TrapCode.TypeMismatch, $"{here}: expected an object with '{slot.Member}'")));
                else if (slot.Kind == IrShapeSlotKind.Get) body.Add(Return(Fit(EntryOf(TableAccess.Read, source, slot.Member), slot.Result)));
                else if (member.Declared is { } result)
                {
                    var called = Fit(EntryOf(TableAccess.Read, source, slot.Member), owner.Signature(member.DeclaredParameters, result));
                    var call = owner.HasLiteralMethods ? WithReceiver(source, called, args) : Apply(called, args);
                    if (slot.Result == IrType.Void) body.Add(Do(call));
                    else body.Add(Return(Fit(call.Type == IrType.Void ? BoxResult(call) : call, slot.Result)));
                }
                else throw new NotYetException("a method of a dictionary");
            }
            return owner.TableTemplate(name, new(name, IrFunctionKind.Free, null, args.Length + 1, [.. locals], slot.Result, [.. body]));
        }

        // spec: CMP-HIL-011(5)
        internal IrFunction TestTable(View view, string name)
        {
            var source = Get(Local("source", Any));
            body.Add(IrCode.If(Not(EntryOf(TableAccess.IsDictionary, source)), Return(False)));
            foreach (var member in view.Ordered)
            {
                var entry = Get(Local("entry", Any));
                var absent = Return(False);
                List<IrStatement> held = [Set(locals[^1], EntryOf(TableAccess.Read, source, member.Key.Name)), IrCode.If(Not(Holds(entry, member.Type)), absent)];
                body.Add(new IrStatement.If(EntryOf(TableAccess.Has, source, member.Key.Name), [.. held], member.Optional ? [] : [absent]));
            }
            body.Add(Return(True));
            return new(name + "/table", IrFunctionKind.Free, null, 1, [.. locals], IrType.Boolean, [.. body]);
        }

        // spec: CMP-HIL-005(3). Open slots say nothing of the items.
        private IrExpression ItemsHold(IrExpression list, Ty item, Ty[]? positions = null)
        {
            var key = positions == null ? item : new Caldril.Shapes.View(positions.Select((type, at) =>
                new Member(new Key(at.ToString(System.Globalization.CultureInfo.InvariantCulture)), type)), Tail.Exact);
            if (!owner.itemTests.TryGetValue(key, out var test))
            {
                owner.itemTests.Add(key, test = owner.Reserve());
                var code = new FunctionLowering(owner, owner.program.Modules[0].Start);
                owner.functions[test] = positions == null ? code.TestItems(item, "<>items" + test) : code.TestPositions(positions, "<>items" + test);
            }
            return IrCode.Call(test, IrType.Boolean, Fit(list, Any));
        }

        // spec: CMP-HIL-005(3), TS-ASSIGN-011(9)
        private IrExpression EntriesHold(IrExpression map, Ty item) =>
            ItemsHold(owner.library.MapValues(owner.TableOf(map.Type)!, map), item);

        // spec: CMP-HIL-005(3). A tuple says how many items there are, and what each of them is.
        private IrFunction TestPositions(Ty[] positions, string name)
        {
            var source = Get(Local("source", Any));
            var open = IrType.ArrayOf(Any);
            var list = Local("list", open);
            body.Add(IrCode.If(Not(new IrExpression.HasType(source, open)), Return(False)));
            body.Add(Set(list, new IrExpression.Narrow(source, open)));
            body.Add(IrCode.If(Ne(Length(Get(list)), Num(positions.Length)), Return(False)));
            for (var at = 0; at < positions.Length; at++)
            {
                var value = Local("item", Any);
                body.Add(Set(value, At(Get(list), Num(at))));
                body.Add(IrCode.If(Not(Holds(Get(value), positions[at])), Return(False)));
            }
            body.Add(Return(True));
            return new(name, IrFunctionKind.Free, null, 1, [.. locals], IrType.Boolean, [.. body]);
        }

        private IrFunction TestItems(Ty item, string name)
        {
            var source = Get(Local("source", Any));
            var open = IrType.ArrayOf(Any);
            var list = Local("list", open);
            var at = Local("at", IrType.Number);
            var value = Local("item", Any);
            body.Add(IrCode.If(Not(new IrExpression.HasType(source, open)), Return(False)));
            body.Add(Set(list, new IrExpression.Narrow(source, open)));
            body.Add(Set(at, Num(0)));
            body.Add(While(Lt(Get(at), Length(Get(list))), Set(value, At(Get(list), Get(at))),
                IrCode.If(Not(Holds(Get(value), item)), Return(False)), Set(at, Add(Get(at), Num(1)))));
            body.Add(Return(True));
            return new(name, IrFunctionKind.Free, null, 1, [.. locals], IrType.Boolean, [.. body]);
        }
    }
}
