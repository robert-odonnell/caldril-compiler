using Caldril.Hil;
using Caldril.Shapes;
using Op = Caldril.Hil.Op;
using Operand = Caldril.Hil.Operand;
using Variable = Caldril.Hil.Variable;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // What the pairs given to `new Map` say of its values, and what the Map says.
    private static (Ty Given, Ty Wanted)? MapEntry(TypeRef pairs, TypeRef map) =>
        map.Shape?.Value.Arms.ToArray() is [Hil.HilShapes.Builtin { Name: "Map", Arguments: [_, var wanted] }] &&
        pairs.Shape?.Value.Arms.ToArray() is [Sequence { Item: var pair }] && Hil.HilShapes.FixedTuple(pair) is [_, var given] ? (given, wanted) : null;

    // spec: TS-ASSIGN-016(5). A list that began empty holds any value, so nothing compares what is put in it with what
    // its readers take out. The lists, dictionaries and records inside have to be made the way they are read.
    private void PlanGrownLists()
    {
        Dictionary<Variable, (HashSet<Ty> In, HashSet<Ty> Out)> lists = [];
        Dictionary<(Function, int), Variable> loads = [];
        foreach (var (scope, op) in AllOps)
            if (op is { Kind: OpKind.Load, Variable: { } loaded, Result: { } value } && IsGrown(value)) loads[(scope, value.Id)] = loaded;
        foreach (var (scope, op) in AllOps)
        {
            if (op.Kind == OpKind.Array)
                foreach (var part in op.Parts)
                    if (part.Kind == PartKind.Spread && Of(scope, part.Value) is { } copied) TakeItems(copied.Out, op.Result?.Type);
            if (op.Operands.Count == 0 || Of(scope, op.Operands[0]) is not { } list) continue;
            switch (op.Kind)
            {
                case OpKind.ForEach:
                    Take(list.Out, op.Item?.Type);
                    break;
                // A reader that only looks at the items takes the list as it is.
                case OpKind.ReadAt when op.Result is { } taken && !new FunctionLowering(this, scope).ReadsItems(taken):
                    Take(list.Out, taken.Type);
                    break;
                case OpKind.WriteAt:
                    Take(list.In, op.Operands[^1].TypeOf);
                    break;
                case OpKind.Call when op is { Target: Target.Library, Name: "push" or "unshift" }:
                    foreach (var part in op.Parts)
                        if (part.Kind == PartKind.Item) Take(list.In, part.Value.TypeOf);
                    break;
                case OpKind.Call when op.Target is Target.Library:
                    foreach (var part in op.Parts)
                        if (part.Value is Operand.Code { Function: var visitor })
                        {
                            foreach (var p in visitor.Parameters)
                                if (!checkedInputs.Contains(p)) Take(list.Out, p.Type);
                        }
                        else if (part.Value.TypeOf.Shape?.Value.Arms.ToArray() is [Hil.HilShapes.Callable { Parameters: var parameters }])
                            foreach (var p in parameters) list.Out.Add(p);
                    if (op.Name is "find" or "findLast" or "at" or "pop" or "shift") Take(list.Out, op.Result?.Type);
                    else if (op.Name is "filter" or "slice" or "concat") TakeItems(list.Out, op.Result?.Type);
                    break;
            }
        }
        foreach (var (held, read) in lists.Values)
            foreach (var wanted in read)
                foreach (var given in held)
                {
                    Admit(wanted, given);
                    foreach (var rows in wanted.Arms.OfType<Sequence>())
                        foreach (var made in given.Arms.OfType<Sequence>())
                            if (rows.Item != Ty.Unknown && !(rows.Item == made.Item && made.Item.Arms.ToArray() is [Atom]))
                            {
                                boxedItems.Add(rows.Item);
                                boxedItems.Add(made.Item);
                            }
                    foreach (var record in wanted.Arms.OfType<View>()) ReadByView(record);
                }

        // The pairs that a Map is made from hold any value as well.
        foreach (var (_, op) in AllOps)
            if (op is { Kind: OpKind.New, Target: Target.Library, Parts: [{ Kind: PartKind.Item, Value: var pairs }], Result: { } map } &&
                MapEntry(pairs.TypeOf, map.Type) is (var given, var wanted))
                foreach (var held in given.Arms.OfType<View>().Concat(wanted.Arms.OfType<View>())) ReadByView(held);

        static bool IsGrown(Operand list) => list.TypeOf.Shape?.Value.Arms.ToArray() is [Sequence { Item: var item }] && item == Ty.Unknown;

        static void Take(HashSet<Ty> types, TypeRef? type) { if (type?.Shape?.Value is { } taken) types.Add(taken); }

        static void TakeItems(HashSet<Ty> types, TypeRef? type)
        {
            if (type?.Shape?.Value is { } taken) foreach (var list in taken.Arms.OfType<Sequence>()) types.Add(list.Item);
        }

        (HashSet<Ty> In, HashSet<Ty> Out)? Of(Function scope, Operand list)
        {
            var variable = list switch
            {
                Operand.Named named when IsGrown(list) => named.Variable,
                Operand.Temp temp => loads.GetValueOrDefault((scope, temp.Id)),
                _ => null,
            };
            if (variable == null) return null;
            if (!lists.TryGetValue(variable, out var found)) lists.Add(variable, found = ([], []));
            return found;
        }
    }
}
