using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private readonly Dictionary<Space, int> spaceValues = [];
    private readonly Dictionary<int, SpaceKind> spaceLayouts = [];
    private readonly Dictionary<(int Class, int Slot), Operand> liveFields = [];
    private readonly Dictionary<Space, List<(string Key, Operand Value)>> spaceMembers = [];

    private bool IsModule(int id) => spaceLayouts.GetValueOrDefault(id) == SpaceKind.Module;

    // spec: TS-MODULE-009(21). A re-export is the original binding.
    // Two stars that lead to different bindings leave the name out.
    private void FindSpace(Space space)
    {
        if (space.Kind == SpaceKind.Enum || spaceMembers.ContainsKey(space)) return;
        var members = spaceMembers[space] = [];
        var files = program.Modules.ToDictionary(m => m.File);
        var exports = space.Kind == SpaceKind.Namespace ? space.Exports : files[space.File].Exports;
        HashSet<string> names = new(StringComparer.Ordinal);
        // A module has sorted export names. A namespace is an ordinary object.
        IEnumerable<string> ordered;
        if (space.Kind == SpaceKind.Module)
        {
            Names(exports, []);
            ordered = names.Order(StringComparer.Ordinal);
        }
        else ordered = exports.Select(e => e.Name).Distinct(StringComparer.Ordinal);
        foreach (var key in ordered)
        {
            if (Lookup(exports, key, []) is not { } value) continue;
            members.Add((key, value));
            if (value is Operand.Named named) exported.Add(named.Variable);
            if (value is Operand.Code code) closures.Add(code.Function);
            if (value is Operand.Whole nested) FindSpace(nested.Space);
        }

        void Names(List<Export> list, HashSet<string> seen)
        {
            foreach (var entry in list)
            {
                if (entry.Name != "*") names.Add(entry.Name);
                else if (entry.From?.File is { } file && seen.Add(file)) Names(files[file].Exports, seen);
            }
        }

        Operand? Lookup(List<Export> list, string key, HashSet<(string, string)> seen)
        {
            if (list.Find(e => e.Name == key) is { } found)
            {
                if (found.From?.File is not { } file) return found.Value;
                if (found.Of == "*") return new Operand.Whole(files[file].Space);
                if (found.Of is not { } name || !seen.Add((file, name))) return null;
                return Lookup(files[file].Exports, name, seen);
            }
            if (key == "default") return null;
            Operand? chosen = null;
            foreach (var star in list)
            {
                if (star.Name != "*" || star.From?.File is not { } file || seen.Contains((file, key))) continue;
                if (Lookup(files[file].Exports, key, [.. seen, (file, key)]) is not { } target) continue;
                if (chosen != null && chosen != target) return null;
                chosen = target;
            }
            return chosen;
        }
    }

    // spec: TS-MODULE-009(14). The handle is created once. A field
    // refers to a binding, so even a read through a view sees updates.
    private IrExpression.GetField SpaceValue(Space space)
    {
        if (!spaceValues.TryGetValue(space, out var slot))
        {
            if (space.Kind == SpaceKind.Enum)
            {
                var table = library.MapOf(IrType.String, Any);
                spaceValues[space] = slot = InitialField(space.Name, library.CollectionNew(table, true));
            }
            else
            {
                if (!spaceMembers.TryGetValue(space, out var members)) throw new NotYetException("an unresolved module object");
                var id = classes.Count;
                var type = IrType.Of(id);
                classes.Add(null!);
                spaceValues[space] = slot = InitialField(space.Name, new IrExpression.InitializeObject(id, []));
                List<IrField> layout = [];
                foreach (var (key, target) in members)
                {
                    liveFields.Add((id, layout.Count), target);
                    // spec: TS-LINK-001(5). Published functions already
                    // have a closure with the layout's own environment.
                    var storage = target is Operand.Code code ?
                        EnvironmentOf(code.Function).Signature : Any;
                    if (reopened.Contains(space))
                    {
                        var flag = layout.Count + 1;
                        exportFlags.Add((space, key), flag);
                        layout.Add(new(key, storage) { AssignedFlag = flag });
                        layout.Add(new("<>present" + flag, IrType.Boolean));
                    }
                    else layout.Add(new(key, storage));
                    if (target is Operand.Whole nested) SpaceValue(nested.Space);
                }
                // Reads use live bindings. Keep this layout separate even when a literal has the same fields.
                spaceLayouts.Add(id, space.Kind);
                classes[id] = new("<>exports" + id, null, [.. layout], []) { IsLiteral = true };
                literals.Add(id);
            }
        }
        return new IrExpression.GetField(State, slot, fields[slot].Type);
    }

    private sealed partial class FunctionLowering
    {
        // spec: TS-VALUE-002(32). Only numbers make a reverse entry.
        private void FillEnum(Op op)
        {
            var table = owner.library.MapOf(IrType.String, Any);
            var target = owner.SpaceValue(op.Space!);
            var held = Local("member", Any);
            foreach (var part in op.Parts)
            {
                var name = Text(part.Name!);
                body.Add(Set(held, Fit(Value(part.Value), Any)));
                body.Add(Do(owner.library.MapSet(table, target, name, Get(held))));
                body.Add(IrCode.If(Is(Get(held), IrTypeOfKind.Number),
                    Do(owner.library.MapSet(table, target, NumberText(new IrExpression.Narrow(Get(held), IrType.Number)), Fit(name, Any)))));
            }
        }

        private IrExpression ExportRead(Operand target, IrType type)
        {
            var outer = body;
            body = [];
            var value = Fit(Value(target), type);
            if (body.Count > 0) value = new IrExpression.Sequence([.. body], value);
            body = outer;
            return value;
        }
    }
}
