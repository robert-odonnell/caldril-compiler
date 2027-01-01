using Caldril.Hil;
using Caldril.Shapes;
using Op = Caldril.Hil.Op;
using Operand = Caldril.Hil.Operand;
using Variable = Caldril.Hil.Variable;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private readonly List<View> mixedItems = [];
    private readonly HashSet<Variable> callbackPacks = [];
    private readonly HashSet<View> joinedRecords = [];

    // spec: TS-CLASS-003(1). The inferred element can be the literal
    // type even though another entry is a class. Read both through
    // their common fields and leave instanceof to the actual receiver.
    private void PlanMixedItems(Op op)
    {
        // spec: TS-ARRAY-015(16). An array found by a test can
        // have any element layout. Keep its handle in the record.
        if (op.Kind == OpKind.Object && op.Result?.Type.Shape?.Value.Arms.ToArray() is
            [View { Tail.Kind: TailKind.Exact } rowWithList] && rowWithList.Ordered.Any(OpenArrayField))
        {
            joinedRecords.Add(rowWithList);
            mixedItems.Add(rowWithList);
        }
        // A copy of a list that is one of several tuples has the slots that all of them share.
        if (op.Kind == OpKind.Array && op.Result?.Type.Shape?.Value is { } choice && choice.Arms.Skip(1).Any() && choice.Arms.All(t => t is Sequence))
            Box(choice);
        // spec: TS-ASSIGN-016(5). Evolving arrays retain their
        // original item slots when gathered into a nested list.
        if (op.Kind == OpKind.Array && op.Result?.Type.Shape?.Value.Arms.ToArray() is [Sequence nested] &&
            nested.Item.Arms.Any(t => t is Sequence) &&
            op.Parts.Any(p => p.Kind == PartKind.Item && p.Value.TypeOf.May(Kinds.Array) &&
                p.Value.TypeOf.Shape?.Value.Arms.ToArray() is [Sequence { Item: var held }] && held == Ty.Unknown))
            Box(nested.Item);
        // spec: TS-ASYNC-005(24). A map entry can include the promise
        // type from its context even when this value is null. Its parent
        // must keep room for the same pair, including both kinds of absence.
        if (op.Kind == OpKind.Array && op.Result?.Type.Shape?.Value.Arms.ToArray() is [Sequence entries] &&
            entries.Item.Arms.ToArray() is [Sequence pair] && pair.Item.Arms.Contains(Ty.Null) &&
            op.Parts.Any(p => p.Kind == PartKind.Item &&
                p.Value.TypeOf.Shape?.Value.Arms.ToArray() is [Sequence actual] &&
                actual.Item.Arms.Any(t => t is Hil.HilShapes.Builtin { Name: "Promise" }) &&
                !pair.Item.Arms.Any(t => t is Hil.HilShapes.Builtin { Name: "Promise" })))
            Box(entries.Item);
        if (op.Kind == OpKind.Array && op.Result?.Type.Shape?.Value.Arms.ToArray() is [Sequence list] &&
            list.Item.Arms.ToArray() is [View { Tail.Kind: TailKind.Exact } item] &&
            item.Ordered.All(m => m.Kind == MemberKind.Data && m.Key.Kind == KeyKind.Text) &&
            op.Parts.Any(p => p.Kind == PartKind.Item && p.Value.TypeOf.May(Kinds.Object) &&
                p.Value.TypeOf.Shape?.Value.Arms.OfType<View>().Any(row =>
                    row.ClassName != null || row != item && (row.Ordered.Any(RecordField) || item.Ordered.Any(m => m.Optional))) == true))
            mixedItems.Add(item);
        // spec: TS-ASSIGN-016(5). A class instance can supply
        // the same fields as the inferred literal. Keep the instance.
        if (op.Kind == OpKind.If && op.Result?.Type.Shape?.Value.Arms.Where(t => t != Ty.Undefined && t != Ty.Null).ToArray() is
            [View { Tail.Kind: TailKind.Exact, ClassName: null } inferred] &&
            inferred.Ordered.All(m => m.Kind == MemberKind.Data && m.Key.Kind == KeyKind.Text) &&
            op.Regions.Any(r => r.Body.LastOrDefault() is { Kind: OpKind.Give, Operands: [var arm] } &&
                arm.TypeOf.Shape?.Value.Arms.OfType<View>().Any(v => v.ClassName != null) == true))
            itemViews.Add(inferred);
        // spec: TS-SYNTAX-014(13). A field missing on the literal
        // branch can be written through the common type after the join.
        if (op.Kind == OpKind.If && op.Result?.Type.Shape?.Value.Arms.ToArray() is
            [View { ClassName: null, Tail.Kind: TailKind.Open } common])
            foreach (var region in op.Regions)
                if (region.Body.LastOrDefault() is { Kind: OpKind.Give, Operands: [var branch] } &&
                    branch.TypeOf.Shape?.Value.Arms.ToArray() is [View { Tail.Kind: TailKind.Exact } record] &&
                    common.Ordered.Where(m => !record.Keys.Contains(m.Key)).ToArray() is
                        [{ Kind: MemberKind.Data, Key.Kind: KeyKind.Text, Optional: true, Readonly: false } field])
                    additions.Add((record, field));
        // spec: TS-ARRAY-015(16). The arms may store different arrays.
        if (op.Kind == OpKind.If && op.Result?.Type.Shape?.Value.Arms.ToArray() is
            [View { Tail.Kind: TailKind.Exact } joined] && joined.Ordered.Any(OpenArrayField))
        {
            itemViews.Add(joined);
            mixedItems.Add(joined);
            foreach (var region in op.Regions)
                if (region.Body.LastOrDefault() is { Kind: OpKind.Give, Operands: [var value] } &&
                    value.TypeOf.Shape?.Value.Arms.ToArray() is [View { Tail.Kind: TailKind.Exact } arm])
                    joinedRecords.Add(arm);
        }
    }

    private void ReadByView(View record)
    {
        if (record is { ClassName: null, Tail.Kind: TailKind.Exact, Ordered.IsEmpty: false } &&
            record.Ordered.All(m => m.Kind == MemberKind.Data && m.Key.Kind == KeyKind.Text) && !ItemView(record)) mixedItems.Add(record);
    }

    private bool ItemView(View view) => itemViews.Contains(view) || rowTables.Count != 0 && rowTables.ContainsKey(view) ||
        view.Tail.Kind == TailKind.Exact && mixedItems.Exists(v =>
            v.Ordered.Length == view.Ordered.Length && v.Ordered.Zip(view.Ordered).All(pair =>
                pair.First == pair.Second || pair.First.Key == pair.Second.Key &&
                (OpenArrayField(pair.First) && OpenArrayField(pair.Second) ||
                    RecordField(pair.First) && RecordField(pair.Second))));

    // spec: TS-ARRAY-015(16). An element can hold a literal in
    // one row and a projection in the next. Read the field from
    // the row and project the nested object at its own use.
    private static bool RecordField(Member field) => field.Kind == MemberKind.Data &&
        field.Type.Arms.ToArray() is [View { ClassName: null, Tail.Kind: TailKind.Open or TailKind.Exact }];

    private static bool OpenArrayField(Member field) => field.Kind == MemberKind.Data &&
        field.Type.Arms.ToArray() is [Sequence { Item: var item }] && item == Ty.Unknown;

    // spec: TS-ITERATION-006(18). An iterable with length may be
    // an array. Keep its identity and read length on the actual value.
    private static bool IterableWithLength(Ty t) =>
        t is View { ClassName: null, Tail.Kind: TailKind.Open, Ordered.Length: 2 } view &&
        Hil.HilShapes.IsIterable(view) &&
        view.Ordered.Any(m => m.Key.Name == "length" && m.Kind == MemberKind.Data && !m.Optional && m.Type == Ty.Number);

    // spec: TS-GENERIC-006(18), TS-PATTERN-008(2). Text, arrays and
    // records can all be the very same argument returned by the callee.
    private static bool LengthConstraint(Ty t) =>
        t is View { ClassName: null, Tail.Kind: TailKind.Open, Ordered:
            [{ Key.Name: "length", Kind: MemberKind.Data, Optional: false, Type: var item }] } &&
        item == Ty.Number;

    // spec: TS-PATTERN-012(29). A rest tuple describes only the used
    // prefix. The index and source array are still passed by the caller.
    private void PlanCallbackPack(Op op)
    {
        if (op.Target is not Target.Library { Name: var name } ||
            !(name.StartsWith("Array.", StringComparison.Ordinal) || name.StartsWith("ReadonlyArray.", StringComparison.Ordinal) ||
                name is "Map.forEach" or "Set.forEach" or "ReadonlyMap.forEach" or "ReadonlySet.forEach") ||
            op.Parts is not [{ Value: Operand.Code code }, ..] ||
            code.Function.Parameters.LastOrDefault() is not { IsRest: true, Changes: false, IsCaptured: false } pack)
            return;
        var input = new Operand.Named(pack);
        if (StepsOf(code.Function).Where(s => s.Uses.Contains(input)).All(s =>
            s is { Kind: OpKind.ReadAt or OpKind.Items, Operands: [var source, ..] } && source == input ||
            s.Kind == OpKind.Call && s.Parts.Any(p => p.Kind == PartKind.Spread && p.Value == input)))
            callbackPacks.Add(pack);
    }
}
