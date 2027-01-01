using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.Shapes;
using Caldril.TypeScript.Frontend.Hil;
using Op = Caldril.Hil.Op;
using Operand = Caldril.Hil.Operand;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private readonly HashSet<(Ty From, Ty To, int Deep)> comparedMembers = [];

    private sealed partial class FunctionLowering
    {
        // spec: CMP-HIL-009(8). A place that holds any value says nothing about the slots of a Map, set or dictionary
        // put in it. Whoever takes it out reads it at the declared type, so the slots are agreed when it goes in.
        private void ShareErasedTables(Op op)
        {
            switch (op.Kind)
            {
                case OpKind.Object when Members(op.Result?.Type) is { } made:
                    foreach (var part in op.Parts)
                        if (part is { Kind: PartKind.Member, Name: { } name }) ShareErasedTable(part.Value, Named(made, name));
                    break;
                case OpKind.Array when op.Result?.Type.Shape?.Value is { } list && op.Parts.All(p => p.Kind == PartKind.Item):
                    var places = HilShapes.FixedTuple(list);
                    var every = list.Arms.ToArray() is [Sequence { Item: var item }] ? item : null;
                    for (var i = 0; i < op.Parts.Count; i++)
                        ShareErasedTable(op.Parts[i].Value, places != null && i < places.Length ? places[i] : every);
                    break;
                // What a spread gives is held as any value on its way to the new list.
                case OpKind.Array when op.Result?.Type.Shape?.Value.Arms.ToArray() is [Sequence { Item: var into }]:
                    foreach (var part in op.Parts)
                        if (part.Kind == PartKind.Item) ShareErasedTable(part.Value, into);
                        else if (part.Value.TypeOf.Shape?.Value is { } source)
                            foreach (var arm in source.Arms)
                                ShareMembers(arm is Sequence rows ? rows.Item : arm is HilShapes.Builtin { Name: "Generator" or "Set" or "Iterable", Arguments: [var each, ..] } ? each : null, into, Outside - 1);
                    break;
                case OpKind.Yield when op.Operands is [.., var yielded] && function.Result.Shape?.Value.Arms.ToArray() is [HilShapes.Builtin { Arguments: [var sent, ..] }]:
                    ShareMembers(yielded.TypeOf.Shape?.Value, sent, Outside - 1);
                    break;
                case OpKind.New when op is { Target: Target.Library, Parts: [{ Kind: PartKind.Item, Value: var pairs }], Result: { } map } &&
                    MapEntry(pairs.TypeOf, map.Type) is (var held, var wanted):
                    ShareMembers(held, wanted, Outside - 1);
                    break;
                case OpKind.Write when op is { Name: { } field, Operands: [var target, var value, ..] } && Members(target.TypeOf) is { } written:
                    ShareErasedTable(value, Named(written, field));
                    break;
                case OpKind.Store when op is { Variable: { } variable, Operands: [var stored, ..] }:
                    ShareErasedTable(stored, variable.Type.Shape?.Value);
                    break;
                case OpKind.Return when op.Operands is [var returned] && !function.IsGenerator:
                    var result = function.Result.Shape?.Value;
                    if (Async && result?.Arms.ToArray() is [HilShapes.Builtin { Name: "Promise", Arguments: [var settled] }]) result = settled;
                    ShareErasedTable(returned, result);
                    break;
                case OpKind.View when op is { Operands: [var seen, ..], Result: { } view }:
                    ShareErasedTable(seen, view.Type.Shape?.Value);
                    break;
                case OpKind.Call when op is { Target: Target.Library, Name: "set" or "add" or "push" or "unshift", Operands: [var holder, ..] }:
                    var entry = Single(holder.TypeOf.Shape?.Value ?? Ty.Never) switch
                    {
                        HilShapes.Builtin { Name: "Map", Arguments: [_, var held] } when op.Name == "set" => held,
                        HilShapes.Builtin { Name: "Set", Arguments: [var held] } when op.Name == "add" => held,
                        Sequence held when op.Name is "push" or "unshift" => held.Item,
                        _ => null,
                    };
                    for (var i = op.Name == "set" ? 1 : 0; i < op.Parts.Count; i++)
                        if (op.Parts[i].Kind == PartKind.Item) ShareErasedTable(op.Parts[i].Value, entry);
                    break;
                case OpKind.Call or OpKind.New when op.Target is not (Target.Library or Target.Package):
                    if (op.Target is Target.One { Function: var callee })
                        for (var i = 0; i < op.Parts.Count && i < callee.Parameters.Count && op.Parts[i].Kind == PartKind.Item && !callee.Parameters[i].IsRest; i++)
                            ShareErasedTable(op.Parts[i].Value, callee.Parameters[i].Type.Shape?.Value);
                    ShareErasedResult(op);
                    break;
                default:
                    if (op.Result?.Type.Shape?.Value is { } joined)
                        foreach (var region in op.Regions)
                            if (region.Body.LastOrDefault() is { Kind: OpKind.Give, Operands: [var given, ..] }) ShareErasedTable(given, joined);
                    break;
            }
        }

        // A generic function gives back a table that it was given, or that a callback made for it, at the type of this call.
        private void ShareErasedResult(Op op)
        {
            if (op.Result?.Type.Shape?.Value is not { } result) return;
            List<IrType>? sources = null;
            for (var i = 0; i < op.Parts.Count; i++)
            {
                if (op.Parts[i] is not { Kind: PartKind.Item, Value: var argument }) break;
                var formal = op.Target is Target.One { Function: var called } && i < called.Parameters.Count
                    ? called.Parameters[i].Type.Shape?.Value : null;
                var made = argument is Operand.Code { Function: var callback } ? owner.Result(callback) :
                    argument.TypeOf.Shape?.Value.Arms.ToArray() is [HilShapes.Callable { Result: var gives }] && OneTable(gives) is { } table
                        ? owner.TypeOf(table) : Held(argument);
                if (made is { } source && owner.TableOf(source.NonNull()) != null && (formal == null || Erases(formal))) (sources ??= []).Add(source);
            }
            if (sources != null) Visit(result, 3);

            void Visit(Ty type, int deep)
            {
                if (OneTable(type) is { } table)
                    foreach (var source in sources) ShareErasedTable(source, table);
                if (deep == 0) return;
                foreach (var arm in type.Arms)
                    if (arm is Sequence list) Visit(list.Item, deep - 1);
                    else if (arm is HilShapes.Builtin known) foreach (var argument in known.Arguments) Visit(argument, deep - 1);
                    else if (arm is View { ClassName: null } view) foreach (var member in view.Ordered) Visit(member.Type, deep - 1);
            }

            static bool Erases(Ty type) => type.Arms.Any(t => t == Ty.Unknown || t is HilShapes.Callable { Result: var result } && Erases(result) ||
                t is HilShapes.Builtin { Name: "Promise", Arguments: [var settled] } && Erases(settled));
        }

        private static View? Members(TypeRef? type) => type?.Shape?.Value.Arms.Where(t => t is not Atom).ToArray() is [View view] ? view : null;

        private static Ty? Named(View view, string name) =>
            view.Ordered.FirstOrDefault(m => m.Kind == MemberKind.Data && m.Key.Kind == KeyKind.Text && m.Key.Name == name)?.Type;

        private static Ty? OneTable(Ty? type) => type?.Arms.Where(t => t is not Atom).ToArray() is
            [HilShapes.Builtin { Name: "Map" or "ReadonlyMap" or "Set" or "ReadonlySet" } or View { Tail.Kind: TailKind.Dictionary }] and [var table] ? table : null;

        private IrType? Held(Operand value) => value switch
        {
            Operand.Temp temp => results.GetValueOrDefault(temp.Id)?.Type,
            Operand.Named { Variable: var variable } when OneTable(variable.Type.Shape?.Value) != null => BindingStorage(variable),
            _ => null,
        };

        private void ShareErasedTable(Operand value, Ty? place)
        {
            if (place == null) return;
            ShareChosenLists(value.TypeOf.Shape?.Value, place);
            if (OneTable(place) is not { } table) ShareMembers(value.TypeOf.Shape?.Value, place, Outside);
            else if (Held(value) is { } source) ShareErasedTable(source, table);
        }

        // A value that is one of several lists is held as any value, and each list was made with its own slots. A place
        // that takes them all as one writable list needs them to be the same. A readonly place reads through a view.
        // spec: CMP-HIL-009(3)
        private void ShareChosenLists(Ty? from, Ty place)
        {
            if (from == null || from == place || Single(place) is not Sequence { Readonly: false } wanted) return;
            var lists = from.Arms.OfType<Sequence>().ToArray();
            if (lists.Length < 2) return;
            var storage = owner.TypeOf(wanted);
            foreach (var list in lists)
            {
                var made = owner.TypeOf(list);
                if (!made.IsArray || !storage.IsArray || made.NonNull() == storage.NonNull()) continue;
                owner.ShareSlots(made, storage);
                owner.sharedOutcome = true;
            }
        }

        private const int Outside = 6;

        // A record keeps its tables when it is read at a wider type, and so does a list of records.
        private void ShareMembers(Ty? from, Ty to, int deep)
        {
            if (from == null || from == to || deep == 0) return;
            // The storage of two types stays the same during one pass.
            if (deep < Outside && !owner.comparedMembers.Add((from, to, deep))) return;
            if (HilShapes.FixedTuple(to) is { } places && HilShapes.FixedTuple(from) is { } parts)
                for (var i = 0; i < places.Length && i < parts.Length; i++) ShareMembers(parts[i], places[i], deep);
            else if (Single(to) is HilShapes.Builtin { Name: "Iterable", Arguments: [var each, ..] })
            {
                if (Single(from) is Sequence rows) ShareMembers(rows.Item, each, deep - 1);
            }
            else if (OneTable(to) is { } table)
            {
                if (OneTable(from) is { } held && held != table) ShareErasedTable(owner.TypeOf(held), table);
            }
            else if (Single(to) is Sequence items)
            {
                foreach (var given in from.Arms.OfType<Sequence>()) ShareInner(given, items, deep);
            }
            // The place holds one of several lists as any value, and gives it out by its kind of item.
            else if (to.Arms.OfType<Sequence>().Skip(1).Any() && Single(from) is Sequence chosen)
            {
                if (Single(chosen.Item) is View { ClassName: null })
                    foreach (var choice in to.Arms.OfType<Sequence>())
                        if (Single(choice.Item) is View { ClassName: null }) ShareInner(chosen, choice, Math.Min(deep, Outside - 1));
                // Several tuples that share their slots are one kind of list, and each has to be made as that one.
                if (owner.TypeOf(to) is { IsArray: true } common && owner.TypeOf(chosen) is { IsArray: true } own && own.NonNull() != common.NonNull())
                {
                    owner.ShareSlots(own, common);
                    owner.sharedOutcome = true;
                }
            }
            else if (Single(to) is View { ClassName: null } wanted && Single(from) is View { ClassName: null } made)
                foreach (var member in wanted.Ordered)
                    if (member.Key.Kind == KeyKind.Text && Named(made, member.Key.Name) is { } type) ShareMembers(type, member.Type, deep - 1);
        }

        // spec: CMP-HIL-009(3). A list inside a record or another list keeps its slots when that one is read at a wider type.
        private void ShareInner(Sequence given, Sequence items, int deep)
        {
            if (deep < Outside && !items.Readonly && owner.TypeOf(given) is { IsArray: true } made && owner.TypeOf(items) is { IsArray: true } wider &&
                made.NonNull() != wider.NonNull())
            {
                owner.ShareSlots(made, wider);
                owner.sharedOutcome = true;
            }
            ShareMembers(given.Item, items.Item, deep - 1);
        }

        private static Ty? Single(Ty type) => type.Arms.Where(t => t is not Atom).ToArray() is [var only] ? only : null;

        private void ShareErasedTable(IrType source, Ty table)
        {
            if (source.Kind != IrTypeKind.Constructed || owner.TableOf(source.NonNull()) is not { } held ||
                owner.TableOf(owner.TypeOf(table).NonNull()) is not { } wanted ||
                held.Class != wanted.Class || held.Type == wanted.Type) return;
            owner.ShareTableSlots(held.Type, wanted.Type);
            owner.sharedOutcome = true;
        }
    }
}
