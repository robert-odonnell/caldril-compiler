using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.Shapes;
using Op = Caldril.Hil.Op;
using Operand = Caldril.Hil.Operand;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // An object that its program first names and then uses as a dictionary is one from the start. Its literal makes the
    // dictionary, and the names of its members read the entries, so that both uses have the same object.
    private readonly Dictionary<View, View> rowTables = new(new SameRow());

    // A literal and the variable that holds it can differ in who may write their members, which says nothing of storage.
    private sealed class SameRow : IEqualityComparer<View>
    {
        public bool Equals(View? x, View? y) => ReferenceEquals(x, y) || x != null && y != null &&
            x.ClassName == y.ClassName && x.Tail.Kind == y.Tail.Kind && x.Ordered.Length == y.Ordered.Length &&
            x.Ordered.Zip(y.Ordered).All(pair => pair.First.Key == pair.Second.Key && pair.First.Optional == pair.Second.Optional &&
                pair.First.Kind == pair.Second.Kind && Same(pair.First.Type, pair.Second.Type));

        public int GetHashCode(View row) => row.Ordered.Aggregate(row.Ordered.Length, (sum, m) => HashCode.Combine(sum, m.Key));

        // A type can hold itself. Two that agree up to there are the same.
        private readonly HashSet<(Ty, Ty)> open = [];

        private bool Same(Ty x, Ty y)
        {
            if (x == y || !open.Add((x, y))) return true;
            try { return SameArms(x, y); }
            finally { open.Remove((x, y)); }
        }

        private bool SameArms(Ty x, Ty y)
        {
            System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
            // A nested literal can be a name for its type. Its arms are the type itself.
            var (left, right) = (x.Arms.ToArray(), y.Arms.ToArray());
            return left.Length == right.Length && left.Zip(right).All(pair => pair.First == pair.Second || pair switch
            {
                (View a, View b) => a.Tail.Kind == TailKind.Exact && Equals(a, b),
                (Sequence a, Sequence b) => IsEmpty(a) || IsEmpty(b) || Same(a.Item, b.Item),
                _ => false,
            });
        }
    }

    // spec: CMP-HIL-009(4,6), TS-ASSIGN-024(1)
    private void PlanRowTables(Function scope, Op op)
    {
        if (GroupedView(op) is { } groups)
        {
            if (groups.Tail.Kind == TailKind.Exact) itemViews.Add(groups);
            hasMappedTables = true;
        }
        if (op.Kind is OpKind.Object or OpKind.Array && op.Result is { } literal) rowLiterals.Add((scope, literal.Id));
        switch (op.Kind)
        {
            case OpKind.Store when op.Variable is { } variable:
                Row(variable.Type, op.Operands[0]);
                break;
            case OpKind.View when op.Result is { } view:
                Row(view.Type, op.Operands[0]);
                break;
            case OpKind.Return when op.Operands is [var returned]:
                if (scope.IsAsync && scope.Result.Shape?.Value.Arms.ToArray() is [Hil.HilShapes.Builtin { Name: "Promise", Arguments: [var settled] }])
                    Rows(settled, returned);
                else if (!scope.IsAsync && !scope.IsGenerator) Row(scope.Result, returned);
                break;
            case OpKind.Write when op.Operands is [var holder, var written] && holder.TypeOf.Shape?.Value is { } holds:
                foreach (var view in holds.Arms.OfType<View>())
                    if (view.Ordered.FirstOrDefault(m => m.Key.Name == op.Name) is { } field) Rows(field.Type, written);
                break;
            case OpKind.WriteAt when op.Operands is [var list, _, var item] && list.TypeOf.Shape?.Value is { } lists:
                foreach (var entry in Entries(lists)) Rows(entry, item);
                break;
            case OpKind.If when op.Result is { } joined:
                foreach (var region in op.Regions)
                    if (region.Body.LastOrDefault() is { Kind: OpKind.Give, Operands: [var given] }) Row(joined.Type, given);
                break;
            case OpKind.Array when op.Result?.Type.Shape?.Value is { } made:
                foreach (var part in op.Parts)
                    if (part.Kind == PartKind.Item)
                        foreach (var entry in Entries(made)) Rows(entry, part.Value);
                break;
            case OpKind.Object when op.Result?.Type.Shape?.Value is { } made:
                foreach (var part in op.Parts)
                    if (part is { Kind: PartKind.Member, Name: { } name })
                        foreach (var view in made.Arms.OfType<View>())
                            if ((view.Ordered.FirstOrDefault(m => m.Key.Name == name)?.Type ??
                                (view.Tail.Kind == TailKind.Dictionary ? view.Facts.DictionaryBound : null)) is { } member)
                                Rows(member, part.Value);
                break;
            case OpKind.Call or OpKind.New or OpKind.CallSuper:
                IReadOnlyList<Function> called = op.Target switch
                {
                    Target.One one => [one.Function],
                    Target.OneOf choices when op.Kind == OpKind.New => byName.TryGetValue(choices.Method, out var type) &&
                        Constructor(type) is { } constructor ? [constructor] : [],
                    Target.OneOf choices => choices.Functions,
                    _ => [],
                };
                foreach (var target in called)
                    for (var i = 0; i < op.Parts.Count && i < target.Parameters.Count; i++)
                    {
                        if (target.Parameters[i].IsRest || op.Parts[i].Kind != PartKind.Item) break;
                        if (!keyInputs.Contains(target.Parameters[i])) Row(target.Parameters[i].Type, op.Parts[i].Value);
                    }
                if (called.Count == 0 && op.Target is Target.Value { Held: var held } && held.TypeOf.Shape?.Value.Arms.ToArray() is
                    [Hil.HilShapes.Callable { Rest: false } signature])
                    for (var i = 0; i < op.Parts.Count && i < signature.Parameters.Length && op.Parts[i].Kind == PartKind.Item; i++)
                        Rows(signature.Parameters[i], op.Parts[i].Value);
                break;
        }

        void Row(TypeRef formal, Operand actual) { if (formal.Shape?.Value is { } type) Rows(type, actual); }

        void Rows(Ty formal, Operand actual)
        {
            if (actual.TypeOf.Shape?.Value is not { } type || !Holds(formal)) return;
            // The one use of a fresh literal says itself how it is stored, unless it is one that says nothing of members
            // or a union of records and a dictionary.
            if (!formal.Arms.Any(arm => arm is View { ClassName: null, Tail.Kind: not TailKind.Dictionary, Ordered.IsEmpty: true }) &&
                !formal.Arms.OfType<View>().Skip(1).Any() &&
                actual is Operand.Temp made && rowLiterals.Contains((scope, made.Id)) && Consumers(scope, actual).Count == 1) return;
            Admit(formal, type);
        }

        static bool Holds(Ty formal)
        {
            foreach (var arm in formal.Arms)
                if (arm is View { ClassName: null } view && (view.Tail.Kind == TailKind.Dictionary || view.Ordered.IsEmpty ||
                    view.Ordered.Any(m => IsTable(m.Type))) || arm is Sequence { Item: not Atom }) return true;
            return false;
        }


        static IEnumerable<Ty> Entries(Ty type) => type.Arms.OfType<Sequence>().Select(s => s.Item)
            .Concat(type.Arms.OfType<View>().Where(v => v.Tail.Kind == TailKind.Dictionary).Select(v => v.Facts.DictionaryBound!));

        Function? Constructor(Class? type)
        {
            // Which class an alias names is found out after this. A base that is not named outright adds nothing here.
            while (type != null)
            {
                if (type.Functions.Find(f => f.Kind == FunctionKind.Constructor) is { } found) return found;
                type = type.Base switch
                {
                    Operand.Made made => made.Class,
                    Operand.Named name => localNames.GetValueOrDefault(name.Variable),
                    _ => null,
                };
            }
            return null;
        }
    }

    private readonly HashSet<(Ty, Ty)> admitted = [];
    private bool blankRows;
    private readonly HashSet<(Function, int)> rowLiterals = [];

    private static bool IsTable(Ty type) => type.Arms.Any(t => t is View { ClassName: null, Tail.Kind: TailKind.Dictionary } or
        Sequence { Item: View { ClassName: null, Tail.Kind: TailKind.Dictionary } });

    private void Admit(Ty formal, Ty actual)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        if (formal == actual || !admitted.Add((formal, actual))) return;
        foreach (var wanted in formal.Arms.OfType<Sequence>())
            foreach (var list in actual.Arms.OfType<Sequence>()) Admit(wanted.Item, list.Item);
        if (formal.Arms.OfType<View>().Where(v => v.ClassName == null).ToArray() is not [var table])
        {
            // A literal that lacks a member of each record in the union can only be the dictionary.
            if (formal.Arms.Where(t => t is View { ClassName: null, Tail.Kind: TailKind.Dictionary }).ToArray() is not [var entries]) return;
            foreach (var arm in actual.Arms)
                if (arm is View { ClassName: null, Tail.Kind: TailKind.Exact } given && formal.Arms.OfType<View>().All(v =>
                    v.Tail.Kind == TailKind.Dictionary || v.Ordered.Any(m => !m.Optional && !given.Keys.Contains(m.Key)))) Admit(entries, arm);
            return;
        }
        // A member can be the dictionary. Its record was made elsewhere, as the result of a callback is.
        if (table.Tail.Kind != TailKind.Dictionary && !table.Ordered.IsEmpty)
        {
            foreach (var arm in actual.Arms)
                if (arm is View { ClassName: null, Tail.Kind: TailKind.Exact } record)
                    foreach (var member in table.Ordered)
                        if (member is { Kind: MemberKind.Data, Key.Kind: KeyKind.Text } &&
                            record.Ordered.FirstOrDefault(m => m.Key == member.Key) is { Kind: MemberKind.Data } given)
                        {
                            Admit(member.Type, given.Type);
                            if (IsTable(member.Type) && !IsTable(given.Type)) ReadByView(record);
                        }
            return;
        }
        // What a variable holds that began as `{}` goes where the empty literal does.
        if (table.Tail.Kind != TailKind.Dictionary && !(table.Ordered.IsEmpty && rowTables.TryGetValue(table, out table!))) return;
        foreach (var arm in actual.Arms)
            if (arm is View { ClassName: null, Tail.Kind: TailKind.Exact } row && row.Lineage.Length == 0 &&
                row.Ordered.All(m => m.Kind == MemberKind.Data && m.Key.Kind == KeyKind.Text))
            {
                if (!rowTables.TryAdd(row, table))
                {
                    // Two kinds of dictionary have one object, whose entries then have open slots.
                    if (rowTables[row].Facts.DictionaryBound == table.Facts.DictionaryBound) continue;
                    tableEntries.Add(rowTables[row].Facts.DictionaryBound!);
                    tableEntries.Add(table.Facts.DictionaryBound!);
                    continue;
                }
                if (row.Ordered.IsEmpty) blankRows = true;
                hasMappedTables = true;
                foreach (var member in row.Ordered) Admit(table.Facts.DictionaryBound!, member.Type);
            }
    }
}
