using Caldril.Hil;
using Caldril.Shapes;
using Op = Caldril.Hil.Op;
using Operand = Caldril.Hil.Operand;
using Variable = Caldril.Hil.Variable;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilAlternatives
{
    private readonly HashSet<Op> keyLoops = [];
    private readonly HashSet<Op> keyReads = [];

    // spec: CMP-HIL-006(43). Object.assign can give an alias an intersection
    // with no single record shape. Index the loop first. A private property
    // map can establish its keys independently of that declared type.
    private void IndexKeyLoop(Op loop)
    {
        if (loop is not { Name: "in", IsOpen: false, Relies: Relies.AllShown, Item: { } item,
                Operands: [var source], Regions: [{ Body: [_, ..] body }] } ||
            !item.Type.Only(Kinds.String) || !Bans.Refusals(loop, level).Any()) return;
        keyLoops.Add(loop);

        // The entry test proves just this receiver and this iteration's key.
        // Stop before any call, branch or write that might invalidate either.
        Variable? binding = null;
        HashSet<Operand> keys = [item];
        foreach (var step in body)
        {
            switch (step)
            {
                case { Kind: OpKind.Declare or OpKind.Global }: break;
                case { Kind: OpKind.Store, Variable: { } local, Operands: [var value] }
                    when binding == null && value == item:
                    binding = local;
                    keys.Add(new Operand.Named(local));
                    break;
                case { Kind: OpKind.Load, Variable: { } variable, Result: { } saved }:
                    if (variable == binding) keys.Add(saved);
                    break;
                case { Kind: OpKind.ReadAt, Operands: [var target, var key], IsOpen: false, Held: null, From: null,
                        Detail: null or HilBuilder.OrAbsent } when target == source && keys.Contains(key) &&
                    (step.Relies & ~(Relies.PlainMember | Relies.KeyPresent | Relies.InRange)) == 0:
                    keyReads.Add(step);
                    // A getter could run code before a second read.
                    return;
                default: return;
            }
        }
    }

    // Outside a proved map, require an ordinary record, dictionary or
    // array with no enumerable inherited names. Never assume this for an
    // opaque intersection, even for a read of the iteration key.
    private static bool OrdinaryKeys(Operand source) => source.TypeOf.Only(Kinds.Object | Kinds.Array) &&
        ShapeArms(source.TypeOf) is { Length: > 0 } arms && arms.All(t => t is View or Sequence);

    private static readonly TypeRef PresentObject = new("object", Kinds.Object) { Shape = new(() => Ty.Object) };

    // spec: CMP-HIL-006(43). A fresh Object.assign target stays an
    // ordinary object even when the result is an opaque intersection.
    // Prove the target and each source, including the absence of a
    // __proto__ assignment. Keep the call and use its actual keys.
    private bool AssignedKeys(Operand source)
    {
        var remaining = definitions.Count;
        while (remaining-- > 0 && source is Operand.Named local && Private(local.Variable) &&
            definitions.GetValueOrDefault(source) is
                { Kind: OpKind.Store, Operands: [var input], Relies: Relies.None, Detail: null })
            source = input;
        if (definitions.GetValueOrDefault(source) is not
            { Kind: OpKind.Call, Target: Target.Library { Name: "Object.assign" }, Detail: "fresh assignment",
                IsOpen: false, Parts: [{ Value: Operand.Temp target }, _, ..] } call) return false;
        if (FreshDataCopy(call)) return changes.GetValueOrDefault(call) is [.., { Kind: OpKind.Object }];
        return call.Relies == Relies.FixedGlobal && Direct(call) &&
            definitions.TryGetValue(target, out var made) && Literal(made) &&
            call.Parts.All(p => p.Kind == PartKind.Item && ShapeArms(p.Value.TypeOf) is
                [View { Tail.Kind: TailKind.Exact, ClassName: null } view] && view.Ordered.All(m =>
                    m is { Kind: MemberKind.Data, Key.Kind: KeyKind.Text, Key.Name: not "__proto__" }));
    }

    // The input has already been evaluated once. Take the key snapshot
    // before entering the loop and skip keys removed before their turn.
    private void KeyLoops()
    {
        foreach (var loop in keyLoops)
        {
            if (changes.ContainsKey(loop)) continue;
            var source = loop.Operands[0];
            List<Op> steps = [];
            if (!OrdinaryKeys(source))
            {
                if (!AssignedKeys(source)) continue;
                var record = Temp(PresentObject);
                steps.Add(new(OpKind.Narrow) { Operands = [source], From = source.TypeOf, Result = record, At = loop.At });
                source = record;
            }
            var keys = Temp(Strings);
            changes.Add(loop, [.. steps, ObjectCall("keys", source, keys, loop.At), EachKey(loop, keys)]);
            var present = Temp(TypeRef.Boolean);
            GuardTurn(changes, loop, new(OpKind.Call)
            {
                Name = "hasOwn", Target = new Target.Library("Object.hasOwn"), Operands = [new Operand.Outside("Object")],
                Parts = [new(PartKind.Item, null, source), new(PartKind.Item, null, loop.Item!)],
                Result = present, Relies = Relies.FixedGlobal, At = loop.At,
            });
        }
        foreach (var read in keyReads)
        {
            if (changes.ContainsKey(read)) continue;
            var receiver = read.Operands[0];
            if (!OrdinaryKeys(receiver)) continue;
            var key = read.Operands[1];
            List<Op> steps = [];
            if (receiver.TypeOf.Only(Kinds.Array))
            {
                // Array iteration exposes a string. Only the indexed
                // access uses its numeric value, never the user binding.
                var index = Temp(Number);
                steps.Add(Convert("Number", key, index, read.At));
                key = index;
            }
            steps.Add(new(OpKind.ReadAt) { Operands = [receiver, key], Relies = read.Relies & Relies.PlainMember,
                Detail = read.Detail, Result = read.Result, At = read.At });
            changes.Add(read, [.. steps]);
        }
    }

    private static Op EachKey(Op loop, Operand keys) => new(OpKind.ForEach)
    {
        Name = "of", Operands = [keys], Item = loop.Item, Detail = loop.Detail,
        Regions = loop.Regions, Relies = Relies.DeclaredMember, At = loop.At,
    };

    private static void GuardTurn(Dictionary<Op, Op[]> proposed, Op loop, Op check)
    {
        var first = loop.Regions[0].Body[0];
        proposed[first] = [check, new(OpKind.If) { Operands = [check.Result!], At = loop.At,
            Regions = [new("then", []), new("else", [new(OpKind.Continue) { Name = loop.Detail, At = loop.At }])] },
            .. proposed.GetValueOrDefault(first) ?? [first]];
    }
}
