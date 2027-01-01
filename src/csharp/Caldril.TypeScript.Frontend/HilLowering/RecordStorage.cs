using Caldril.Hil;
using Caldril.Shapes;
using Op = Caldril.Hil.Op;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private readonly HashSet<View> errorRecords = [];
    private readonly HashSet<(string, string)> accessorFields = [];

    private readonly HashSet<(View View, string Name)> accessorLiterals = [];

    // The fresh initializer and its widened variable have separate
    // views of the same literal layout (as in WithDestination).
    private bool AccessorLiteral(View view, string name) =>
        accessorLiterals.Any(slot => slot.Name == name && SameMembers(slot.View, view, 0));

    // Widening also reaches the literals inside it, in members and in lists.
    private static bool SameMembers(View a, View b, int depth) =>
        a.Ordered.Length == b.Ordered.Length && a.Ordered.Zip(b.Ordered).All(pair =>
            pair.First == pair.Second || pair.First with { Type = pair.Second.Type } == pair.Second &&
            SameSlots(pair.First.Type, pair.Second.Type, depth + 1));

    private static bool SameSlots(Ty a, Ty b, int depth) => a == b || depth < 32 && (a.Arms.ToArray(), b.Arms.ToArray()) switch
    {
        ([Sequence x], [Sequence y]) => x.Readonly == y.Readonly && SameSlots(x.Item, y.Item, depth + 1),
        ([View { ClassName: null } x], [View { ClassName: null } y]) =>
            x.Tail.Kind is TailKind.Exact or TailKind.Open && y.Tail.Kind is TailKind.Exact or TailKind.Open && SameMembers(x, y, depth + 1),
        _ => false,
    };

    // spec: TS-CLASS-003(1). A data implementation has no setter to
    // convert its input. Both aliases must see the stored value.
    private void PlanWritableFields(TypeRef actual, TypeRef expected)
    {
        if (actual.Shape?.Value is { } produced && expected.Shape?.Value is { } place) PlanReplacedCallbacks(produced, place, 0);
        if (!expected.May(Kinds.Object) || !actual.May(Kinds.Object) || expected.Shape?.Value is not { } target) return;
        foreach (var view in target.Arms.OfType<View>())
            foreach (var member in view.Ordered)
            {
                // An empty array in a fresh record says nothing about the next
                // iterable stored through a writable field of its contextual type.
                if (member is { Kind: MemberKind.Data, Readonly: false } &&
                    member.Type.Arms.Any(t => t is Hil.HilShapes.Builtin { Name: "Iterable" }) &&
                    actual.Shape?.Value.Arms.ToArray() is [View { ClassName: null, Tail.Kind: TailKind.Exact } literal] &&
                    literal.Ordered.Any(m => m.Key == member.Key && m.Kind == MemberKind.Data &&
                        m.Type.Arms.ToArray() is [var type] && IsEmpty(type)))
                    accessorLiterals.Add((literal, member.Key.Name));
                if (member.Kind == MemberKind.Accessor && actual.Shape?.Value is { } source)
                    foreach (var original in source.Arms.OfType<View>())
                        if (original.Ordered.Any(m => m.Key == member.Key && m.Kind == MemberKind.Data))
                        {
                            if (original.ClassName is { } name) accessorFields.Add((name, member.Key.Name));
                            else if (original.Tail.Kind == TailKind.Exact) accessorLiterals.Add((original, member.Key.Name));
                        }
            }
    }

    // spec: TS-VALUE-011(21). A literal is stored by its own types. A field that first
    // holds one function can be given any function of its declared type later.
    // bug: A function with a rest parameter takes its arguments packed, which an open field cannot tell. Replacing one by
    // a function of another signature still stops the program.
    private void PlanReplacedCallbacks(Ty actual, Ty expected, int depth)
    {
        if (actual == expected || depth == 8) return;
        foreach (var list in actual.Arms.OfType<Sequence>())
            foreach (var target in expected.Arms.OfType<Sequence>())
                PlanReplacedCallbacks(list.Item, target.Item, depth + 1);
        foreach (var literal in actual.Arms.OfType<View>())
        {
            if (literal is not { ClassName: null, Tail.Kind: TailKind.Exact }) continue;
            foreach (var target in expected.Arms.OfType<View>())
            {
                if (target.Tail.Kind == TailKind.Dictionary)
                    foreach (var field in literal.Ordered) PlanReplacedCallbacks(field.Type, target.Facts.DictionaryBound!, depth + 1);
                foreach (var member in target.Ordered)
                {
                    // spec: TS-ASSIGN-024(1). An absent member of a nested literal can be written through the declared type.
                    if (depth > 0 && target.Tail.Kind == TailKind.Open && member is { Optional: true, Readonly: false, Kind: MemberKind.Data, Key.Kind: KeyKind.Text } &&
                        !literal.Keys.Contains(member.Key) && WrittenNames.Contains(member.Key.Name)) additions.Add((literal, member));
                    if (member.Kind != MemberKind.Data || member.Key.Kind != KeyKind.Text ||
                        literal.Ordered.FirstOrDefault(m => m.Key == member.Key) is not { Kind: MemberKind.Data } field) continue;
                    if (!member.Readonly && field.Type.Arms.ToArray() is [Hil.HilShapes.Callable { Rest: false } held] &&
                        member.Type.Arms.Any(t => t is Hil.HilShapes.Callable && t != held) &&
                        !member.Type.Arms.Any(t => t is Hil.HilShapes.Callable { Rest: true }) && WrittenNames.Contains(member.Key.Name))
                        accessorLiterals.Add((literal, member.Key.Name));
                    else if (!member.Readonly && TakesOthers(field.Type, member.Type) && WrittenNames.Contains(member.Key.Name))
                        accessorLiterals.Add((literal, member.Key.Name));
                    PlanReplacedCallbacks(field.Type, member.Type, depth + 1);
                }
            }
        }
    }

    // Whether a field of the declared type can be given a value that the slot of its first value does not hold: a list
    // where it began with a text, another record, or one of several lists.
    // spec: TS-ASSIGN-011(16)
    private static bool TakesOthers(Ty held, Ty declared)
    {
        if (held == declared) return false;
        int lists = 0, records = 0;
        foreach (var arm in declared.Arms)
            if (arm == Ty.Null || arm == Ty.Undefined)
            {
                // The slot of a list, a record or a collection has no room for absence.
                if (!held.Arms.Any(t => t is Atom)) return true;
            }
            else if (arm is Sequence && ++lists > 1 || arm is View && ++records > 1 || !held.Arms.Any(t => IsAlike(t, arm))) return true;
        return false;

        static bool IsAlike(Ty a, Ty b) => (a, b) switch
        {
            (Atom x, Atom y) => x.Tag == y.Tag,
            (Hil.HilShapes.Builtin x, Hil.HilShapes.Builtin y) => x.Name == y.Name,
            _ => a.GetType() == b.GetType(),
        };
    }

    // The same for a value that goes into a list, a collection or a field.
    private void PlanKeptCallbacks(Op op)
    {
        if (op is { Kind: OpKind.Array, Result.Type.Shape: { } made })
        {
            foreach (var list in made.Value.Arms.OfType<Sequence>())
                foreach (var part in op.Parts)
                    if (part.Value.TypeOf.Shape?.Value is not { } given) continue;
                    else if (part.Kind == PartKind.Item) PlanReplacedCallbacks(given, list.Item, 0);
                    else if (part.Kind == PartKind.Spread) PlanReplacedCallbacks(given, list, 0);
        }
        else if (op is { Kind: OpKind.Object, Result.Type.Shape: { } record })
        {
            foreach (var view in record.Value.Arms.OfType<View>())
                foreach (var part in op.Parts)
                    if (part is { Kind: PartKind.Member, Value.TypeOf.Shape: { } given } &&
                        (view.Ordered.FirstOrDefault(m => m.Key.Name == part.Name)?.Type ??
                            (view.Tail.Kind == TailKind.Dictionary ? view.Facts.DictionaryBound : null)) is { } held)
                        PlanReplacedCallbacks(given.Value, held, 0);
        }
        else if (op is { Kind: OpKind.Write, Name: { } name, Operands: [var holder, var value] })
        {
            if (value.TypeOf.Shape?.Value is not { } given || holder.TypeOf.Shape?.Value is not { } holders) return;
            foreach (var view in holders.Arms.OfType<View>())
                if (view.Ordered.FirstOrDefault(m => m.Key.Name == name) is { Kind: MemberKind.Data } member)
                    PlanReplacedCallbacks(given, member.Type, 0);
        }
        else if (op is { Kind: OpKind.WriteAt, Operands: [var list, _, var item] })
        {
            if (item.TypeOf.Shape?.Value is { } given && list.TypeOf.Shape?.Value is { } lists)
                foreach (var held in Items(lists)) PlanReplacedCallbacks(given, held, 0);
        }
        else if (op is { Kind: OpKind.Call, Target: Target.Library, Operands: [var receiver, ..] } &&
            receiver.TypeOf.Shape?.Value is { } receivers)
            foreach (var held in Items(receivers))
                foreach (var part in op.Parts)
                    if (part.Value.TypeOf.Shape?.Value is not { } given) continue;
                    else if (part.Kind == PartKind.Item) PlanReplacedCallbacks(given, held, 0);
                    else if (part.Kind == PartKind.Spread)
                        foreach (var rows in given.Arms.OfType<Sequence>()) PlanReplacedCallbacks(rows.Item, held, 0);

        static IEnumerable<Ty> Items(Ty type) => type.Arms.SelectMany(t => t switch
        {
            Sequence s => [s.Item],
            View { Tail.Kind: TailKind.Dictionary } d => [d.Facts.DictionaryBound!],
            Hil.HilShapes.Builtin { Name: "Map" or "Set" or "WeakMap", Arguments: [.., var last] } => [last],
            _ => (Ty[])[],
        });
    }

    private readonly HashSet<(Function, int)> spreadLiterals = [];

    private HashSet<string>? writtenNames;

    private HashSet<string> WrittenNames => writtenNames ??=
        [.. AllOps.Where(x => x.Op is { Kind: OpKind.Write, Name: not null }).Select(x => x.Op.Name!)];

    // spec: TS-ASSIGN-030(9). An intersection can reach a callback
    // through a type parameter. Use the callback's writable fields
    // when laying out the original literal.
    private void CallbackFields(Op call)
    {
        if (call.Target is not Target.One { Function: var callee } ||
            !call.Parts.Any(p => p.Value is Caldril.Hil.Operand.Code) ||
            !call.Parts.Any(p => p.Value.TypeOf.Shape?.Value.Arms.ToArray() is
                [View { Tail.Kind: TailKind.Exact }]) || call.Parts.Any(p => p.Kind != PartKind.Item)) return;
        foreach (var step in StepsOf(callee))
        {
            if (step.Target is not Target.Value { Held: Caldril.Hil.Operand.Named callback } ||
                Actual(callback) is not Caldril.Hil.Operand.Code code || step.Parts.Any(p => p.Kind != PartKind.Item)) continue;
            foreach (var (part, parameter) in step.Parts.Zip(code.Function.Parameters))
            {
                if (part.Value is not Caldril.Hil.Operand.Named input ||
                    Actual(input)?.TypeOf.Shape?.Value.Arms.ToArray() is not [View { Tail.Kind: TailKind.Exact } literal] ||
                    parameter.Type.Shape?.Value.Arms.ToArray() is not [View { ClassName: null } target]) continue;
                foreach (var field in target.Ordered)
                    if (field is { Optional: true, Readonly: false, Kind: MemberKind.Data, Key.Kind: KeyKind.Text } &&
                        !literal.Keys.Contains(field.Key))
                        additions.Add((literal, field));
            }
        }

        Caldril.Hil.Operand? Actual(Caldril.Hil.Operand.Named name)
        {
            var i = callee.Parameters.IndexOf(name.Variable);
            return i >= 0 && i < call.Parts.Count ? call.Parts[i].Value : null;
        }
    }

    // spec: CMP-HIL-006(16). A fresh result keeps its identity inside a
    // list or promise. Plan the absent slot before laying out its producer.
    private void PlanResultFields(Ty produced, Ty destination)
    {
        if (produced == destination) return;
        if (destination.Arms.ToArray() is [Hil.HilShapes.Builtin { Name: "Promise", Arguments: [var item] }])
        {
            destination = item;
            if (produced.Arms.ToArray() is [Hil.HilShapes.Builtin { Name: "Promise", Arguments: [var result] }])
                produced = result;
        }
        if (produced.Arms.ToArray() is [Sequence rows] && destination.Arms.ToArray() is [Sequence list])
            (produced, destination) = (rows.Item, list.Item);
        if (destination.Arms.ToArray() is [View { ClassName: null, Tail.Kind: TailKind.Open } target] &&
            produced.Arms.Where(t => t != target).ToArray() is [View { ClassName: null, Tail.Kind: TailKind.Exact } source] &&
            target.Ordered.Where(m => !source.Keys.Contains(m.Key)).ToArray() is
                [{ Optional: true, Readonly: false, Kind: MemberKind.Data, Key.Kind: KeyKind.Text } field])
            additions.Add((source, field));
    }

    // spec: TS-OBJECT-009(3), TS-ASSIGN-011(16), TS-PATTERN-010(20). A field that
    // first holds a literal or a class instance can be replaced
    // through the declared view. Keep the replacement on the holder.
    private void PlanRecordFields(Function scope, Op op)
    {
        if (op.Kind == OpKind.Call) CallbackFields(op);
        PlanKeptCallbacks(op);
        // spec: CMP-HIL-009(4). A write through a common property must
        // share the incoming list with every possible receiver layout.
        if (op is { Kind: OpKind.Write, Name: { } name, Operands: [var receiver, var replacement] } &&
            replacement.TypeOf.May(Kinds.Array) && replacement.TypeOf.Shape?.Value.Arms.ToArray() is [Sequence incoming] &&
            receiver.TypeOf.Shape?.Value is { } destinations)
            foreach (var arm in destinations.Arms.OfType<View>())
                if (arm.Ordered.FirstOrDefault(m => m.Key.Name == name)?.Type is { } fieldType &&
                    fieldType.Arms.OfType<Sequence>().Any(s => s.Item != incoming.Item))
                {
                    boxedItems.Add(incoming.Item);
                    Box(fieldType);
                }
        // spec: VM-LOAD-016(1), TS-VALUE-002(20). The runtime
        // cannot acquire a new witness for a local error interface.
        // Read and write its public fields on the original instance.
        if (op is { Kind: OpKind.Store, Variable: { } local, Operands: [var error] } &&
            error.TypeOf.Shape?.Value.Arms.ToArray() is [Hil.HilShapes.Builtin builtin] && IsError(builtin.Name) &&
            local.Type.Shape?.Value.Arms.ToArray() is [View { ClassName: null, Tail.Kind: TailKind.Open } record] &&
            record.Ordered.All(m => m.Kind == MemberKind.Data && m.Key.Kind == KeyKind.Text &&
                (m.Key.Name is "name" or "message" && m.Type == Ty.String ||
                    m.Key.Name == "cause" && m.Optional && m.Type.Arms.Contains(Ty.Unknown))))
            errorRecords.Add(record);
        // spec: CMP-HIL-005(11), CMP-HIL-009(1). A member can be given more
        // than its inferred type says: the default of a lookup that TypeScript
        // takes for present, or a list seen through its destination's type.
        // The record holds the value itself. A typed read checks it.
        if (op.Kind == OpKind.Object && op.Result?.Type.Shape?.Value.Arms.ToArray() is [View { ClassName: null, Tail.Kind: TailKind.Exact } made])
            foreach (var part in op.Parts)
                if (part is { Kind: PartKind.Member, Name: { } label } && part.Value.TypeOf.Shape?.Value is { } given &&
                    made.Ordered.FirstOrDefault(m => m.Key.Name == label) is { Optional: false, Type: var said } && said != Ty.Unknown &&
                    (said.Arms.ToArray() is [Sequence] && given.Arms.Any(t => t is not Sequence) ||
                     given.Arms.OfType<Atom>().Any(t => !said.Arms.OfType<Atom>().Any(other => other.Tag == t.Tag))))
                    accessorLiterals.Add((made, label));
        // A copy takes over which of several lists a member holds.
        if (op.Kind == OpKind.Object && op.Result?.Type.Shape?.Value.Arms.ToArray() is [View { ClassName: null, Tail.Kind: TailKind.Exact } copy])
            foreach (var part in op.Parts)
                if (part.Kind == PartKind.Spread && part.Value.TypeOf.Shape?.Value is { } copied)
                    foreach (var view in copied.Arms.OfType<View>())
                        foreach (var member in view.Ordered)
                            if (member.Kind == MemberKind.Data && member.Type.Arms.OfType<Sequence>().Skip(1).Any() && copy.Keys.Contains(member.Key))
                                accessorLiterals.Add((copy, member.Key.Name));
        // spec: TS-PATTERN-012(3). Spreading a list creates new
        // slots for the references. A new optional field must still
        // be writable on the original item.
        if (op.Kind == OpKind.Array && op.Result?.Type.Shape?.Value.Arms.ToArray() is [Sequence array])
            foreach (var part in op.Parts)
            {
                if (part.Kind == PartKind.Spread) PlanDestination(part.Value.TypeOf, op.Result.Type);
                if (part.Kind == PartKind.Item && part.Value.TypeOf.Shape?.Value.Arms.ToArray() is
                    [View { ClassName: null, Tail.Kind: TailKind.Exact } row] &&
                    array.Item.Arms.ToArray() is [View { ClassName: null, Tail.Kind: TailKind.Exact } joined] &&
                    !row.Keys.SequenceEqual(joined.Keys) && joined.Ordered.All(m =>
                        m.Kind == MemberKind.Data && m.Key.Kind == KeyKind.Text))
                    itemViews.Add(joined);
            }
        if (op is { Kind: OpKind.Object, Result: { } spread } && op.Parts.Any(p => p.Kind == PartKind.Spread)) spreadLiterals.Add((scope, spread.Id));
        if (op.Kind is not (OpKind.Return or OpKind.Store or OpKind.View) ||
            op.Operands is not [var value]) return;
        // The variable of a literal with a spread can say less of a member: that it is there, or what record it holds.
        if (op is { Kind: OpKind.Store, Variable: { } holder } && value is Caldril.Hil.Operand.Temp literalTemp && spreadLiterals.Contains((scope, literalTemp.Id)) &&
            value.TypeOf.Shape?.Value.Arms.ToArray() is [View { ClassName: null, Tail.Kind: TailKind.Exact } whole] &&
            holder.Type.Shape?.Value.Arms.ToArray() is [View { ClassName: null, Tail.Kind: TailKind.Exact } held] && whole != held &&
            held.Ordered.Any(m => whole.Ordered.FirstOrDefault(other => other.Key == m.Key) is not { } other || other.Optional != m.Optional ||
                other.Type != m.Type && (RecordField(m) || m.Type.Arms.Any(t => t is Sequence))))
            ReadByView(held);
        var place = op.Kind == OpKind.Return ? scope.Result : op.Variable?.Type ?? op.Result?.Type;
        if (place?.Shape?.Value is not { } type) return;
        PlanWritableFields(value.TypeOf, place);
        // spec: TS-ARRAY-015(16). A result type can describe what a literal holds by types of its own, and add the members
        // of the other records that are returned.
        if (op.Kind == OpKind.Return && value.TypeOf.Shape?.Value.Arms.ToArray() is [View { ClassName: null, Tail.Kind: TailKind.Exact } madeHere])
        {
            var declaredResults = (scope.IsAsync && type.Arms.ToArray() is [Hil.HilShapes.Builtin { Name: "Promise", Arguments: [var settled] }] ? settled : type).Arms.ToArray();
            if (declaredResults.All(t => t is View { ClassName: null, Tail.Kind: TailKind.Exact }) && !declaredResults.Contains(madeHere) &&
                declaredResults.Cast<View>().Any(v => v.Ordered.Length != madeHere.Ordered.Length || !v.Ordered.SequenceEqual(madeHere.Ordered)))
                foreach (var declaredResult in declaredResults.Cast<View>()) ReadByView(declaredResult);
        }
        if (value is Caldril.Hil.Operand.Code { Function.Result.Shape: { } result } &&
            type.Arms.ToArray() is [Hil.HilShapes.Callable expected])
            PlanResultFields(result.Value, expected.Result);
        else if (value.TypeOf.Shape?.Value is { } produced &&
            type.Arms.ToArray() is [Sequence or Hil.HilShapes.Builtin { Name: "Promise" }])
            PlanResultFields(produced, type);
        if (value.TypeOf.Shape?.Value.Arms.ToArray() is not [View { Tail.Kind: TailKind.Exact } source]) return;
        foreach (var view in type.Arms.OfType<View>())
        {
            if (view.Tail.Kind != TailKind.Open || view.ClassName != null) continue;
            foreach (var member in view.Ordered)
            {
                // spec: TS-PATTERN-002(16). A method returning [] gets
                // its item slots from the declared method result.
                if (member.Kind == MemberKind.Method && value is Caldril.Hil.Operand.Temp literalValue &&
                    member.Type.Arms.ToArray() is [Hil.HilShapes.Callable operation] &&
                    operation.Result.Arms.ToArray() is [Sequence row] &&
                    StepsOf(scope).FirstOrDefault(s => s.Result == literalValue && s.Kind == OpKind.Object)
                        ?.Parts.FirstOrDefault(p => p.Name == member.Key.Name).Value is Caldril.Hil.Operand.Code { Function: var handler } &&
                    handler.Result.Shape?.Value.Arms.ToArray() is [Sequence originalList] && originalList.Item == Ty.Never &&
                    handler.Body is [.., { Kind: OpKind.Array, Parts.Count: 0, Result: var arrayValue },
                        { Kind: OpKind.Return, Operands: [var direct] }] && arrayValue == direct)
                    callbackResults[handler] = row;
                if (member.Readonly || member.Kind != MemberKind.Data || member.Key.Kind != KeyKind.Text) continue;
                var field = source.Ordered.FirstOrDefault(m => m.Key == member.Key);
                if (field == null)
                {
                    if (member.Optional) additions.Add((source, member));
                    continue;
                }
                if (member.Type == Ty.Unknown ||
                    field.Type.Arms.ToArray() is [Sequence] && member.Type.Arms.Any(a => a is Sequence) &&
                        member.Type.Arms.Any(a => a == Ty.Null || a == Ty.Undefined) ||
                    field.Type.Arms.ToArray() is [View original] && member.Type.Arms.OfType<View>().Any(t => t != original))
                    unionFields.Add((source, member.Key.Name));
            }
        }
    }
}
